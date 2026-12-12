using System.Windows;
using System.Windows.Controls;
using StudentRecords.Client;
using StudentRecords.Contracts;

namespace student_records_and_grades_system;

/// <summary>Раздел «Студенты»: поиск и отбор, добавление, изменение и удаление, краткая успеваемость.</summary>
public partial class StudentsView : UserControl, ISection
{
    private const int SearchDelayMilliseconds = 350;

    private readonly LatestRequest listRequest = new();
    private readonly LatestRequest detailsRequest = new();
    private readonly LatestRequest searchDelay = new();
    private Session session = null!;
    private bool updating;

    public StudentsView()
    {
        InitializeComponent();
        ShowNoSelection();
    }

    public void Attach(Session session) => this.session = session;

    public Task ReloadAsync() => session.RunAsync(async () =>
    {
        await LoadGroupsAsync();
        await LoadStudentsAsync(session.SelectedStudentId);
    });

    private StudentDto? Selected => StudentsList.SelectedItem as StudentDto;

    private async Task LoadGroupsAsync()
    {
        var groups = await session.Api.GetGroupsAsync();
        var filter = (GroupFilter.SelectedItem as FilterOption)?.Id;
        var formGroup = (StudentGroupInput.SelectedItem as GroupDto)?.Id;
        var options = new List<FilterOption> { new(null, "Все группы") };
        options.AddRange(groups.Select(group => new FilterOption(group.Id, group.Name)));

        updating = true;
        try
        {
            GroupFilter.ItemsSource = options;
            GroupFilter.SelectedItem = options.FirstOrDefault(option => option.Id == filter) ?? options[0];
            StudentGroupInput.ItemsSource = groups;
            StudentGroupInput.SelectedItem = groups.FirstOrDefault(group => group.Id == formGroup);
        }
        finally
        {
            updating = false;
        }
    }

    /// <summary>Загружает список по текущим условиям отбора и выбирает в нём указанного студента.</summary>
    private async Task LoadStudentsAsync(Guid? select)
    {
        var token = listRequest.Begin();
        var groupId = (GroupFilter.SelectedItem as FilterOption)?.Id;
        var search = SearchInput.Text.Trim();
        ListStateText.Text = StudentsList.Items.Count == 0 ? "Загрузка…" : string.Empty;

        var students = await session.Api.GetStudentsAsync(groupId, search, token);
        if (!listRequest.IsCurrent(token))
            return;

        updating = true;
        try
        {
            StudentsList.ItemsSource = students;
            StudentsList.SelectedItem = students.FirstOrDefault(student => student.Id == select);
        }
        finally
        {
            updating = false;
        }

        if (students.Count > 0)
            ListStateText.Text = string.Empty;
        else if (groupId is null && search.Length == 0)
            ListStateText.Text = "Список пуст. Добавьте первого студента в карточке справа.";
        else
            ListStateText.Text = "Студенты не найдены. Измените условия поиска.";
        session.SetStatus($"Студентов в списке: {students.Count}");

        await ShowSelectedAsync();
    }

    /// <summary>Показывает карточку и успеваемость выбранного студента. Ответ устаревшего запроса отбрасывается.</summary>
    private async Task ShowSelectedAsync()
    {
        var token = detailsRequest.Begin();
        var student = Selected;
        session.SelectedStudentId = student?.Id;
        if (student is null)
        {
            ShowNoSelection();
            return;
        }

        updating = true;
        try
        {
            FormTitle.Text = $"Студент № {student.RecordNumber}";
            StudentNameInput.Text = student.FullName;
            StudentGroupInput.SelectedItem = StudentGroupInput.Items.OfType<GroupDto>().FirstOrDefault(group => group.Id == student.GroupId);
        }
        finally
        {
            updating = false;
        }
        SelectedNameText.Text = student.FullName;
        SelectedGroupText.Text = $"Группа {student.Group} · № {student.RecordNumber}";
        GradesCountText.Text = string.Empty;
        AverageText.Text = "–";
        AverageBar.Value = 0;
        SubjectAveragesGrid.ItemsSource = null;
        SummaryStateText.Text = "Загрузка…";
        UpdateButtons();

        var performance = await session.Api.GetStudentPerformanceAsync(student.Id, token);
        if (!detailsRequest.IsCurrent(token))
            return;

        var distribution = performance.Distribution;
        GradesCountText.Text = performance.GradesCount == 0
            ? "Учитываемых оценок нет"
            : $"Учитываемых оценок: {performance.GradesCount} (5: {distribution.Five}, 4: {distribution.Four}, 3: {distribution.Three}, 2: {distribution.Two})";
        AverageText.Text = Session.FormatAverage(performance.Average);
        AverageBar.Value = performance.Average ?? 0;
        SubjectAveragesGrid.ItemsSource = performance.Subjects
            .Select(item => new SubjectAverageRow(item.Subject, Session.FormatAverage(item.Average), item.GradesCount))
            .ToList();
        SummaryStateText.Text = performance.Subjects.Count == 0 ? "У студента пока нет оценок." : string.Empty;
    }

