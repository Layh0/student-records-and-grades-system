using System.Windows;
using System.Windows.Controls;
using StudentRecords.Client;
using StudentRecords.Contracts;

namespace student_records_and_grades_system;

/// <summary>Раздел «Оценки»: выставление, изменение и удаление оценок выбранного студента.</summary>
public partial class GradesView : UserControl, ISection
{
    private readonly LatestRequest gradesRequest = new();
    private Session session = null!;
    private bool updating;

    public GradesView()
    {
        InitializeComponent();
        ShowNoStudent();
    }

    public void Attach(Session session) => this.session = session;

    public Task ReloadAsync() => session.RunAsync(async () =>
    {
        var subjects = await session.Api.GetSubjectsAsync();
        var students = await session.Api.GetStudentsAsync();
        var subjectId = (SubjectInput.SelectedItem as SubjectDto)?.Id;

        updating = true;
        try
        {
            SubjectInput.ItemsSource = subjects;
            SubjectInput.SelectedItem = subjects.FirstOrDefault(subject => subject.Id == subjectId);
            GradeStudentInput.ItemsSource = students;
            GradeStudentInput.SelectedItem = students.FirstOrDefault(student => student.Id == session.SelectedStudentId);
        }
        finally
        {
            updating = false;
        }

        await LoadGradesAsync((GradesGrid.SelectedItem as GradeRow)?.Id);
    });

    private StudentDto? Student => GradeStudentInput.SelectedItem as StudentDto;

    /// <summary>
    /// Загружает оценки выбранного студента. Если за время запроса выбран другой студент,
    /// ответ отбрасывается и на экран не попадает.
    /// </summary>
    private async Task LoadGradesAsync(long? selectGradeId)
    {
        var token = gradesRequest.Begin();
        var student = Student;
        if (student is null)
        {
            ShowNoStudent();
            return;
        }

        GradesStateText.Text = GradesGrid.Items.Count == 0 ? "Загрузка…" : string.Empty;
        var grades = await session.Api.GetGradesAsync(student.Id, token);
        var performance = await session.Api.GetStudentPerformanceAsync(student.Id, token);
        if (!gradesRequest.IsCurrent(token))
            return;

        var rows = grades.Select(grade => new GradeRow(grade)).ToList();
        updating = true;
        try
        {
            GradesGrid.ItemsSource = rows;
            GradesGrid.SelectedItem = rows.FirstOrDefault(row => row.Id == selectGradeId);
        }
        finally
        {
            updating = false;
        }

        AverageText.Text = Session.FormatAverage(performance.Average);
        AverageBar.Value = performance.Average ?? 0;
        GradesCountText.Text = $"Учитывается оценок: {performance.GradesCount} из {grades.Count}";
        GradesStateText.Text = rows.Count == 0 ? "У студента пока нет оценок. Выберите дисциплину и оценку, затем нажмите «Добавить оценку»." : string.Empty;
        session.SetStatus($"Оценок у студента: {grades.Count}");
        ShowSelectedGrade();
    }

    private void ShowNoStudent()
    {
        updating = true;
        try
        {
            GradesGrid.ItemsSource = null;
        }
        finally
        {
            updating = false;
        }
        AverageText.Text = "–";
        AverageBar.Value = 0;
        GradesCountText.Text = string.Empty;
        GradesStateText.Text = "Выберите студента, чтобы увидеть и выставить оценки.";
        UpdateButtons();
    }

