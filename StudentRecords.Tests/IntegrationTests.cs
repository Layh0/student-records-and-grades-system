using Npgsql;
using StudentRecords.Core;
using StudentRecords.Data;
using Xunit;

namespace StudentRecords.Tests;

[Collection("PostgreSQL")]
[Trait("Category", "Integration")]
public class IntegrationTests : IDisposable
{
    private readonly NpgsqlDataSource dataSource = null!;
    private readonly Services app = null!;

    public IntegrationTests()
    {
        if (!TestDatabase.IsConfigured)
            return;
        dataSource = TestDatabase.OpenClean();
        app = new Services(dataSource);
    }

    public void Dispose() => dataSource?.Dispose();

    /// <summary>Ядро приложения на хранилищах PostgreSQL.</summary>
    private sealed class Services
    {
        public Services(NpgsqlDataSource dataSource)
        {
            GroupStore = new PostgresGroupStore(dataSource);
            SubjectStore = new PostgresSubjectStore(dataSource);
            StudentStore = new PostgresStudentStore(dataSource);
            GradeStore = new PostgresGradeStore(dataSource);
            Groups = new GroupDirectory(GroupStore);
            Subjects = new SubjectDirectory(SubjectStore);
            Students = new StudentRegistry(StudentStore, GroupStore, GradeStore, Clock);
            Grades = new GradeService(Students, SubjectStore, GradeStore, Clock);
            Performance = new PerformanceService(StudentStore, GroupStore, SubjectStore, GradeStore);
        }

        public TestClock Clock { get; } = new();

        public PostgresGroupStore GroupStore { get; }

        public PostgresSubjectStore SubjectStore { get; }

        public PostgresStudentStore StudentStore { get; }

        public PostgresGradeStore GradeStore { get; }

        public GroupDirectory Groups { get; }

        public SubjectDirectory Subjects { get; }

        public StudentRegistry Students { get; }

        public GradeService Grades { get; }

        public PerformanceService Performance { get; }
    }

    [PostgresFact]
    public void RegisteredStudent_CanReceiveGradesAndAverage()
    {
        var group = app.Groups.Add("ИС-21");
        var math = app.Subjects.Add("Математика");
        var physics = app.Subjects.Add("Физика");
        var student = app.Students.Add("Иван Петров", group.Id);

        var first = app.Grades.AddGrade(student.Id, math.Id, 5);
        var second = app.Grades.AddGrade(student.Id, physics.Id, 3);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal("ИС-21", student.Group);
        Assert.True(student.RecordNumber > 0);
        Assert.Equal(new[] { first, second }, app.Grades.GetGrades(student.Id).ToArray());
        Assert.Equal(4.0, app.Grades.GetAverage(student.Id));
    }

    [PostgresFact]
    public void InvalidData_IsRejectedAndNotStored()
    {
        var group = app.Groups.Add("ИС-21");
        var math = app.Subjects.Add("Математика");
        var student = app.Students.Add("Иван Петров", group.Id);

        Assert.Throws<ValidationException>(() => app.Grades.AddGrade(student.Id, math.Id, 6));
        Assert.Throws<NotFoundException>(() => app.Grades.AddGrade(Guid.NewGuid(), math.Id, 5));
        Assert.Throws<ValidationException>(() => app.Grades.AddGrade(student.Id, Guid.NewGuid(), 5));
        Assert.Throws<ValidationException>(() => app.Students.Add(new string('А', Limits.FullNameMaxLength + 1), group.Id));
        Assert.Throws<ValidationException>(() => app.Students.Add("Пётр Иванов", Guid.NewGuid()));

        Assert.Empty(app.Grades.GetGrades(student.Id));
        Assert.Single(app.Students.GetStudents());
    }

    [PostgresFact]
    public void Data_SurvivesNewConnection()
    {
        var group = app.Groups.Add("ИС-22");
        var history = app.Subjects.Add("История");
        var student = app.Students.Add("Мария Соколова", group.Id);
        var grade = app.Grades.AddGrade(student.Id, history.Id, 4);

        using var second = new NpgsqlDataSourceBuilder(TestDatabase.RequireSafeConnectionString()).Build();
        var reopened = new Services(second);

        Assert.Equal(student, reopened.Students.Find(student.Id));
        Assert.Equal(grade, reopened.Grades.GetGrade(grade.Id));
        Assert.Equal(group, reopened.Groups.Get(group.Id));
        Assert.Equal(history, reopened.Subjects.Get(history.Id));
        Assert.Equal(4.0, reopened.Grades.GetAverage(student.Id));
    }

