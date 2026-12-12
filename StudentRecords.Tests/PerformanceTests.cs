using StudentRecords.Core;
using Xunit;

namespace StudentRecords.Tests;

[Trait("Category", "Unit")]
public class PerformanceTests
{
    private readonly Workspace app = new();
    private readonly StudyGroup first;
    private readonly StudyGroup second;
    private readonly Subject math;
    private readonly Subject physics;
    private readonly Student ivan;
    private readonly Student maria;
    private readonly Student oleg;
    private readonly Student anna;

    /// <summary>
    /// Исходные данные.
    /// ИС-21: Иван - математика 5 и 4, физика 3; Мария - математика 2, затем пересдача на 4; Олег - без оценок.
    /// ИС-22: Анна - физика 2 и 5.
    /// </summary>
    public PerformanceTests()
    {
        first = app.Groups.Add("ИС-21");
        second = app.Groups.Add("ИС-22");
        math = app.Subjects.Add("Математика");
        physics = app.Subjects.Add("Физика");
        ivan = app.Students.Add("Иван Петров", first.Id);
        maria = app.Students.Add("Мария Соколова", first.Id);
        oleg = app.Students.Add("Олег Новиков", first.Id);
        anna = app.Students.Add("Анна Белова", second.Id);

        app.Grades.AddGrade(ivan.Id, math.Id, 5);
        app.Grades.AddGrade(ivan.Id, math.Id, 4);
        app.Grades.AddGrade(ivan.Id, physics.Id, 3);
        app.Grades.AddGrade(maria.Id, math.Id, 2);
        app.Grades.AddGrade(maria.Id, math.Id, 4, isRetake: true);
        app.Grades.AddGrade(anna.Id, physics.Id, 2);
        app.Grades.AddGrade(anna.Id, physics.Id, 5);
    }

    [Fact]
    public void Student_AveragesPerSubjectAndOverall()
    {
        var performance = app.Performance.GetStudentPerformance(ivan.Id);

        Assert.Equal(4.0, performance.Average);
        Assert.Equal(3, performance.GradesCount);
        Assert.Equal(new GradeDistribution(0, 1, 1, 1), performance.Distribution);
        Assert.Equal(2, performance.Subjects.Count);
        Assert.Equal(new SubjectAverage(math.Id, "Математика", 4.5, 2), performance.Subjects[0]);
        Assert.Equal(new SubjectAverage(physics.Id, "Физика", 3.0, 1), performance.Subjects[1]);
    }

    [Fact]
    public void Student_WithoutGradesHasNoAverageAndZeroCounts()
    {
        var performance = app.Performance.GetStudentPerformance(oleg.Id);

        Assert.Null(performance.Average);
        Assert.Equal(0, performance.GradesCount);
        Assert.Equal(new GradeDistribution(0, 0, 0, 0), performance.Distribution);
        Assert.Empty(performance.Subjects);
    }

    [Fact]
    public void Student_RetakeReplacesFailedGrade()
    {
        var performance = app.Performance.GetStudentPerformance(maria.Id);

        Assert.Equal(4.0, performance.Average);
        Assert.Equal(1, performance.GradesCount);
        Assert.Equal(0, performance.Distribution.Two);
    }

    [Fact]
    public void Student_UnknownIdIsNotFound()
    {
        Assert.Throws<NotFoundException>(() => app.Performance.GetStudentPerformance(Guid.NewGuid()));
    }

    [Fact]
    public void Summary_GroupAverageIsMeanOfCountedGrades()
    {
        var summary = app.Performance.GetSummary(first.Id);

        Assert.Equal(3, summary.StudentsCount);
        Assert.Equal(2, summary.GradedStudentsCount);
        Assert.Equal(4, summary.GradesCount);
        Assert.Equal(4.0, summary.Average);
        Assert.Equal(new GradeDistribution(0, 1, 2, 1), summary.Distribution);
    }

    [Fact]
    public void Summary_GroupAverageBySubject()
    {
        var summary = app.Performance.GetSummary(first.Id, math.Id);

        Assert.Equal(3, summary.GradesCount);
        Assert.Equal(13.0 / 3, summary.Average!.Value, 10);
        Assert.Equal(new GradeDistribution(0, 0, 2, 1), summary.Distribution);
    }

    [Fact]
    public void Summary_WithoutFiltersCoversAllGroups()
    {
        var summary = app.Performance.GetSummary();

        Assert.Equal(4, summary.StudentsCount);
        Assert.Equal(6, summary.GradesCount);
        Assert.Equal(new GradeDistribution(1, 1, 2, 2), summary.Distribution);
        Assert.Equal(23.0 / 6, summary.Average!.Value, 10);
    }

