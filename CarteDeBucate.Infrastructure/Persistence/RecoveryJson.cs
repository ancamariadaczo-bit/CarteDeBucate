using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;

internal static class RecoveryJson
{
    internal const int Version = 1;

    private static readonly UTF8Encoding StrictUtf8 = new(
        encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    internal static JsonDocument Parse(ReadOnlyMemory<byte> bytes)
    {
        try
        {
            StrictUtf8.GetCharCount(bytes.Span);
            return JsonDocument.Parse(bytes);
        }
        catch (Exception exception) when (exception is JsonException or DecoderFallbackException)
        {
            throw new InvalidDataException("Invalid recovery JSON.", exception);
        }
    }

    internal static Dictionary<string, JsonElement> Fields(JsonElement element, params string[] names)
    {
        Require(element.ValueKind == JsonValueKind.Object);
        Dictionary<string, JsonElement> fields = new(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            Require(names.Contains(property.Name, StringComparer.Ordinal));
            Require(fields.TryAdd(property.Name, property.Value));
        }

        Require(fields.Count == names.Length);
        return fields;
    }

    internal static string ReadString(JsonElement element)
    {
        Require(element.ValueKind == JsonValueKind.String);
        try
        {
            return element.GetString()!;
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidDataException("Invalid string in recovery data.", exception);
        }
    }

    internal static Guid ReadUuid(JsonElement element)
    {
        string value = ReadString(element);
        Require(Guid.TryParseExact(value, "D", out Guid uuid) && value == uuid.ToString("D"));
        Require(uuid != Guid.Empty);
        return uuid;
    }

    internal static DateTime ReadUtc(JsonElement element)
    {
        string value = ReadString(element);
        Require(DateTime.TryParseExact(value, "O", CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind, out DateTime timestamp));
        Require(timestamp.Kind == DateTimeKind.Utc &&
            value == timestamp.ToString("O", CultureInfo.InvariantCulture));
        return timestamp;
    }

    internal static long ReadLong(JsonElement element)
    {
        Require(element.ValueKind == JsonValueKind.Number);
        if (!element.TryGetInt64(out long value))
        {
            throw new InvalidDataException("Invalid integer in recovery data.");
        }

        return value;
    }

    internal static void Require([DoesNotReturnIf(false)] bool valid)
    {
        if (!valid)
        {
            throw new InvalidDataException("Invalid account recovery data.");
        }
    }
}
