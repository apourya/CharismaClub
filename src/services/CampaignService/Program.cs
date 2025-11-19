using Charisma.CampaignService.Application.Campaigns;
using Charisma.CampaignService.Infrastructure;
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
builder.Services.AddMediatR(typeof(CreateCampaignHandler));
builder.Services.AddSingleton<IHasher, Sha256Hasher>();

var connectionString = builder.Configuration.GetConnectionString("CampaignDb");
if (string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddDbContext<CampaignDbContext>(options => options.UseInMemoryDatabase("campaigns"));
}
else
{
    builder.Services.AddDbContext<CampaignDbContext>(options => options.UseNpgsql(connectionString));
}

builder.Services.AddKafkaOutbox<CampaignDbContext, OutboxMessageModel>(builder.Configuration);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();

app.MapPost("/v1/campaigns", async (
        HttpRequest httpRequest,
        [FromBody] CreateCampaignRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var command = new CreateCampaignCommand(
            request.Name,
            request.Description,
            request.Budget,
            request.Currency ?? "POINT",
            request.Segment ?? "ALL",
            request.RewardAmount,
            idempotencyKey!);

        var result = await sender.Send(command);
        return result.IsSuccess
            ? Results.Created($"/v1/campaigns/{result.Value!.CampaignId}", result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("CreateCampaign")
    .WithOpenApi();

app.MapPost("/v1/campaigns/{campaignId:guid}/start", async (
        Guid campaignId,
        HttpRequest httpRequest,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new StartCampaignCommand(campaignId, idempotencyKey!));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("StartCampaign")
    .WithOpenApi();

app.MapPost("/v1/campaigns/{campaignId:guid}/trigger", async (
        Guid campaignId,
        HttpRequest httpRequest,
        [FromBody] TriggerCampaignRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new TriggerCampaignCommand(campaignId, request.MemberId, idempotencyKey!));
        return result.IsSuccess
            ? Results.Accepted($"/v1/campaigns/{campaignId}/triggers/{result.Value!.TriggerId}", result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("TriggerCampaign")
    .WithOpenApi();

app.MapPatch("/v1/campaigns/{campaignId:guid}", async (
        Guid campaignId,
        HttpRequest httpRequest,
        [FromBody] UpdateCampaignRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var command = new UpdateCampaignCommand(
            campaignId,
            request.Name,
            request.Description,
            request.Budget,
            request.Segment,
            request.RewardAmount,
            idempotencyKey!);

        var result = await sender.Send(command);
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("UpdateCampaign")
    .WithOpenApi();

app.MapPost("/v1/campaigns/{campaignId:guid}/stop", async (
        Guid campaignId,
        HttpRequest httpRequest,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new StopCampaignCommand(campaignId, idempotencyKey!));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("StopCampaign")
    .WithOpenApi();

app.MapPost("/v1/campaigns/{campaignId:guid}/budget", async (
        Guid campaignId,
        HttpRequest httpRequest,
        [FromBody] SetCampaignBudgetRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new SetCampaignBudgetCommand(campaignId, request.Budget, idempotencyKey!));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("SetCampaignBudget")
    .WithOpenApi();

app.MapPost("/v1/campaigns/{campaignId:guid}/simulate", async (
        Guid campaignId,
        HttpRequest httpRequest,
        [FromBody] SimulateCampaignRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { code = "ERR_IDEMPOTENCY_REQUIRED", message = "Missing idempotency-key header" });
        }

        var result = await sender.Send(new SimulateCampaignCommand(campaignId, request.SampleSize, idempotencyKey!));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("SimulateCampaign")
    .WithOpenApi();

app.MapGet("/v1/campaigns", async (
        [FromQuery] string? status,
        CampaignDbContext dbContext,
        CancellationToken cancellationToken) =>
    {
        var query = dbContext.Campaigns.AsQueryable();
        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(c => c.Status == status.ToUpperInvariant());
        }

        var items = await query
            .OrderByDescending(c => c.CreatedAt)
            .Take(50)
            .Select(c => new CampaignSummary(
                c.Id,
                c.Name,
                c.Status,
                c.Budget,
                c.CostCurrency,
                c.RewardAmount,
                c.CreatedAt))
            .ToListAsync(cancellationToken);

        return Results.Ok(items);
    })
    .WithName("ListCampaigns")
    .WithOpenApi();

app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }))
    .WithName("CampaignLive");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<CampaignDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.Run();

internal sealed record CreateCampaignRequest(
    string Name,
    string Description,
    decimal Budget,
    string? Currency,
    string? Segment,
    decimal RewardAmount);

internal sealed record TriggerCampaignRequest(Guid MemberId);
internal sealed record UpdateCampaignRequest(string Name, string Description, decimal Budget, string Segment, decimal RewardAmount);
internal sealed record SetCampaignBudgetRequest(decimal Budget);
internal sealed record SimulateCampaignRequest(int SampleSize);
// Removed: now using shared CampaignSummary from Charisma.Contracts.SharedDtosAndEvents
