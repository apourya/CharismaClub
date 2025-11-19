using Charisma.Common;
using Charisma.SagaHostService.Application;
using Charisma.SagaHostService.Application.Sagas;
using Charisma.SagaHostService.Infrastructure;
using MassTransit;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Serilog;
using CommonHeaders = Charisma.Common.Headers;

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
builder.Services.AddMediatR(typeof(RedeemRewardSagaHandler), typeof(CompensateSagaHandler));
builder.Services.AddMassTransit(x =>
{
    x.SetKebabCaseEndpointNameFormatter();
    x.AddSagaStateMachine<VoucherRedeemStateMachine, VoucherRedeemState>().InMemoryRepository();
    x.AddSagaStateMachine<SettlementStateMachine, SettlementState>().InMemoryRepository();
    x.AddSagaStateMachine<ChargebackStateMachine, ChargebackState>().InMemoryRepository();

    x.UsingInMemory((context, cfg) =>
    {
        cfg.ConfigureEndpoints(context);
    });
});
builder.Services.AddSingleton<IHasher, Sha256Hasher>();

var sagaConnection = builder.Configuration.GetConnectionString("SagaDb");
if (string.IsNullOrWhiteSpace(sagaConnection))
{
    builder.Services.AddDbContext<SagaDbContext>(options => options.UseInMemoryDatabase("saga-db"));
}
else
{
    builder.Services.AddDbContext<SagaDbContext>(options => options.UseNpgsql(sagaConnection));
}

builder.Services.AddHttpClient<IRewardsGateway, RewardsHttpClient>(client =>
{
    var baseUrl = builder.Configuration["RewardsService:BaseUrl"] ?? "http://localhost:5055";
    client.BaseAddress = new Uri(baseUrl);
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();

app.MapPost("/sagas/redeem", async (
        HttpRequest httpRequest,
        [FromBody] RedeemRewardRequest request,
        IPublishEndpoint publisher) =>
    {
        if (!httpRequest.Headers.TryGetValue(CommonHeaders.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var correlationId = httpRequest.Headers.TryGetValue(CommonHeaders.CorrelationId, out var correlation)
            ? Guid.Parse(correlation.ToString()!)
            : Guid.NewGuid();

        await publisher.Publish(new VoucherRedeemRequested(
            correlationId,
            request.MemberId,
            request.RewardId,
            request.Quantity,
            request.Reason,
            idempotencyKey!));

        return Results.Accepted($"/sagas/{correlationId}", new { correlationId });
    })
    .WithName("StartRedeemSaga")
    .WithOpenApi();

app.MapGet("/sagas/{sagaId:guid}", async (Guid sagaId, SagaDbContext db, CancellationToken cancellationToken) =>
    {
        var saga = await db.Sagas.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sagaId, cancellationToken);
        if (saga is null)
        {
            return Results.NotFound(new { code = "ERR_SAGA_NOT_FOUND", message = "Saga not found" });
        }

        var logs = await db.SagaLogs.AsNoTracking()
            .Where(x => x.SagaId == sagaId)
            .OrderBy(x => x.CreatedAt)
            .Select(x => new SagaLogDto(x.Step, x.Status, x.Message, x.CreatedAt))
            .ToListAsync(cancellationToken);

        return Results.Ok(new SagaDetailDto(
            saga.Id,
            saga.SagaType,
            saga.Status,
            saga.MemberId,
            saga.RewardId,
            saga.Quantity,
            saga.ReservationId,
            saga.CaptureJournalId,
            saga.LastError,
            saga.CreatedAt,
            saga.UpdatedAt,
            logs));
    })
    .WithName("GetSagaById")
    .WithOpenApi();

app.MapGet("/sagas", async ([FromQuery] string? status, SagaDbContext db, CancellationToken cancellationToken) =>
    {
        var query = db.Sagas.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(x => x.Status == status.ToUpperInvariant());
        }

        var sagas = await query.OrderByDescending(x => x.CreatedAt)
            .Take(100)
            .Select(x => new SagaInstanceDto(
                x.Id,
                x.Status,
                x.MemberId,
                x.RewardId,
                x.Quantity,
                x.ReservationId,
                x.CaptureJournalId,
                x.LastError,
                x.CreatedAt,
                x.UpdatedAt))
            .ToListAsync(cancellationToken);

        return Results.Ok(sagas);
    })
    .WithName("ListSagas")
    .WithOpenApi();

app.MapPost("/sagas/settlements", async (
        HttpRequest httpRequest,
        [FromBody] SettlementSagaRequest request,
        IPublishEndpoint publisher) =>
    {
        if (!httpRequest.Headers.TryGetValue(CommonHeaders.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var correlationId = Guid.NewGuid();
        await publisher.Publish(new SettlementRunRequested(correlationId, request.Provider ?? "manual", request.Currency ?? "POINT"));
        return Results.Accepted($"/orchestrations/settlements/{correlationId}", new { correlationId });
    })
    .WithName("StartSettlementSaga")
    .WithOpenApi();

app.MapPost("/sagas/chargebacks", async (
        HttpRequest httpRequest,
        [FromBody] ChargebackSagaRequest request,
        IPublishEndpoint publisher) =>
    {
        if (!httpRequest.Headers.TryGetValue(CommonHeaders.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var correlationId = Guid.NewGuid();
        await publisher.Publish(new ChargebackRequested(correlationId, request.MemberId, request.TransactionId, request.Reason));
        return Results.Accepted($"/orchestrations/chargebacks/{correlationId}", new { correlationId });
    })
    .WithName("StartChargebackSaga")
    .WithOpenApi();

app.MapPost("/sagas/{sagaId:guid}/compensate", async (
        Guid sagaId,
        HttpRequest httpRequest,
        [FromBody] CompensateSagaRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(CommonHeaders.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var command = new CompensateSagaCommand(sagaId, request.Reason ?? "Manual compensation", idempotencyKey!);
        var result = await sender.Send(command);
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode, extensions: new Dictionary<string, object?>
            {
                ["code"] = result.Error.Code
            });
    })
    .WithName("CompensateSaga")
    .WithOpenApi();

app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }))
    .WithName("SagaHostLive");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<SagaDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.Run();

internal sealed record RedeemRewardRequest(Guid MemberId, Guid RewardId, int Quantity, string Reason);
internal sealed record CompensateSagaRequest(string? Reason);
internal sealed record SettlementSagaRequest(string Provider, string Currency);
internal sealed record ChargebackSagaRequest(Guid MemberId, Guid TransactionId, string Reason);
internal sealed record SagaDetailDto(
    Guid SagaId,
    string SagaType,
    string Status,
    Guid MemberId,
    Guid RewardId,
    int Quantity,
    Guid? ReservationId,
    Guid? CaptureJournalId,
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    IReadOnlyCollection<SagaLogDto> Logs);
internal sealed record SagaLogDto(string Step, string Status, string Message, DateTimeOffset CreatedAt);
