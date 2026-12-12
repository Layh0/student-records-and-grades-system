using System.Net.Sockets;
using Npgsql;
using StudentRecords.Core;

namespace StudentRecords.Data;

/// <summary>
/// Единая точка выполнения SQL-команд. Переводит ошибки PostgreSQL в ошибки предметной области,
/// чтобы верхние слои не зависели от Npgsql и не показывали пользователю технические сведения.
/// </summary>
internal static class Db
{
    private const string UniqueViolation = "23505";
    private const string ForeignKeyViolation = "23503";
    private const string CheckViolation = "23514";
    private const string NotNullViolation = "23502";
    private const string StringTooLong = "22001";

    public static int Execute(NpgsqlDataSource dataSource, string sql, params object[] arguments) =>
        Guarded(() =>
        {
            using var command = Create(dataSource, sql, arguments);
            return command.ExecuteNonQuery();
        });

    public static List<T> Query<T>(NpgsqlDataSource dataSource, string sql, Func<NpgsqlDataReader, T> map, params object[] arguments) =>
        Guarded(() =>
        {
            using var command = Create(dataSource, sql, arguments);
            using var reader = command.ExecuteReader();
            var rows = new List<T>();
            while (reader.Read())
                rows.Add(map(reader));
            return rows;
        });

    public static T? QuerySingle<T>(NpgsqlDataSource dataSource, string sql, Func<NpgsqlDataReader, T> map, params object[] arguments)
        where T : class =>
        Query(dataSource, sql, map, arguments).FirstOrDefault();

    public static int Count(NpgsqlDataSource dataSource, string sql, params object[] arguments) =>
        Query(dataSource, sql, reader => reader.GetInt32(0), arguments).FirstOrDefault();

    /// <summary>Выполняет действие и переводит ошибки Npgsql в исключения ядра.</summary>
    public static T Guarded<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (PostgresException error) when (error.SqlState == UniqueViolation)
        {
            throw new ConflictException("Такая запись уже существует.", ErrorCodes.Duplicate);
        }
        catch (PostgresException error) when (error.SqlState == ForeignKeyViolation)
        {
            throw new ConflictException("Операция невозможна: запись связана с другими данными.", ErrorCodes.InUse);
        }
        catch (PostgresException error) when (error.SqlState is CheckViolation or NotNullViolation or StringTooLong)
        {
            throw new ValidationException("Данные не соответствуют ограничениям базы данных.");
        }
        catch (PostgresException error) when (error.IsTransient || IsConnectionState(error.SqlState))
        {
            throw Unavailable(error);
        }
        catch (NpgsqlException error) when (error is not PostgresException)
        {
            throw Unavailable(error);
        }
        catch (Exception error) when (error is SocketException or TimeoutException)
        {
            throw Unavailable(error);
        }
    }

    /// <summary>Классы 08 (ошибка соединения) и 57P (остановка или запуск сервера).</summary>
    private static bool IsConnectionState(string sqlState) =>
        sqlState.StartsWith("08", StringComparison.Ordinal) || sqlState.StartsWith("57P", StringComparison.Ordinal);

    private static StorageUnavailableException Unavailable(Exception error) =>
        new("База данных временно недоступна.", error);

    private static NpgsqlCommand Create(NpgsqlDataSource dataSource, string sql, object[] arguments)
    {
        var command = dataSource.CreateCommand(sql);
        foreach (var argument in arguments)
            command.Parameters.AddWithValue(argument);
        return command;
    }
}
