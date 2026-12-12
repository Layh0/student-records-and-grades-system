namespace StudentRecords.Core;

/// <summary>Справочник дисциплин: добавление, переименование и удаление с контролем связанных оценок.</summary>
public sealed class SubjectDirectory(ISubjectStore store)
{
    public Subject Add(string? name)
    {
        var clean = ValidateName(name);
        if (store.FindByName(clean) is not null)
            throw Duplicate(clean);

        var subject = new Subject(Guid.NewGuid(), clean);
        store.Insert(subject);
        return subject;
    }

    public Subject Rename(Guid subjectId, string? name)
    {
        var clean = ValidateName(name);
        var existing = Get(subjectId);
        var sameName = store.FindByName(clean);
        if (sameName is not null && sameName.Id != subjectId)
            throw Duplicate(clean);

        var renamed = existing with { Name = clean };
        if (!store.Update(renamed))
            throw NotFound();
        return renamed;
    }

    public void Delete(Guid subjectId)
    {
        Get(subjectId);
        var grades = store.CountGrades(subjectId);
        if (grades > 0)
            throw new ConflictException(
                $"Нельзя удалить дисциплину: по ней выставлены оценки ({grades}). Сначала удалите или перенесите эти оценки.",
                ErrorCodes.InUse);
        if (!store.Delete(subjectId))
            throw NotFound();
    }

    public Subject Get(Guid subjectId) => store.Find(subjectId) ?? throw NotFound();

    public Subject? Find(Guid subjectId) => store.Find(subjectId);

    public IReadOnlyList<Subject> GetAll() => store.GetAll();

    public IReadOnlyDictionary<Guid, int> GetGradeCounts() => store.GetGradeCounts();

    private static string ValidateName(string? name) => Text.Required(
        name,
        Limits.SubjectNameMaxLength,
        "Укажите название дисциплины.",
        $"Название дисциплины не должно быть длиннее {Limits.SubjectNameMaxLength} символов.");

    private static ConflictException Duplicate(string name) =>
        new($"Дисциплина «{name}» уже есть в справочнике.", ErrorCodes.Duplicate);

    private static NotFoundException NotFound() => new("Дисциплина не найдена.");
}