    /// <summary>Переносит выбранную в таблице оценку в поля ввода для изменения.</summary>
    private void ShowSelectedGrade()
    {
        if (GradesGrid.SelectedItem is GradeRow row)
        {
            SubjectInput.SelectedItem = SubjectInput.Items.OfType<SubjectDto>().FirstOrDefault(subject => subject.Id == row.SubjectId);
            GradeInput.SelectedIndex = row.Value - 2;
            RetakeInput.IsChecked = row.IsRetake;
        }
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var hasStudent = Student is not null;
        var hasGrade = GradesGrid.SelectedItem is GradeRow;
        AddGradeButton.IsEnabled = hasStudent && !hasGrade;
        SaveGradeButton.IsEnabled = hasStudent && hasGrade;
        DeleteGradeButton.IsEnabled = hasStudent && hasGrade;
        ResetGradeButton.IsEnabled = hasGrade;
        SubjectInput.IsEnabled = hasStudent;
        GradeInput.IsEnabled = hasStudent;
        RetakeInput.IsEnabled = hasStudent;
    }

    private bool TryReadInput(out SubjectDto subject, out int value)
    {
        subject = null!;
        value = 0;
        if (SubjectInput.SelectedItem is not SubjectDto selected)
        {
            Session.ShowWarning("Выберите дисциплину. Если список пуст, сначала добавьте дисциплину в разделе «Дисциплины».");
            return false;
        }
        if (GradeInput.SelectedItem is not ComboBoxItem item || !int.TryParse(item.Content as string, out value))
        {
            Session.ShowWarning("Выберите оценку от 2 до 5.");
            return false;
        }
        subject = selected;
        return true;
    }

    private async void GradeStudentInput_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating || session is null)
            return;
        session.SelectedStudentId = Student?.Id;
        await session.RunAsync(() => LoadGradesAsync(null));
    }

    private void GradesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!updating)
            ShowSelectedGrade();
    }

    private async void AddGrade_Click(object sender, RoutedEventArgs e)
    {
        if (Student is not StudentDto student)
        {
            Session.ShowWarning("Сначала выберите студента.");
            return;
        }
        if (!TryReadInput(out var subject, out var value))
            return;

        var isRetake = RetakeInput.IsChecked == true;
        await session.RunAsync(async () =>
        {
            await session.Api.AddGradeAsync(student.Id, subject.Id, value, isRetake);
            GradeInput.SelectedIndex = -1;
            RetakeInput.IsChecked = false;
            await LoadGradesAsync(null);
            session.SetStatus($"Добавлена оценка {value} по дисциплине «{subject.Name}»");
        }, blockUi: true);
    }

    private async void SaveGrade_Click(object sender, RoutedEventArgs e)
    {
        if (GradesGrid.SelectedItem is not GradeRow row || !TryReadInput(out var subject, out var value))
            return;

        var isRetake = RetakeInput.IsChecked == true;
        await session.RunAsync(async () =>
        {
            await session.Api.UpdateGradeAsync(row.Id, subject.Id, value, isRetake);
            await LoadGradesAsync(row.Id);
            session.SetStatus("Оценка изменена");
        }, blockUi: true);
    }

    private async void DeleteGrade_Click(object sender, RoutedEventArgs e)
    {
        if (GradesGrid.SelectedItem is not GradeRow row)
            return;
        if (!Session.Confirm($"Удалить оценку {row.Value} по дисциплине «{row.Subject}» от {row.Date}?"))
            return;

        await session.RunAsync(async () =>
        {
            await session.Api.DeleteGradeAsync(row.Id);
            await LoadGradesAsync(null);
            session.SetStatus("Оценка удалена");
        }, blockUi: true);
    }

    private void ResetGrade_Click(object sender, RoutedEventArgs e)
    {
        GradesGrid.SelectedItem = null;
        GradeInput.SelectedIndex = -1;
        RetakeInput.IsChecked = false;
        UpdateButtons();
    }

    /// <summary>Строка таблицы оценок.</summary>
    public sealed class GradeRow(GradeDto grade)
    {
        public long Id => grade.Id;

        public Guid SubjectId => grade.SubjectId;

        public bool IsRetake => grade.IsRetake;

        public string Date => grade.CreatedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");

        public string Subject => grade.Subject;

        public int Value => grade.Value;

        public string Kind => grade.IsRetake ? "пересдача" : "оценка";

        public string State => grade.IsCounted ? "учитывается" : "заменена пересдачей";
    }
}
