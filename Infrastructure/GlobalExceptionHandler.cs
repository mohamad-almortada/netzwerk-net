using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Netzwerk.Infrastructure;

/// <summary>
/// Einheitliches Fehlerformat (RFC 7807). Interne Details (SQL, Stacktraces) gehen nie an den Client.
/// </summary>
public class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, title) = exception switch
        {
            AppException app => (app.StatusCode, app.Message),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } =>
                (StatusCodes.Status409Conflict, "Eintrag existiert bereits."),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } } =>
                (StatusCodes.Status409Conflict, "Der Eintrag wird noch verwendet oder verweist auf etwas Unbekanntes."),
            DbUpdateException => (StatusCodes.Status400BadRequest, "Ungültige Daten."),
            _ => (StatusCodes.Status500InternalServerError, "Interner Serverfehler.")
        };

        if (status >= 500 || exception is DbUpdateException)
            logger.LogError(exception, "Unbehandelter Fehler bei {Method} {Path}", context.Request.Method, context.Request.Path);

        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(new ProblemDetails { Status = status, Title = title }, ct);
        return true;
    }
}
