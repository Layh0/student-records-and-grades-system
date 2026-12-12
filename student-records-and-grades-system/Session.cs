using System.Windows;
using StudentRecords.Client;

namespace student_records_and_grades_system;

/// <summary>Раздел главного окна, который умеет заново загрузить свои данные с сервера.</summary>
internal interface ISection
{
    Task ReloadAsync();
}

/// <summary>Вариант отбора в выпадающем списке. Пустой идентификатор означает «без отбора».</summary>
public sealed record FilterOption(Guid? Id, string Name);

/// <summary>
/// Общее состояние клиента: доступ к API, выбранный студент, занятость и связь с сервером.
/// Все обращения разделов к серверу проходят через <see cref="RunAsync"/>, поэтому ошибки
/// обрабатываются одинаково, а повторный запуск операции до её завершения невозможен.
/// </summary>
public sealed class Session(ApiClient api)
{
    private int running;
    private int blocking;

    public ApiClient Api { get; } = api;

    /// <summary>Студент, выбранный в разделе «Студенты» или «Оценки».</summary>
    public Guid? SelectedStudentId { get; set; }

    public bool IsBusy => running > 0;

    /// <summary>Истина, пока выполняется изменение данных: разделы в это время недоступны.</summary>
    public bool IsBlocked => blocking > 0;

    public bool IsOffline { get; private set; }

    public event Action? StateChanged;

    public event Action<string>? StatusChanged;

    public event Action<string>? ConnectionLost;

    public event Action? ConnectionRestored;

    public event Action<Guid>? GradesRequested;

    /// <summary>
    /// Выполняет обращение к серверу. Возвращает <c>false</c>, если операция не удалась или была
    /// отменена более новым запросом. Ошибки связи показываются в окне, остальные - в сообщении.
    /// </summary>
    public async Task<bool> RunAsync(Func<Task> action, bool blockUi = false)
    {
        if (blockUi && IsBlocked)
            return false;

        running++;
        if (blockUi)
            blocking++;
        StateChanged?.Invoke();
        try
        {
            await action();
            if (IsOffline)
            {
                IsOffline = false;
                ConnectionRestored?.Invoke();
            }
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (ApiException error) when (error.IsConnectionProblem)
        {
            IsOffline = true;
            ConnectionLost?.Invoke(error.Message);
            return false;
        }
        catch (ApiException error)
        {
            ShowWarning(error.Message);
            return false;
        }
        finally
        {
            running--;
            if (blockUi)
                blocking--;
            StateChanged?.Invoke();
        }
    }

    public void SetStatus(string text) => StatusChanged?.Invoke(text);

    /// <summary>Просит главное окно открыть раздел оценок для студента.</summary>
    public void RequestGrades(Guid studentId)
    {
        SelectedStudentId = studentId;
        GradesRequested?.Invoke(studentId);
    }

    public static void ShowWarning(string message) =>
        MessageBox.Show(message, "Учёт студентов и оценок", MessageBoxButton.OK, MessageBoxImage.Warning);

    public static bool Confirm(string question) =>
        MessageBox.Show(question, "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    public static string FormatAverage(double? average) => average is double value ? value.ToString("F2") : "–";
}
