using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

namespace FamilyHome.Shared.Features.Lists;

/// <summary>Reads the fields of a sync patch: a JSON object with the camelCase names of the fields a client may set.</summary>
internal static class PatchReader
{
    public static string FieldNotAllowed(string name) => "field-not-allowed:" + name;

    public static string InvalidField(string name) => "invalid-field:" + name;

    /// <summary>Checks that the patch is an object and contains only <paramref name="allowed"/> fields.</summary>
    public static bool TryGetFields(
        JsonElement? patch, IReadOnlySet<string> allowed, [NotNullWhen(true)] out HashSet<string>? fields, out string error)
    {
        fields = null;
        error = "";
        if (patch is not { ValueKind: JsonValueKind.Object } obj)
        {
            error = "invalid-patch";
            return false;
        }

        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in obj.EnumerateObject())
        {
            if (!allowed.Contains(property.Name) || !found.Add(property.Name))
            {
                error = FieldNotAllowed(property.Name);
                return false;
            }
        }

        fields = found;
        return true;
    }

    /// <summary>Required text: trimmed, 1 to <paramref name="maxLength"/> characters.</summary>
    public static bool TryReadText(JsonElement value, int maxLength, [NotNullWhen(true)] out string? text)
    {
        text = TryGetString(value, out var raw) ? raw.Trim() : null;
        return text is { Length: > 0 } && text.Length <= maxLength;
    }

    /// <summary>Optional text: <c>null</c> or empty clears the field; otherwise trimmed, at most <paramref name="maxLength"/>.</summary>
    public static bool TryReadOptionalText(JsonElement value, int maxLength, out string? text)
    {
        text = null;
        if (value.ValueKind == JsonValueKind.Null) return true;
        if (!TryGetString(value, out var raw)) return false;
        var trimmed = raw.Trim();
        text = trimmed.Length == 0 ? null : trimmed;
        return trimmed.Length <= maxLength;
    }

    /// <summary>A JSON string that is valid UTF-16. An escaped lone surrogate (<c>"\ud83d"</c>) parses as JSON but
    /// cannot become a string: <see cref="JsonElement.GetString"/> throws, which would turn the push into a 500.</summary>
    private static bool TryGetString(JsonElement value, [NotNullWhen(true)] out string? text)
    {
        text = null;
        if (value.ValueKind != JsonValueKind.String) return false;
        try
        {
            text = value.GetString()!;
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public static bool TryReadInt(JsonElement value, out int number)
    {
        number = 0;
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out number);
    }

    public static bool TryReadBool(JsonElement value, out bool flag)
    {
        flag = value.ValueKind == JsonValueKind.True;
        return value.ValueKind is JsonValueKind.True or JsonValueKind.False;
    }

    public static bool TryReadGuid(JsonElement value, out Guid id)
    {
        id = Guid.Empty;
        return value.ValueKind == JsonValueKind.String && value.TryGetGuid(out id) && id != Guid.Empty;
    }

    /// <summary>A defined enum value, as number or as name (case-insensitive).</summary>
    public static bool TryReadEnum<TEnum>(JsonElement value, out TEnum result) where TEnum : struct, Enum
    {
        result = default;
        var parsed = value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetInt32(out var number) =>
                Enum.TryParse(number.ToString(CultureInfo.InvariantCulture), out result),
            JsonValueKind.String => TryGetString(value, out var name)
                && !int.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
                && Enum.TryParse(name, ignoreCase: true, out result),
            _ => false,
        };
        return parsed && Enum.IsDefined(result);
    }
}
