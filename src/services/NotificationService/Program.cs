using Charisma.Common;
using Charisma.Common.Messaging;
using Charisma.NotificationService.Application.Notifications;
using Charisma.NotificationService.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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
builder.Services.AddMediatR(typeof(UpsertTemplateHandler));
builder.Services.AddSingleton<IHasher, Sha256Hasher>();

var connectionString = builder.Configuration.GetConnectionString("NotificationDb");
if (string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddDbContext<NotificationDbContext>(options => options.UseInMemoryDatabase("notifications"));
}
else
{
    builder.Services.AddDbContext<NotificationDbContext>(options => options.UseNpgsql(connectionString));
}

builder.Services.AddKafkaOutbox<NotificationDbContext, OutboxMessageModel>(builder.Configuration);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();

app.MapPost("/v1/templates", async (
        HttpRequest httpRequest,
        [FromBody] UpsertTemplateRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var command = new UpsertTemplateCommand(
            request.Name,
            request.Locale ?? "en-US",
            request.Channel ?? "EMAIL",
            request.Subject,
            request.Body,
            idempotencyKey!);

        var result = await sender.Send(command);
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("UpsertTemplate")
    .WithOpenApi();

app.MapDelete("/v1/templates", async (
        HttpRequest httpRequest,
        [FromBody] DeleteTemplateRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new DeleteTemplateCommand(request.Name, request.Locale ?? "en-US", idempotencyKey!));
        return result.IsSuccess
            ? Results.NoContent()
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("DeleteTemplate")
    .WithOpenApi();

app.MapPost("/v1/notifications", async (
        HttpRequest httpRequest,
        [FromBody] SendNotificationRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var command = new SendNotificationCommand(
            request.MemberId,
            request.TemplateName,
            request.Locale ?? "en-US",
            request.Channel ?? "EMAIL",
            request.Tokens ?? new Dictionary<string, string>(),
            idempotencyKey!);

        var result = await sender.Send(command);
        return result.IsSuccess
            ? Results.Accepted($"/v1/notifications/{result.Value!.NotificationId}", result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("SendNotification")
    .WithOpenApi();

app.MapPost("/v1/notifications/{notificationId:guid}/read", async (
        Guid notificationId,
        HttpRequest httpRequest,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new MarkNotificationReadCommand(notificationId, idempotencyKey!));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("MarkNotificationRead")
    .WithOpenApi();

app.MapPost("/v1/notifications/{notificationId:guid}/unread", async (
        Guid notificationId,
        HttpRequest httpRequest,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new MarkNotificationUnreadCommand(notificationId, idempotencyKey!));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("MarkNotificationUnread")
    .WithOpenApi();

app.MapPost("/v1/notifications/preferences", async (
        HttpRequest httpRequest,
        [FromBody] ChannelPreferenceRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new SubscribeChannelCommand(
            request.MemberId,
            request.Channel ?? "EMAIL",
            request.Enabled,
            idempotencyKey!));

        return result.IsSuccess
            ? Results.Ok()
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("UpdateChannelPreference")
    .WithOpenApi();

app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }))
    .WithName("NotificationLive");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.Run();

internal sealed record UpsertTemplateRequest(
    string Name,
    string? Locale,
    string? Channel,
    string Subject,
    string Body);

internal sealed record SendNotificationRequest(
    Guid MemberId,
    string TemplateName,
    string? Locale,
    string? Channel,
    Dictionary<string, string>? Tokens);
internal sealed record DeleteTemplateRequest(string Name, string? Locale);
internal sealed record ChannelPreferenceRequest(Guid MemberId, string? Channel, bool Enabled);
