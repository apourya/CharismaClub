using Charisma.Common;
using Charisma.Common.Messaging;
using Charisma.VoucherService.Application.Vouchers;
using Charisma.VoucherService.Infrastructure;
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
builder.Services.AddMediatR(typeof(GenerateVoucherBatchHandler));
builder.Services.AddSingleton<IHasher, Sha256Hasher>();

var connectionString = builder.Configuration.GetConnectionString("VoucherDb");
if (string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddDbContext<VoucherDbContext>(options => options.UseInMemoryDatabase("vouchers"));
}
else
{
    builder.Services.AddDbContext<VoucherDbContext>(options => options.UseNpgsql(connectionString));
}

builder.Services.AddKafkaOutbox<VoucherDbContext, OutboxMessageModel>(builder.Configuration);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();

app.MapPost("/v1/vouchers/batches", async (
        HttpRequest httpRequest,
        [FromBody] GenerateVoucherBatchRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var command = new GenerateVoucherBatchCommand(
            request.CodePattern,
            request.Size,
            request.CampaignId,
            request.ExpiresAt,
            request.MaxRedemptions,
            idempotencyKey!);

        var result = await sender.Send(command);
        return result.IsSuccess
            ? Results.Created($"/v1/vouchers/batches/{result.Value!.BatchId}", result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("GenerateVoucherBatch")
    .WithOpenApi();

app.MapPost("/v1/vouchers/batches/{batchId:guid}/issue", async (
        Guid batchId,
        HttpRequest httpRequest,
        [FromBody] IssueVoucherRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new IssueVoucherToMemberCommand(batchId, request.MemberId, idempotencyKey!));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("IssueVoucherToMember")
    .WithOpenApi();

app.MapPost("/v1/vouchers/redeem", async (
        HttpRequest httpRequest,
        [FromBody] RedeemVoucherRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new RedeemVoucherCommand(request.Code, request.MemberId, idempotencyKey!));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("RedeemVoucher")
    .WithOpenApi();

app.MapPost("/v1/vouchers/revoke", async (
        HttpRequest httpRequest,
        [FromBody] RevokeVoucherRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new RevokeVoucherCommand(request.Code, request.Reason, idempotencyKey!));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("RevokeVoucher")
    .WithOpenApi();

app.MapPost("/v1/vouchers/extend", async (
        HttpRequest httpRequest,
        [FromBody] ExtendVoucherRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new ExtendVoucherExpiryCommand(request.Code, request.ExpiresAt, idempotencyKey!));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("ExtendVoucherExpiry")
    .WithOpenApi();

app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }))
    .WithName("VoucherLive");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<VoucherDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.Run();

internal sealed record GenerateVoucherBatchRequest(
    string CodePattern,
    int Size,
    Guid? CampaignId,
    DateTimeOffset? ExpiresAt,
    int MaxRedemptions);

internal sealed record IssueVoucherRequest(Guid MemberId);
internal sealed record RedeemVoucherRequest(string Code, Guid MemberId);
internal sealed record RevokeVoucherRequest(string Code, string Reason);
internal sealed record ExtendVoucherRequest(string Code, DateTimeOffset ExpiresAt);
