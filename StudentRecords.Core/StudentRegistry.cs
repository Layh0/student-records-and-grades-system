namespace StudentRecords.Core;

/// <summary>Реестр студентов: регистрация, изменение ФИО и группы, удаление с контролем оценок, поиск.</summary>
public sealed class StudentRegistry : IStudentLookup
{
    private readonly IStudentStore store;
    private readonly IGroupStore groups;
    private readonly IGradeStore grades;
    private readonly TimeProvider clock;

    public StudentRegistry(IStudentStore store, IGroupStore groups, IGradeStore grades, TimeProvider? clock = null)
    {
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        this.groups = groups ?? throw new ArgumentNullException(nameof(groups));
        this.grades = grades ?? throw new ArgumentNullException(nameof(grades));
        this.clock = clock ?? TimeProvider.System;
    }

    public Student Add(string? fullName, Guid groupId)
    {
        var name = ValidateName(fullName);
        RequireGroup(groupId);

        var now = clock.GetUtcNow();
        var twin = store.FindLatestTwin(name, groupId);
        if (twin is not null && (now - twin.CreatedAt).Duration() < Limits.DuplicateWindow)
            throw new ConflictException(
                "Студент с такими ФИО и группой только что был добавлен. Если это однофамилец, повторите добавление через несколько секунд.",
                ErrorCodes.Duplicate);

        return store.Insert(Guid.NewGuid(), name, groupId, now);
    }

    public Student Update(Guid studentId, string? fullName, Guid groupId)
    {
        var name = ValidateName(fullName);
        Get(studentId);
        RequireGroup(groupId);
        return store.Update(studentId, name, groupId) ?? throw NotFound();
    }

    /// <summary>
    /// Удаляет студента. Если у него есть оценки, удаление выполняется только при явном
    /// подтверждении <paramref name="withGrades"/>: оценки удаляются вместе со студентом.
    /// </summary>
    public void Delete(Guid studentId, bool withGrades = false)
    {
        Get(studentId);
        var count = grades.CountByStudent(studentId);
        if (count > 0 && !withGrades)
            throw new ConflictException(
                $"У студента есть оценки ({count}). При удалении студента они тоже будут удалены.",
                ErrorCodes.StudentHasGrades);
        if (!store.Delete(studentId))
            throw NotFound();
    }

    public Student Get(Guid studentId) => store.Find(studentId) ?? throw NotFound();

    public Student? Find(Guid studentId) => store.Find(studentId);

    public IReadOnlyList<Student> GetStudents(Guid? groupId = null, string? search = null)
    {
        if (groupId is Guid id && groups.Find(id) is null)
            throw new NotFoundException("Учебная группа не найдена.");

        var term = Text.Normalize(search);
        if (term.Length > Limits.FullNameMaxLength)
            throw new ValidationException($"Строка поиска не должна быть длиннее {Limits.FullNameMaxLength} символов.");

        return store.GetAll(groupId, term.Length == 0 ? null : term);
    }

    private StudyGroup RequireGroup(Guid groupId)
    {
        if (groupId == Guid.Empty)
            throw new ValidationException("Выберите учебную группу.");
        return groups.Find(groupId)
            ?? throw new ValidationException("Указанная учебная группа не найдена в справочнике.", ErrorCodes.UnknownReference);
    }

    private static string ValidateName(string? fullName) => Text.Required(
        fullName,
        Limits.FullNameMaxLength,
        "Укажите ФИО студента.",
        $"ФИО студента не должно быть длиннее {Limits.FullNameMaxLength} символов.");

    private static NotFoundException NotFound() => new("Студент не найден.");
}
