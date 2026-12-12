namespace StudentRecords.Core;

public interface ISubjectStore
{
    void Insert(Subject subject);

    /// <summary>Возвращает <c>false</c>, если дисциплины с таким идентификатором нет.</summary>
    bool Update(Subject subject);

    bool Delete(Guid subjectId);

    Subject? Find(Guid subjectId);

    /// <summary>Поиск по названию без учёта регистра.</summary>
    Subject? FindByName(string name);

    IReadOnlyList<Subject> GetAll();

    int CountGrades(Guid subjectId);

    IReadOnlyDictionary<Guid, int> GetGradeCounts();
}
