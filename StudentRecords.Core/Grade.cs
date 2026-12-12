namespace StudentRecords.Core;

/// <summary>Оценка студента по дисциплине. <see cref="IsRetake"/> отмечает пересдачу.</summary>
public sealed record Grade(long Id, Guid StudentId, Guid SubjectId, string Subject, int Value, bool IsRetake, DateTimeOffset CreatedAt);
