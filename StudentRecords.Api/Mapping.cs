using StudentRecords.Contracts;
using StudentRecords.Core;

namespace StudentRecords.Api;

/// <summary>Перевод объектов ядра в DTO контракта.</summary>
internal static class Mapping
{
    public static GroupDto ToDto(this StudyGroup group, int studentsCount) => new(group.Id, group.Name, studentsCount);

    public static SubjectDto ToDto(this Subject subject, int gradesCount) => new(subject.Id, subject.Name, gradesCount);

    public static StudentDto ToDto(this Student student) =>
        new(student.Id, student.FullName, student.GroupId, student.Group, student.RecordNumber);

    public static GradeDto ToDto(this Grade grade, IReadOnlySet<long> superseded) => new(
        grade.Id,
        grade.StudentId,
        grade.SubjectId,
        grade.Subject,
        grade.Value,
        grade.IsRetake,
        !superseded.Contains(grade.Id),
        grade.CreatedAt);

    public static GradeDistributionDto ToDto(this GradeDistribution distribution) =>
        new(distribution.Two, distribution.Three, distribution.Four, distribution.Five);

    public static SubjectAverageDto ToDto(this SubjectAverage item) =>
        new(item.SubjectId, item.Subject, item.Average, item.GradesCount);

    public static StudentPerformanceDto ToDto(this StudentPerformance performance) => new(
        performance.Student.ToDto(),
        performance.Average,
        performance.GradesCount,
        performance.Distribution.ToDto(),
        performance.Subjects.Select(item => item.ToDto()).ToList());

    public static PerformanceSummaryDto ToDto(this PerformanceSummary summary) => new(
        summary.GroupId,
        summary.SubjectId,
        summary.StudentsCount,
        summary.GradedStudentsCount,
        summary.GradesCount,
        summary.Average,
        summary.Distribution.ToDto());

    public static GroupPerformanceDto ToDto(this GroupPerformance performance) => new(
        performance.Group.ToDto(performance.Students.Count),
        performance.SubjectId,
        performance.Average,
        performance.GradesCount,
        performance.Distribution.ToDto(),
        performance.Subjects.Select(item => item.ToDto()).ToList(),
        performance.Students
            .Select(row => new GroupPerformanceRowDto(
                row.Student.ToDto(),
                row.Average,
                row.GradesCount,
                row.Subjects.Select(item => item.ToDto()).ToList()))
            .ToList());

    public static UnsatisfactoryDto ToDto(this UnsatisfactoryRecord record) =>
        new(record.Student.ToDto(), record.SubjectId, record.Subject, record.Count, record.LastDate);
}
