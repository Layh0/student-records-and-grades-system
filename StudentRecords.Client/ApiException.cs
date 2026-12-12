namespace StudentRecords.Client;

public enum ApiErrorKind
{
    /// <summary>Сервер отклонил запрос: ошибка данных, дубликат, запись не найдена.</summary>
    Rejected,

    /// <summary>Нет сетевого соединения с сервером.</summary>
    Network,

    /// <summary>Сервер не ответил за отведённое время.</summary>
    Timeout,

    /// <summary>Сервер или база данных временно недоступны.</summary>
    Unavailable,

    /// <summary>Внутренняя ошибка сервера.</summary>
    Server,

    /// <summary>Ответ сервера не удалось разобрать.</summary>
    InvalidResponse,
}

/// <summary>Ошибка обращения к API с сообщением, пригодным для показа пользователю.</summary>
public sealed class ApiException(ApiErrorKind kind, string message, string? code = null, int? statusCode = null, Exception? innerException = null)
    : Exception(message, innerException)
{
    public ApiErrorKind Kind { get; } = kind;

    /// <summary>Код ошибки из <c>ErrorDto</c>, если сервер его передал.</summary>
    public string? Code { get; } = code;

    public int? StatusCode { get; } = statusCode;

    /// <summary>Истина, если причина в связи с сервером, а не в данных запроса.</summary>
    public bool IsConnectionProblem => Kind is ApiErrorKind.Network or ApiErrorKind.Timeout or ApiErrorKind.Unavailable;
}