    [PostgresFact]
    public void Updates_ArePersistedAndVisibleThroughRelations()
    {
        var first = app.Groups.Add("ИС-21");
        var second = app.Groups.Add("ИС-22");
        var math = app.Subjects.Add("Математика");
        var physics = app.Subjects.Add("Физика");
        var student = app.Students.Add("Иван Петров", first.Id);
        var grade = app.Grades.AddGrade(student.Id, math.Id, 3);

        app.Groups.Rename(first.Id, "ИС-31");
        app.Subjects.Rename(math.Id, "Высшая математика");
        Assert.Equal("ИС-31", app.Students.Get(student.Id).Group);
        Assert.Equal("Высшая математика", app.Grades.GetGrade(grade.Id).Subject);

        var moved = app.Students.Update(student.Id, "Иван Сидоров", second.Id);
        var changed = app.Grades.UpdateGrade(grade.Id, physics.Id, 5);

        using var other = new NpgsqlDataSourceBuilder(TestDatabase.RequireSafeConnectionString()).Build();
        var reopened = new Services(other);
        Assert.Equal(moved, reopened.Students.Get(student.Id));
        Assert.Equal("ИС-22", moved.Group);
        Assert.Equal(student.RecordNumber, moved.RecordNumber);
        Assert.Equal(changed, reopened.Grades.GetGrade(grade.Id));
        Assert.Equal("Физика", changed.Subject);
        Assert.Equal(5.0, reopened.Grades.GetAverage(student.Id));
    }

    [PostgresFact]
    public void Deletes_RemoveExactlySelectedRows()
    {
        var group = app.Groups.Add("ИС-21");
        var math = app.Subjects.Add("Математика");
        var student = app.Students.Add("Иван Петров", group.Id);
        var other = app.Students.Add("Мария Соколова", group.Id);
        var first = app.Grades.AddGrade(student.Id, math.Id, 2);
        var second = app.Grades.AddGrade(student.Id, math.Id, 4);
        app.Grades.AddGrade(other.Id, math.Id, 5);

        app.Grades.DeleteGrade(first.Id);
        Assert.Equal(new[] { second }, app.Grades.GetGrades(student.Id).ToArray());
        Assert.Equal(4.0, app.Grades.GetAverage(student.Id));

        var error = Assert.Throws<ConflictException>(() => app.Students.Delete(student.Id));
        Assert.Equal(ErrorCodes.StudentHasGrades, error.Code);
        app.Students.Delete(student.Id, withGrades: true);

        Assert.Null(app.Students.Find(student.Id));
        Assert.Null(app.GradeStore.Find(second.Id));
        Assert.Single(app.Grades.GetGrades(other.Id));
        Assert.Throws<NotFoundException>(() => app.Grades.DeleteGrade(first.Id));
    }

    [PostgresFact]
    public void Directories_AreProtectedByServicesAndForeignKeys()
    {
        var group = app.Groups.Add("ИС-21");
        var math = app.Subjects.Add("Математика");
        var student = app.Students.Add("Иван Петров", group.Id);
        app.Grades.AddGrade(student.Id, math.Id, 4);

        Assert.Equal(ErrorCodes.InUse, Assert.Throws<ConflictException>(() => app.Groups.Delete(group.Id)).Code);
        Assert.Equal(ErrorCodes.InUse, Assert.Throws<ConflictException>(() => app.Subjects.Delete(math.Id)).Code);

        // Обход сервисов: ссылочную целостность обеспечивает сама база данных.
        Assert.Equal("23503", Assert.Throws<PostgresException>(() => Execute("DELETE FROM study_groups WHERE id = $1", group.Id)).SqlState);
        Assert.Equal("23503", Assert.Throws<PostgresException>(() => Execute("DELETE FROM subjects WHERE id = $1", math.Id)).SqlState);
        Assert.Equal("23503", Assert.Throws<PostgresException>(() => Execute(
            "INSERT INTO students (id, full_name, group_id) VALUES ($1, 'Без группы', $2)", Guid.NewGuid(), Guid.NewGuid())).SqlState);
        Assert.Equal(ErrorCodes.InUse, Assert.Throws<ConflictException>(() => app.GroupStore.Delete(group.Id)).Code);

        Assert.NotNull(app.Groups.Find(group.Id));
        Assert.NotNull(app.Subjects.Find(math.Id));
    }

    [PostgresFact]
    public void Directories_RejectDuplicatesInServiceAndInDatabase()
    {
        app.Groups.Add("ИС-21");
        app.Subjects.Add("Физика");

        Assert.Throws<ConflictException>(() => app.Groups.Add("ис-21"));
        Assert.Throws<ConflictException>(() => app.Subjects.Add("ФИЗИКА"));

        // Уникальный индекс защищает и от записи в обход проверки сервиса.
        Assert.Equal(ErrorCodes.Duplicate, Assert.Throws<ConflictException>(() => app.GroupStore.Insert(new StudyGroup(Guid.NewGuid(), "ИС-21"))).Code);
        Assert.Equal(ErrorCodes.Duplicate, Assert.Throws<ConflictException>(() => app.SubjectStore.Insert(new Subject(Guid.NewGuid(), "Физика"))).Code);

        Assert.Single(app.Groups.GetAll());
        Assert.Single(app.Subjects.GetAll());
    }

