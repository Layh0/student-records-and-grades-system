using StudentRecords.Core;
using Xunit;

namespace StudentRecords.Tests;

[Trait("Category", "Unit")]
public class DirectoryTests
{
    [Fact]
    public void Group_IsAddedTrimmedAndListedByName()
    {
        var app = new Workspace();
        var second = app.Groups.Add("  ИС-22 ");
        var first = app.Groups.Add("ИС-21");

        Assert.Equal("ИС-22", second.Name);
        Assert.Equal(new[] { first, second }, app.Groups.GetAll().ToArray());
    }

    [Fact]
    public void Group_DuplicateNameIsRejectedIgnoringCaseAndSpaces()
    {
        var app = new Workspace();
        app.Groups.Add("ИС-21");
        var error = Assert.Throws<ConflictException>(() => app.Groups.Add(" ис-21 "));
        Assert.Equal(ErrorCodes.Duplicate, error.Code);
        Assert.Single(app.Groups.GetAll());
    }

    [Fact]
    public void Group_RenameChangesNameForItsStudents()
    {
        var app = new Workspace();
        var group = app.Groups.Add("ИС-21");
        var student = app.Students.Add("Иван Петров", group.Id);

        app.Groups.Rename(group.Id, "ИС-31");

        Assert.Equal("ИС-31", app.Students.Get(student.Id).Group);
        Assert.Equal(group.Id, app.Students.Get(student.Id).GroupId);
    }

    [Fact]
    public void Group_RenameRejectsNameOfAnotherGroupButAllowsOwnName()
    {
        var app = new Workspace();
        var first = app.Groups.Add("ИС-21");
        app.Groups.Add("ИС-22");

        Assert.Throws<ConflictException>(() => app.Groups.Rename(first.Id, "ис-22"));
        Assert.Equal("ис-21", app.Groups.Rename(first.Id, "ис-21").Name);
    }

    [Fact]
    public void Group_UnknownIdIsNotFound()
    {
        var app = new Workspace();
        Assert.Throws<NotFoundException>(() => app.Groups.Rename(Guid.NewGuid(), "ИС-21"));
        Assert.Throws<NotFoundException>(() => app.Groups.Delete(Guid.NewGuid()));
    }

    [Fact]
    public void Group_WithStudentsCannotBeDeleted()
    {
        var app = new Workspace();
        var group = app.Groups.Add("ИС-21");
        var student = app.Students.Add("Иван Петров", group.Id);

        var error = Assert.Throws<ConflictException>(() => app.Groups.Delete(group.Id));
        Assert.Equal(ErrorCodes.InUse, error.Code);

        app.Students.Delete(student.Id);
        app.Groups.Delete(group.Id);
        Assert.Empty(app.Groups.GetAll());
    }

    [Fact]
    public void Group_StudentCountsAreReported()
    {
        var app = new Workspace();
        var first = app.Groups.Add("ИС-21");
        var second = app.Groups.Add("ИС-22");
        app.Students.Add("Иван Петров", first.Id);
        app.Students.Add("Мария Соколова", first.Id);

        var counts = app.Groups.GetStudentCounts();
        Assert.Equal(2, counts[first.Id]);
        Assert.False(counts.ContainsKey(second.Id));
    }

    [Fact]
    public void Subject_IsAddedRenamedAndDeleted()
    {
        var app = new Workspace();
        var subject = app.Subjects.Add(" Высшая   математика ");
        Assert.Equal("Высшая математика", subject.Name);

        var renamed = app.Subjects.Rename(subject.Id, "Математика");
        Assert.Equal("Математика", app.Subjects.Get(subject.Id).Name);
        Assert.Equal(subject.Id, renamed.Id);

        app.Subjects.Delete(subject.Id);
        Assert.Empty(app.Subjects.GetAll());
    }

    [Fact]
    public void Subject_DuplicateNameIsRejectedIgnoringCase()
    {
        var app = new Workspace();
        var physics = app.Subjects.Add("Физика");
        app.Subjects.Add("Химия");

        Assert.Equal(ErrorCodes.Duplicate, Assert.Throws<ConflictException>(() => app.Subjects.Add("ФИЗИКА")).Code);
        Assert.Throws<ConflictException>(() => app.Subjects.Rename(physics.Id, "химия"));
        Assert.Throws<NotFoundException>(() => app.Subjects.Rename(Guid.NewGuid(), "Биология"));
        Assert.Equal(2, app.Subjects.GetAll().Count);
    }

    [Fact]
    public void Subject_RenameIsVisibleInExistingGrades()
    {
        var app = new Workspace();
        var group = app.Groups.Add("ИС-21");
        var subject = app.Subjects.Add("Физика");
        var student = app.Students.Add("Иван Петров", group.Id);
        app.Grades.AddGrade(student.Id, subject.Id, 4);

        app.Subjects.Rename(subject.Id, "Общая физика");

        Assert.Equal("Общая физика", Assert.Single(app.Grades.GetGrades(student.Id)).Subject);
    }

    [Fact]
    public void Subject_WithGradesCannotBeDeleted()
    {
        var app = new Workspace();
        var group = app.Groups.Add("ИС-21");
        var subject = app.Subjects.Add("Физика");
        var student = app.Students.Add("Иван Петров", group.Id);
        var grade = app.Grades.AddGrade(student.Id, subject.Id, 4);

        var error = Assert.Throws<ConflictException>(() => app.Subjects.Delete(subject.Id));
        Assert.Equal(ErrorCodes.InUse, error.Code);

        app.Grades.DeleteGrade(grade.Id);
        app.Subjects.Delete(subject.Id);
        Assert.Empty(app.Subjects.GetAll());
    }
}
