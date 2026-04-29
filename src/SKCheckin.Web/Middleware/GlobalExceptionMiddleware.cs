using System.Net;
using System.Text.Json;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SKCheckin.Domain.Exceptions;

namespace SKCheckin.Web.Middleware;

public class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        var (statusCode, message, errors) = exception switch
        {
            NotFoundException => (HttpStatusCode.NotFound, exception.Message, (object?)null),
            ConflictException => (HttpStatusCode.Conflict, exception.Message, null),
            ForbiddenException => (HttpStatusCode.Forbidden, exception.Message, null),
            DomainException => (HttpStatusCode.BadRequest, exception.Message, null),
            UnauthorizedAccessException => (HttpStatusCode.Unauthorized, "Unauthorized", null),
            ValidationException vex => (HttpStatusCode.BadRequest, "Validation failed.",
                (object?)vex.Errors.Select(e => new { e.PropertyName, e.ErrorMessage })),
            DbUpdateConcurrencyException => (HttpStatusCode.Conflict,
                "Dữ liệu đã được cập nhật bởi người khác. Vui lòng tải lại và thử lại.", null),
            _ => (HttpStatusCode.InternalServerError, "An unexpected error occurred.", null)
        };

        if (statusCode == HttpStatusCode.InternalServerError)
            _logger.LogError(exception, "Unhandled exception");
        else
            _logger.LogWarning("Handled exception: {Type} - {Message}", exception.GetType().Name, exception.Message);

        if (context.Response.HasStarted)
        {
            _logger.LogWarning("Response already started, cannot write error response for {Type}", exception.GetType().Name);
            return;
        }

        if (context.Request.Path.StartsWithSegments("/api") ||
            context.Request.Headers.Accept.ToString().Contains("application/json"))
        {
            context.Response.StatusCode = (int)statusCode;
            context.Response.ContentType = "application/json";
            var response = errors != null
                ? new { success = false, message, statusCode = (int)statusCode, errors }
                : (object)new { success = false, message, statusCode = (int)statusCode };
            await context.Response.WriteAsync(JsonSerializer.Serialize(response));
        }
        else
        {
            context.Response.StatusCode = (int)statusCode;
            context.Response.Redirect("/Home/Error");
        }
    }
}
