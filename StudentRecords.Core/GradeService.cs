using System.Diagnostics;

namespace StudentRecords.Core;

/// <summary>Результаты обучения: выставление, изменение и удаление оценок, средний балл студента.</summary>
public sealed class GradeService
{
    private readonly IStudentLookup students;
    private readonly ISubjectStore subjects;
    private readonly IGradeStore grades;
    private readonly TimeProvider clock;

    public GradeService(IStudentLookup students, ISubjectStore subjects, IGradeStore grades, TimeProvider? clock = null)
    {
        this.students = students ?? throw new ArgumentNullException(nameof(students));
        this.subjects = subjects ?? throw new ArgumentNullException(nameof(subjects));
        this.grades = grades ?? throw new ArgumentNullException(nameof(grades));
        this.clock = clock ?? TimeProvider.System;
    }

    public Grade AddGrade(Guid studentId, Guid subjectId, int value, bool isRetake = false)
    {
        EnsureStudentExists(studentId);
        RequireSubject(subjectId);
        ValidateValue(value);

        var existing = grades.GetByStudent(studentId).Where(grade => grade.SubjectId == subjectId).ToList();
        if (isRetake && existing.Count == 0)
            throw NoGradeToRetake();

        var now = clock.GetUtcNow();
        var last = existing.LastOrDefault();
        if (last is not null && last.Value == value && last.IsRetake == isRetake
            && (now - last.CreatedAt).Duration() < Limits.DuplicateWindow)
            throw new ConflictException(
                "Такая же оценка по этой дисциплине только что была добавлена. Повторное добавление отклонено.",
                ErrorCodes.Duplicate);

        var grade = grades.Insert(studentId, subjectId, value, isRetake, now);
        Trace.TraceInformation("Grade added: gradeId={0}, studentId={1}, value={2}", grade.Id, studentId, value);
        return grade;
    }

    public Grade UpdateGrade(long gradeId, Guid subjectId, int value, bool isRetake = false)
    {
        var current = GetGrade(gradeId);
        RequireSubject(subjectId);
        ValidateValue(value);

        if (isRetake)
        {
            var hasEarlier = grades.GetByStudent(current.StudentId)
                .Any(grade => grade.Id != gradeId && grade.SubjectId == subjectId && GradeRules.IsEarlier(grade, current));
            if (!hasEarlier)
                throw NoGradeToRetake();
        }

        var updated = grades.Update(gradeId, subjectId, value, isRetake) ?? throw GradeNotFound();
        Trace.TraceInformation("Grade updated: gradeId={0}, value={1}", gradeId, value);
        return updated;
    }

    public void DeleteGrade(long gradeId)
    {
        if (!grades.Delete(gradeId))
            throw GradeNotFound();
        Trace.TraceInformation("Grade deleted: gradeId={0}", gradeId);
    }

    public Grade GetGrade(long gradeId) => grades.Find(gradeId) ?? throw GradeNotFound();

    /// <summary>Все оценки студента в порядке выставления, включая заменённые пересдачами.</summary>
    public IReadOnlyList<Grade> GetGrades(Guid studentId)
    {
        EnsureStudentExists(studentId);
        return grades.GetByStudent(studentId);
    }

    /// <summary>Общий средний балл студента по учитываемым оценкам; <c>null</c>, если оценок нет.</summary>
    public double? GetAverage(Guid studentId) => GradeRules.Average(GradeRules.Counted(GetGrades(studentId)));

    private void EnsureStudentExists(Guid studentId)
    {
        if (students.Find(studentId) is null)
        {
            Trace.TraceWarning("Student lookup failed: studentId={0}, reason=student_not_found", studentId);
            throw new NotFoundException("Студент не найден.");
        }
    }

    private Subject RequireSubject(Guid subjectId)
    {
        if (subjectId == Guid.Empty)
            throw new ValidationException("Выберите дисциплину.");
        return subjects.Find(subjectId)
            ?? throw new ValidationException("Указанная дисциплина не найдена в справочнике.", ErrorCodes.UnknownReference);
    }

    private static void ValidateValue(int value)
    {
        if (value is < Limits.MinGrade or > Limits.MaxGrade)
            throw new ValidationException($"Оценка должна быть от {Limits.MinGrade} до {Limits.MaxGrade}.");
    }

    private static ValidationException NoGradeToRetake() =>
        new("Пересдача возможна только по дисциплине, по которой у студента уже есть более ранняя оценка.");

    private static NotFoundException GradeNotFound() => new("Оценка не найдена.");
}
