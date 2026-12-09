using System.Buffers;
using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal static class DeletionRegisterJson
{
    internal static DeletionRegister Read(ReadOnlyMemory<byte> bytes)
    {
        using JsonDocument document = RecoveryJson.Parse(bytes);
        var envelope = RecoveryJson.Fields(document.RootElement, "payload", "sha256");
        JsonElement payload = envelope["payload"];
        byte[] rawPayload = Encoding.UTF8.GetBytes(payload.GetRawText());
        RecoveryJson.Require(RecoveryJson.ReadString(envelope["sha256"]) == Digest(rawPayload));

        var fields = RecoveryJson.Fields(payload,
            "formatVersion", "lineageUuid", "photoRootUuid", "revision", "entries");
        RecoveryJson.Require(RecoveryJson.ReadLong(fields["formatVersion"]) == RecoveryJson.Version);
        RecoveryJson.Require(fields["entries"].ValueKind == JsonValueKind.Array);

        DeletionRegister register = new(
            RecoveryJson.ReadUuid(fields["lineageUuid"]),
            RecoveryJson.ReadUuid(fields["photoRootUuid"]),
            RecoveryJson.ReadLong(fields["revision"]),
            fields["entries"].EnumerateArray().Select(ReadEntry).ToImmutableArray());
        Validate(register);
        return register;
    }

    internal static byte[] Write(DeletionRegister register)
    {
        Validate(register);

        ArrayBufferWriter<byte> payload = new();
        using (Utf8JsonWriter writer = new(payload))
        {
            writer.WriteStartObject();
            writer.WriteNumber("formatVersion", RecoveryJson.Version);
            writer.WriteString("lineageUuid", register.LineageUuid);
            writer.WriteString("photoRootUuid", register.PhotoRootUuid);
            writer.WriteNumber("revision", register.Revision);
            writer.WriteStartArray("entries");
            foreach (DeletionRegisterEntry entry in register.Entries
                .OrderBy(entry => entry.AccountUuid.ToString("D"), StringComparer.Ordinal))
            {
                WriteEntry(writer, entry);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        ArrayBufferWriter<byte> envelope = new();
        using (Utf8JsonWriter writer = new(envelope))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("payload");
            writer.WriteRawValue(payload.WrittenSpan, skipInputValidation: true);
            writer.WriteString("sha256", Digest(payload.WrittenSpan));
            writer.WriteEndObject();
        }

        return envelope.WrittenSpan.ToArray();
    }

    private static string Digest(ReadOnlySpan<byte> payload) =>
        Convert.ToHexStringLower(SHA256.HashData(payload));

    private static DeletionRegisterEntry ReadEntry(JsonElement element)
    {
        var fields = RecoveryJson.Fields(element,
            "accountUuid", "state", "committedAtUtc", "completedAtUtc", "pendingPhotoKeys");
        DeletionState state = RecoveryJson.ReadString(fields["state"]) switch
        {
            "pending" => DeletionState.Pending,
            "complete" => DeletionState.Complete,
            _ => throw new InvalidDataException("Unknown deletion state.")
        };
        RecoveryJson.Require(fields["pendingPhotoKeys"].ValueKind == JsonValueKind.Array);

        return new DeletionRegisterEntry(
            RecoveryJson.ReadUuid(fields["accountUuid"]),
            state,
            RecoveryJson.ReadUtc(fields["committedAtUtc"]),
            fields["completedAtUtc"].ValueKind == JsonValueKind.Null
                ? null
                : RecoveryJson.ReadUtc(fields["completedAtUtc"]),
            fields["pendingPhotoKeys"].EnumerateArray().Select(RecoveryJson.ReadString).ToImmutableArray());
    }

    private static void WriteEntry(Utf8JsonWriter writer, DeletionRegisterEntry entry)
    {
        writer.WriteStartObject();
        writer.WriteString("accountUuid", entry.AccountUuid);
        writer.WriteString("state", entry.State == DeletionState.Pending ? "pending" : "complete");
        writer.WriteString("committedAtUtc", entry.CommittedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        if (entry.CompletedAtUtc is DateTime completedAt)
        {
            writer.WriteString("completedAtUtc", completedAt.ToString("O", CultureInfo.InvariantCulture));
        }
        else
        {
            writer.WriteNull("completedAtUtc");
        }

        writer.WriteStartArray("pendingPhotoKeys");
        foreach (string key in entry.PendingPhotoKeys.Order(StringComparer.Ordinal))
        {
            writer.WriteStringValue(key);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void Validate(DeletionRegister register)
    {
        RecoveryJson.Require(register.LineageUuid != Guid.Empty && register.PhotoRootUuid != Guid.Empty);
        RecoveryJson.Require(register.Revision >= 0 && !register.Entries.IsDefault &&
            (register.Revision != 0 || register.Entries.IsEmpty));

        HashSet<Guid> accounts = [];
        HashSet<string> keys = new(StringComparer.Ordinal);
        foreach (DeletionRegisterEntry entry in register.Entries)
        {
            RecoveryJson.Require(entry is not null);
            RecoveryJson.Require(entry.AccountUuid != Guid.Empty && accounts.Add(entry.AccountUuid));
            RecoveryJson.Require(entry.CommittedAtUtc.Kind == DateTimeKind.Utc && !entry.PendingPhotoKeys.IsDefault);
            RecoveryJson.Require(entry.State switch
            {
                DeletionState.Pending => entry.CompletedAtUtc is null,
                DeletionState.Complete => entry.PendingPhotoKeys.IsEmpty &&
                    entry.CompletedAtUtc is DateTime completed &&
                    completed.Kind == DateTimeKind.Utc && completed >= entry.CommittedAtUtc,
                _ => false
            });

            foreach (string key in entry.PendingPhotoKeys)
            {
                try
                {
                    RecipePhotoStorageLayout.ValidateStorageKey(key);
                }
                catch (ArgumentException exception)
                {
                    throw new InvalidDataException("Invalid photo storage key in the deletion register.", exception);
                }

                RecoveryJson.Require(keys.Add(key));
            }
        }
    }
}
