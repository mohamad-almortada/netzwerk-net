namespace Netzwerk.Infrastructure;

/// <summary>Fachlicher Fehler mit HTTP-Status; wird vom GlobalExceptionHandler als ProblemDetails ausgegeben.</summary>
public class AppException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public class NotFoundException(string message = "Nicht gefunden.") : AppException(StatusCodes.Status404NotFound, message);

public class ForbiddenException(string message = "Keine Berechtigung.") : AppException(StatusCodes.Status403Forbidden, message);

public class ConflictException(string message) : AppException(StatusCodes.Status409Conflict, message);

public class BadRequestException(string message) : AppException(StatusCodes.Status400BadRequest, message);

public class UnauthorizedAppException(string message = "Nicht angemeldet.") : AppException(StatusCodes.Status401Unauthorized, message);
