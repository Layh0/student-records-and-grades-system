using Npgsql;
using StudentRecords.Core;

namespace StudentRecords.Data;

public sealed class PostgresStudentStore(NpgsqlDataSource dataSource) : IStudentStore
{
    private const string Columns = "s.id, s.full_name, s.group_id, g.name, s.record_number, s.created_at";
    private const string Select = $"SELECT {Columns} FROM students s JOIN study_groups g ON g.id = s.group_id";

    public Student Insert(Guid id, string fullName, Guid groupId, DateTimeOffset createdAt) =>
        Db.QuerySingle(
            dataSource,
            $"""
            WITH s AS (
                INSERT INTO students (id, full_name, group_id, created_at)
                VALUES ($1, $2, $3, $4)
                RETURNING id, full_name, group_id, record_number, created_at
            )
            SELECT {Columns} FROM s JOIN study_groups g ON g.id = s.group_id
            """,
            Read,
            id,
            fullName,
            groupId,
            createdAt.ToUniversalTime())
        ?? throw new InvalidOperationException("PostgreSQL не вернул сохранённую запись студента.");

    public Student? Update(Guid studentId, string fullName, Guid groupId) =>
        Db.QuerySingle(
            dataSource,
            $"""
            WITH s AS (
                UPDATE students SET full_name = $2, group_id = $3
                WHERE id = $1
                RETURNING id, full_name, group_id, record_number, created_at
            )
            SELECT {Columns} FROM s JOIN study_groups g ON g.id = s.group_id
            """,
            Read,
            studentId,
            fullName,
            groupId);

    public bool Delete(Guid studentId) =>
        Db.Execute(dataSource, "DELETE FROM students WHERE id = $1", studentId) > 0;

    public Student? Find(Guid studentId) =>
        Db.QuerySingle(dataSource, $"{Select} WHERE s.id = $1", Read, studentId);

    public Student? FindLatestTwin(string fullName, Guid groupId) =>
        Db.QuerySingle(
            dataSource,
            $"{Select} WHERE s.group_id = $1 AND lower(s.full_name) = lower($2) ORDER BY s.created_at DESC, s.record_number DESC LIMIT 1",
            Read,
            groupId,
            fullName);

    public IReadOnlyList<Student> GetAll(Guid? groupId = null, string? search = null)
    {
        var conditions = new List<string>();
        var arguments = new List<object>();
        if (groupId is Guid group)
        {
            arguments.Add(group);
            conditions.Add($"s.group_id = ${arguments.Count}");
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            arguments.Add(EscapeLike(search.Trim()));
            conditions.Add($"s.full_name ILIKE '%' || ${arguments.Count} || '%' ESCAPE '\\'");
        }

        var where = conditions.Count == 0 ? string.Empty : " WHERE " + string.Join(" AND ", conditions);
        return Db.Query(
            dataSource,
            $"{Select}{where} ORDER BY lower(s.full_name), lower(g.name), s.record_number",
            Read,
            arguments.ToArray());
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private static Student Read(NpgsqlDataReader reader) => new(
        reader.GetGuid(0),
        reader.GetString(1),
        reader.GetGuid(2),
        reader.GetString(3),
        reader.GetInt64(4),
        reader.GetFieldValue<DateTimeOffset>(5));
}
