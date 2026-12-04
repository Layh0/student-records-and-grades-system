using Npgsql;
using StudentRecords.Core;
using StudentRecords.Data;
using Xunit;

namespace StudentRecords.Tests;

[Collection("PostgreSQL")]
public class IntegrationTests : IDisposable
{
    private readonly NpgsqlDataSource dataSource;
    private readonly StudentRegistry students;
    private readonly GradeService grades;

    public IntegrationTests()
    {
        var connectionString = Environment.GetEnvironmentVariable("STUDENT_RECORDS_TEST_DB")
            ?? throw new InvalidOperationException("Задайте STUDENT_RECORDS_TEST_DB со строкой подключения к PostgreSQL.");
        dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();
        DatabaseSchema.Initialize(dataSource);
        using var clean = dataSource.CreateCommand("TRUNCATE grades, students RESTART IDENTITY");
        clean.ExecuteNonQuery();
        students = new StudentRegistry(new PostgresStudentStore(dataSource));
        grades = new GradeService(students, new PostgresGradeStore(dataSource));
    }

    public void Dispose() => dataSource.Dispose();

    [Fact]
    public void RegisteredStudent_CanReceiveGradesAndAverage()
    {
        var student = students.Add("Иван Петров", "ИС-21");
        grades.AddGrade(student.Id, "Математика", 5);
        grades.AddGrade(student.Id, "Физика", 3);
        Assert.Equal(2, grades.GetGrades(student.Id).Count);
        Assert.Equal(4.0, grades.GetAverage(student.Id));
    }

    [Fact]
    public void UnknownStudent_CannotReceiveGrade()
    {
        Assert.Throws<ArgumentException>(() => grades.AddGrade(Guid.NewGuid(), "Математика", 5));
    }

    [Fact]
    public void InvalidGrade_IsRejectedAndNotStored()
    {
        var student = students.Add("Иван Петров", "ИС-21");
        Assert.Throws<ArgumentOutOfRangeException>(() => grades.AddGrade(student.Id, "Математика", 6));
        Assert.Empty(grades.GetGrades(student.Id));
    }

    [Fact]
    public void StudentsAndGrades_SurviveNewConnection()
    {
        var student = students.Add("Мария Соколова", "ИС-22");
        grades.AddGrade(student.Id, "История", 4);
        using var second = new NpgsqlDataSourceBuilder(dataSource.ConnectionString).Build();
        var reopened = new StudentRegistry(new PostgresStudentStore(second));
        var reopenedGrades = new GradeService(reopened, new PostgresGradeStore(second));
        Assert.Equal(student, reopened.Find(student.Id));
        Assert.Equal(4.0, reopenedGrades.GetAverage(student.Id));
    }
}
