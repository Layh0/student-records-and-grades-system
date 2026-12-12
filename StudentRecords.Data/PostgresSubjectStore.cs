using Npgsql;
using StudentRecords.Core;

namespace StudentRecords.Data;

public sealed class PostgresSubjectStore(NpgsqlDataSource dataSource) : ISubjectStore
{
    public void Insert(Subject subject) =>
        Db.Execute(dataSource, "INSERT INTO subjects (id, name) VALUES ($1, $2)", subject.Id, subject.Name);

    public bool Update(Subject subject) =>
        Db.Execute(dataSource, "UPDATE subjects SET name = $2 WHERE id = $1", subject.Id, subject.Name) > 0;

    public bool Delete(Guid subjectId) =>
        Db.Execute(dataSource, "DELETE FROM subjects WHERE id = $1", subjectId) > 0;

    public Subject? Find(Guid subjectId) =>
        Db.QuerySingle(dataSource, "SELECT id, name FROM subjects WHERE id = $1", Read, subjectId);

    public Subject? FindByName(string name) =>
        Db.QuerySingle(dataSource, "SELECT id, name FROM subjects WHERE lower(name) = lower($1)", Read, name);

    public IReadOnlyList<Subject> GetAll() =>
        Db.Query(dataSource, "SELECT id, name FROM subjects ORDER BY lower(name), name", Read);

    public int CountGrades(Guid subjectId) =>
        Db.Count(dataSource, "SELECT count(*)::int FROM grades WHERE subject_id = $1", subjectId);

    public IReadOnlyDictionary<Guid, int> GetGradeCounts() =>
        Db.Query(
                dataSource,
                "SELECT subject_id, count(*)::int FROM grades GROUP BY subject_id",
                reader => (Id: reader.GetGuid(0), Count: reader.GetInt32(1)))
            .ToDictionary(row => row.Id, row => row.Count);

    private static Subject Read(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetString(1));
}
