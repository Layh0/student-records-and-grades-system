using StudentRecords.Core;
using Xunit;

namespace StudentRecords.Tests;

[Trait("Category", "Unit")]
public class GradeServiceTests
{
    private readonly Workspace app = new();
    private readonly StudyGroup group;
    private readonly Subject math;
    private readonly Subject physics;
    private readonly Student student;

    public GradeServiceTests()
    {
        group = app.Groups.Add("ИС-21");
        math = app.Subjects.Add("Математика");
        physics = app.Subjects.Add("Физика");
        student = app.Students.Add("Иван Петров", group.Id);
    }

    [Fact]
    public void AddGrade_ReturnsGradeWithUniqueIdAndSubjectName()
    {
        var first = app.Grades.AddGrade(student.Id, math.Id, 5);
        var second = app.Grades.AddGrade(student.Id, physics.Id, 3);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal("Математика", first.Subject);
        Assert.Equal(math.Id, first.SubjectId);
        Assert.Equal(new[] { first, second }, app.Grades.GetGrades(student.Id).ToArray());
        Assert.Equal(4.0, app.Grades.GetAverage(student.Id));
    }

    [Fact]
    public void AddGrade_RequiresExistingStudentAndSubject()
    {
        Assert.Throws<NotFoundException>(() => app.Grades.AddGrade(Guid.NewGuid(), math.Id, 5));
        Assert.Throws<ValidationException>(() => app.Grades.AddGrade(student.Id, Guid.Empty, 5));
        var error = Assert.Throws<ValidationException>(() => app.Grades.AddGrade(student.Id, Guid.NewGuid(), 5));
        Assert.Equal(ErrorCodes.UnknownReference, error.Code);
        Assert.Empty(app.Data.Grades);
    }

    [Fact]
    public void GradeLists_AreIsolatedByStudent()
    {
        var other = app.Students.Add("Мария Соколова", group.Id);
        app.Grades.AddGrade(student.Id, physics.Id, 4);

        Assert.Empty(app.Grades.GetGrades(other.Id));
        Assert.Null(app.Grades.GetAverage(other.Id));
        Assert.Single(app.Grades.GetGrades(student.Id));
    }

    [Fact]
    public void AddGrade_RejectsImmediateRepeatOfSameGrade()
    {
        var frozen = new Workspace(autoAdvanceClock: false);
        var frozenGroup = frozen.Groups.Add("ИС-21");
        var subject = frozen.Subjects.Add("Математика");
        var other = frozen.Subjects.Add("Физика");
        var target = frozen.Students.Add("Иван Петров", frozenGroup.Id);
        frozen.Grades.AddGrade(target.Id, subject.Id, 5);

        var error = Assert.Throws<ConflictException>(() => frozen.Grades.AddGrade(target.Id, subject.Id, 5));
        Assert.Equal(ErrorCodes.Duplicate, error.Code);

        frozen.Grades.AddGrade(target.Id, subject.Id, 4);
        frozen.Grades.AddGrade(target.Id, other.Id, 5);
        frozen.Clock.Advance(Limits.DuplicateWindow);
        frozen.Grades.AddGrade(target.Id, subject.Id, 4);

        Assert.Equal(4, frozen.Grades.GetGrades(target.Id).Count);
    }

    [Fact]
    public void UpdateGrade_ChangesExactlySelectedGradeAndRecalculatesAverage()
    {
        var first = app.Grades.AddGrade(student.Id, math.Id, 3);
        var second = app.Grades.AddGrade(student.Id, math.Id, 3);

        var updated = app.Grades.UpdateGrade(second.Id, physics.Id, 5);

        Assert.Equal(second.Id, updated.Id);
        Assert.Equal("Физика", updated.Subject);
        Assert.Equal(first, app.Grades.GetGrade(first.Id));
        Assert.Equal(5, app.Grades.GetGrade(second.Id).Value);
        Assert.Equal(4.0, app.Grades.GetAverage(student.Id));
    }

