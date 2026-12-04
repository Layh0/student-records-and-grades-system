namespace StudentRecords.Contracts;

public sealed record StudentDto(Guid Id, string FullName, string Group)
{
    public string DisplayName => $"{FullName} · {Group}";
}

public sealed record CreateStudentRequest(string FullName, string Group);

public sealed record GradeDto(Guid StudentId, string Subject, int Value);

public sealed record AddGradeRequest(string Subject, int Value);

public sealed record AverageDto(Guid StudentId, double? Average);

public sealed record ErrorDto(string Message);
