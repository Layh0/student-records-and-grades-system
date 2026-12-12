using StudentRecords.Core;

namespace StudentRecords.Tests;

/// <summary>Управляемые часы. По умолчанию каждое обращение сдвигает время на минуту.</summary>
internal sealed class TestClock(bool autoAdvance = true) : TimeProvider
{
    private DateTimeOffset now = new(2026, 9, 1, 9, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow()
    {
        var value = now;
        if (autoAdvance)
            now += TimeSpan.FromMinutes(1);
        return value;
    }

    public void Advance(TimeSpan by) => now += by;
}

/// <summary>Общие данные тестовых хранилищ в памяти.</summary>
internal sealed class InMemoryData
{
    public List<StudyGroup> Groups { get; } = [];

    public List<Subject> Subjects { get; } = [];

    public List<Student> Students { get; } = [];

    public List<Grade> Grades { get; } = [];

    public long NextRecordNumber { get; set; } = 1;

    public long NextGradeId { get; set; } = 1;
}

internal sealed class InMemoryGroupStore(InMemoryData data) : IGroupStore
{
    public void Insert(StudyGroup group) => data.Groups.Add(group);

    public bool Update(StudyGroup group)
    {
        var index = data.Groups.FindIndex(item => item.Id == group.Id);
        if (index < 0)
            return false;
        data.Groups[index] = group;
        return true;
    }

    public bool Delete(Guid groupId) => data.Groups.RemoveAll(item => item.Id == groupId) > 0;

    public StudyGroup? Find(Guid groupId) => data.Groups.Find(item => item.Id == groupId);

    public StudyGroup? FindByName(string name) =>
        data.Groups.Find(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<StudyGroup> GetAll() =>
        data.Groups.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    public int CountStudents(Guid groupId) => data.Students.Count(student => student.GroupId == groupId);

    public IReadOnlyDictionary<Guid, int> GetStudentCounts() =>
        data.Students.GroupBy(student => student.GroupId).ToDictionary(series => series.Key, series => series.Count());
}

internal sealed class InMemorySubjectStore(InMemoryData data) : ISubjectStore
{
    public void Insert(Subject subject) => data.Subjects.Add(subject);

    public bool Update(Subject subject)
    {
        var index = data.Subjects.FindIndex(item => item.Id == subject.Id);
        if (index < 0)
            return false;
        data.Subjects[index] = subject;
        return true;
    }

    public bool Delete(Guid subjectId) => data.Subjects.RemoveAll(item => item.Id == subjectId) > 0;

    public Subject? Find(Guid subjectId) => data.Subjects.Find(item => item.Id == subjectId);

    public Subject? FindByName(string name) =>
        data.Subjects.Find(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<Subject> GetAll() =>
        data.Subjects.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    public int CountGrades(Guid subjectId) => data.Grades.Count(grade => grade.SubjectId == subjectId);

    public IReadOnlyDictionary<Guid, int> GetGradeCounts() =>
        data.Grades.GroupBy(grade => grade.SubjectId).ToDictionary(series => series.Key, series => series.Count());
}

internal sealed class InMemoryStudentStore(InMemoryData data) : IStudentStore
{
    public Student Insert(Guid id, string fullName, Guid groupId, DateTimeOffset createdAt)
    {
        var student = new Student(id, fullName, groupId, string.Empty, data.NextRecordNumber++, createdAt);
        data.Students.Add(student);
        return WithGroupName(student);
    }

    public Student? Update(Guid studentId, string fullName, Guid groupId)
    {
        var index = data.Students.FindIndex(item => item.Id == studentId);
        if (index < 0)
            return null;
        data.Students[index] = data.Students[index] with { FullName = fullName, GroupId = groupId };
        return WithGroupName(data.Students[index]);
    }

    public bool Delete(Guid studentId)
    {
        data.Grades.RemoveAll(grade => grade.StudentId == studentId);
        return data.Students.RemoveAll(item => item.Id == studentId) > 0;
    }

    public Student? Find(Guid studentId)
    {
        var student = data.Students.Find(item => item.Id == studentId);
        return student is null ? null : WithGroupName(student);
    }