    private void ShowNoSelection()
    {
        updating = true;
        try
        {
            FormTitle.Text = "Новый студент";
            StudentNameInput.Text = string.Empty;
        }
        finally
        {
            updating = false;
        }
        SelectedNameText.Text = "Студент не выбран";
        SelectedGroupText.Text = "Выберите студента в списке слева";
        GradesCountText.Text = string.Empty;
        AverageText.Text = "–";
        AverageBar.Value = 0;
        SubjectAveragesGrid.ItemsSource = null;
        SummaryStateText.Text = string.Empty;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var selected = Selected is not null;
        AddStudentButton.IsEnabled = !selected;
        SaveStudentButton.IsEnabled = selected;
        DeleteStudentButton.IsEnabled = selected;
        NewStudentButton.IsEnabled = selected;
        OpenGradesButton.IsEnabled = selected;
    }

    private async void SearchInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (updating || session is null)
            return;

        // Запрос отправляется после паузы во вводе, а не на каждую букву.
        var token = searchDelay.Begin();
        try
        {
            await Task.Delay(SearchDelayMilliseconds, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        await session.RunAsync(() => LoadStudentsAsync(Selected?.Id));
    }

    private async void GroupFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating || session is null)
            return;
        await session.RunAsync(() => LoadStudentsAsync(Selected?.Id));
    }

    private async void StudentsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating || session is null)
            return;
        await session.RunAsync(ShowSelectedAsync);
    }

    private async void AddStudent_Click(object sender, RoutedEventArgs e)
    {
        if (StudentGroupInput.SelectedItem is not GroupDto group)
        {
            Session.ShowWarning("Выберите учебную группу. Если список пуст, сначала добавьте группу в разделе «Группы».");
            return;
        }

        var name = StudentNameInput.Text;
        await session.RunAsync(async () =>
        {
            var created = await session.Api.CreateStudentAsync(name, group.Id);
            MakeVisibleInList(created);
            await LoadStudentsAsync(created.Id);
            if (StudentsList.SelectedItem is not null)
                StudentsList.ScrollIntoView(StudentsList.SelectedItem);
            session.SetStatus($"Добавлен студент: {created.DisplayName}");
        }, blockUi: true);
    }

    private async void SaveStudent_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not StudentDto student)
            return;
        if (StudentGroupInput.SelectedItem is not GroupDto group)
        {
            Session.ShowWarning("Выберите учебную группу.");
            return;
        }

        var name = StudentNameInput.Text;
        await session.RunAsync(async () =>
        {
            var updated = await session.Api.UpdateStudentAsync(student.Id, name, group.Id);
            MakeVisibleInList(updated);
            await LoadStudentsAsync(updated.Id);
            session.SetStatus($"Изменения сохранены: {updated.DisplayName}");
        }, blockUi: true);
    }

    private async void DeleteStudent_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not StudentDto student)
            return;
        if (!Session.Confirm($"Удалить студента «{student.DisplayName}»?"))
            return;

        await session.RunAsync(async () =>
        {
            try
            {
                await session.Api.DeleteStudentAsync(student.Id);
            }
            catch (ApiException error) when (error.Code == "student_has_grades")
            {
                if (!Session.Confirm($"{error.Message}\n\nУдалить студента вместе с оценками?"))
                    return;
                await session.Api.DeleteStudentAsync(student.Id, withGrades: true);
            }

            await LoadStudentsAsync(null);
            session.SetStatus($"Студент удалён: {student.DisplayName}");
        }, blockUi: true);
    }

    private async void NewStudent_Click(object sender, RoutedEventArgs e)
    {
        updating = true;
        try
        {
            StudentsList.SelectedItem = null;
        }
        finally
        {
            updating = false;
        }
        await session.RunAsync(ShowSelectedAsync);
        StudentNameInput.Focus();
    }

    private void OpenGrades_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is StudentDto student)
            session.RequestGrades(student.Id);
    }

    /// <summary>Снимает условия отбора, которые скрыли бы только что сохранённого студента.</summary>
    private void MakeVisibleInList(StudentDto student)
    {
        updating = true;
        try
        {
            if (GroupFilter.SelectedItem is FilterOption { Id: Guid groupId } && groupId != student.GroupId)
                GroupFilter.SelectedIndex = 0;
            var search = SearchInput.Text.Trim();
            if (search.Length > 0 && !student.FullName.Contains(search, StringComparison.CurrentCultureIgnoreCase))
                SearchInput.Text = string.Empty;
        }
        finally
        {
            updating = false;
        }
    }

    public sealed record SubjectAverageRow(string Subject, string Average, int Count);
}
