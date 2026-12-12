using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using StudentRecords.Client;

namespace student_records_and_grades_system;

public partial class MainWindow : Window
{
    private readonly Session session;
    private readonly DispatcherTimer reconnectTimer;
    private bool reconnecting;

    public MainWindow()
    {
        InitializeComponent();

        session = new Session(CreateApiClient());
        StudentsSection.Attach(session);
        GradesSection.Attach(session);
        GroupsSection.Attach(session, DirectoryKind.Groups);
        SubjectsSection.Attach(session, DirectoryKind.Subjects);
        PerformanceSection.Attach(session);

        session.StateChanged += UpdateState;
        session.StatusChanged += text => StatusText.Text = text;
        session.ConnectionLost += OnConnectionLost;
        session.ConnectionRestored += OnConnectionRestored;
        session.GradesRequested += _ => Sections.SelectedItem = GradesTab;

        reconnectTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        reconnectTimer.Tick += async (_, _) => await TryReconnectAsync();

        Sections.SelectionChanged += Sections_SelectionChanged;
        Loaded += async (_, _) => await ReloadCurrentAsync();
        Closed += (_, _) => reconnectTimer.Stop();
    }

    private static ApiClient CreateApiClient()
    {
        var timeout = int.TryParse(Environment.GetEnvironmentVariable("STUDENT_API_TIMEOUT_SECONDS"), out var seconds) && seconds is > 0 and <= 300
            ? TimeSpan.FromSeconds(seconds)
            : (TimeSpan?)null;
        try
        {
            return ApiClient.Create(Environment.GetEnvironmentVariable("STUDENT_API_URL"), timeout);
        }
        catch (ArgumentException)
        {
            Session.ShowWarning($"В переменной STUDENT_API_URL указан некорректный адрес. Используется адрес по умолчанию: {ApiClient.DefaultAddress}");
            return ApiClient.Create(null, timeout);
        }
    }

    private Task ReloadCurrentAsync() =>
        (Sections.SelectedItem as TabItem)?.Content is ISection section ? section.ReloadAsync() : Task.CompletedTask;

    private async void Sections_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Событие всплывает и от списков внутри разделов: реагируем только на смену самой вкладки.
        if (ReferenceEquals(e.OriginalSource, Sections))
            await ReloadCurrentAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ReloadCurrentAsync();

    private async void Retry_Click(object sender, RoutedEventArgs e) => await ReloadCurrentAsync();

    private void UpdateState()
    {
        BusyBar.Visibility = session.IsBusy ? Visibility.Visible : Visibility.Hidden;
        Sections.IsEnabled = !session.IsBlocked;
        RefreshButton.IsEnabled = !session.IsBlocked;
        RetryButton.IsEnabled = !session.IsBusy;
    }

    private void OnConnectionLost(string message)
    {
        ConnectionText.Text = $"{message} Данные на экране могли устареть. Соединение проверяется автоматически каждые 5 секунд.";
        ConnectionBanner.Visibility = Visibility.Visible;
        StatusText.Text = "Нет соединения с сервером";
        reconnectTimer.Start();
    }

    private void OnConnectionRestored()
    {
        reconnectTimer.Stop();
        ConnectionBanner.Visibility = Visibility.Collapsed;
    }

    /// <summary>Пока связи нет, периодически проверяет сервер и после восстановления перезагружает раздел.</summary>
    private async Task TryReconnectAsync()
    {
        if (reconnecting || session.IsBusy)
            return;
        reconnecting = true;
        try
        {
            if (await session.Api.PingAsync())
                await ReloadCurrentAsync();
        }
        finally
        {
            reconnecting = false;
        }
    }
}
