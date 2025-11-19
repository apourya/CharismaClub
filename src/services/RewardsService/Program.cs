using Charisma.Common;
using Charisma.Common.Messaging;
using Charisma.RewardsService.Application.Rewards;
using Charisma.RewardsService.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Serilog;
using System.Linq;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, config) =>
{
    config.ReadFrom.Configuration(ctx.Configuration)
        .Enrich.FromLogContext()
        .WriteTo.Console();
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddRewardsModule(builder.Configuration);
builder.Services.AddKafkaOutbox<RewardsDbContext, OutboxMessageModel>(builder.Configuration);
builder.Services.AddMediatR(typeof(CreateRewardHandler));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();

app.MapPost("/rewards", async (
        HttpRequest httpRequest,
        [FromBody] CreateRewardRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { error = "Missing idempotency-key header" });
        }

        var command = new CreateRewardCommand(
            request.Name,
            request.Inventory,
            request.Cost,
            request.Currency,
            idempotencyKey!);

        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Created($"/rewards/{result.Value!.RewardId}", result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("CreateReward")
    .WithOpenApi();

app.MapPatch("/rewards/{rewardId:guid}", async (
        Guid rewardId,
        HttpRequest httpRequest,
        [FromBody] UpdateRewardRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { error = "Missing idempotency-key header" });
        }

        var command = new UpdateRewardCommand(
            rewardId,
            request.Name,
            request.Description,
            request.Category,
            request.ImageUrl,
            request.Status,
            request.EligibilityRules,
            request.Metadata,
            idempotencyKey!);

        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("UpdateReward")
    .WithOpenApi();

app.MapPost("/rewards/{rewardId:guid}/inventory", async (
        Guid rewardId,
        HttpRequest httpRequest,
        [FromBody] AdjustInventoryRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { error = "Missing idempotency-key header" });
        }

        var command = new AdjustRewardInventoryCommand(
            rewardId,
            request.Delta,
            request.Reason,
            idempotencyKey!);

        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("AdjustRewardInventory")
    .WithOpenApi();

app.MapGet("/rewards", async (RewardsDbContext dbContext, CancellationToken cancellationToken) =>
    {
        var rewards = await dbContext.Rewards
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new RewardSummary(r.Id, r.Name, r.Inventory, r.Cost, r.Currency))
            .ToListAsync(cancellationToken);

        return Results.Ok(rewards);
    })
    .WithName("ListRewards")
    .WithOpenApi();

app.MapPost("/rewards/{rewardId:guid}/reservations", async (
        Guid rewardId,
        HttpRequest httpRequest,
        [FromBody] ReserveRewardRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { error = "Missing idempotency-key header" });
        }

        var command = new ReserveRewardCommand(
            rewardId,
            request.MemberId,
            request.Quantity,
            request.Reason,
            request.ExpiresAt,
            idempotencyKey!);

        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("ReserveReward")
    .WithOpenApi();

app.MapPost("/rewards/bundles", async (
        HttpRequest httpRequest,
        [FromBody] CreateBundleRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { error = "Missing idempotency-key header" });
        }

        var command = new CreateRewardBundleCommand(
            request.Name,
            request.Description,
            request.Currency,
            request.TotalCost,
            request.Items,
            request.Metadata,
            idempotencyKey!);

        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("CreateRewardBundle")
    .WithOpenApi();

app.MapPatch("/rewards/bundles/{bundleId:guid}", async (
        Guid bundleId,
        HttpRequest httpRequest,
        [FromBody] UpdateBundleRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { error = "Missing idempotency-key header" });
        }

        var command = new UpdateRewardBundleCommand(
            bundleId,
            request.Name,
            request.Description,
            request.Status,
            request.Items,
            request.Metadata,
            idempotencyKey!);

        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("UpdateRewardBundle")
    .WithOpenApi();

app.MapPost("/reservations/{reservationId:guid}/redeem", async (
        Guid reservationId,
        HttpRequest httpRequest,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { error = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new RedeemRewardCommand(reservationId, idempotencyKey!));
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("RedeemReward")
    .WithOpenApi();

app.MapPost("/reservations/{reservationId:guid}/fulfill", async (
        Guid reservationId,
        HttpRequest httpRequest,
        [FromBody] FulfillRewardRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { error = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new FulfillRewardCommand(
            reservationId,
            request.Provider,
            request.TrackingCode,
            request.Payload,
            idempotencyKey!));

        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("FulfillRewardReservation")
    .WithOpenApi();

app.MapPost("/reservations/{reservationId:guid}/cancel", async (
        Guid reservationId,
        HttpRequest httpRequest,
        [FromBody] CancelReservationRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { error = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new CancelRewardReservationCommand(
            reservationId,
            request.Reason,
            idempotencyKey!));

        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("CancelRewardReservation")
    .WithOpenApi();

app.MapPost("/reservations/{reservationId:guid}/fulfillment/cancel", async (
        Guid reservationId,
        HttpRequest httpRequest,
        [FromBody] CancelFulfillmentRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { error = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new CancelFulfillmentCommand(reservationId, request.Reason, idempotencyKey!));
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("CancelRewardFulfillment")
    .WithOpenApi();

app.Run();

public sealed record CreateRewardRequest(string Name, int Inventory, decimal Cost, string Currency);
public sealed record UpdateRewardRequest(
    string Name,
    string? Description,
    string? Category,
    string? ImageUrl,
    string? Status,
    IDictionary<string, string>? EligibilityRules,
    IDictionary<string, string>? Metadata);
public sealed record AdjustInventoryRequest(int Delta, string Reason);
public sealed record ReserveRewardRequest(Guid MemberId, int Quantity, string Reason, DateTimeOffset ExpiresAt);
public sealed record CreateBundleRequest(string Name, string Description, string Currency, decimal TotalCost, IDictionary<Guid, int> Items, IDictionary<string, string>? Metadata);
public sealed record UpdateBundleRequest(string? Name, string? Description, string? Status, IDictionary<Guid, int>? Items, IDictionary<string, string>? Metadata);
public sealed record CancelReservationRequest(string Reason);
public sealed record FulfillRewardRequest(string Provider, string? TrackingCode, IDictionary<string, string>? Payload);
public sealed record CancelFulfillmentRequest(string Reason);
// Removed: now using shared RewardSummary from Charisma.Contracts.SharedDtosAndEvents
