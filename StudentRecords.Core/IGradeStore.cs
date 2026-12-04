namespace StudentRecords.Core;

public interface IGradeStore
{
    void Save(Grade grade);

    IReadOnlyList<Grade> GetByStudent(Guid studentId);
}
