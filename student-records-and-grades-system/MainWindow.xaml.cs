using System.Net.Http;
using System.Net.Http.Json;
using System.Windows;
using System.Windows.Controls;
using StudentRecords.Contracts;

namespace student_records_and_grades_system;

public partial class MainWindow : Window
{
    private readonly HttpClient http;

    public MainWindow()
    {
        InitializeComponent();
        var address = Environment.GetEnvironmentVariable("STUDENT_API_URL") ?? "http://localhost:5080/";
        http = new HttpClient { BaseAddress = new Uri(address) };
        Loaded += async (_, _) => await RunAsync(LoadStudentsAsync);
    }

    private async Task LoadStudentsAsync()
    {
        var students = await http.GetFromJsonAsync<List<StudentDto>>("api/students") ?? [];
        var selected = (StudentsList.SelectedItem as StudentDto)?.Id;
        StudentsList.ItemsSource = students;
        StudentsList.SelectedItem = students.FirstOrDefault(student => student.Id == selected);
        StatusText.Text = $"Студентов: {students.Count}";
    }

    private async Task RefreshSelectedAsync()
    {
        if (StudentsList.SelectedItem is not StudentDto student)
        {
            GradesGrid.ItemsSource = null;
            SelectedNameText.Text = "Студент не выбран";
            SelectedGroupText.Text = "Выберите студента слева";
            AverageText.Text = "–";
            AverageBar.Value = 0;
            return;
        }

        var grades = await http.GetFromJsonAsync<List<GradeDto>>($"api/students/{student.Id}/grades") ?? [];
        var average = await http.GetFromJsonAsync<AverageDto>($"api/students/{student.Id}/average");
        SelectedNameText.Text = student.FullName;
        SelectedGroupText.Text = $"Группа {student.Group}";
        GradesGrid.ItemsSource = grades;
        AverageText.Text = average?.Average is double value ? value.ToString("F2") : "–";
        AverageBar.Value = average?.Average ?? 0;
    }

    private async void AddStudent_Click(object sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            var response = await http.PostAsJsonAsync("api/students", new CreateStudentRequest(StudentNameInput.Text, GroupInput.Text));
            if (!await IsSuccessAsync(response))
                return;
            StudentNameInput.Clear();
            GroupInput.Clear();
            await LoadStudentsAsync();
            await RefreshSelectedAsync();
        });
    }

    private async void AddGrade_Click(object sender, RoutedEventArgs e)
    {
        if (StudentsList.SelectedItem is not StudentDto student)
        {
            MessageBox.Show("Сначала выберите студента.", "Проверка данных", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (GradeInput.SelectedItem is not ComboBoxItem item || !int.TryParse((string)item.Content, out int value))
        {
            MessageBox.Show("Выберите оценку от 2 до 5.", "Проверка данных", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        await RunAsync(async () =>
        {
            var response = await http.PostAsJsonAsync($"api/students/{student.Id}/grades", new AddGradeRequest(SubjectInput.Text, value));
            if (!await IsSuccessAsync(response))
                return;
            SubjectInput.Clear();
            await RefreshSelectedAsync();
        });
    }

    private async void StudentsList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        await RunAsync(RefreshSelectedAsync);

    private async Task<bool> IsSuccessAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
            return true;
        var error = await response.Content.ReadFromJsonAsync<ErrorDto>();
        MessageBox.Show(error?.Message ?? "Сервер отклонил запрос.", "Проверка данных", MessageBoxButton.OK, MessageBoxImage.Warning);
        return false;
    }

    private async Task RunAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (HttpRequestException)
        {
            StatusText.Text = "Нет связи с сервером учёта. Проверьте, что API запущен.";
        }
    }
}
