namespace StudentRecords.Core;

internal static class Text
{
    /// <summary>Убирает пробелы по краям и схлопывает повторяющиеся пробельные символы.</summary>
    public static string Normalize(string? value) =>
        string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static string Required(string? value, int maxLength, string emptyMessage, string tooLongMessage)
    {
        var text = Normalize(value);
        if (text.Length == 0)
            throw new ValidationException(emptyMessage);
        if (text.Length > maxLength)
            throw new ValidationException(tooLongMessage);
        return text;
    }
}