    [Fact]
    public void UpdateGrade_ValidatesInputAndTarget()
    {
        var grade = app.Grades.AddGrade(student.Id, math.Id, 3);

        Assert.Throws<ValidationException>(() => app.Grades.UpdateGrade(grade.Id, math.Id, 6));
        Assert.Throws<ValidationException>(() => app.Grades.UpdateGrade(grade.Id, Guid.NewGuid(), 4));
        Assert.Throws<NotFoundException>(() => app.Grades.UpdateGrade(grade.Id + 100, math.Id, 4));
        Assert.Equal(grade, app.Grades.GetGrade(grade.Id));
    }

    [Fact]
    public void DeleteGrade_RemovesExactlySelectedGradeAndRecalculatesAverage()
    {
        var first = app.Grades.AddGrade(student.Id, math.Id, 2);
        var second = app.Grades.AddGrade(student.Id, math.Id, 4);

        app.Grades.DeleteGrade(first.Id);

        Assert.Equal(new[] { second }, app.Grades.GetGrades(student.Id).ToArray());
        Assert.Equal(4.0, app.Grades.GetAverage(student.Id));
        Assert.Throws<NotFoundException>(() => app.Grades.DeleteGrade(first.Id));

        app.Grades.DeleteGrade(second.Id);
        Assert.Null(app.Grades.GetAverage(student.Id));
    }

    [Fact]
    public void Retake_ReplacesPreviousGradeInCalculationsButKeepsHistory()
    {
        var failed = app.Grades.AddGrade(student.Id, math.Id, 2);
        app.Grades.AddGrade(student.Id, physics.Id, 4);
        var retake = app.Grades.AddGrade(student.Id, math.Id, 4, isRetake: true);

        var all = app.Grades.GetGrades(student.Id);
        var superseded = GradeRules.FindSuperseded(all);

        Assert.Equal(3, all.Count);
        Assert.Equal(new[] { failed.Id }, superseded.ToArray());
        Assert.False(superseded.Contains(retake.Id));
        Assert.Equal(4.0, app.Grades.GetAverage(student.Id));
    }

    [Fact]
    public void Retake_ReplacesOnlyLatestCountedGradeOfSameSubject()
    {
        var first = app.Grades.AddGrade(student.Id, math.Id, 3);
        var second = app.Grades.AddGrade(student.Id, math.Id, 2);
        var retake = app.Grades.AddGrade(student.Id, math.Id, 4, isRetake: true);
        var secondRetake = app.Grades.AddGrade(student.Id, math.Id, 5, isRetake: true);

        var counted = GradeRules.Counted(app.Grades.GetGrades(student.Id));

        Assert.Equal(new[] { first.Id, secondRetake.Id }, counted.Select(grade => grade.Id).ToArray());
        Assert.DoesNotContain(counted, grade => grade.Id == second.Id || grade.Id == retake.Id);
        Assert.Equal(4.0, app.Grades.GetAverage(student.Id));
    }

    [Fact]
    public void Retake_RequiresEarlierGradeInSameSubject()
    {
        app.Grades.AddGrade(student.Id, physics.Id, 2);

        Assert.Throws<ValidationException>(() => app.Grades.AddGrade(student.Id, math.Id, 4, isRetake: true));

        var first = app.Grades.AddGrade(student.Id, math.Id, 2);
        Assert.Throws<ValidationException>(() => app.Grades.UpdateGrade(first.Id, math.Id, 4, isRetake: true));
    }

    [Fact]
    public void DeletingRetake_RestoresReplacedGrade()
    {
        app.Grades.AddGrade(student.Id, math.Id, 2);
        var retake = app.Grades.AddGrade(student.Id, math.Id, 5, isRetake: true);
        Assert.Equal(5.0, app.Grades.GetAverage(student.Id));

        app.Grades.DeleteGrade(retake.Id);

        Assert.Equal(2.0, app.Grades.GetAverage(student.Id));
    }

    [Fact]
    public void Service_RejectsNullDependencies()
    {
        Assert.Throws<ArgumentNullException>(() => new GradeService(null!, app.SubjectStore, app.GradeStore));
        Assert.Throws<ArgumentNullException>(() => new GradeService(app.Students, null!, app.GradeStore));
        Assert.Throws<ArgumentNullException>(() => new GradeService(app.Students, app.SubjectStore, null!));
    }
}
