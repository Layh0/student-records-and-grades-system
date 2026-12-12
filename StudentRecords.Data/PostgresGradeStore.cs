using Npgsql;
using StudentRecords.Core;

namespace StudentRecords.Data;

public sealed class PostgresGradeStore(NpgsqlDataSource dataSource) : IGradeStore
{
    private const string Columns = "g.id, g.student_id, g.subject_id, sub.name, g.value, g.is_retake, g.created_at";
    private const string Select = $"SELECT {Columns} FROM grades g JOIN subjects sub ON sub.id = g.subject_id";
    private const string Order = " ORDER BY g.created_at, g.id";

    public Grade Insert(Guid studentId, Guid subjectId, int value, bool isRetake, DateTimeOffset createdAt) =>
        Db.QuerySingle(
            dataSource,
            $"""
            WITH g AS (
                INSERT INTO grades (student_id, subject_id, value, is_retake, created_at)
                VALUES ($1, $2, $3, $4, $5)
                RETURNING id, student_id, subject_id, value, is_retake, created_at
            )
            SELECT {Columns} FROM g JOIN subjects sub ON sub.id = g.subject_id
            """,
            Read,
            studentId,
            subjectId,
            value,
            isRetake,
            createdAt.ToUniversalTime())
        ?? throw new InvalidOperationException("PostgreSQL не вернул сохранённую оценку.");

    public Grade? Update(long gradeId, Guid subjectId, int value, bool isRetake) =>
        Db.QuerySingle(
            dataSource,
            $"""
            WITH g AS (
                UPDATE grades SET subject_id = $2, value = $3, is_retake = $4
                WHERE id = $1
                RETURNING id, student_id, subject_id, value, is_retake, created_at
            )
            SELECT {Columns} FROM g JOIN subjects sub ON sub.id = g.subject_id
            """,
            Read,
            gradeId,
            subjectId,
            value,
            isRetake);

    public bool Delete(long gradeId) =>
        Db.Execute(dataSource, "DELETE FROM grades WHERE id = $1", gradeId) > 0;

    public Grade? Find(long gradeId) =>
        Db.QuerySingle(dataSource, $"{Select} WHERE g.id = $1", Read, gradeId);

    public IReadOnlyList<Grade> GetByStudent(Guid studentId) =>
        Db.Query(dataSource, $"{Select} WHERE g.student_id = $1{Order}", Read, studentId);

    public IReadOnlyList<Grade> Query(Guid? groupId = null, Guid? subjectId = null)
    {
        var conditions = new List<string>();
        var arguments = new List<object>();
        if (groupId is Guid group)
        {
            arguments.Add(group);
            conditions.Add($"g.student_id IN (SELECT id FROM students WHERE group_id = ${arguments.Count})");
        }
        if (subjectId is Guid subject)
        {
            arguments.Add(subject);
            conditions.Add($"g.subject_id = ${arguments.Count}");
        }

        var where = conditions.Count == 0 ? string.Empty : " WHERE " + string.Join(" AND ", conditions);
        return Db.Query(dataSource, $"{Select}{where}{Order}", Read, arguments.ToArray());
    }

    public int CountByStudent(Guid studentId) =>
        Db.Count(dataSource, "SELECT count(*)::int FROM grades WHERE student_id = $1", studentId);

    private static Grade Read(NpgsqlDataReader reader) => new(
        reader.GetInt64(0),
        reader.GetGuid(1),
        reader.GetGuid(2),
        reader.GetString(3),
        reader.GetInt32(4),
        reader.GetBoolean(5),
        reader.GetFieldValue<DateTimeOffset>(6));
}