    [Fact]
    public void Summary_WithoutGradesHasNoAverage()
    {
        var empty = app.Groups.Add("ИС-23");
        app.Students.Add("Павел Орлов", empty.Id);

        var summary = app.Performance.GetSummary(empty.Id);

        Assert.Null(summary.Average);
        Assert.Equal(1, summary.StudentsCount);
        Assert.Equal(0, summary.GradedStudentsCount);
        Assert.Equal(0, summary.GradesCount);
        Assert.Equal(0, summary.Distribution.Total);
    }

    [Fact]
    public void Summary_UnknownFiltersAreNotFound()
    {
        Assert.Throws<NotFoundException>(() => app.Performance.GetSummary(Guid.NewGuid()));
        Assert.Throws<NotFoundException>(() => app.Performance.GetSummary(first.Id, Guid.NewGuid()));
    }

    [Fact]
    public void GroupTable_HasRowPerStudentAndColumnPerSubject()
    {
        var table = app.Performance.GetGroupPerformance(first.Id);

        Assert.Equal(first, table.Group);
        Assert.Equal(4.0, table.Average);
        Assert.Equal(new[] { "Математика", "Физика" }, table.Subjects.Select(column => column.Subject).ToArray());
        Assert.Equal(new[] { "Иван Петров", "Мария Соколова", "Олег Новиков" }, table.Students.Select(row => row.Student.FullName).ToArray());

        var ivanRow = table.Students[0];
        Assert.Equal(4.0, ivanRow.Average);
        Assert.Equal(4.5, ivanRow.Subjects[0].Average);
        Assert.Equal(3.0, ivanRow.Subjects[1].Average);

        var mariaRow = table.Students[1];
        Assert.Equal(4.0, mariaRow.Average);
        Assert.Equal(4.0, mariaRow.Subjects[0].Average);
        Assert.Null(mariaRow.Subjects[1].Average);
        Assert.Equal(0, mariaRow.Subjects[1].GradesCount);

        var olegRow = table.Students[2];
        Assert.Null(olegRow.Average);
        Assert.Equal(0, olegRow.GradesCount);
        Assert.All(olegRow.Subjects, cell => Assert.Null(cell.Average));
    }

    [Fact]
    public void GroupTable_CanBeLimitedToOneSubject()
    {
        var table = app.Performance.GetGroupPerformance(first.Id, physics.Id);

        Assert.Equal(physics.Id, Assert.Single(table.Subjects).SubjectId);
        Assert.Equal(3.0, table.Average);
        Assert.Equal(3, table.Students.Count);
        Assert.Null(table.Students[1].Average);
    }

    [Fact]
    public void GroupTable_ForEmptyGroupHasNoRowsAndNoAverage()
    {
        var empty = app.Groups.Add("ИС-23");

        var table = app.Performance.GetGroupPerformance(empty.Id);

        Assert.Null(table.Average);
        Assert.Empty(table.Students);
        Assert.Empty(table.Subjects);
        Assert.Throws<NotFoundException>(() => app.Performance.GetGroupPerformance(Guid.NewGuid()));
    }

    [Fact]
    public void Unsatisfactory_ListsOnlyCountedFailedGrades()
    {
        var records = app.Performance.GetUnsatisfactory();

        var record = Assert.Single(records);
        Assert.Equal(anna.Id, record.Student.Id);
        Assert.Equal(physics.Id, record.SubjectId);
        Assert.Equal("Физика", record.Subject);
        Assert.Equal(1, record.Count);
    }

    [Fact]
    public void Unsatisfactory_IsFilteredByGroupAndSubject()
    {
        app.Grades.AddGrade(ivan.Id, physics.Id, 2);
        app.Grades.AddGrade(ivan.Id, math.Id, 2);

        Assert.Equal(3, app.Performance.GetUnsatisfactory().Count);
        Assert.Equal(2, app.Performance.GetUnsatisfactory(first.Id).Count);
        Assert.Equal(ivan.Id, Assert.Single(app.Performance.GetUnsatisfactory(first.Id, math.Id)).Student.Id);
        Assert.Equal(anna.Id, Assert.Single(app.Performance.GetUnsatisfactory(second.Id)).Student.Id);
        Assert.Empty(app.Performance.GetUnsatisfactory(second.Id, math.Id));
    }

    [Fact]
    public void Calculations_FollowDataChanges()
    {
        var failed = app.Grades.GetGrades(anna.Id)[0];
        app.Grades.UpdateGrade(failed.Id, physics.Id, 4);

        Assert.Empty(app.Performance.GetUnsatisfactory());
        Assert.Equal(4.5, app.Performance.GetSummary(second.Id).Average);

        app.Grades.DeleteGrade(failed.Id);
        Assert.Equal(5.0, app.Performance.GetSummary(second.Id).Average);
    }
}
