using StudentRecords.Core;
using Xunit;

namespace StudentRecords.Tests;

[Trait("Category", "Unit")]
public class RegistryTests
{
    [Fact]
    public void Add_StoresStudentWithGroupAndNumber()
    {
        var app = new Workspace();
        var group = app.Groups.Add("ИС-21");

        var student = app.Students.Add("  Иван   Петров ", group.Id);

        Assert.Equal("Иван Петров", student.FullName);
        Assert.Equal(group.Id, student.GroupId);
        Assert.Equal("ИС-21", student.Group);
        Assert.Equal(1, student.RecordNumber);
        Assert.Equal(student, app.Students.Find(student.Id));
        Assert.Single(app.Students.GetStudents());
    }

    [Fact]
    public void Add_RequiresExistingGroup()
    {
        var app = new Workspace();

        Assert.Throws<ValidationException>(() => app.Students.Add("Иван Петров", Guid.Empty));
        var error = Assert.Throws<ValidationException>(() => app.Students.Add("Иван Петров", Guid.NewGuid()));

        Assert.Equal(ErrorCodes.UnknownReference, error.Code);
        Assert.Empty(app.Students.GetStudents());
    }

    [Fact]
    public void Add_RejectsImmediateRepeatButAllowsNamesakeLater()
    {
        var app = new Workspace(autoAdvanceClock: false);
        var group = app.Groups.Add("ИС-21");
        var first = app.Students.Add("Иван Петров", group.Id);

        var error = Assert.Throws<ConflictException>(() => app.Students.Add("иван петров", group.Id));
        Assert.Equal(ErrorCodes.Duplicate, error.Code);

        app.Clock.Advance(Limits.DuplicateWindow);
        var namesake = app.Students.Add("Иван Петров", group.Id);

        Assert.NotEqual(first.Id, namesake.Id);
        Assert.NotEqual(first.RecordNumber, namesake.RecordNumber);
        Assert.NotEqual(first.DisplayName, namesake.DisplayName);
        Assert.Equal(2, app.Students.GetStudents().Count);
    }

    [Fact]
    public void Add_SameNameInAnotherGroupIsNotARepeat()
    {
        var app = new Workspace(autoAdvanceClock: false);
        var first = app.Groups.Add("ИС-21");
        var second = app.Groups.Add("ИС-22");

        app.Students.Add("Иван Петров", first.Id);
        app.Students.Add("Иван Петров", second.Id);

        Assert.Equal(2, app.Students.GetStudents().Count);
    }

    [Fact]
    public void Update_ChangesNameAndGroupAndKeepsNumber()
    {
        var app = new Workspace();
        var first = app.Groups.Add("ИС-21");
        var second = app.Groups.Add("ИС-22");
        var student = app.Students.Add("Иван Петров", first.Id);

        var updated = app.Students.Update(student.Id, " Иван Сидоров ", second.Id);

        Assert.Equal("Иван Сидоров", updated.FullName);
        Assert.Equal("ИС-22", updated.Group);
        Assert.Equal(student.RecordNumber, updated.RecordNumber);
        Assert.Equal(updated, app.Students.Get(student.Id));
        Assert.Empty(app.Students.GetStudents(first.Id));
        Assert.Single(app.Students.GetStudents(second.Id));
    }

    [Fact]
    public void Update_ValidatesInputAndTarget()
    {
        var app = new Workspace();
        var group = app.Groups.Add("ИС-21");
        var student = app.Students.Add("Иван Петров", group.Id);

        Assert.Throws<ValidationException>(() => app.Students.Update(student.Id, " ", group.Id));
        Assert.Throws<ValidationException>(() => app.Students.Update(student.Id, "Иван Петров", Guid.NewGuid()));
        Assert.Throws<NotFoundException>(() => app.Students.Update(Guid.NewGuid(), "Иван Петров", group.Id));
        Assert.Equal(student, app.Students.Get(student.Id));
    }

    [Fact]
    public void Delete_WithoutGradesRemovesStudent()
    {
        var app = new Workspace();
        var group = app.Groups.Add("ИС-21");
        var student = app.Students.Add("Иван Петров", group.Id);

        app.Students.Delete(student.Id);

        Assert.Null(app.Students.Find(student.Id));
        Assert.Throws<NotFoundException>(() => app.Students.Delete(student.Id));
    }

    [Fact]
    public void Delete_WithGradesRequiresConfirmationAndRemovesGrades()
    {
        var app = new Workspace();
        var group = app.Groups.Add("ИС-21");
        var subject = app.Subjects.Add("Физика");
        var student = app.Students.Add("Иван Петров", group.Id);
        app.Grades.AddGrade(student.Id, subject.Id, 4);

        var error = Assert.Throws<ConflictException>(() => app.Students.Delete(student.Id));
        Assert.Equal(ErrorCodes.StudentHasGrades, error.Code);
        Assert.NotNull(app.Students.Find(student.Id));

        app.Students.Delete(student.Id, withGrades: true);

        Assert.Null(app.Students.Find(student.Id));
        Assert.Empty(app.Data.Grades);
    }

    [Fact]
    public void GetStudents_FiltersByGroupAndSearchesByNamePart()
    {
        var app = new Workspace();
        var first = app.Groups.Add("ИС-21");
        var second = app.Groups.Add("ИС-22");
        app.Students.Add("Иван Петров", first.Id);
        app.Students.Add("Пётр Иванов", first.Id);
        app.Students.Add("Мария Петрова", second.Id);

        Assert.Equal(3, app.Students.GetStudents().Count);
        Assert.Equal(2, app.Students.GetStudents(first.Id).Count);
        Assert.Equal(2, app.Students.GetStudents(search: " петров ").Count);
        Assert.Equal("Иван Петров", Assert.Single(app.Students.GetStudents(first.Id, "ПЕТРОВ")).FullName);
        Assert.Empty(app.Students.GetStudents(search: "Сидоров"));
        Assert.Throws<NotFoundException>(() => app.Students.GetStudents(Guid.NewGuid()));
    }

    [Fact]
    public void GetStudents_ReturnsSnapshot()
    {
        var app = new Workspace();
        var group = app.Groups.Add("ИС-21");
        app.Students.Add("Анна", group.Id);
        var snapshot = app.Students.GetStudents();
        app.Students.Add("Мария", group.Id);
        Assert.Single(snapshot);
    }

    [Fact]
    public void Registry_RejectsNullDependencies()
    {
        var app = new Workspace();
        Assert.Throws<ArgumentNullException>(() => new StudentRegistry(null!, app.GroupStore, app.GradeStore));
        Assert.Throws<ArgumentNullException>(() => new StudentRegistry(app.StudentStore, null!, app.GradeStore));
        Assert.Throws<ArgumentNullException>(() => new StudentRegistry(app.StudentStore, app.GroupStore, null!));
    }
}
