using Npgsql;
using StudentRecords.Data;
using Xunit;

namespace StudentRecords.Tests;

/// <summary>
/// Доступ к тестовой базе PostgreSQL. Строка подключения берётся из переменной STUDENT_RECORDS_TEST_DB.
/// Тесты очищают таблицы, поэтому работают только с базой, имя которой оканчивается на "_test":
/// так рабочую базу нельзя очистить по ошибке.
/// </summary>
internal static class TestDatabase
{
    public const string VariableName = "STUDENT_RECORDS_TEST_DB";
    public const string RequiredSuffix = "_test";

    public static string? ConnectionString
    {
        get
        {
            var value = Environment.GetEnvironmentVariable(VariableName);
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }
    }

    public static bool IsConfigured => ConnectionString is not null;

    public static bool IsSafeName(string? database) =>
        !string.IsNullOrWhiteSpace(database) && database.EndsWith(RequiredSuffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Возвращает строку подключения или выбрасывает исключение, если база не похожа на тестовую.</summary>
    public static string RequireSafeConnectionString()
    {
        var connectionString = ConnectionString
            ?? throw new InvalidOperationException($"Задайте {VariableName} со строкой подключения к тестовой базе PostgreSQL.");
        var database = new NpgsqlConnectionStringBuilder(connectionString).Database;
        if (!IsSafeName(database))
            throw new InvalidOperationException(
                $"Интеграционные тесты очищают таблицы и запускаются только в базе с именем на \"{RequiredSuffix}\". " +
                $"В {VariableName} указана база \"{database}\". Создайте отдельную базу, например student_records_test.");
        return connectionString;
    }

    /// <summary>Открывает тестовую базу, создаёт схему и очищает таблицы.</summary>
    public static NpgsqlDataSource OpenClean()
    {
        var dataSource = new NpgsqlDataSourceBuilder(RequireSafeConnectionString()).Build();
        DatabaseSchema.Initialize(dataSource);
        Clean(dataSource);
        return dataSource;
    }

    public static void Clean(NpgsqlDataSource dataSource)
    {
        using var command = dataSource.CreateCommand("TRUNCATE grades, students, subjects, study_groups RESTART IDENTITY CASCADE");
        command.ExecuteNonQuery();
    }
}

/// <summary>Тест, которому нужен PostgreSQL. Без STUDENT_RECORDS_TEST_DB он пропускается, а не падает.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (!TestDatabase.IsConfigured)
            Skip = $"Не задана переменная {TestDatabase.VariableName}: тесты с PostgreSQL пропущены.";
    }
}

[Trait("Category", "Unit")]
public class TestDatabaseGuardTests
{
    [Theory]
    [InlineData("student_records_test", true)]
    [InlineData("STUDENT_RECORDS_TEST", true)]
    [InlineData("student_records", false)]
    [InlineData("postgres", false)]
    [InlineData("test_student_records", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyDatabasesWithTestSuffixMayBeCleaned(string? database, bool expected)
    {
        Assert.Equal(expected, TestDatabase.IsSafeName(database));
    }
}
