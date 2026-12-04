using Npgsql;
using StudentRecords.Core;

namespace StudentRecords.Data;

public sealed class PostgresStudentStore(NpgsqlDataSource dataSource) : IStudentStore
{
    public void Save(Student student)
    {
        using var command = dataSource.CreateCommand(
            "INSERT INTO students (id, full_name, group_name) VALUES ($1, $2, $3)");
        command.Parameters.AddWithValue(student.Id);
        command.Parameters.AddWithValue(student.FullName);
        command.Parameters.AddWithValue(student.Group);
        command.ExecuteNonQuery();
    }

    public Student? Find(Guid studentId)
    {
        using var command = dataSource.CreateCommand(
            "SELECT id, full_name, group_name FROM students WHERE id = $1");
        command.Parameters.AddWithValue(studentId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    public IReadOnlyList<Student> GetAll()
    {
        using var command = dataSource.CreateCommand(
            "SELECT id, full_name, group_name FROM students ORDER BY full_name, group_name, created_at");
        using var reader = command.ExecuteReader();
        var students = new List<Student>();
        while (reader.Read())
            students.Add(Read(reader));
        return students;
    }

    private static Student Read(NpgsqlDataReader reader) =>
        new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2));
}
