using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Toir.Shared;

/// <summary>Нарушение бизнес-правила: превращается в ответ с указанным кодом.</summary>
public class RuleException(string message, int status = StatusCodes.Status409Conflict) : Exception(message)
{
    public int Status { get; } = status;
}

/// <summary>Все ошибки уходят клиенту в одном формате ProblemDetails.</summary>
public class ErrorHandler(ILogger<ErrorHandler> logger, IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, message) = Map(exception);
        if (status == 500) logger.LogError(exception, "Необработанная ошибка");
        context.Response.StatusCode = status;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails { Status = status, Title = message }
        });
    }

    private static (int, string) Map(Exception e) => e switch
    {
        RuleException r => (r.Status, r.Message),
        DbUpdateException { InnerException: PostgresException pg } => Map(pg),
        PostgresException { SqlState: "P0001" } pg => (409, pg.MessageText),
        PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } => (409, "Такая запись уже существует"),
        PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } => (409, "Связанная запись не найдена или запись уже используется"),
        PostgresException { SqlState: PostgresErrorCodes.CheckViolation } => (400, "Недопустимое значение поля"),
        BadHttpRequestException b => (b.StatusCode, "Некорректный запрос"),
        _ => (500, "Внутренняя ошибка сервера")
    };
}
