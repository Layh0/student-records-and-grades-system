using Npgsql;

namespace StudentRecords.Data;

/// <summary>
/// Создание и обновление схемы PostgreSQL. Каждая миграция выполняется один раз,
/// номер применённой версии хранится в таблице <c>schema_migrations</c>.
/// </summary>
public static class DatabaseSchema
{
    private const long AdvisoryLockKey = 727274001;

    /// <summary>Версия 1: исходная схема, где группа и предмет были строками.</summary>
    private const string Baseline = """
        CREATE TABLE IF NOT EXISTS students (
            id uuid PRIMARY KEY,
            full_name varchar(120) NOT NULL,
            group_name varchar(40) NOT NULL,
            created_at timestamptz NOT NULL DEFAULT now()
        );
        CREATE TABLE IF NOT EXISTS grades (
            id bigserial PRIMARY KEY,
            student_id uuid NOT NULL REFERENCES students (id) ON DELETE CASCADE,
            subject varchar(120) NOT NULL,
            value integer NOT NULL CHECK (value BETWEEN 2 AND 5),
            created_at timestamptz NOT NULL DEFAULT now()
        );
        CREATE INDEX IF NOT EXISTS ix_grades_student_id ON grades (student_id);
        """;

    /// <summary>
    /// Версия 2: справочники групп и дисциплин, внешние ключи, номер студента, признак пересдачи.
    /// Существующие строковые значения переносятся в справочники, данные не теряются.
    /// </summary>
    private const string Directories = """
        CREATE TABLE study_groups (
            id uuid PRIMARY KEY,
            name varchar(40) NOT NULL CHECK (btrim(name) <> ''),
            created_at timestamptz NOT NULL DEFAULT now()
        );
        CREATE UNIQUE INDEX ux_study_groups_name ON study_groups (lower(name));

        CREATE TABLE subjects (
            id uuid PRIMARY KEY,
            name varchar(120) NOT NULL CHECK (btrim(name) <> ''),
            created_at timestamptz NOT NULL DEFAULT now()
        );
        CREATE UNIQUE INDEX ux_subjects_name ON subjects (lower(name));

        INSERT INTO study_groups (id, name)
        SELECT gen_random_uuid(), min(btrim(group_name))
        FROM students
        GROUP BY lower(btrim(group_name));

        INSERT INTO subjects (id, name)
        SELECT gen_random_uuid(), min(btrim(subject))
        FROM grades
        GROUP BY lower(btrim(subject));

        ALTER TABLE students ADD COLUMN group_id uuid REFERENCES study_groups (id) ON DELETE RESTRICT;
        UPDATE students SET group_id = study_groups.id
        FROM study_groups
        WHERE lower(study_groups.name) = lower(btrim(students.group_name));
        ALTER TABLE students ALTER COLUMN group_id SET NOT NULL;
        ALTER TABLE students DROP COLUMN group_name;
        ALTER TABLE students ADD COLUMN record_number bigserial;
        ALTER TABLE students ADD CONSTRAINT ux_students_record_number UNIQUE (record_number);
        ALTER TABLE students ADD CONSTRAINT ck_students_full_name CHECK (btrim(full_name) <> '');
        CREATE INDEX ix_students_group_id ON students (group_id);

        ALTER TABLE grades ADD COLUMN subject_id uuid REFERENCES subjects (id) ON DELETE RESTRICT;
        UPDATE grades SET subject_id = subjects.id
        FROM subjects
        WHERE lower(subjects.name) = lower(btrim(grades.subject));
        ALTER TABLE grades ALTER COLUMN subject_id SET NOT NULL;
        ALTER TABLE grades DROP COLUMN subject;
        ALTER TABLE grades ADD COLUMN is_retake boolean NOT NULL DEFAULT false;
        CREATE INDEX ix_grades_subject_id ON grades (subject_id);
        """;

    private static readonly string[] Migrations = [Baseline, Directories];

    /// <summary>Номер последней версии схемы.</summary>
    public static int CurrentVersion => Migrations.Length;

    public static void Initialize(NpgsqlDataSource dataSource)
    {
        using var connection = dataSource.OpenConnection();
        using var transaction = connection.BeginTransaction();

        Execute(connection, transaction, $"SELECT pg_advisory_xact_lock({AdvisoryLockKey})");
        Execute(connection, transaction, """
            CREATE TABLE IF NOT EXISTS schema_migrations (
                version integer PRIMARY KEY,
                applied_at timestamptz NOT NULL DEFAULT now()
            )
            """);

        var applied = GetAppliedVersion(connection, transaction);
        for (var version = applied + 1; version <= Migrations.Length; version++)
        {
            Execute(connection, transaction, Migrations[version - 1]);
            Execute(connection, transaction, $"INSERT INTO schema_migrations (version) VALUES ({version})");
        }

        transaction.Commit();
    }

    private static int GetAppliedVersion(NpgsqlConnection connection, NpgsqlTransaction transaction)
    {
        using var command = new NpgsqlCommand("SELECT coalesce(max(version), 0) FROM schema_migrations", connection, transaction);
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static void Execute(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql)
    {
        using var command = new NpgsqlCommand(sql, connection, transaction);
        command.ExecuteNonQuery();
    }
}
