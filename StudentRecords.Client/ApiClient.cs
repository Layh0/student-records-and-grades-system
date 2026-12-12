using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using StudentRecords.Contracts;

namespace StudentRecords.Client;

/// <summary>
/// Типизированный клиент HTTP API. Любую неудачу переводит в <see cref="ApiException"/>
/// с понятным сообщением: сетевую ошибку, таймаут, отказ сервера и некорректный ответ.
/// </summary>
public sealed class ApiClient
{
    public const string DefaultAddress = "http://localhost:5080/";
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient http;

    public ApiClient(HttpClient http)
    {
        this.http = http ?? throw new ArgumentNullException(nameof(http));
    }

    /// <summary>Создаёт клиент по адресу API. Адрес дополняется завершающей косой чертой.</summary>
    public static ApiClient Create(string? address = null, TimeSpan? timeout = null)
    {
        var text = string.IsNullOrWhiteSpace(address) ? DefaultAddress : address.Trim();
        if (!text.EndsWith('/'))
            text += "/";
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException($"Некорректный адрес API: {address}", nameof(address));
        return new ApiClient(new HttpClient { BaseAddress = uri, Timeout = timeout ?? DefaultTimeout });
    }

    public Uri? BaseAddress => http.BaseAddress;

    // Служебные вызовы