    public Student? FindLatestTwin(string fullName, Guid groupId)
    {
        var twin = data.Students
            .Where(item => item.GroupId == groupId && string.Equals(item.FullName, fullName, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.RecordNumber)
            .FirstOrDefault();
        return twin is null ? null : WithGroupName(twin);
    }

    public IReadOnlyList<Student> GetAll(Guid? groupId = null, string? search = null) =>
        data.Students
            .Where(item => groupId is null || item.GroupId == groupId)
            .Where(item => string.IsNullOrWhiteSpace(search) || item.FullName.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Select(WithGroupName)
            .OrderBy(item => item.FullName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Group, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.RecordNumber)
            .ToArray();

    private Student WithGroupName(Student student) =>
        student with { Group = data.Groups.Find(item => item.Id == student.GroupId)?.Name ?? string.Empty };
}

internal sealed class InMemoryGradeStore(InMemoryData data) : IGradeStore
{
    public Grade Insert(Guid studentId, Guid subjectId, int value, bool isRetake, DateTimeOffset createdAt)
    {
        var grade = new Grade(data.NextGradeId++, studentId, subjectId, string.Empty, value, isRetake, createdAt);
        data.Grades.Add(grade);
        return WithSubjectName(grade);
    }

    public Grade? Update(long gradeId, Guid subjectId, int value, bool isRetake)
    {
        var index = data.Grades.FindIndex(item => item.Id == gradeId);
        if (index < 0)
            return null;
        data.Grades[index] = data.Grades[index] with { SubjectId = subjectId, Value = value, IsRetake = isRetake };
        return WithSubjectName(data.Grades[index]);
    }

    public bool Delete(long gradeId) => data.Grades.RemoveAll(item => item.Id == gradeId) > 0;

    public Grade? Find(long gradeId)
    {
        var grade = data.Grades.Find(item => item.Id == gradeId);
        return grade is null ? null : WithSubjectName(grade);
    }

    public IReadOnlyList<Grade> GetByStudent(Guid studentId) =>
        Ordered(data.Grades.Where(item => item.StudentId == studentId));

    public IReadOnlyList<Grade> Query(Guid? groupId = null, Guid? subjectId = null)
    {
        var students = data.Students
            .Where(student => groupId is null || student.GroupId == groupId)
            .Select(student => student.Id)
            .ToHashSet();
        return Ordered(data.Grades
            .Where(item => students.Contains(item.StudentId))
            .Where(item => subjectId is null || item.SubjectId == subjectId));
    }

    public int CountByStudent(Guid studentId) => data.Grades.Count(item => item.StudentId == studentId);

    private Grade[] Ordered(IEnumerable<Grade> grades) =>
        grades.OrderBy(item => item.CreatedAt).ThenBy(item => item.Id).Select(WithSubjectName).ToArray();

    private Grade WithSubjectName(Grade grade) =>
        grade with { Subject = data.Subjects.Find(item => item.Id == grade.SubjectId)?.Name ?? string.Empty };
}

/// <summary>Ядро приложения, собранное на хранилищах в памяти.</summary>
internal sealed class Workspace
{
    public Workspace(bool autoAdvanceClock = true)
    {
        Clock = new TestClock(autoAdvanceClock);
        GroupStore = new InMemoryGroupStore(Data);
        SubjectStore = new InMemorySubjectStore(Data);
        StudentStore = new InMemoryStudentStore(Data);
        GradeStore = new InMemoryGradeStore(Data);
        Groups = new GroupDirectory(GroupStore);
        Subjects = new SubjectDirectory(SubjectStore);
        Students = new StudentRegistry(StudentStore, GroupStore, GradeStore, Clock);
        Grades = new GradeService(Students, SubjectStore, GradeStore, Clock);
        Performance = new PerformanceService(StudentStore, GroupStore, SubjectStore, GradeStore);
    }

    public InMemoryData Data { get; } = new();

    public TestClock Clock { get; }

    public InMemoryGroupStore GroupStore { get; }

    public InMemorySubjectStore SubjectStore { get; }

    public InMemoryStudentStore StudentStore { get; }

    public InMemoryGradeStore GradeStore { get; }

    public GroupDirectory Groups { get; }

    public SubjectDirectory Subjects { get; }

    public StudentRegistry Students { get; }

    public GradeService Grades { get; }

    public PerformanceService Performance { get; }
}