    [PostgresFact]
    public void DatabaseConstraints_MatchCoreLimits()
    {
        Assert.Equal(Limits.FullNameMaxLength, ColumnLength("students", "full_name"));
        Assert.Equal(Limits.GroupNameMaxLength, ColumnLength("study_groups", "name"));
        Assert.Equal(Limits.SubjectNameMaxLength, ColumnLength("subjects", "name"));

        var group = app.Groups.Add(new string('Г', Limits.GroupNameMaxLength));
        var subject = app.Subjects.Add(new string('Д', Limits.SubjectNameMaxLength));
        var student = app.Students.Add(new string('С', Limits.FullNameMaxLength), group.Id);
        Assert.Equal(Limits.FullNameMaxLength, app.Students.Get(student.Id).FullName.Length);

        // Запись в обход ядра: ограничения базы не пропускают оценку вне диапазона и пустое название.
        Assert.Throws<ValidationException>(() => app.GradeStore.Insert(student.Id, subject.Id, 6, false, DateTimeOffset.UtcNow));
        Assert.Throws<ValidationException>(() => app.GroupStore.Insert(new StudyGroup(Guid.NewGuid(), "   ")));
        Assert.Throws<ValidationException>(() => app.GroupStore.Insert(new StudyGroup(Guid.NewGuid(), new string('Г', Limits.GroupNameMaxLength + 1))));
    }

    [PostgresFact]
    public void Students_AreFilteredAndSearchedInDatabase()
    {
        var first = app.Groups.Add("ИС-21");
        var second = app.Groups.Add("ИС-22");
        app.Students.Add("Иван Петров", first.Id);
        app.Students.Add("Пётр Иванов", first.Id);
        app.Students.Add("Мария Петрова", second.Id);
        app.Students.Add("Анна 100%_Тест", second.Id);

        Assert.Equal(4, app.Students.GetStudents().Count);
        Assert.Equal(2, app.Students.GetStudents(first.Id).Count);
        Assert.Equal(2, app.Students.GetStudents(search: "петров").Count);
        Assert.Equal("Иван Петров", Assert.Single(app.Students.GetStudents(first.Id, "Петров")).FullName);
        Assert.Equal("Анна 100%_Тест", Assert.Single(app.Students.GetStudents(search: "0%_т")).FullName);
        Assert.Single(app.Students.GetStudents(search: "%"));
        Assert.Single(app.Students.GetStudents(search: "_"));
        Assert.Empty(app.Students.GetStudents(search: "Сидоров"));
        Assert.Equal(new[] { "Анна 100%_Тест", "Иван Петров", "Мария Петрова", "Пётр Иванов" }, app.Students.GetStudents().Select(student => student.FullName).ToArray());
    }

    [PostgresFact]
    public void Namesakes_GetDifferentNumbersAndLabels()
    {
        var group = app.Groups.Add("ИС-21");
        var first = app.Students.Add("Иван Петров", group.Id);
        var second = app.Students.Add("Иван Петров", group.Id);

        Assert.NotEqual(first.RecordNumber, second.RecordNumber);
        Assert.NotEqual(first.DisplayName, second.DisplayName);
        Assert.Equal(2, app.Groups.GetStudentCounts()[group.Id]);
    }

    [PostgresFact]
    public void Performance_MatchesSqlAggregates()
    {
        var group = app.Groups.Add("ИС-21");
        var math = app.Subjects.Add("Математика");
        var physics = app.Subjects.Add("Физика");
        var ivan = app.Students.Add("Иван Петров", group.Id);
        var maria = app.Students.Add("Мария Соколова", group.Id);
        app.Students.Add("Олег Новиков", group.Id);
        app.Grades.AddGrade(ivan.Id, math.Id, 5);
        app.Grades.AddGrade(ivan.Id, physics.Id, 3);
        app.Grades.AddGrade(maria.Id, math.Id, 2);
        app.Grades.AddGrade(maria.Id, physics.Id, 4);

        var summary = app.Performance.GetSummary(group.Id);
        var table = app.Performance.GetGroupPerformance(group.Id);

        Assert.Equal(Scalar<decimal>("SELECT avg(value) FROM grades"), (decimal)summary.Average!.Value);
        Assert.Equal(Scalar<long>("SELECT count(*) FROM grades"), summary.GradesCount);
        Assert.Equal(Scalar<long>("SELECT count(*) FROM grades WHERE value = 2"), summary.Distribution.Two);
        Assert.Equal(Scalar<decimal>("SELECT avg(value) FROM grades WHERE subject_id = $1", math.Id), (decimal)app.Performance.GetSummary(group.Id, math.Id).Average!.Value);
        Assert.Equal(3, table.Students.Count);
        Assert.Null(table.Students[2].Average);
        Assert.Equal(maria.Id, Assert.Single(app.Performance.GetUnsatisfactory(group.Id)).Student.Id);

        app.Grades.AddGrade(maria.Id, math.Id, 5, isRetake: true);
        Assert.Empty(app.Performance.GetUnsatisfactory(group.Id));
        Assert.Equal(4.25, app.Performance.GetSummary(group.Id).Average);
    }

