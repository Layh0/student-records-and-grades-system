using System.Text.Json.Serialization;

namespace StudentRecords.Contracts;

/// <summary>Предельные длины строковых полей. Совпадают с ограничениями ядра и PostgreSQL.</summary>
public static class FieldLimits
{
    public const int FullName = 120;
    public const int GroupName = 40;
    public const int SubjectName = 120;
}

// Справочники

public sealed record GroupDto(Guid Id, string Name, int StudentsCount);

public sealed record SubjectDto(Guid Id, string Name, int GradesCount);

/// <summary>Тело запроса на создание или переименование записи справочника.</summary>
public sealed record SaveNameRequest(string? Name);

// Студенты

public sealed record StudentDto(Guid Id, string FullName, Guid GroupId, string Group, long RecordNumber)
{
    /// <summary>Подпись в списках. Номер учётной записи отличает студентов с одинаковыми ФИО и группой.</summary>
    [JsonIgnore]
    public string DisplayName => $"{FullName} · {Group} · № {RecordNumber}";
}

public sealed record SaveStudentRequest(string? FullName, Guid GroupId);

// Оценки

/// <summary><see cref="IsCounted"/> равно <c>false</c>, если оценка заменена пересдачей и не входит в расчёты.</summary>
public sealed record GradeDto(
    long Id,
    Guid StudentId,
    Guid SubjectId,
    string Subject,
    int Value,
    bool IsRetake,
    bool IsCounted,
    DateTimeOffset CreatedAt);

public sealed record SaveGradeRequest(Guid SubjectId, int Value, bool IsRetake = false);

public sealed record AverageDto(Guid StudentId, double? Average);

// Успеваемость

public sealed record GradeDistributionDto(int Two, int Three, int Four, int Five);

public sealed record SubjectAverageDto(Guid SubjectId, string Subject, double? Average, int GradesCount);

public sealed record StudentPerformanceDto(
    StudentDto Student,
    double? Average,
    int GradesCount,
    GradeDistributionDto Distribution,
    IReadOnlyList<SubjectAverageDto> Subjects);

public sealed record PerformanceSummaryDto(
    Guid? GroupId,
    Guid? SubjectId,
    int StudentsCount,
    int GradedStudentsCount,
    int GradesCount,
    double? Average,
    GradeDistributionDto Distribution);

public sealed record GroupPerformanceRowDto(
    StudentDto Student,
    double? Average,
    int GradesCount,
    IReadOnlyList<SubjectAverageDto> Subjects);

public sealed record GroupPerformanceDto(
    GroupDto Group,
    Guid? SubjectId,
    double? Average,
    int GradesCount,
    GradeDistributionDto Distribution,
    IReadOnlyList<SubjectAverageDto> Subjects,
    IReadOnlyList<GroupPerformanceRowDto> Students);

public sealed record UnsatisfactoryDto(StudentDto Student, Guid SubjectId, string Subject, int Count, DateTimeOffset LastDate);

// Служебные ответы

/// <summary>Единый формат ответа об ошибке: машинный код и сообщение для пользователя.</summary>
public sealed record ErrorDto(string Code, string Message);

public sealed record HealthDto(string Status);
