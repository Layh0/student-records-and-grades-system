using System.Windows.Controls;
using System.Windows.Data;
using StudentRecords.Client;
using StudentRecords.Contracts;

namespace student_records_and_grades_system;

/// <summary>
/// Раздел «Успеваемость»: сводные показатели, сводная таблица группы и список студентов
/// с неудовлетворительными оценками. Отбор по учебной группе и дисциплине.
/// </summary>
public partial class PerformanceView : UserControl, ISection
{
    private readonly LatestRequest reportRequest = new();
    private Session session = null!;
    private bool updating;

    public PerformanceView()
    {
        InitializeComponent();
        ShowTable(null);
        UnsatisfactoryStateText.Text = string.Empty;
    }

    public void Attach(Session session) => this.session = session;

    public Task ReloadAsync() => session.RunAsync(async () =>
    {
        var groups = await session.Api.GetGroupsAsync();
        var subjects = await session.Api.GetSubjectsAsync();
        var groupId = (PerformanceGroupFilter.SelectedItem as FilterOption)?.Id;
        var subjectId = (PerformanceSubjectFilter.SelectedItem as FilterOption)?.Id;
        var groupOptions = new List<FilterOption> { new(null, "Все группы") };
        groupOptions.AddRange(groups.Select(group => new FilterOption(group.Id, group.Name)));
        var subjectOptions = new List<FilterOption> { new(null, "Все дисциплины") };
        subjectOptions.AddRange(subjects.Select(subject => new FilterOption(subject.Id, subject.Name)));

        updating = true;
        try
        {
            PerformanceGroupFilter.ItemsSource = groupOptions;
            PerformanceGroupFilter.SelectedItem = groupOptions.FirstOrDefault(option => option.Id == groupId) ?? groupOptions[0];
            PerformanceSubjectFilter.ItemsSource = subjectOptions;
            PerformanceSubjectFilter.SelectedItem = subjectOptions.FirstOrDefault(option => option.Id == subjectId) ?? subjectOptions[0];
        }
        finally
        {
            updating = false;
        }

        await LoadReportAsync();
    });

    private async Task LoadReportAsync()
    {
        var token = reportRequest.Begin();
        var groupId = (PerformanceGroupFilter.SelectedItem as FilterOption)?.Id;
        var subjectId = (PerformanceSubjectFilter.SelectedItem as FilterOption)?.Id;

        var summary = await session.Api.GetSummaryAsync(groupId, subjectId, token);
        var unsatisfactory = await session.Api.GetUnsatisfactoryAsync(groupId, subjectId, token);
        var table = groupId is Guid id ? await session.Api.GetGroupPerformanceAsync(id, subjectId, token) : null;
        if (!reportRequest.IsCurrent(token))
            return;

        var distribution = summary.Distribution;
        SummaryAverageText.Text = Session.FormatAverage(summary.Average);
        SummaryStudentsText.Text = summary.StudentsCount.ToString();
        SummaryGradesText.Text = summary.GradesCount.ToString();
        SummaryDistributionText.Text = $"{distribution.Five} / {distribution.Four} / {distribution.Three} / {distribution.Two}";

        ShowTable(table);

        UnsatisfactoryGrid.ItemsSource = unsatisfactory
            .Select(item => new UnsatisfactoryRow(
                item.Student.RecordNumber,
                item.Student.FullName,
                item.Student.Group,
                item.Subject,
                item.Count,
                item.LastDate.ToLocalTime().ToString("dd.MM.yyyy")))
            .ToList();
        UnsatisfactoryStateText.Text = unsatisfactory.Count == 0 ? "Неудовлетворительных оценок нет." : string.Empty;
        session.SetStatus(summary.GradesCount == 0
            ? "По выбранным условиям оценок нет: средний балл не рассчитывается"
            : $"Учтено оценок: {summary.GradesCount}, студентов с оценками: {summary.GradedStudentsCount} из {summary.StudentsCount}");
    }

    /// <summary>Строит сводную таблицу: столбец на каждую дисциплину, последняя строка - средние по группе.</summary>
    private void ShowTable(GroupPerformanceDto? table)
    {
        GroupTable.ItemsSource = null;
        GroupTable.Columns.Clear();
        if (table is null)
        {
            GroupTableTitle.Text = "Сводная таблица группы";
            GroupTableStateText.Text = "Выберите учебную группу, чтобы увидеть сводную таблицу успеваемости.";
            return;
        }

        GroupTableTitle.Text = $"Сводная таблица группы {table.Group.Name}";
        if (table.Students.Count == 0)
        {
            GroupTableStateText.Text = "В группе нет студентов.";
            return;
        }

        var headers = new List<string> { "№", "Студент" };
        headers.AddRange(table.Subjects.Select(subject => subject.Subject));
        headers.Add("Средний балл");
        headers.Add("Оценок");
        for (var index = 0; index < headers.Count; index++)
        {
            GroupTable.Columns.Add(new DataGridTextColumn
            {
                // Подчёркивание в заголовке WPF считает клавишей доступа, поэтому оно удваивается.
                Header = headers[index].Replace("_", "__"),
                Binding = new Binding($"[{index}]"),
                Width = index switch
                {
                    0 => new DataGridLength(60),
                    1 => new DataGridLength(2, DataGridLengthUnitType.Star),
                    _ => new DataGridLength(1, DataGridLengthUnitType.Star),
                },
                MinWidth = index == 1 ? 180 : 60,
            });
        }

        var rows = table.Students.Select(row =>
        {
            var cells = new List<string> { row.Student.RecordNumber.ToString(), row.Student.FullName };
            cells.AddRange(row.Subjects.Select(subject => Session.FormatAverage(subject.Average)));
            cells.Add(Session.FormatAverage(row.Average));
            cells.Add(row.GradesCount.ToString());
            return cells.ToArray();
        }).ToList();

        var footer = new List<string> { string.Empty, "Средний балл по группе" };
        footer.AddRange(table.Subjects.Select(subject => Session.FormatAverage(subject.Average)));
        footer.Add(Session.FormatAverage(table.Average));
        footer.Add(table.GradesCount.ToString());
        rows.Add(footer.ToArray());

        GroupTable.ItemsSource = rows;
        GroupTableStateText.Text = string.Empty;
    }

    private async void Filter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating || session is null)
            return;
        await session.RunAsync(LoadReportAsync);
    }

    /// <summary>Строка списка неудовлетворительных оценок.</summary>
    public sealed record UnsatisfactoryRow(long Number, string FullName, string Group, string Subject, int Count, string LastDate);
}