    /// <summary>Проверяет, что сервер и база данных готовы. Не выбрасывает исключений о недоступности.</summary>
    public async Task<bool> PingAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await SendAsync<HealthDto>(HttpMethod.Get, "health", null, cancellationToken);
            return true;
        }
        catch (ApiException)
        {
            return false;
        }
    }

    // Учебные группы

    public Task<IReadOnlyList<GroupDto>> GetGroupsAsync(CancellationToken cancellationToken = default) =>
        GetListAsync<GroupDto>("api/groups", cancellationToken);

    public Task<GroupDto> CreateGroupAsync(string name, CancellationToken cancellationToken = default) =>
        SendAsync<GroupDto>(HttpMethod.Post, "api/groups", new SaveNameRequest(name), cancellationToken);

    public Task<GroupDto> RenameGroupAsync(Guid groupId, string name, CancellationToken cancellationToken = default) =>
        SendAsync<GroupDto>(HttpMethod.Put, $"api/groups/{groupId}", new SaveNameRequest(name), cancellationToken);

    public Task DeleteGroupAsync(Guid groupId, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, $"api/groups/{groupId}", null, cancellationToken);

    // Дисциплины

    public Task<IReadOnlyList<SubjectDto>> GetSubjectsAsync(CancellationToken cancellationToken = default) =>
        GetListAsync<SubjectDto>("api/subjects", cancellationToken);

    public Task<SubjectDto> CreateSubjectAsync(string name, CancellationToken cancellationToken = default) =>
        SendAsync<SubjectDto>(HttpMethod.Post, "api/subjects", new SaveNameRequest(name), cancellationToken);

    public Task<SubjectDto> RenameSubjectAsync(Guid subjectId, string name, CancellationToken cancellationToken = default) =>
        SendAsync<SubjectDto>(HttpMethod.Put, $"api/subjects/{subjectId}", new SaveNameRequest(name), cancellationToken);

    public Task DeleteSubjectAsync(Guid subjectId, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, $"api/subjects/{subjectId}", null, cancellationToken);

    // Студенты

    public Task<IReadOnlyList<StudentDto>> GetStudentsAsync(Guid? groupId = null, string? search = null, CancellationToken cancellationToken = default) =>
        GetListAsync<StudentDto>("api/students" + BuildQuery(("groupId", groupId?.ToString()), ("search", search)), cancellationToken);

    public Task<StudentDto> CreateStudentAsync(string fullName, Guid groupId, CancellationToken cancellationToken = default) =>
        SendAsync<StudentDto>(HttpMethod.Post, "api/students", new SaveStudentRequest(fullName, groupId), cancellationToken);

    public Task<StudentDto> UpdateStudentAsync(Guid studentId, string fullName, Guid groupId, CancellationToken cancellationToken = default) =>
        SendAsync<StudentDto>(HttpMethod.Put, $"api/students/{studentId}", new SaveStudentRequest(fullName, groupId), cancellationToken);

    public Task DeleteStudentAsync(Guid studentId, bool withGrades = false, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, $"api/students/{studentId}" + BuildQuery(("withGrades", withGrades ? "true" : null)), null, cancellationToken);

    // Оценки

    public Task<IReadOnlyList<GradeDto>> GetGradesAsync(Guid studentId, CancellationToken cancellationToken = default) =>
        GetListAsync<GradeDto>($"api/students/{studentId}/grades", cancellationToken);

    public Task<GradeDto> AddGradeAsync(Guid studentId, Guid subjectId, int value, bool isRetake, CancellationToken cancellationToken = default) =>
        SendAsync<GradeDto>(HttpMethod.Post, $"api/students/{studentId}/grades", new SaveGradeRequest(subjectId, value, isRetake), cancellationToken);

    public Task<GradeDto> UpdateGradeAsync(long gradeId, Guid subjectId, int value, bool isRetake, CancellationToken cancellationToken = default) =>
        SendAsync<GradeDto>(HttpMethod.Put, $"api/grades/{gradeId}", new SaveGradeRequest(subjectId, value, isRetake), cancellationToken);

    public Task DeleteGradeAsync(long gradeId, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, $"api/grades/{gradeId}", null, cancellationToken);

    // Успеваемость

    public Task<StudentPerformanceDto> GetStudentPerformanceAsync(Guid studentId, CancellationToken cancellationToken = default) =>
        SendAsync<StudentPerformanceDto>(HttpMethod.Get, $"api/students/{studentId}/performance", null, cancellationToken);

    public Task<PerformanceSummaryDto> GetSummaryAsync(Guid? groupId = null, Guid? subjectId = null, CancellationToken cancellationToken = default) =>
        SendAsync<PerformanceSummaryDto>(HttpMethod.Get, "api/performance/summary" + Filters(groupId, subjectId), null, cancellationToken);

    public Task<GroupPerformanceDto> GetGroupPerformanceAsync(Guid groupId, Guid? subjectId = null, CancellationToken cancellationToken = default) =>
        SendAsync<GroupPerformanceDto>(HttpMethod.Get, $"api/groups/{groupId}/performance" + Filters(null, subjectId), null, cancellationToken);

    public Task<IReadOnlyList<UnsatisfactoryDto>> GetUnsatisfactoryAsync(Guid? groupId = null, Guid? subjectId = null, CancellationToken cancellationToken = default) =>
        GetListAsync<UnsatisfactoryDto>("api/performance/unsatisfactory" + Filters(groupId, subjectId), cancellationToken);

    // Общая отправка запросов

    private static string Filters(Guid? groupId, Guid? subjectId) =>
        BuildQuery(("groupId", groupId?.ToString()), ("subjectId", subjectId?.ToString()));

    private static string BuildQuery(params (string Name, string? Value)[] parameters)
    {
        var parts = parameters
            .Where(parameter => !string.IsNullOrWhiteSpace(parameter.Value))
            .Select(parameter => $"{parameter.Name}={Uri.EscapeDataString(parameter.Value!)}")
            .ToList();
        return parts.Count == 0 ? string.Empty : "?" + string.Join("&", parts);
    }

    private async Task<IReadOnlyList<T>> GetListAsync<T>(string uri, CancellationToken cancellationToken) =>
        await SendAsync<List<T>>(HttpMethod.Get, uri, null, cancellationToken);

    private async Task<T> SendAsync<T>(HttpMethod method, string uri, object? body, CancellationToken cancellationToken)
    {
        var text = await SendCoreAsync(method, uri, body, cancellationToken);
        try
        {
            return JsonSerializer.Deserialize<T>(text, Json) ?? throw InvalidResponse();
        }
        catch (JsonException error)
        {
            throw InvalidResponse(error);
        }
    }

    private Task SendAsync(HttpMethod method, string uri, object? body, CancellationToken cancellationToken) =>
        SendCoreAsync(method, uri, body, cancellationToken);

    /// <summary>Отправляет запрос и возвращает тело успешного ответа.</summary>
    private async Task<string> SendCoreAsync(HttpMethod method, string uri, object? body, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(method, uri);
            if (body is not null)
                request.Content = JsonContent.Create(body, body.GetType(), options: Json);

            using var response = await http.SendAsync(request, cancellationToken);
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.IsSuccessStatusCode)
                return text;
            throw FromErrorResponse(response.StatusCode, text);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException error)
        {
            throw new ApiException(
                ApiErrorKind.Timeout,
                "Сервер не ответил вовремя. Проверьте соединение и повторите попытку.",
                innerException: error);
        }
        catch (Exception error) when (error is HttpRequestException or IOException)
        {
            throw new ApiException(
                ApiErrorKind.Network,
                "Нет связи с сервером учёта. Проверьте, что API запущен и адрес указан верно.",
                innerException: error);
        }
    }

    private static ApiException FromErrorResponse(HttpStatusCode status, string text)
    {
        var code = (int)status;
        ErrorDto? error = null;
        try
        {
            error = string.IsNullOrWhiteSpace(text) ? null : JsonSerializer.Deserialize<ErrorDto>(text, Json);
        }
        catch (JsonException)
        {
            // Тело ошибки не в формате ErrorDto: ниже подставляется сообщение по коду состояния.
        }

        var hasMessage = !string.IsNullOrWhiteSpace(error?.Message);
        if (status == HttpStatusCode.ServiceUnavailable || status == HttpStatusCode.BadGateway || status == HttpStatusCode.GatewayTimeout)
            return new ApiException(
                ApiErrorKind.Unavailable,
                hasMessage ? error!.Message : "Сервер временно недоступен. Повторите попытку позже.",
                error?.Code,
                code);
        if (code >= 500)
            return new ApiException(
                ApiErrorKind.Server,
                hasMessage ? error!.Message : "На сервере произошла ошибка. Повторите попытку позже.",
                error?.Code,
                code);
        return new ApiException(
            ApiErrorKind.Rejected,
            hasMessage ? error!.Message : $"Сервер отклонил запрос (код {code}).",
            error?.Code,
            code);
    }

    private static ApiException InvalidResponse(Exception? innerException = null) =>
        new(ApiErrorKind.InvalidResponse, "Сервер вернул некорректный ответ. Повторите попытку позже.", innerException: innerException);
}
