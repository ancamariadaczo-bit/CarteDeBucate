using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

public sealed class S3AccountDeletionRegisterTests : IDisposable
{
    private const string EnvironmentId = "test";
    private const string MarkerKey = "v1/environment.json";
    private static readonly Guid LineageId = Guid.NewGuid();
    private static readonly DateTimeOffset PreparedAt = new(2026, 12, 7, 0, 0, 0, TimeSpan.Zero);

    private readonly FakeS3Handler _storage = new();
    private readonly AmazonS3Client _client;
    private readonly IAccountDeletionRegister _register;

    public S3AccountDeletionRegisterTests()
    {
        _storage.Store(MarkerKey, JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            environmentId = EnvironmentId,
            lineageId = LineageId
        }));
        _client = new AmazonS3Client(new BasicAWSCredentials("test", "test"), new AmazonS3Config
        {
            RegionEndpoint = RegionEndpoint.EUWest1,
            MaxErrorRetry = 0,
            HttpClientFactory = new FakeS3HttpClientFactory(_storage)
        });
        _register = new S3AccountDeletionRegister(_client, "account-deletion-test", EnvironmentId, LineageId);
    }

    [Fact]
    public async Task PutAsync_WhenCommitResponseTimesOutAfterWrite_ShouldConfirmCommitOnRead()
    {
        AccountDeletionRecord prepared = PrepareRecord();
        string version = await WritePreparedAsync(prepared);
        AccountDeletionRecord commit = Transition(prepared, AccountDeletionState.Committed);
        _storage.CommitFault = CommitFault.LoseResponse;

        Assert.Equal(DeletionWriteResult.Unknown, await _register.PutAsync(commit, version));
        Assert.Equal(DeletionWriteResult.Conflict,
            await _register.PutAsync(Transition(prepared, AccountDeletionState.Cancelled), version));
        VersionedDeletionRecord stored = await ReadRequiredAsync(prepared.AccountUuid);

        Assert.Equal(AccountDeletionState.Committed, stored.Record.State);
        Assert.Equal(commit.OperationId, stored.Record.OperationId);
        Assert.NotEqual(version, stored.Version);
        Assert.Equal(DeletionWriteResult.Applied,
            await _register.PutAsync(Transition(commit, AccountDeletionState.Completed), stored.Version));
        Assert.Equal(AccountDeletionState.Completed, (await ReadRequiredAsync(prepared.AccountUuid)).Record.State);
    }

    [Fact]
    public async Task PutAsync_WhenCancellationWinsAfterTimeout_ShouldFenceTheDelayedCommit()
    {
        AccountDeletionRecord prepared = PrepareRecord();
        string version = await WritePreparedAsync(prepared);
        _storage.CommitFault = CommitFault.DelayWrite;

        Assert.Equal(DeletionWriteResult.Unknown,
            await _register.PutAsync(Transition(prepared, AccountDeletionState.Committed), version));
        VersionedDeletionRecord observed = await ReadRequiredAsync(prepared.AccountUuid);
        Assert.Equal(AccountDeletionState.Prepared, observed.Record.State);
        Assert.Equal(version, observed.Version);

        Assert.Equal(DeletionWriteResult.Applied,
            await _register.PutAsync(Transition(prepared, AccountDeletionState.Cancelled), observed.Version));
        Assert.Equal(HttpStatusCode.PreconditionFailed, _storage.ApplyDelayedCommit());
        VersionedDeletionRecord cancelled = await ReadRequiredAsync(prepared.AccountUuid);
        Assert.Equal(AccountDeletionState.Cancelled, cancelled.Record.State);
        Assert.Equal(prepared.OperationId, cancelled.Record.OperationId);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _register.PutAsync(prepared, cancelled.Version));
        AccountDeletionRecord next = PrepareRecord() with
        {
            AccountUuid = prepared.AccountUuid,
            PreparedAtUtc = cancelled.Record.UpdatedAtUtc,
            UpdatedAtUtc = cancelled.Record.UpdatedAtUtc
        };
        Assert.Equal(DeletionWriteResult.Applied, await _register.PutAsync(next, cancelled.Version));
        Assert.Equal(next.OperationId, (await ReadRequiredAsync(prepared.AccountUuid)).Record.OperationId);
    }

    [Fact]
    public async Task PutAsync_WhenAccountHasNoRecord_ShouldAllowFencingAnAmbiguousFirstPrepare()
    {
        AccountDeletionRecord prepared = PrepareRecord();

        Assert.Equal(DeletionWriteResult.Applied,
            await _register.PutAsync(Transition(prepared, AccountDeletionState.Cancelled), null));
        Assert.Equal(DeletionWriteResult.Conflict, await _register.PutAsync(prepared, null));
        Assert.Equal(AccountDeletionState.Cancelled, (await ReadRequiredAsync(prepared.AccountUuid)).Record.State);
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, "ConditionalRequestConflict", DeletionWriteResult.Conflict)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "ServiceUnavailable", DeletionWriteResult.Unknown)]
    public async Task PutAsync_WhenS3RejectsRequest_ShouldPreserveTheWriteOutcome(
        HttpStatusCode status, string errorCode, DeletionWriteResult expected)
    {
        AccountDeletionRecord prepared = PrepareRecord();
        string version = await WritePreparedAsync(prepared);
        _storage.PutError = (status, errorCode);

        Assert.Equal(expected, await _register.PutAsync(Transition(prepared, AccountDeletionState.Committed), version));
        Assert.Equal(AccountDeletionState.Prepared, (await ReadRequiredAsync(prepared.AccountUuid)).Record.State);
    }

    [Fact]
    public async Task PutAsync_WhenTransitionChangesInventory_ShouldRejectIt()
    {
        AccountDeletionRecord prepared = PrepareRecord();
        string version = await WritePreparedAsync(prepared);
        AccountDeletionRecord altered = Transition(prepared, AccountDeletionState.Committed) with { PhotoKeys = [] };

        await Assert.ThrowsAsync<InvalidOperationException>(() => _register.PutAsync(altered, version));

        Assert.Equal(AccountDeletionState.Prepared, (await ReadRequiredAsync(prepared.AccountUuid)).Record.State);
    }

    [Fact]
    public async Task ReadAsync_WhenS3ReportsMissingKey_ShouldReturnNull()
    {
        Assert.Null(await _register.ReadAsync(Guid.NewGuid()));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "AccessDenied")]
    [InlineData(HttpStatusCode.NotFound, "NoSuchBucket")]
    public async Task ReadAsync_WhenS3CannotConfirmAbsence_ShouldThrow(HttpStatusCode status, string errorCode)
    {
        Guid accountUuid = Guid.NewGuid();
        _storage.Errors[AccountKey(accountUuid)] = (status, errorCode);

        AmazonS3Exception failure = await Assert.ThrowsAsync<AmazonS3Exception>(() => _register.ReadAsync(accountUuid));
        Assert.Equal(errorCode, failure.ErrorCode);
    }

    [Fact]
    public async Task ReadAllAsync_WhenTheRegisterIsEmpty_ShouldReturnNoRecords()
    {
        _storage.Pages[""] = Listing([]);

        Assert.Empty(await _register.ReadAllAsync());
    }

    [Fact]
    public async Task ReadAllAsync_WhenTheMarkerIsMissing_ShouldFailBeforeListing()
    {
        _storage.Objects.Remove(MarkerKey);

        AmazonS3Exception failure = await Assert.ThrowsAnyAsync<AmazonS3Exception>(() => _register.ReadAllAsync());
        Assert.Equal("NoSuchKey", failure.ErrorCode);
        Assert.Empty(_storage.RequestedContinuations);
    }

    [Fact]
    public async Task ReadAllAsync_WhenListingSpansPages_ShouldFetchEveryRecord()
    {
        AccountDeletionRecord first = PrepareRecord();
        AccountDeletionRecord second = PrepareRecord();
        string firstVersion = await WritePreparedAsync(first);
        string secondVersion = await WritePreparedAsync(second);
        _storage.Pages[""] = Listing([AccountKey(first.AccountUuid)], "second");
        _storage.Pages["second"] = Listing([AccountKey(second.AccountUuid)]);

        IReadOnlyList<VersionedDeletionRecord> records = await _register.ReadAllAsync();

        Assert.Collection(records,
            record => Assert.Equal((first.AccountUuid, firstVersion), (record.Record.AccountUuid, record.Version)),
            record => Assert.Equal((second.AccountUuid, secondVersion), (record.Record.AccountUuid, record.Version)));
    }

    [Theory]
    [InlineData("missing token")]
    [InlineData("repeated token")]
    [InlineData("incorrect key count")]
    [InlineData("missing record")]
    [InlineData("invalid account key")]
    public async Task ReadAllAsync_WhenListingCannotBeFullyValidated_ShouldThrow(string problem)
    {
        switch (problem)
        {
            case "missing token":
                _storage.Pages[""] = Listing([], truncated: true);
                break;
            case "repeated token":
                _storage.Pages[""] = Listing([], "repeat");
                _storage.Pages["repeat"] = Listing([], "repeat");
                break;
            case "incorrect key count":
                _storage.Pages[""] = Listing([], keyCount: 1);
                break;
            case "missing record":
                _storage.Pages[""] = Listing([AccountKey(Guid.NewGuid())]);
                break;
            case "invalid account key":
                _storage.Pages[""] = Listing(["v1/accounts/garbage.json"]);
                break;
        }

        await Assert.ThrowsAsync<InvalidDataException>(() => _register.ReadAllAsync());
    }

    [Fact]
    public async Task ReadAllAsync_WhenMarkerHasDifferentLineage_ShouldThrowBeforeListing()
    {
        _storage.Store(MarkerKey, JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            environmentId = EnvironmentId,
            lineageId = Guid.NewGuid()
        }));

        await Assert.ThrowsAsync<InvalidDataException>(() => _register.ReadAllAsync());
        Assert.Empty(_storage.RequestedContinuations);
    }

    [Theory]
    [InlineData("accountUuid", "\"A0000000-0000-4000-8000-000000000001\"")]
    [InlineData("accountUuid", "\"a0000000-0000-4000-8000-000000000002\"")]
    [InlineData("operationId", "\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("schemaVersion", "2")]
    [InlineData("schemaVersion", "\"1\"")]
    [InlineData("environmentId", "\"other\"")]
    [InlineData("state", "2")]
    [InlineData("updatedAtUtc", "\"2026-12-07T01:00:00+01:00\"")]
    [InlineData("updatedAtUtc", "\"2026-12-07T00:00:00\"")]
    [InlineData("photoKeys", "[\"../photo.jpg\"]")]
    [InlineData("photoKeys", "[\"a0000000000040008000000000000001.jpg\",\"a0000000000040008000000000000001.jpg\"]")]
    public async Task ReadAsync_WhenRecordContainsInvalidData_ShouldThrow(string field, string jsonValue)
    {
        AccountDeletionRecord record = PrepareRecord() with
        {
            AccountUuid = Guid.Parse("a0000000-0000-4000-8000-000000000001")
        };
        await WritePreparedAsync(record);
        string key = AccountKey(record.AccountUuid);
        using JsonDocument document = JsonDocument.Parse(_storage.Objects[key].Body);
        string body = document.RootElement.GetRawText().Replace(
            $"\"{field}\":{document.RootElement.GetProperty(field).GetRawText()}",
            $"\"{field}\":{jsonValue}", StringComparison.Ordinal);
        _storage.Store(key, body);

        await Assert.ThrowsAsync<InvalidDataException>(() => _register.ReadAsync(record.AccountUuid));
    }

    private async Task<string> WritePreparedAsync(AccountDeletionRecord record)
    {
        Assert.Equal(DeletionWriteResult.Applied, await _register.PutAsync(record, null));
        return (await ReadRequiredAsync(record.AccountUuid)).Version;
    }

    private async Task<VersionedDeletionRecord> ReadRequiredAsync(Guid accountUuid) =>
        Assert.IsType<VersionedDeletionRecord>(await _register.ReadAsync(accountUuid));

    private static AccountDeletionRecord PrepareRecord() =>
        new(1, EnvironmentId, LineageId, Guid.NewGuid(), Guid.NewGuid(), AccountDeletionState.Prepared,
            PreparedAt, PreparedAt, [$"{Guid.NewGuid():N}.jpg"]);

    private static AccountDeletionRecord Transition(AccountDeletionRecord record, AccountDeletionState state) =>
        record with { State = state, UpdatedAtUtc = record.UpdatedAtUtc.AddSeconds(1) };

    private static string AccountKey(Guid accountUuid) => $"v1/accounts/{accountUuid:D}.json";

    private static string Listing(string[] keys, string? next = null, bool truncated = false, int? keyCount = null) =>
        new XElement("ListBucketResult",
            new XElement("IsTruncated", truncated || next is not null),
            new XElement("KeyCount", keyCount ?? keys.Length),
            next is null ? null : new XElement("NextContinuationToken", next),
            keys.Select(key => new XElement("Contents", new XElement("Key", key)))).ToString();

    public void Dispose()
    {
        _client.Dispose();
        _storage.Dispose();
    }

    private enum CommitFault
    {
        None,
        LoseResponse,
        DelayWrite
    }

    private sealed class FakeS3HttpClientFactory(FakeS3Handler handler) : HttpClientFactory
    {
        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(handler, disposeHandler: false);
    }

    private sealed class FakeS3Handler : HttpMessageHandler
    {
        private record PendingWrite(string Key, string Body, string? IfMatch, string? IfNoneMatch);

        private PendingWrite? _delayedCommit;

        public Dictionary<string, (string Body, string ETag)> Objects { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> Pages { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, (HttpStatusCode Status, string ErrorCode)> Errors { get; } = new(StringComparer.Ordinal);
        public List<string> RequestedContinuations { get; } = [];
        public CommitFault CommitFault { get; set; }
        public (HttpStatusCode Status, string ErrorCode)? PutError { get; set; }

        public void Store(string key, string body)
        {
            // S3 uses the MD5 digest as the ETag for a single-part SSE-S3 object.
            string digest = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(body)));
            Objects[key] = (body, $"\"{digest}\"");
        }

        public HttpStatusCode ApplyDelayedCommit() => Apply(Assert.IsType<PendingWrite>(_delayedCommit));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri uri = Assert.IsType<Uri>(request.RequestUri, exactMatch: false);
            string key = uri.AbsolutePath.TrimStart('/');
            if (request.Method == HttpMethod.Get)
            {
                if (uri.Query.Contains("list-type=2", StringComparison.Ordinal))
                {
                    var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query);
                    Assert.Equal("v1/accounts/", query["prefix"].ToString());
                    string continuation = query.GetValueOrDefault("continuation-token").ToString();
                    RequestedContinuations.Add(continuation);
                    return Response(HttpStatusCode.OK, Pages[continuation]);
                }

                if (Errors.TryGetValue(key, out var error))
                {
                    return Error(error.Status, error.ErrorCode);
                }

                return Objects.TryGetValue(key, out var stored)
                    ? Response(HttpStatusCode.OK, stored.Body, stored.ETag)
                    : Error(HttpStatusCode.NotFound, "NoSuchKey");
            }

            Assert.Equal(HttpMethod.Put, request.Method);
            if (PutError is { } putError)
            {
                return Error(putError.Status, putError.ErrorCode);
            }

            string body = await request.Content!.ReadAsStringAsync(cancellationToken);
            var write = new PendingWrite(key, body, Header(request, "If-Match"), Header(request, "If-None-Match"));
            using JsonDocument document = JsonDocument.Parse(body);
            if (document.RootElement.GetProperty("state").GetString() == "Committed")
            {
                switch (CommitFault)
                {
                    case CommitFault.LoseResponse:
                        Assert.Equal(HttpStatusCode.OK, Apply(write));
                        throw new TaskCanceledException("Simulated response timeout after S3 committed the write.");
                    case CommitFault.DelayWrite:
                        _delayedCommit = write;
                        throw new TaskCanceledException("Simulated response timeout before S3 evaluated the write.");
                }
            }

            return Apply(write) == HttpStatusCode.OK
                ? Response(HttpStatusCode.OK, "", Objects[key].ETag)
                : Error(HttpStatusCode.PreconditionFailed, "PreconditionFailed");
        }

        private HttpStatusCode Apply(PendingWrite write)
        {
            if (Objects.TryGetValue(write.Key, out var current)
                ? write.IfMatch != current.ETag || write.IfNoneMatch is not null
                : write.IfNoneMatch != "*" || write.IfMatch is not null)
            {
                return HttpStatusCode.PreconditionFailed;
            }

            Store(write.Key, write.Body);
            return HttpStatusCode.OK;
        }

        private static string? Header(HttpRequestMessage request, string header) =>
            request.Headers.TryGetValues(header, out IEnumerable<string>? values) ? Assert.Single(values) : null;

        private static HttpResponseMessage Error(HttpStatusCode status, string code) =>
            new(status) { Content = new StringContent($"<Error><Code>{code}</Code><Message>{code}</Message></Error>", Encoding.UTF8, "application/xml") };

        private static HttpResponseMessage Response(HttpStatusCode status, string body, string? etag = null)
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8) };
            if (etag is not null)
            {
                response.Headers.ETag = System.Net.Http.Headers.EntityTagHeaderValue.Parse(etag);
            }

            return response;
        }
    }
}
