namespace StudentRecords.Core;

/// <summary>Ограничения предметной области. Длины строк совпадают с ограничениями столбцов PostgreSQL.</summary>
public static class Limits
{
    public const int FullNameMaxLength = 120;
    public const int GroupNameMaxLength = 40;
    public const int SubjectNameMaxLength = 120;
    public const int MinGrade = 2;
    public const int MaxGrade = 5;
    public const int UnsatisfactoryGrade = 2;

    /// <summary>Интервал, в течение которого точное повторение записи считается случайным повтором.</summary>
    public static readonly TimeSpan DuplicateWindow = TimeSpan.FromSeconds(5);
}
