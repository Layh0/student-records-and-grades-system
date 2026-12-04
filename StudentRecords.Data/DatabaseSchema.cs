using Npgsql;

namespace StudentRecords.Data;

public static class DatabaseSchema
{
    private const string Script = """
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

    public static void Initialize(NpgsqlDataSource dataSource)
    {
        using var command = dataSource.CreateCommand(Script);
        command.ExecuteNonQuery();
    }
}
