using StudentRecords.Contracts;
using StudentRecords.Core;

namespace StudentRecords.Api;

/// <summary>
/// Централизованная обработка ошибок API. Любая ошибка возвращается в формате <see cref="ErrorDto"/>:
/// ошибки данных - 400, отсутствие записи - 404, конфликт - 409, недоступность базы - 503, прочее - 500.
/// Технические сведения пишутся только в журнал.
/// </summary>
public sealed class ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception error) when (!context.Response.HasStarted)
        {
            var (status, body) = Describe(context, error);
            await WriteAsync(context, status, body);
            return;
        }

        // Ответы маршрутизации без тела (неизвестный адрес, неподдерживаемый метод) приводятся к общему формату.
        if (!context.Response.HasStarted && context.Response.ContentLength is null && context.Response.ContentType is null)
        {
            if (context.Response.StatusCode == StatusCodes.Status404NotFound)
                await WriteAsync(context, StatusCodes.Status404NotFound, new ErrorDto(ErrorCodes.NotFound, "Запрошенный адрес не найден."));
            else if (context.Response.StatusCode == StatusCodes.Status405MethodNotAllowed)
                await WriteAsync(context, StatusCodes.Status405MethodNotAllowed, new ErrorDto("method_not_allowed", "Метод не поддерживается для этого адреса."));
        }
    }

    private (int Status, ErrorDto Body) Describe(HttpContext context, Exception error)
    {
        var request = $"{context.Request.Method} {context.Request.Path}";
        switch (error)
        {
            case ValidationException validation:
                logger.LogInformation("Запрос {Request} отклонён: {Code}", request, validation.Code);
                return (StatusCodes.Status400BadRequest, new ErrorDto(validation.Code, validation.Message));
            case NotFoundException notFound:
                logger.LogInformation("Запрос {Request}: запись не найдена", request);
                return (StatusCodes.Status404NotFound, new ErrorDto(notFound.Code, notFound.Message));
            case ConflictException conflict:
                logger.LogInformation("Запрос {Request} отклонён: {Code}", request, conflict.Code);
                return (StatusCodes.Status409Conflict, new ErrorDto(conflict.Code, conflict.Message));
            case BadHttpRequestException badRequest:
                logger.LogInformation("Некорректный запрос {Request}: {Reason}", request, badRequest.Message);
                return (
                    badRequest.StatusCode is >= 400 and < 500 ? badRequest.StatusCode : StatusCodes.Status400BadRequest,
                    new ErrorDto("bad_request", "Некорректный запрос: проверьте формат и состав переданных данных."));
            case StorageUnavailableException:
            case Npgsql.NpgsqlException { IsTransient: true }:
                logger.LogError(error, "База данных недоступна при обработке {Request}", request);
                return (
                    StatusCodes.Status503ServiceUnavailable,
                    new ErrorDto("database_unavailable", "База данных временно недоступна. Повторите попытку позже."));
            default:
                logger.LogError(error, "Необработанная ошибка при обработке {Request}", request);
                return (
                    StatusCodes.Status500InternalServerError,
                    new ErrorDto("internal_error", "Внутренняя ошибка сервера. Повторите попытку позже."));
        }
    }

    private static Task WriteAsync(HttpContext context, int status, ErrorDto body)
    {
        context.Response.Clear();
        context.Response.StatusCode = status;
        if (status == StatusCodes.Status503ServiceUnavailable)
            context.Response.Headers.RetryAfter = "5";
        return context.Response.WriteAsJsonAsync(body);
    }
}
