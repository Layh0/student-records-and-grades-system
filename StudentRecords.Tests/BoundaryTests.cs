using StudentRecords.Core;
using Xunit;

namespace StudentRecords.Tests;

/// <summary>Граничные условия: пустые значения, предельные длины строк, диапазон оценок, отсутствие данных.</summary>
[Trait("Category", "Unit")]
public class BoundaryTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void EmptyNames_AreRejectedEverywhere(string? name)
    {
        var app = new Workspace();
        var group = app.Groups.Add("ИС-21");

        Assert.Throws<ValidationException>(() => app.Groups.Add(name));
        Assert.Throws<ValidationException>(() => app.Subjects.Add(name));
        Assert.Throws<ValidationException>(() => app.Students.Add(name, group.Id));

        Assert.Single(app.Groups.GetAll());
        Assert.Empty(app.Subjects.GetAll());
        Assert.Empty(app.Students.GetStudents());
    }

    [Fact]
    public void Group_NameLengthIsLimited()
    {
        var app = new Workspace();
        app.Groups.Add(new string('А', Limits.GroupNameMaxLength));

        Assert.Throws<ValidationException>(() => app.Groups.Add(new string('Б', Limits.GroupNameMaxLength + 1)));
        Assert.Single(app.Groups.GetAll());
    }

    [Fact]
    public void Subject_NameLengthIsLimited()
    {
        var app = new Workspace();
        app.Subjects.Add(new string('А', Limits.SubjectNameMaxLength));

        Assert.Throws<ValidationException>(() => app.Subjects.Add(new string('Б', Limits.SubjectNameMaxLength + 1)));
        Assert.Single(app.Subjects.GetAll());
    }

    [Fact]
    public void Student_NameLengthIsLimited()
    {
        var app = new Workspace();
        var group = app.Groups.Add("ИС-21");
        var student = app.Students.Add(new string('А', Limits.FullNameMaxLength), group.Id);

        Assert.Throws<ValidationException>(() => app.Students.Add(new string('Б', Limits.FullNameMaxLength + 1), group.Id));
        Assert.Throws<ValidationException>(() => app.Students.Update(student.Id, new string('Б', Limits.FullNameMaxLength + 1), group.Id));
        Assert.Throws<ValidationException>(() => app.Students.GetStudents(search: new string('Б', Limits.FullNameMaxLength + 1)));
        Assert.Single(app.Students.GetStudents());
    }

    [Fact]
    public void LengthIsCheckedAfterTrimming()
    {
        var app = new Workspace();

        var group = app.Groups.Add("  " + new string('А', Limits.GroupNameMaxLength) + "  ");

        Assert.Equal(Limits.GroupNameMaxLength, group.Name.Length);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(int.MaxValue)]
    public void Grade_RejectsValueOutOfRange(int value)
    {
        var app = new Workspace();
        var group = app.Groups.Add("ИС-21");
        var subject = app.Subjects.Add("Математика");
        var student = app.Students.Add("Иван Петров", group.Id);
        var grade = app.Grades.AddGrade(student.Id, subject.Id, 4);

        Assert.Throws<ValidationException>(() => app.Grades.AddGrade(student.Id, subject.Id, value));
        Assert.Throws<ValidationException>(() => app.Grades.UpdateGrade(grade.Id, subject.Id, value));
        Assert.Equal(4, Assert.Single(app.Grades.GetGrades(student.Id)).Value);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Grade_AcceptsEveryValueInRange(int value)
    {
        var app = new Workspace();
        var group = app.Groups.Add("ИС-21");
        var subject = app.Subjects.Add("Математика");
        var student = app.Students.Add("Иван Петров", group.Id);

        Assert.Equal(value, app.Grades.AddGrade(student.Id, subject.Id, value).Value);
        Assert.Equal((double)value, app.Grades.GetAverage(student.Id));
    }

    [Fact]
    public void NewStudent_HasNoGradesAndNoAverage()
    {
        var app = new Workspace();
        var group = app.Groups.Add("ИС-21");
        var student = app.Students.Add("Анна", group.Id);

        Assert.Empty(app.Grades.GetGrades(student.Id));
        Assert.Null(app.Grades.GetAverage(student.Id));
    }

    [Fact]
    public void EmptyIdentifiers_AreRejectedWithExplanation()
    {
        var app = new Workspace();
        var group = app.Groups.Add("ИС-21");
        var student = app.Students.Add("Иван Петров", group.Id);

        Assert.Equal(ErrorCodes.Validation, Assert.Throws<ValidationException>(() => app.Students.Add("Пётр Иванов", Guid.Empty)).Code);
        Assert.Equal(ErrorCodes.Validation, Assert.Throws<ValidationException>(() => app.Grades.AddGrade(student.Id, Guid.Empty, 4)).Code);
        Assert.Throws<NotFoundException>(() => app.Grades.AddGrade(Guid.Empty, Guid.Empty, 4));
    }

    [Fact]
    public void EmptyDatabase_ProducesEmptyReports()
    {
        var app = new Workspace();

        var summary = app.Performance.GetSummary();

        Assert.Null(summary.Average);
        Assert.Equal(0, summary.StudentsCount);
        Assert.Equal(0, summary.Distribution.Total);
        Assert.Empty(app.Performance.GetUnsatisfactory());
        Assert.Empty(app.Students.GetStudents());
    }
}