    [PostgresFact]
    public void Schema_InitializationIsRepeatable()
    {
        var group = app.Groups.Add("ИС-21");

        DatabaseSchema.Initialize(dataSource);
        DatabaseSchema.Initialize(dataSource);

        Assert.Equal(DatabaseSchema.CurrentVersion, Scalar<int>("SELECT max(version) FROM schema_migrations"));
        Assert.Equal(group, app.Groups.Get(group.Id));
    }

    [PostgresFact]
    public void Schema_UpgradeFromFirstVersionKeepsData()
    {
        var schema = "legacy_" + Guid.NewGuid().ToString("N");
        Execute($"CREATE SCHEMA {schema}");
        try
        {
            var legacyConnection = new NpgsqlConnectionStringBuilder(TestDatabase.RequireSafeConnectionString()) { SearchPath = schema }.ConnectionString;
            using var legacy = new NpgsqlDataSourceBuilder(legacyConnection).Build();
            var ivan = Guid.NewGuid();
            var maria = Guid.NewGuid();
            using (var command = legacy.CreateCommand($"""
                CREATE TABLE students (
                    id uuid PRIMARY KEY,
                    full_name varchar(120) NOT NULL,
                    group_name varchar(40) NOT NULL,
                    created_at timestamptz NOT NULL DEFAULT now()
                );
                CREATE TABLE grades (
                    id bigserial PRIMARY KEY,
                    student_id uuid NOT NULL REFERENCES students (id) ON DELETE CASCADE,
                    subject varchar(120) NOT NULL,
                    value integer NOT NULL CHECK (value BETWEEN 2 AND 5),
                    created_at timestamptz NOT NULL DEFAULT now()
                );
                INSERT INTO students (id, full_name, group_name) VALUES
                    ('{ivan}', 'Иван Петров', 'ИС-21'),
                    ('{maria}', 'Мария Соколова', 'ис-21 ');
                INSERT INTO grades (student_id, subject, value) VALUES
                    ('{ivan}', 'Математика', 5),
                    ('{ivan}', 'математика', 3),
                    ('{maria}', 'Физика', 4);
                """))
            {
                command.ExecuteNonQuery();
            }

            DatabaseSchema.Initialize(legacy);
            var upgraded = new Services(legacy);

            var group = Assert.Single(upgraded.Groups.GetAll());
            Assert.Equal("ис-21", group.Name, ignoreCase: true);
            Assert.Equal(2, upgraded.Subjects.GetAll().Count);
            Assert.Equal(2, upgraded.Students.GetStudents(group.Id).Count);
            Assert.Equal(group.Id, upgraded.Students.Get(ivan).GroupId);
            Assert.NotEqual(upgraded.Students.Get(ivan).RecordNumber, upgraded.Students.Get(maria).RecordNumber);
            Assert.Equal(4.0, upgraded.Grades.GetAverage(ivan));
            Assert.Single(upgraded.Grades.GetGrades(ivan).Select(grade => grade.SubjectId).Distinct());
            Assert.Equal(4.0, upgraded.Grades.GetAverage(maria));
        }
        finally
        {
            Execute($"DROP SCHEMA {schema} CASCADE");
        }
    }

    private void Execute(string sql, params object[] arguments)
    {
        using var command = dataSource.CreateCommand(sql);
        foreach (var argument in arguments)
            command.Parameters.AddWithValue(argument);
        command.ExecuteNonQuery();
    }

    private T Scalar<T>(string sql, params object[] arguments)
    {
        using var command = dataSource.CreateCommand(sql);
        foreach (var argument in arguments)
            command.Parameters.AddWithValue(argument);
        return (T)Convert.ChangeType(command.ExecuteScalar()!, typeof(T));
    }

    private int ColumnLength(string table, string column) => Scalar<int>(
        "SELECT character_maximum_length FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = $1 AND column_name = $2",
        table,
        column);
}
