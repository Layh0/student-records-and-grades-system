using StudentRecords.Core;

namespace StudentRecords.Tests;

internal sealed class InMemoryStudentStore : IStudentStore
{
    private readonly List<Student> students = [];

    public void Save(Student student) => students.Add(student);

    public Student? Find(Guid studentId) => students.Find(student => student.Id == studentId);

    public IReadOnlyList<Student> GetAll() => students.ToArray();
}

internal sealed class InMemoryGradeStore : IGradeStore
{
    private readonly List<Grade> grades = [];

    public void Save(Grade grade) => grades.Add(grade);

    public IReadOnlyList<Grade> GetByStudent(Guid studentId) =>
        grades.Where(grade => grade.StudentId == studentId).ToArray();
}
