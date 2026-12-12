using System.Text.Json;
using StudentRecords.Contracts;
using Xunit;

namespace StudentRecords.Tests;

[Trait("Category", "Unit")]
public class ContractTests
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    [Fact]
    public void StudentDto_SerializesWithoutComputedLabel()
    {
        var dto = new StudentDto(Guid.NewGuid(), "Иван Петров", Guid.NewGuid(), "ИС-21", 3);

        var json = JsonSerializer.Serialize(dto, Options);
        var restored = JsonSerializer.Deserialize<StudentDto>(json, Options);

        Assert.DoesNotContain("displayName", json);
        Assert.Contains("\"recordNumber\":3", json);
        Assert.Equal(dto, restored);
    }

    [Fact]
    public void GradeDto_CarriesIdentifierAndState()
    {
        var dto = new GradeDto(15, Guid.NewGuid(), Guid.NewGuid(), "Физика", 4, true, true, DateTimeOffset.UnixEpoch);

        var json = JsonSerializer.Serialize(dto, Options);

        Assert.Contains("\"id\":15", json);
        Assert.Contains("\"isRetake\":true", json);
        Assert.Contains("\"isCounted\":true", json);
        Assert.Equal(dto, JsonSerializer.Deserialize<GradeDto>(json, Options));
    }

    [Fact]
    public void SaveGradeRequest_RetakeFlagIsOptional()
    {
        var subject = Guid.NewGuid();

        var request = JsonSerializer.Deserialize<SaveGradeRequest>($$"""{"subjectId":"{{subject}}","value":4}""", Options);

        Assert.Equal(new SaveGradeRequest(subject, 4, false), request);
    }

    [Fact]
    public void FieldLimits_MatchCoreLimits()
    {
        Assert.Equal(StudentRecords.Core.Limits.FullNameMaxLength, FieldLimits.FullName);
        Assert.Equal(StudentRecords.Core.Limits.GroupNameMaxLength, FieldLimits.GroupName);
        Assert.Equal(StudentRecords.Core.Limits.SubjectNameMaxLength, FieldLimits.SubjectName);
    }

    [Fact]
    public void ErrorDto_HasCodeAndMessage()
    {
        var json = JsonSerializer.Serialize(new ErrorDto("validation_error", "Укажите ФИО студента."), Options);

        Assert.Equal(
            new ErrorDto("validation_error", "Укажите ФИО студента."),
            JsonSerializer.Deserialize<ErrorDto>(json, Options));
        Assert.StartsWith("{\"code\":\"validation_error\",\"message\":", json);
    }
}
