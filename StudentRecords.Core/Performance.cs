namespace StudentRecords.Core;

/// <summary>Количество учитываемых оценок каждого значения.</summary>
public sealed record GradeDistribution(int Two, int Three, int Four, int Five)
{
    public int Total => Two + Three + Four + Five;

    public static GradeDistribution From(IEnumerable<Grade> counted)
    {
        var byValue = counted.GroupBy(grade => grade.Value).ToDictionary(group => group.Key, group => group.Count());
        return new GradeDistribution(
            byValue.GetValueOrDefault(2),
            byValue.GetValueOrDefault(3),
            byValue.GetValueOrDefault(4),
            byValue.GetValueOrDefault(5));
    }
}

/// <summary>Средний балл по дисциплине. <see cref="Average"/> равен <c>null</c>, если оценок нет.</summary>
public sealed record SubjectAverage(Guid SubjectId, string Subject, double? Average, int GradesCount);

public sealed record StudentPerformance(
    Student Student,
    double? Average,
    int GradesCount,
    GradeDistribution Distribution,
    IReadOnlyList<SubjectAverage> Subjects);

public sealed record PerformanceSummary(
    Guid? GroupId,
    Guid? SubjectId,
    int StudentsCount,
    int GradedStudentsCount,
    int GradesCount,
    double? Average,
    GradeDistribution Distribution);

public sealed record GroupPerformanceRow(
    Student Student,
    double? Average,
    int GradesCount,
    IReadOnlyList<SubjectAverage> Subjects);

public sealed record GroupPerformance(
    StudyGroup Group,
    Guid? SubjectId,
    double? Average,
    int GradesCount,
    GradeDistribution Distribution,
    IReadOnlyList<SubjectAverage> Subjects,
    IReadOnlyList<GroupPerformanceRow> Students);

public sealed record UnsatisfactoryRecord(Student Student, Guid SubjectId, string Subject, int Count, DateTimeOffset LastDate);
