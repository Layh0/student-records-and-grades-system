namespace StudentRecords.Core;

public interface IStudentStore
{
    /// <summary>Сохраняет студента и возвращает запись с присвоенным номером.</summary>
    Student Insert(Guid id, string fullName, Guid groupId, DateTimeOffset createdAt);

    /// <summary>Возвращает обновлённую запись или <c>null</c>, если студента нет.</summary>
    Student? Update(Guid studentId, string fullName, Guid groupId);

    bool Delete(Guid studentId);

    Student? Find(Guid studentId);

    /// <summary>Последний добавленный студент с теми же ФИО и группой.</summary>
    Student? FindLatestTwin(string fullName, Guid groupId);

    /// <summary>Список студентов с необязательным отбором по группе и подстроке ФИО.</summary>
    IReadOnlyList<Student> GetAll(Guid? groupId = null, string? search = null);
}
