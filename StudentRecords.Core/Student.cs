namespace StudentRecords.Core;

/// <summary>Студент. <see cref="RecordNumber"/> - уникальный порядковый номер учётной записи, который видит пользователь.</summary>
public sealed record Student(Guid Id, string FullName, Guid GroupId, string Group, long RecordNumber, DateTimeOffset CreatedAt)
{
    /// <summary>Подпись в списках. Формат совпадает с <c>StudentDto.DisplayName</c>.</summary>
    public string DisplayName => $"{FullName} · {Group} · № {RecordNumber}";
}
