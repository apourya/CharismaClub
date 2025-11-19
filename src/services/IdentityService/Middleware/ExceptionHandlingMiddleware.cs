using Microsoft.AspNetCore.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Charisma.Common;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;

    public ExceptionHandlingMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            context.Response.ContentType = "application/json";
            context.Response.StatusCode = 500;
            var errorResponse = new
            {
                code = ErrorCodes.InternalError,
                message = ex.Message,
                details = ex.StackTrace,
                correlationId = context.TraceIdentifier
            };
            await context.Response.WriteAsync(JsonSerializer.Serialize(errorResponse));
        }
    }
}
