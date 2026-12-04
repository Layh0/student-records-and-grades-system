using Npgsql;
using StudentRecords.Core;

namespace StudentRecords.Data;

public sealed class PostgresGradeStore(NpgsqlDataSource dataSource) : IGradeStore
{
    public void Save(Grade grade)
    {
        using var command = dataSource.CreateCommand(
            "INSERT INTO grades (student_id, subject, value) VALUES ($1, $2, $3)");
        command.Parameters.AddWithValue(grade.StudentId);
        command.Parameters.AddWithValue(grade.Subject);
        command.Parameters.AddWithValue(grade.Value);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<Grade> GetByStudent(Guid studentId)
    {
        using var command = dataSource.CreateCommand(
            "SELECT student_id, subject, value FROM grades WHERE student_id = $1 ORDER BY created_at, id");
        command.Parameters.AddWithValue(studentId);
        using var reader = command.ExecuteReader();
        var grades = new List<Grade>();
        while (reader.Read())
            grades.Add(new Grade(reader.GetGuid(0), reader.GetString(1), reader.GetInt32(2)));
        return grades;
    }
}
