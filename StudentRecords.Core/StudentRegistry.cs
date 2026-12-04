namespace StudentRecords.Core;

public sealed class StudentRegistry(IStudentStore store) : IStudentLookup
{
    public Student Add(string fullName, string group)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            throw new ArgumentException("Укажите имя студента.", nameof(fullName));
        if (string.IsNullOrWhiteSpace(group))
            throw new ArgumentException("Укажите группу.", nameof(group));

        var student = new Student(Guid.NewGuid(), fullName.Trim(), group.Trim());
        store.Save(student);
        return student;
    }

    public Student? Find(Guid studentId) => store.Find(studentId);

    public IReadOnlyList<Student> GetStudents() => store.GetAll();
}
