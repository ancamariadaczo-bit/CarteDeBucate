using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

public sealed class S3AccountDeletionRegister(
    IAmazonS3 client, string bucketName, string environmentId, Guid lineageId) : IAccountDeletionRegister
{
    private const int SchemaVersion = 1;
    private const string EnvironmentKey = "v1/environment.json";
    private const string AccountsPrefix = "v1/accounts/";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        AllowDuplicateProperties = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters =
        {
            new CanonicalUuidConverter(),
            new UtcTimestampConverter(),
            new JsonStringEnumConverter<AccountDeletionState>(allowIntegerValues: false)
        }
    };

    public async Task<VersionedDeletionRecord?> ReadAsync(
        Guid accountUuid, CancellationToken cancellationToken = default)
    {
        if (accountUuid == Guid.Empty)
        {
            throw new ArgumentException("An account UUID is required.", nameof(accountUuid));
        }

        await ValidateEnvironmentAsync(cancellationToken);
        return await ReadRecordAsync(accountUuid, cancellationToken);
    }

    public async Task<DeletionWriteResult> PutAsync(
        AccountDeletionRecord record, string? expectedVersion, CancellationToken cancellationToken = default)
    {
        ValidateRecord(record, record.AccountUuid);
        await ValidateEnvironmentAsync(cancellationToken);

        if (expectedVersion is null)
        {
            if (record.State is not (AccountDeletionState.Prepared or AccountDeletionState.Cancelled))
            {
                throw new InvalidOperationException("A new deletion record must be Prepared or Cancelled.");
            }
        }
        else
        {
            if (!IsEntityTag(expectedVersion))
            {
                throw new ArgumentException("A concrete S3 ETag is required.", nameof(expectedVersion));
            }

            VersionedDeletionRecord? current = await ReadRecordAsync(record.AccountUuid, cancellationToken);
            if (current?.Version != expectedVersion)
            {
                return DeletionWriteResult.Conflict;
            }

            ValidateTransition(current.Record, record);
        }

        var request = new PutObjectRequest
        {
            BucketName = bucketName,
            Key = AccountKey(record.AccountUuid),
            ContentType = "application/json",
            ContentBody = JsonSerializer.Serialize(record, JsonOptions),
            UseChunkEncoding = false,
            IfNoneMatch = expectedVersion is null ? "*" : null,
            IfMatch = expectedVersion
        };

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await client.PutObjectAsync(request, cancellationToken);
            return DeletionWriteResult.Applied;
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == HttpStatusCode.PreconditionFailed ||
            (exception.StatusCode == HttpStatusCode.Conflict && exception.ErrorCode == "ConditionalRequestConflict"))
        {
            return DeletionWriteResult.Conflict;
        }
        catch (AmazonServiceException exception) when (
            exception.StatusCode is 0 or HttpStatusCode.RequestTimeout || (int)exception.StatusCode >= 500)
        {
            return DeletionWriteResult.Unknown;
        }
        catch (Exception exception) when (
            exception is AmazonClientException or OperationCanceledException or TimeoutException or HttpRequestException or IOException)
        {
            return DeletionWriteResult.Unknown;
        }
    }

    public async Task<IReadOnlyList<VersionedDeletionRecord>> ReadAllAsync(
        CancellationToken cancellationToken = default)
    {
        await ValidateEnvironmentAsync(cancellationToken);

        List<VersionedDeletionRecord> records = [];
        HashSet<Guid> accountUuids = [];
        HashSet<string> continuationTokens = new(StringComparer.Ordinal);
        string? continuationToken = null;

        do
        {
            var request = new ListObjectsV2Request
            {
                BucketName = bucketName,
                Prefix = AccountsPrefix,
                ContinuationToken = continuationToken
            };
            ListObjectsV2Response page = await client.ListObjectsV2Async(request, cancellationToken);

            // SDK v4 can return a null collection for an empty page.
            if (page.IsTruncated is null || page.CommonPrefixes is { Count: > 0 } ||
                page.KeyCount != (page.S3Objects?.Count ?? 0))
            {
                throw new InvalidDataException("The deletion register listing is incomplete.");
            }

            continuationToken = page.NextContinuationToken;
            if (page.IsTruncated == true
                ? string.IsNullOrWhiteSpace(continuationToken) || !continuationTokens.Add(continuationToken)
                : continuationToken is not null)
            {
                throw new InvalidDataException("The deletion register listing has invalid pagination.");
            }

            foreach (S3Object item in page.S3Objects ?? [])
            {
                if (item.Key is null || !item.Key.StartsWith(AccountsPrefix, StringComparison.Ordinal) ||
                    !item.Key.EndsWith(".json", StringComparison.Ordinal) ||
                    !TryParseUuid(item.Key[AccountsPrefix.Length..^".json".Length], out Guid accountUuid) ||
                    !accountUuids.Add(accountUuid))
                {
                    throw new InvalidDataException("The deletion register listing contains an invalid account key.");
                }

                VersionedDeletionRecord record = await ReadRecordAsync(accountUuid, cancellationToken)
                    ?? throw new InvalidDataException("An account record disappeared from the deletion register listing.");
                records.Add(record);
            }
        }
        while (continuationToken is not null);

        return records;
    }

    private async Task ValidateEnvironmentAsync(CancellationToken cancellationToken)
    {
        using GetObjectResponse response = await GetObjectAsync(EnvironmentKey, cancellationToken);
        EnvironmentMarker marker = await ReadJsonAsync<EnvironmentMarker>(response, cancellationToken);
        if (marker.SchemaVersion != SchemaVersion || marker.EnvironmentId != environmentId ||
            string.IsNullOrWhiteSpace(environmentId) || marker.LineageId != lineageId)
        {
            throw new InvalidDataException("The deletion register marker does not match the environment and database lineage.");
        }
    }

    private async Task<VersionedDeletionRecord?> ReadRecordAsync(Guid accountUuid, CancellationToken cancellationToken)
    {
        GetObjectResponse response;
        try
        {
            response = await GetObjectAsync(AccountKey(accountUuid), cancellationToken);
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == HttpStatusCode.NotFound &&
            exception.ErrorCode == "NoSuchKey")
        {
            return null;
        }

        using (response)
        {
            AccountDeletionRecord record = await ReadJsonAsync<AccountDeletionRecord>(response, cancellationToken);
            ValidateRecord(record, accountUuid);
            if (!IsEntityTag(response.ETag))
            {
                throw new InvalidDataException("The deletion register record has no concrete ETag.");
            }

            return new VersionedDeletionRecord(record, response.ETag);
        }
    }

    private Task<GetObjectResponse> GetObjectAsync(string key, CancellationToken cancellationToken)
        => client.GetObjectAsync(new GetObjectRequest { BucketName = bucketName, Key = key }, cancellationToken);

    private static async Task<T> ReadJsonAsync<T>(GetObjectResponse response, CancellationToken cancellationToken)
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<T>(response.ResponseStream, JsonOptions, cancellationToken)
                ?? throw new InvalidDataException("The deletion register contains an empty document.");
        }
        catch (JsonException)
        {
            throw new InvalidDataException("The deletion register contains malformed JSON.");
        }
    }

    private void ValidateRecord(AccountDeletionRecord record, Guid accountUuid)
    {
        if (record.SchemaVersion != SchemaVersion || record.EnvironmentId != environmentId ||
            record.LineageId != lineageId || record.AccountUuid != accountUuid ||
            record.LineageId == Guid.Empty || record.AccountUuid == Guid.Empty || record.OperationId == Guid.Empty ||
            !Enum.IsDefined(record.State) || record.PreparedAtUtc == default ||
            record.PreparedAtUtc.Offset != TimeSpan.Zero || record.UpdatedAtUtc.Offset != TimeSpan.Zero ||
            record.UpdatedAtUtc < record.PreparedAtUtc || record.PhotoKeys is null)
        {
            throw new InvalidDataException("The deletion register contains invalid account record metadata.");
        }

        HashSet<string> photoKeys = new(StringComparer.Ordinal);
        foreach (string photoKey in record.PhotoKeys)
        {
            try
            {
                RecipePhotoStorageKey.Validate(photoKey);
            }
            catch (ArgumentException)
            {
                throw new InvalidDataException("The deletion register contains an invalid photo key.");
            }

            if (!photoKeys.Add(photoKey))
            {
                throw new InvalidDataException("The deletion register contains a duplicate photo key.");
            }
        }
    }

    private static void ValidateTransition(AccountDeletionRecord current, AccountDeletionRecord next)
    {
        bool valid = (current.State, next.State) switch
        {
            (AccountDeletionState.Cancelled, AccountDeletionState.Prepared) => current.OperationId != next.OperationId &&
                next.PreparedAtUtc >= current.UpdatedAtUtc,
            (AccountDeletionState.Prepared, AccountDeletionState.Cancelled or AccountDeletionState.Committed) or
            (AccountDeletionState.Committed, AccountDeletionState.Completed) => current.OperationId == next.OperationId &&
                current.PreparedAtUtc == next.PreparedAtUtc && current.PhotoKeys.ToHashSet(StringComparer.Ordinal).SetEquals(next.PhotoKeys),
            _ => false
        };

        if (!valid || next.UpdatedAtUtc < current.UpdatedAtUtc)
        {
            throw new InvalidOperationException("The deletion register transition is invalid.");
        }
    }

    private static string AccountKey(Guid accountUuid) => $"{AccountsPrefix}{accountUuid:D}.json";

    private static bool IsEntityTag(string? value) =>
        value is { Length: > 2 } && value[0] == '"' && value[^1] == '"' &&
        value[1..^1].All(character => character is > ' ' and < '\u007f' and not ('"' or '*'));

    private static bool TryParseUuid(string? value, out Guid uuid) =>
        Guid.TryParseExact(value, "D", out uuid) && uuid != Guid.Empty && value == uuid.ToString("D");

    private sealed record EnvironmentMarker(int SchemaVersion, string EnvironmentId, Guid LineageId);

    private sealed class UtcTimestampConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String ||
                !reader.TryGetDateTimeOffset(out DateTimeOffset timestamp) || timestamp.Offset != TimeSpan.Zero ||
                reader.GetString() is not { } text ||
                (!text.EndsWith('Z') && !text.EndsWith("+00:00", StringComparison.Ordinal)))
            {
                throw new JsonException("An explicit UTC timestamp is required.");
            }

            return timestamp;
        }

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
            => writer.WriteStringValue(value.UtcDateTime);
    }

    private sealed class CanonicalUuidConverter : JsonConverter<Guid>
    {
        public override Guid Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => reader.TokenType == JsonTokenType.String && TryParseUuid(reader.GetString(), out Guid uuid)
                ? uuid
                : throw new JsonException("A canonical UUID is required.");

        public override void Write(Utf8JsonWriter writer, Guid value, JsonSerializerOptions options)
            => writer.WriteStringValue(value.ToString("D"));
    }
}
