namespace StudentRecords.Core;

public interface IGradeStore
{
    /// <summary>Сохраняет оценку и возвращает запись с присвоенным идентификатором.</summary>
    Grade Insert(Guid studentId, Guid subjectId, int value, bool isRetake, DateTimeOffset createdAt);

    /// <summary>Возвращает обновлённую запись или <c>null</c>, если оценки нет.</summary>
    Grade? Update(long gradeId, Guid subjectId, int value, bool isRetake);

    bool Delete(long gradeId);

    Grade? Find(long gradeId);

    /// <summary>Оценки студента в порядке выставления.</summary>
    IReadOnlyList<Grade> GetByStudent(Guid studentId);

    /// <summary>Оценки с необязательным отбором по группе студента и дисциплине, в порядке выставления.</summary>
    IReadOnlyList<Grade> Query(Guid? groupId = null, Guid? subjectId = null);

    int CountByStudent(Guid studentId);
}
