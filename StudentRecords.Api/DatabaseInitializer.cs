using System.Net.Sockets;
using Npgsql;
using StudentRecords.Core;
using StudentRecords.Data;

namespace StudentRecords.Api;

/// <summary>Признак того, что схема базы данных создана и API может обслуживать запросы.</summary>
public sealed class DatabaseState
{
    private volatile bool ready;

    public bool IsReady => ready;

    public void MarkReady() => ready = true;
}

/// <summary>
/// Создаёт и обновляет схему при запуске. Если PostgreSQL ещё не готов, повторяет попытки,
/// не останавливая API: до готовности запросы получают ответ 503.
/// </summary>
public sealed class DatabaseInitializer(NpgsqlDataSource dataSource, DatabaseState state, ILogger<DatabaseInitializer> logger)
    : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        for (var attempt = 1; !stoppingToken.IsCancellationRequested; attempt++)
        {
            try
            {
                DatabaseSchema.Initialize(dataSource);
                state.MarkReady();
                logger.LogInformation("Схема базы данных готова, версия {Version}, попытка {Attempt}.", DatabaseSchema.CurrentVersion, attempt);
                return;
            }
            catch (Exception error) when (IsUnavailable(error))
            {
                logger.LogWarning(
                    "PostgreSQL недоступен, попытка {Attempt}: {Reason}. Повтор через {Delay} с.",
                    attempt,
                    error.Message,
                    RetryDelay.TotalSeconds);
            }

            try
            {
                await Task.Delay(RetryDelay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static bool IsUnavailable(Exception error) => error switch
    {
        PostgresException postgres => postgres.IsTransient || postgres.SqlState.StartsWith("08", StringComparison.Ordinal) || postgres.SqlState.StartsWith("57P", StringComparison.Ordinal),
        NpgsqlException or SocketException or TimeoutException or StorageUnavailableException => true,
        _ => false,
    };
}

/// <summary>Пока схема не готова, запросы к данным получают единообразный ответ 503.</summary>
public sealed class DatabaseReadinessMiddleware(RequestDelegate next, DatabaseState state)
{
    public Task InvokeAsync(HttpContext context)
    {
        if (!state.IsReady && context.Request.Path.StartsWithSegments("/api"))
            throw new StorageUnavailableException("База данных ещё не готова.");
        return next(context);
    }
}
