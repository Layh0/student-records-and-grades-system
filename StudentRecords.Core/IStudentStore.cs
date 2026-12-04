namespace StudentRecords.Core;

public interface IStudentStore
{
    void Save(Student student);

    Student? Find(Guid studentId);

    IReadOnlyList<Student> GetAll();
}
