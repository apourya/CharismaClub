using System.Collections.Generic;
using System.Linq;
using Charisma.Common;
using Charisma.Common.Messaging;
using Charisma.TokenLedgerService.Application.Ledger;
using Charisma.TokenLedgerService.Application.Wallets;
using Charisma.TokenLedgerService.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, config) =>
{
    config
        .ReadFrom.Configuration(ctx.Configuration)
        .Enrich.FromLogContext()
        .WriteTo.Console();
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddLedgerModule(builder.Configuration);
builder.Services.AddKafkaOutbox<LedgerDbContext, OutboxMessageModel>(builder.Configuration);
builder.Services.AddMediatR(typeof(PostJournalEntryHandler));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();

app.MapPost("/v1/ledger/accounts", async ([FromBody] CreateWalletRequest request, ISender sender) =>
    {
        var result = await sender.Send(new CreateWalletCommand(request.OwnerId, request.Currency, request.Kind ?? "WALLET"));
        return ToHttpResult(result);
    })
    .WithName("CreateLedgerAccount")
    .WithOpenApi();

app.MapPost("/v1/ledger/journal", async (
        HttpRequest httpRequest,
        [FromBody] PostJournalRequest request,
        ISender sender) =>
    {
        if (!TryGetIdempotencyKey(httpRequest, out var idempotency, out var errorResult))
        {
            return errorResult!;
        }

        if (request.Lines is null || request.Lines.Count == 0)
        {
            return Results.BadRequest(new { code = "ERR_INVALID_REQUEST", message = "At least one posting line is required" });
        }

        var correlation = ResolveContext(httpRequest);
        var command = new PostJournalEntryCommand(
            request.Reference,
            request.Currency,
            request.Description,
            idempotency,
            request.TransactionType ?? "JOURNAL",
            request.Lines.Select(line => new PostJournalEntryLine(line.AccountId, line.Direction, line.Amount, line.Memo)).ToList(),
            correlation.CorrelationId.ToString(),
            correlation.CausationId.ToString(),
            request.Metadata);

        var result = await sender.Send(command);
        return ToHttpResult(result);
    })
    .WithName("PostJournalEntry")
    .WithOpenApi();

app.MapPost("/v1/ledger/transfer", async (
        HttpRequest httpRequest,
        [FromBody] TransferRequest request,
        ISender sender) =>
    {
        if (!TryGetIdempotencyKey(httpRequest, out var idempotency, out var errorResult)) return errorResult!;
        var correlation = ResolveContext(httpRequest);
        var result = await sender.Send(new TransferCommand(
            request.SourceAccountId,
            request.DestinationAccountId,
            request.Amount,
            request.Currency,
            request.Reference,
            request.Description,
            idempotency,
            correlation.CorrelationId.ToString(),
            correlation.CausationId.ToString()));
        return ToHttpResult(result);
    })
    .WithName("TransferAssets")
    .WithOpenApi();

app.MapPost("/v1/ledger/mint", async (
        HttpRequest httpRequest,
        [FromBody] MintRequest request,
        ISender sender) =>
    {
        if (!TryGetIdempotencyKey(httpRequest, out var idempotency, out var errorResult)) return errorResult!;
        var correlation = ResolveContext(httpRequest);
        var result = await sender.Send(new MintAssetCommand(
            request.DestinationAccountId,
            request.Amount,
            request.Currency,
            request.Reason,
            idempotency,
            correlation.CorrelationId.ToString(),
            correlation.CausationId.ToString()));
        return ToHttpResult(result);
    })
    .WithName("MintAssets")
    .WithOpenApi();

app.MapPost("/v1/ledger/burn", async (
        HttpRequest httpRequest,
        [FromBody] BurnRequest request,
        ISender sender) =>
    {
        if (!TryGetIdempotencyKey(httpRequest, out var idempotency, out var errorResult)) return errorResult!;
        var correlation = ResolveContext(httpRequest);
        var result = await sender.Send(new BurnAssetCommand(
            request.SourceAccountId,
            request.Amount,
            request.Currency,
            request.Reason,
            idempotency,
            correlation.CorrelationId.ToString(),
            correlation.CausationId.ToString()));
        return ToHttpResult(result);
    })
    .WithName("BurnAssets")
    .WithOpenApi();

app.MapPost("/v1/ledger/fees", async (
        HttpRequest httpRequest,
        [FromBody] FeeRequest request,
        ISender sender) =>
    {
        if (!TryGetIdempotencyKey(httpRequest, out var idempotency, out var errorResult)) return errorResult!;
        var correlation = ResolveContext(httpRequest);
        var result = await sender.Send(new ApplyFeeCommand(
            request.SourceAccountId,
            request.FeeAccountId,
            request.Amount,
            request.Currency,
            request.Reason,
            idempotency,
            correlation.CorrelationId.ToString(),
            correlation.CausationId.ToString()));
        return ToHttpResult(result);
    })
    .WithName("ApplyLedgerFee")
    .WithOpenApi();

app.MapPost("/v1/ledger/reservations", async (
        HttpRequest httpRequest,
        [FromBody] ReservePointsRequest request,
        ISender sender) =>
    {
        if (!TryGetIdempotencyKey(httpRequest, out var idempotency, out var errorResult)) return errorResult!;
        var context = ResolveContext(httpRequest);
        var result = await sender.Send(new ReservePointsCommand(
            request.MemberId,
            request.Amount,
            request.Currency,
            request.Reason,
            request.ExpiresAt,
            request.Reference,
            request.Metadata ?? new Dictionary<string, string>(),
            idempotency,
            context));
        return ToHttpResult(result);
    })
    .WithName("CreateReservation")
    .WithOpenApi();

app.MapPost("/v1/ledger/reservations/{reservationId:guid}/confirm", async (
        Guid reservationId,
        HttpRequest httpRequest,
        ISender sender) =>
    {
        if (!TryGetIdempotencyKey(httpRequest, out var idempotency, out var errorResult)) return errorResult!;
        var context = ResolveContext(httpRequest);
        var result = await sender.Send(new ConfirmReservationCommand(reservationId, idempotency, context));
        return ToHttpResult(result);
    })
    .WithName("ConfirmReservation")
    .WithOpenApi();

app.MapPost("/v1/ledger/reservations/{reservationId:guid}/release", async (
        Guid reservationId,
        HttpRequest httpRequest,
        ISender sender) =>
    {
        if (!TryGetIdempotencyKey(httpRequest, out var idempotency, out var errorResult)) return errorResult!;
        var context = ResolveContext(httpRequest);
        var result = await sender.Send(new ReleaseReservationCommand(reservationId, idempotency, context));
        return ToHttpResult(result);
    })
    .WithName("ReleaseReservation")
    .WithOpenApi();

app.MapPost("/v1/ledger/vesting/schedules", async (
        HttpRequest httpRequest,
        [FromBody] VestingScheduleRequest request,
        ISender sender) =>
    {
        if (!TryGetIdempotencyKey(httpRequest, out var idempotency, out var errorResult)) return errorResult!;
        var correlation = ResolveContext(httpRequest);
        var result = await sender.Send(new CreateVestingScheduleCommand(
            request.AccountId,
            request.HoldingAccountId,
            request.TotalAmount,
            request.StartAt,
            request.CliffAt,
            request.IntervalDays,
            request.TotalPeriods,
            idempotency,
            correlation.CorrelationId.ToString(),
            correlation.CausationId.ToString(),
            request.Metadata ?? new Dictionary<string, string>()));
        return ToHttpResult(result);
    })
    .WithName("CreateVestingSchedule")
    .WithOpenApi();

app.MapPost("/v1/ledger/vesting/tick", async (
        [FromBody] VestingTickRequest request,
        ISender sender) =>
    {
        var result = await sender.Send(new ProcessVestingTickCommand(request.AsOfUtc));
        return ToHttpResult(result);
    })
    .WithName("ProcessVestingTick")
    .WithOpenApi();

app.MapPost("/v1/ledger/settlements", async (
        HttpRequest httpRequest,
        [FromBody] SettlementRequest request,
        ISender sender) =>
    {
        if (!TryGetIdempotencyKey(httpRequest, out var idempotency, out var errorResult)) return errorResult!;
        var result = await sender.Send(new StartSettlementRunCommand(
            request.Provider,
            request.Currency,
            request.From,
            request.To,
            idempotency,
            request.Metadata ?? new Dictionary<string, string>()));
        return ToHttpResult(result);
    })
    .WithName("StartSettlementRun")
    .WithOpenApi();

app.MapPost("/v1/ledger/reconcile", async (
        [FromBody] SnapshotRequest request,
        ISender sender) =>
    {
        var result = await sender.Send(new SnapshotLedgerCommand(request.Scope, request.Currency, request.Notes ?? string.Empty));
        return ToHttpResult(result);
    })
    .WithName("CreateReconciliationSnapshot")
    .WithOpenApi();

app.MapGet("/v1/ledger/accounts/{ownerId:guid}/balance", async (
        Guid ownerId,
        [FromQuery] string? currency,
        ISender sender) =>
    {
        var normalizedCurrency = string.IsNullOrWhiteSpace(currency) ? "POINT" : currency!;
        var result = await sender.Send(new GetAccountBalanceQuery(ownerId, normalizedCurrency));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("GetLedgerAccountBalance")
    .WithOpenApi();

app.Run();

static bool TryGetIdempotencyKey(HttpRequest request, out string key, out IResult? error)
{
    if (request.Headers.TryGetValue(Headers.IdempotencyKey, out var header) && !string.IsNullOrWhiteSpace(header))
    {
        key = header!;
        error = null;
        return true;
    }

    key = string.Empty;
    error = Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
    return false;
}

static CorrelationContext ResolveContext(HttpRequest request)
{
    var correlationId = request.Headers.TryGetValue(Headers.CorrelationId, out var correlation)
        ? Guid.Parse(correlation!)
        : Guid.NewGuid();

    var causationId = request.Headers.TryGetValue(Headers.CausationId, out var causation)
        ? Guid.Parse(causation!)
        : correlationId;

    var userId = request.Headers.TryGetValue("x-user-id", out var user) ? user.ToString() : null;
    return new CorrelationContext(correlationId, causationId, user);
}

static IResult ToHttpResult<T>(Result<T> result)
{
    return result.IsSuccess
        ? Results.Ok(result.Value)
        : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode, extensions: new Dictionary<string, object?>
        {
            ["code"] = result.Error!.Code
        });
}

public sealed record CreateWalletRequest(Guid OwnerId, string Currency, string? Kind);
public sealed record PostJournalRequest(string Reference, string Currency, string Description, string? TransactionType, IList<PostJournalLineRequest> Lines, IDictionary<string, string>? Metadata);
public sealed record PostJournalLineRequest(Guid AccountId, string Direction, decimal Amount, string? Memo);
public sealed record TransferRequest(Guid SourceAccountId, Guid DestinationAccountId, decimal Amount, string Currency, string Reference, string? Description);
public sealed record MintRequest(Guid DestinationAccountId, decimal Amount, string Currency, string Reason);
public sealed record BurnRequest(Guid SourceAccountId, decimal Amount, string Currency, string Reason);
public sealed record FeeRequest(Guid SourceAccountId, Guid FeeAccountId, decimal Amount, string Currency, string Reason);
public sealed record ReservePointsRequest(Guid MemberId, decimal Amount, string Currency, string Reason, DateTimeOffset ExpiresAt, string Reference, IDictionary<string, string>? Metadata);
public sealed record VestingScheduleRequest(Guid AccountId, Guid? HoldingAccountId, decimal TotalAmount, DateTimeOffset StartAt, DateTimeOffset? CliffAt, int IntervalDays, int TotalPeriods, IDictionary<string, string>? Metadata);
public sealed record VestingTickRequest(DateTimeOffset? AsOfUtc);
public sealed record SettlementRequest(string Provider, string Currency, DateTimeOffset? From, DateTimeOffset? To, IDictionary<string, string>? Metadata);
public sealed record SnapshotRequest(string Scope, string Currency, string? Notes);
