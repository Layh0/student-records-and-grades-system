namespace StudentRecords.Core;

public interface IGroupStore
{
    void Insert(StudyGroup group);

    /// <summary>Возвращает <c>false</c>, если группы с таким идентификатором нет.</summary>
    bool Update(StudyGroup group);

    bool Delete(Guid groupId);

    StudyGroup? Find(Guid groupId);

    /// <summary>Поиск по названию без учёта регистра.</summary>
    StudyGroup? FindByName(string name);

    IReadOnlyList<StudyGroup> GetAll();

    int CountStudents(Guid groupId);

    IReadOnlyDictionary<Guid, int> GetStudentCounts();
}
