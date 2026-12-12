namespace StudentRecords.Core;

/// <summary>Ошибка предметной области с понятным пользователю сообщением и машинным кодом.</summary>
public abstract class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>Входные данные не прошли проверку.</summary>
public sealed class ValidationException(string message, string code = ErrorCodes.Validation) : DomainException(code, message);

/// <summary>Запрошенная запись не существует.</summary>
public sealed class NotFoundException(string message) : DomainException(ErrorCodes.NotFound, message);

/// <summary>Операция противоречит текущему состоянию данных: дубликат или связанные записи.</summary>
public sealed class ConflictException(string message, string code = ErrorCodes.Conflict) : DomainException(code, message);

/// <summary>Хранилище временно недоступно. Технические подробности остаются во внутреннем исключении.</summary>
public sealed class StorageUnavailableException(string message, Exception? innerException = null) : Exception(message, innerException);

public static class ErrorCodes
{
    public const string Validation = "validation_error";
    public const string UnknownReference = "unknown_reference";
    public const string NotFound = "not_found";
    public const string Conflict = "conflict";
    public const string Duplicate = "duplicate";
    public const string InUse = "in_use";
    public const string StudentHasGrades = "student_has_grades";
}
