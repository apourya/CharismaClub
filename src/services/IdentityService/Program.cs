using Charisma.Common;
using Charisma.Common.Messaging;
using Charisma.IdentityService.Application.Users;
using Charisma.IdentityService.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, cfg) =>
{
    cfg.ReadFrom.Configuration(ctx.Configuration)
        .Enrich.FromLogContext()
        .WriteTo.Console();
});

builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddMediatR(typeof(CreateUserHandler));
builder.Services.AddIdentityModule(builder.Configuration);
builder.Services.AddKafkaOutbox<IdentityServiceDbContext, OutboxMessageModel>(builder.Configuration);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();
app.UseMiddleware<Charisma.Common.ExceptionHandlingMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapPost("/v1/identity/users", async (
        HttpRequest httpRequest,
        [FromBody] CreateUserRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var command = new CreateUserCommand(
            request.Email,
            request.Password,
            request.DisplayName,
            request.Locale ?? "en-US",
            idempotencyKey!,
            httpRequest.Headers.TryGetValue(Headers.CorrelationId, out var correlation) ? correlation.ToString() : null,
            request.Actor ?? "self-service");

        var result = await sender.Send(command);
        return result.IsSuccess
            ? Results.Created($"/v1/identity/users/{result.Value!.UserId}", result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode, extensions: new Dictionary<string, object?>
            {
                ["code"] = result.Error.Code
            });
    })
    .WithName("CreateUser")
    .WithOpenApi();

app.MapGet("/v1/identity/users/{userId:guid}", async (Guid userId, ISender sender) =>
    {
        var result = await sender.Send(new GetUserByIdQuery(userId));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode, extensions: new Dictionary<string, object?>
            {
                ["code"] = result.Error.Code
            });
    })
    .RequireAuthorization()
    .WithName("GetUserById")
    .WithOpenApi();

app.MapGet("/v1/identity/users", async (
        [FromQuery] int page,
        [FromQuery] int pageSize,
        [FromQuery] string? status,
        ISender sender) =>
    {
        var normalizedPage = page <= 0 ? 1 : page;
        var normalizedSize = pageSize is <= 0 or > 100 ? 20 : pageSize;
        var result = await sender.Send(new ListUsersQuery(normalizedPage, normalizedSize, status));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .RequireAuthorization("admin")
    .WithName("ListUsers")
    .WithOpenApi();

app.MapPatch("/v1/identity/users/{userId:guid}", async (
        Guid userId,
        [FromBody] UpdateUserProfileRequest request,
        HttpContext httpContext,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "api";
        var result = await sender.Send(new UpdateUserProfileCommand(
            userId,
            request.DisplayName,
            request.Locale ?? "en-US",
            actor));

        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .RequireAuthorization()
    .WithName("UpdateUserProfile")
    .WithOpenApi();

app.MapPost("/v1/identity/users/{userId:guid}/photo", async (
        Guid userId,
        HttpContext httpContext,
        [FromForm] IFormFile file,
        ISender sender) =>
    {
        if (file is null)
        {
            return Results.BadRequest(new { code = "ERR_INVALID_FILE", message = "File is required" });
        }

        await using var memory = new MemoryStream();
        await file.CopyToAsync(memory);
        memory.Position = 0;
        var actor = httpContext.User?.Identity?.Name ?? "api";
        var command = new UploadUserProfilePhotoCommand(
            userId,
            memory,
            file.ContentType,
            file.Length,
            actor);

        var result = await sender.Send(command);
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .RequireAuthorization()
    .Accepts<IFormFile>("multipart/form-data")
    .WithName("UploadUserPhoto")
    .WithOpenApi();

app.MapPost("/v1/identity/users/{userId:guid}/external/link", async (
        Guid userId,
        HttpContext httpContext,
        [FromBody] LinkExternalIdentityRequest request,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "api";
        var correlation = httpContext.Request.Headers.TryGetValue(Headers.CorrelationId, out var correlationId)
            ? correlationId.ToString()
            : null;
        var command = new LinkExternalIdentityCommand(
            userId,
            request.AccessToken,
            request.Provider ?? "duende",
            actor,
            correlation);
        var result = await sender.Send(command);
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode, extensions: new Dictionary<string, object?>
            {
                ["code"] = result.Error.Code
            });
    })
    .RequireAuthorization()
    .WithName("LinkExternalIdentity")
    .WithOpenApi();

app.MapDelete("/v1/identity/users/{userId:guid}/external/link", async (
        Guid userId,
        HttpContext httpContext,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "api";
        var correlation = httpContext.Request.Headers.TryGetValue(Headers.CorrelationId, out var correlationId)
            ? correlationId.ToString()
            : null;
        var command = new UnlinkExternalIdentityCommand(userId, actor, correlation);
        var result = await sender.Send(command);
        return result.IsSuccess
            ? Results.NoContent()
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode, extensions: new Dictionary<string, object?>
            {
                ["code"] = result.Error.Code
            });
    })
    .RequireAuthorization("admin")
    .WithName("UnlinkExternalIdentity")
    .WithOpenApi();

app.MapPost("/v1/identity/service-tokens", async (
        HttpContext httpContext,
        [FromBody] GenerateServiceTokenRequest request,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "admin";
        var command = new GenerateServiceTokenCommand(request.Scope, actor);
        var result = await sender.Send(command);
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode, extensions: new Dictionary<string, object?>
            {
                ["code"] = result.Error.Code
            });
    })
    .RequireAuthorization("admin")
    .WithName("GenerateServiceToken")
    .WithOpenApi();

app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }))
    .WithName("IdentityLive");

app.Run();

internal sealed record CreateUserRequest(string Email, string Password, string DisplayName, string? Locale, string? Actor);
internal sealed record UpdateUserProfileRequest(string DisplayName, string? Locale);
internal sealed record LinkExternalIdentityRequest(string AccessToken, string? Provider);
internal sealed record GenerateServiceTokenRequest(string? Scope);
