using Npgsql;
using StudentRecords.Core;

namespace StudentRecords.Data;

public sealed class PostgresGroupStore(NpgsqlDataSource dataSource) : IGroupStore
{
    public void Insert(StudyGroup group) =>
        Db.Execute(dataSource, "INSERT INTO study_groups (id, name) VALUES ($1, $2)", group.Id, group.Name);

    public bool Update(StudyGroup group) =>
        Db.Execute(dataSource, "UPDATE study_groups SET name = $2 WHERE id = $1", group.Id, group.Name) > 0;

    public bool Delete(Guid groupId) =>
        Db.Execute(dataSource, "DELETE FROM study_groups WHERE id = $1", groupId) > 0;

    public StudyGroup? Find(Guid groupId) =>
        Db.QuerySingle(dataSource, "SELECT id, name FROM study_groups WHERE id = $1", Read, groupId);

    public StudyGroup? FindByName(string name) =>
        Db.QuerySingle(dataSource, "SELECT id, name FROM study_groups WHERE lower(name) = lower($1)", Read, name);

    public IReadOnlyList<StudyGroup> GetAll() =>
        Db.Query(dataSource, "SELECT id, name FROM study_groups ORDER BY lower(name), name", Read);

    public int CountStudents(Guid groupId) =>
        Db.Count(dataSource, "SELECT count(*)::int FROM students WHERE group_id = $1", groupId);

    public IReadOnlyDictionary<Guid, int> GetStudentCounts() =>
        Db.Query(
                dataSource,
                "SELECT group_id, count(*)::int FROM students GROUP BY group_id",
                reader => (Id: reader.GetGuid(0), Count: reader.GetInt32(1)))
            .ToDictionary(row => row.Id, row => row.Count);

    private static StudyGroup Read(NpgsqlDataReader reader) => new(reader.GetGuid(0), reader.GetString(1));
}
