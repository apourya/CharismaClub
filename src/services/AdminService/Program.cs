using Charisma.AdminService.Application.Admin;
using Charisma.AdminService.Infrastructure;
using Charisma.Common;
using Charisma.Common.Messaging;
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
builder.Services.AddMediatR(typeof(CreateAdjustmentRequestHandler), typeof(FreezeLedgerHandler));
builder.Services.AddSingleton<IHasher, Sha256Hasher>();

var connectionString = builder.Configuration.GetConnectionString("AdminDb");
if (string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddDbContext<AdminDbContext>(options => options.UseInMemoryDatabase("admin"));
}
else
{
    builder.Services.AddDbContext<AdminDbContext>(options => options.UseNpgsql(connectionString));
}

builder.Services.AddKafkaOutbox<AdminDbContext, OutboxMessageModel>(builder.Configuration);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();
app.UseMiddleware<Charisma.Common.ExceptionHandlingMiddleware>();

app.MapPost("/v1/admin/adjustments", async (
        HttpRequest httpRequest,
        [FromBody] CreateAdjustmentRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var command = new CreateAdjustmentRequestCommand(
            request.MemberId,
            request.Amount,
            request.Currency ?? "POINT",
            request.Reason,
            request.RequestedBy,
            idempotencyKey!);

        var result = await sender.Send(command);
        return result.IsSuccess
            ? Results.Created($"/v1/admin/adjustments/{result.Value!.AdjustmentId}", result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("CreateAdjustment")
    .WithOpenApi();

app.MapPost("/v1/admin/adjustments/{adjustmentId:guid}/approve", async (
        Guid adjustmentId,
        HttpRequest httpRequest,
        [FromBody] ApproveAdjustmentRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new ApproveAdjustmentCommand(adjustmentId, request.ApproverId, idempotencyKey!));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("ApproveAdjustment")
    .WithOpenApi();

app.MapPost("/v1/admin/dlq/{messageId:guid}/replay", async (
        Guid messageId,
        HttpRequest httpRequest,
        [FromBody] ReplayDlqRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new ReplayDlqMessageCommand(messageId, request.ActorId, idempotencyKey!));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("ReplayDlqMessage")
    .WithOpenApi();

app.MapPost("/v1/admin/disputes", async (
        HttpRequest httpRequest,
        [FromBody] CreateDisputeRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new CreateDisputeCommand(request.MemberId, request.JournalId, request.Description, idempotencyKey!));
        return result.IsSuccess
            ? Results.Created($"/v1/admin/disputes/{result.Value!.DisputeId}", result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("CreateDispute")
    .WithOpenApi();

app.MapPost("/v1/admin/disputes/{disputeId:guid}/resolve", async (
        Guid disputeId,
        HttpRequest httpRequest,
        [FromBody] ResolveDisputeRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new ResolveDisputeCommand(disputeId, request.Resolution, idempotencyKey!));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("ResolveDispute")
    .WithOpenApi();

app.MapGet("/v1/admin/adjustments", async (
        [FromQuery] string? status,
        AdminDbContext dbContext,
        CancellationToken cancellationToken) =>
    {
        var query = dbContext.Adjustments.AsQueryable();
        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(x => x.Status == status.ToUpperInvariant());
        }

        var items = await query
            .OrderByDescending(x => x.RequestedAt)
            .Take(50)
            .Select(x => new AdjustmentSummary(
                x.Id,
                x.MemberId,
                x.Amount,
                x.Currency,
                x.Status,
                x.RequestedAt,
                x.RequestedBy))
            .ToListAsync(cancellationToken);

        return Results.Ok(items);
    })
    .WithName("ListAdjustments")
    .WithOpenApi();

app.MapPost("/v1/admin/ledger/freeze", async (
        HttpRequest httpRequest,
        [FromBody] FreezeLedgerRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var command = new FreezeLedgerCommand(request.Freeze, request.Reason, request.ActorId, idempotencyKey!);
        var result = await sender.Send(command);
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("FreezeLedger")
    .WithOpenApi();

app.MapGet("/v1/admin/audit", async (
        [FromQuery] Guid? userId,
        [FromQuery] string? action,
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        AdminDbContext dbContext,
        CancellationToken cancellationToken) =>
    {
        var query = dbContext.AuditLogs.AsQueryable();
        if (userId.HasValue)
        {
            query = query.Where(x => x.UserId == userId.Value);
        }
        if (!string.IsNullOrWhiteSpace(action))
        {
            query = query.Where(x => x.Action.Contains(action));
        }
        if (from.HasValue)
        {
            query = query.Where(x => x.CreatedAt >= from.Value);
        }
        if (to.HasValue)
        {
            query = query.Where(x => x.CreatedAt <= to.Value);
        }

        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .Take(100)
            .Select(x => new AuditLogSummary(
                x.Id,
                x.UserId,
                x.Action,
                x.Actor,
                x.CreatedAt,
                x.CorrelationId))
            .ToListAsync(cancellationToken);

        return Results.Ok(items);
    })
    .WithName("ListAuditLogs")
    .WithOpenApi();

app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }))
    .WithName("AdminLive");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AdminDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.Run();

internal sealed record CreateAdjustmentRequest(
    Guid MemberId,
    decimal Amount,
    string? Currency,
    string Reason,
    Guid RequestedBy);

internal sealed record ApproveAdjustmentRequest(Guid ApproverId);
internal sealed record ReplayDlqRequest(Guid ActorId);
internal sealed record FreezeLedgerRequest(bool Freeze, string Reason, Guid ActorId);
internal sealed record CreateDisputeRequest(Guid MemberId, Guid JournalId, string Description);
internal sealed record ResolveDisputeRequest(string Resolution);

internal sealed record AdjustmentSummary(
    Guid AdjustmentId,
    Guid MemberId,
    decimal Amount,
    string Currency,
    string Status,
    DateTimeOffset RequestedAt,
    Guid RequestedBy);

internal sealed record AuditLogSummary(
    Guid Id,
    Guid? UserId,
    string Action,
    string Actor,
    DateTimeOffset CreatedAt,
    string CorrelationId);
