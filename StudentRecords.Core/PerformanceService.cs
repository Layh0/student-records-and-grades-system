namespace StudentRecords.Core;

/// <summary>
/// Анализ успеваемости. Все показатели считаются по учитываемым оценкам (см. <see cref="GradeRules"/>).
/// Средний балл - среднее арифметическое оценок, а не среднее средних. При отсутствии оценок
/// средний балл не определён (<c>null</c>), количества равны нулю.
/// </summary>
public sealed class PerformanceService(IStudentStore students, IGroupStore groups, ISubjectStore subjects, IGradeStore grades)
{
    public StudentPerformance GetStudentPerformance(Guid studentId)
    {
        var student = students.Find(studentId) ?? throw new NotFoundException("Студент не найден.");
        var counted = GradeRules.Counted(grades.GetByStudent(studentId));
        return new StudentPerformance(
            student,
            GradeRules.Average(counted),
            counted.Count,
            GradeDistribution.From(counted),
            BySubject(counted));
    }

    public PerformanceSummary GetSummary(Guid? groupId = null, Guid? subjectId = null)
    {
        RequireFilters(groupId, subjectId);
        var counted = GradeRules.Counted(grades.Query(groupId, subjectId));
        return new PerformanceSummary(
            groupId,
            subjectId,
            students.GetAll(groupId).Count,
            counted.Select(grade => grade.StudentId).Distinct().Count(),
            counted.Count,
            GradeRules.Average(counted),
            GradeDistribution.From(counted));
    }

    /// <summary>Сводная таблица группы: строка на каждого студента, столбец на каждую дисциплину с оценками.</summary>
    public GroupPerformance GetGroupPerformance(Guid groupId, Guid? subjectId = null)
    {
        var group = groups.Find(groupId) ?? throw new NotFoundException("Учебная группа не найдена.");
        RequireFilters(null, subjectId);

        var counted = GradeRules.Counted(grades.Query(groupId, subjectId));
        var columns = BySubject(counted);
        var byStudent = counted.ToLookup(grade => grade.StudentId);

        var rows = students.GetAll(groupId).Select(student =>
        {
            var own = byStudent[student.Id].ToList();
            var bySubject = own.ToLookup(grade => grade.SubjectId);
            var cells = columns.Select(column =>
            {
                var cell = bySubject[column.SubjectId].ToList();
                return new SubjectAverage(column.SubjectId, column.Subject, GradeRules.Average(cell), cell.Count);
            }).ToList();
            return new GroupPerformanceRow(student, GradeRules.Average(own), own.Count, cells);
        }).ToList();

        return new GroupPerformance(
            group,
            subjectId,
            GradeRules.Average(counted),
            counted.Count,
            GradeDistribution.From(counted),
            columns,
            rows);
    }

    /// <summary>Студенты с неудовлетворительными учитываемыми оценками, по одной записи на дисциплину.</summary>
    public IReadOnlyList<UnsatisfactoryRecord> GetUnsatisfactory(Guid? groupId = null, Guid? subjectId = null)
    {
        RequireFilters(groupId, subjectId);
        var byId = students.GetAll(groupId).ToDictionary(student => student.Id);
        return GradeRules.Counted(grades.Query(groupId, subjectId))
            .Where(grade => grade.Value == Limits.UnsatisfactoryGrade && byId.ContainsKey(grade.StudentId))
            .GroupBy(grade => (grade.StudentId, grade.SubjectId))
            .Select(series => new UnsatisfactoryRecord(
                byId[series.Key.StudentId],
                series.Key.SubjectId,
                series.First().Subject,
                series.Count(),
                series.Max(grade => grade.CreatedAt)))
            .OrderBy(record => record.Student.Group, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(record => record.Student.FullName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(record => record.Student.RecordNumber)
            .ThenBy(record => record.Subject, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private void RequireFilters(Guid? groupId, Guid? subjectId)
    {
        if (groupId is Guid group && groups.Find(group) is null)
            throw new NotFoundException("Учебная группа не найдена.");
        if (subjectId is Guid subject && subjects.Find(subject) is null)
            throw new NotFoundException("Дисциплина не найдена.");
    }

    private static List<SubjectAverage> BySubject(IEnumerable<Grade> counted) =>
        counted.GroupBy(grade => grade.SubjectId)
            .Select(series => new SubjectAverage(series.Key, series.First().Subject, series.Average(grade => grade.Value), series.Count()))
            .OrderBy(item => item.Subject, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
}
