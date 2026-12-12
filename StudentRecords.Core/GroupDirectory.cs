namespace StudentRecords.Core;

/// <summary>Справочник учебных групп: добавление, переименование и удаление с контролем связанных студентов.</summary>
public sealed class GroupDirectory(IGroupStore store)
{
    public StudyGroup Add(string? name)
    {
        var clean = ValidateName(name);
        if (store.FindByName(clean) is not null)
            throw Duplicate(clean);

        var group = new StudyGroup(Guid.NewGuid(), clean);
        store.Insert(group);
        return group;
    }

    public StudyGroup Rename(Guid groupId, string? name)
    {
        var clean = ValidateName(name);
        var existing = Get(groupId);
        var sameName = store.FindByName(clean);
        if (sameName is not null && sameName.Id != groupId)
            throw Duplicate(clean);

        var renamed = existing with { Name = clean };
        if (!store.Update(renamed))
            throw NotFound();
        return renamed;
    }

    public void Delete(Guid groupId)
    {
        Get(groupId);
        var students = store.CountStudents(groupId);
        if (students > 0)
            throw new ConflictException(
                $"Нельзя удалить группу: в ней числятся студенты ({students}). Сначала переведите их в другую группу или удалите.",
                ErrorCodes.InUse);
        if (!store.Delete(groupId))
            throw NotFound();
    }

    public StudyGroup Get(Guid groupId) => store.Find(groupId) ?? throw NotFound();

    public StudyGroup? Find(Guid groupId) => store.Find(groupId);

    public IReadOnlyList<StudyGroup> GetAll() => store.GetAll();

    public IReadOnlyDictionary<Guid, int> GetStudentCounts() => store.GetStudentCounts();

    private static string ValidateName(string? name) => Text.Required(
        name,
        Limits.GroupNameMaxLength,
        "Укажите название учебной группы.",
        $"Название учебной группы не должно быть длиннее {Limits.GroupNameMaxLength} символов.");

    private static ConflictException Duplicate(string name) =>
        new($"Учебная группа «{name}» уже есть в справочнике.", ErrorCodes.Duplicate);

    private static NotFoundException NotFound() => new("Учебная группа не найдена.");
}
