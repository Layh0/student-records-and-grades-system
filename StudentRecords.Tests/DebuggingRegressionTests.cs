using System.Xml.Linq;
using StudentRecords.Contracts;
using StudentRecords.Core;
using Xunit;

namespace StudentRecords.Tests;

/// <summary>Регрессионные тесты дефектов, найденных на этапе отладки и при проверке замечаний.</summary>
[Trait("Category", "Unit")]
public class DebuggingRegressionTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void QueryingUnknownStudent_DoesNotPretendToHaveNoGrades()
    {
        var app = new Workspace();

        Assert.Throws<NotFoundException>(() => app.Grades.GetGrades(Guid.NewGuid()));
        Assert.Throws<NotFoundException>(() => app.Grades.GetAverage(Guid.NewGuid()));
    }

    [Fact]
    public void StudentDto_LabelsDifferForSameNameAndGroup()
    {
        var group = Guid.NewGuid();
        var first = new StudentDto(Guid.NewGuid(), "Иван Петров", group, "ИС-21", 7);
        var second = new StudentDto(Guid.NewGuid(), "Иван Петров", group, "ИС-21", 8);

        Assert.NotEqual(first.DisplayName, second.DisplayName);
        Assert.Contains("Иван Петров", first.DisplayName);
        Assert.Contains("ИС-21", first.DisplayName);
    }

    [Fact]
    public void StudentDto_LabelMatchesDomainModel()
    {
        var student = new Student(Guid.NewGuid(), "Иван Петров", Guid.NewGuid(), "ИС-21", 42, DateTimeOffset.UnixEpoch);
        var dto = new StudentDto(student.Id, student.FullName, student.GroupId, student.Group, student.RecordNumber);

        Assert.Equal(student.DisplayName, dto.DisplayName);
    }

    [Theory]
    [InlineData("StudentsView.xaml", "ListBox", "StudentsList")]
    [InlineData("GradesView.xaml", "ComboBox", "GradeStudentInput")]
    public void StudentLists_AreBoundToDistinguishingLabel(string file, string control, string name)
    {
        var group = Guid.NewGuid();
        var first = new StudentDto(Guid.NewGuid(), "Иван Петров", group, "ИС-21", 1);
        var second = new StudentDto(Guid.NewGuid(), "Иван Петров", group, "ИС-21", 2);

        var element = FindControl(file, control, name);
        var propertyName = (string?)element.Attribute("DisplayMemberPath");
        var property = typeof(StudentDto).GetProperty(propertyName ?? string.Empty);

        Assert.NotNull(property);
        Assert.NotEqual(property.GetValue(first), property.GetValue(second));
    }

    [Fact]
    public void GradeInput_HasNoDefaultValue()
    {
        var input = FindControl("GradesView.xaml", "ComboBox", "GradeInput");

        Assert.Null(input.Attribute("SelectedIndex"));
        Assert.Null(input.Attribute("SelectedValue"));
        Assert.Null(input.Attribute("SelectedItem"));
    }

    private static XElement FindControl(string file, string control, string name)
    {
        var markup = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Xaml", file));
        return markup.Descendants(Wpf + control).Single(element => (string?)element.Attribute(Xaml + "Name") == name);
    }
}
