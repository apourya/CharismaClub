using System.Collections.Generic;
using System.IO;
using Charisma.Common;
using Charisma.Common.Messaging;
using Charisma.MemberService.Application.Members;
using Charisma.MemberService.Infrastructure;
using Charisma.MemberService.Infrastructure.Clients;
using MediatR;
using Microsoft.AspNetCore.Http;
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
builder.Services.AddMemberModule(builder.Configuration);
builder.Services.AddKafkaOutbox<MemberDbContext, OutboxMessageModel>(builder.Configuration);
builder.Services.AddMediatR(typeof(RegisterMemberHandler));

var ledgerBaseUrl = builder.Configuration["LedgerService:BaseUrl"] ?? "http://localhost:5088";
builder.Services.AddHttpClient<ILedgerClient, LedgerHttpClient>(client =>
{
    client.BaseAddress = new Uri(ledgerBaseUrl);
});
builder.Services.AddHttpClient<IMemberWalletClient, MemberWalletClient>(client =>
{
    client.BaseAddress = new Uri(ledgerBaseUrl);
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();
app.UseMiddleware<Charisma.Common.ExceptionHandlingMiddleware>();

// In-memory member store
var members = new List<Member> {
    new Member { Id = Guid.NewGuid(), FirstName = "John", LastName = "Doe", Email = "john@example.com" },
    new Member { Id = Guid.NewGuid(), FirstName = "Jane", LastName = "Smith", Email = "jane@example.com" },
    new Member { Id = Guid.NewGuid(), FirstName = "Alice", LastName = "Brown", Email = "alice@example.com" }
};

app.MapGet("/api/members", () => members);

app.MapGet("/api/members/search", (string? name) =>
{
    if (string.IsNullOrWhiteSpace(name)) return members;
    return members.Where(m => ($"{m.FirstName} {m.LastName}").Contains(name, StringComparison.OrdinalIgnoreCase)).ToList();
});

app.Run();

record Member(Guid Id, string FirstName, string LastName, string Email);

app.MapPost("/members/{memberId:guid}/awards", async (
        Guid memberId,
        HttpRequest httpRequest,
        [FromBody] AwardPointsRequest request,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotencyKey))
        {
            return Results.BadRequest(new { error = "Missing idempotency-key header" });
        }

        var command = new AwardPointsCommand(
            memberId,
            request.Amount,
            request.Currency,
            request.CampaignId,
            request.Reason,
            idempotencyKey!);

        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.BadRequest(result.Error);
    })
    .WithName("AwardPoints")
    .WithOpenApi();

app.MapGet("/members/{memberId:guid}", async (Guid memberId, ISender sender) =>
    {
        var result = await sender.Send(new GetMemberByIdQuery(memberId));
        return result.IsSuccess
            ? Results.Ok(result.Value)
            : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("GetMemberById")
    .WithOpenApi();

app.MapPost("/members/{memberId:guid}/kyc/documents", async (
        Guid memberId,
        HttpRequest httpRequest,
        [FromForm] string documentType,
        [FromForm] IFormFile file,
        HttpContext httpContext,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotency))
        {
            return Results.BadRequest(new { error = "Missing idempotency-key header" });
        }

        if (file is null || file.Length == 0)
        {
            return Results.BadRequest(new { error = "File is required" });
        }

        await using var memory = new MemoryStream();
        await file.CopyToAsync(memory);
        memory.Position = 0;
        var actor = httpContext.User?.Identity?.Name ?? "api";

        var command = new StartKycVerificationCommand(
            memberId,
            documentType,
            file.FileName,
            memory,
            file.ContentType,
            actor,
            idempotency!);

        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .Accepts<IFormFile>("multipart/form-data")
    .WithName("StartMemberKyc")
    .WithOpenApi();

app.MapPost("/members/{memberId:guid}/kyc/result", async (
        Guid memberId,
        HttpRequest httpRequest,
        [FromBody] KycResultRequest request,
        HttpContext httpContext,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotency))
        {
            return Results.BadRequest(new { error = "Missing idempotency-key header" });
        }

        var actor = httpContext.User?.Identity?.Name ?? "api";
        var command = new KycVerificationResultCommand(memberId, request.Approved, request.Reason, actor, idempotency!);
        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("CompleteMemberKyc")
    .WithOpenApi();

app.MapPost("/members/{memberId:guid}/tier", async (
        Guid memberId,
        HttpRequest httpRequest,
        [FromBody] AssignTierRequest request,
        HttpContext httpContext,
        ISender sender) =>
    {
        if (!httpRequest.Headers.TryGetValue(Headers.IdempotencyKey, out var idempotency))
        {
            return Results.BadRequest(new { error = "Missing idempotency-key header" });
        }

        var actor = httpContext.User?.Identity?.Name ?? "api";
        var command = new AssignTierCommand(
            memberId,
            request.Tier,
            request.TierPoints,
            request.TierExpiresAt,
            request.Reason,
            actor,
            idempotency!);

        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("AssignTier")
    .WithOpenApi();

app.MapPatch("/members/{memberId:guid}", async (
        Guid memberId,
        [FromBody] UpdateMemberRequest request,
        HttpContext httpContext,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "api";
        var command = new UpdateMemberCommand(memberId, request.Email, request.FirstName, request.LastName, request.Locale, request.MarketingOptInStatus, actor);
        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("UpdateMember")
    .WithOpenApi();

app.MapPost("/members/{memberId:guid}/link-user", async (
        Guid memberId,
        [FromBody] LinkMemberUserRequest request,
        HttpContext httpContext,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "api";
        var command = new LinkUserToMemberCommand(memberId, request.IdentityUserId, actor);
        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("LinkUserToMember")
    .WithOpenApi();

app.MapDelete("/members/{memberId:guid}/link-user", async (
        Guid memberId,
        HttpContext httpContext,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "api";
        var command = new UnlinkUserFromMemberCommand(memberId, actor);
        var result = await sender.Send(command);
        return result.IsSuccess ? Results.NoContent() : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("UnlinkUserFromMember")
    .WithOpenApi();

app.MapPost("/members/{memberId:guid}/wallet", async (
        Guid memberId,
        [FromBody] LinkWalletAccountRequest request,
        HttpContext httpContext,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "api";
        var command = new LinkWalletAccountCommand(memberId, request.WalletAccountId, actor);
        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("LinkWalletAccount")
    .WithOpenApi();

app.MapPost("/members/{memberId:guid}/referrals", async (
        Guid memberId,
        [FromBody] ReferralLinkRequest request,
        HttpContext httpContext,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "api";
        var command = new CreateReferralCommand(memberId, request.ReferralCode, actor);
        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("CreateReferral")
    .WithOpenApi();

app.MapGet("/members/{memberId:guid}/referrals", async (
        Guid memberId,
        ISender sender) =>
    {
        var result = await sender.Send(new GetReferralTreeQuery(memberId));
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("GetReferralTree")
    .WithOpenApi();

app.MapPost("/members/{memberId:guid}/attributes", async (
        Guid memberId,
        [FromBody] UpsertAttributesRequest request,
        HttpContext httpContext,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "api";
        var attrs = request.Attributes ?? new Dictionary<string, string>();
        var command = new SetMemberAttributesCommand(memberId, attrs, request.Source ?? "api", actor);
        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("SetMemberAttributes")
    .WithOpenApi();

app.MapPost("/members/{memberId:guid}/preferences", async (
        Guid memberId,
        [FromBody] UpsertPreferencesRequest request,
        HttpContext httpContext,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "api";
        var prefs = request.Preferences ?? new Dictionary<string, string>();
        var command = new SetMemberPreferencesCommand(memberId, prefs, actor);
        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("SetMemberPreferences")
    .WithOpenApi();

app.MapPost("/members/{memberId:guid}/suspend", async (
        Guid memberId,
        [FromBody] SuspensionRequest request,
        HttpContext httpContext,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "api";
        var command = new SuspendMemberCommand(memberId, request.Reason, request.ExpiresAt, actor);
        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("SuspendMember")
    .WithOpenApi();

app.MapPost("/members/{memberId:guid}/unsuspend", async (
        Guid memberId,
        HttpContext httpContext,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "api";
        var result = await sender.Send(new UnsuspendMemberCommand(memberId, actor));
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("UnsuspendMember")
    .WithOpenApi();

app.MapPost("/members/{memberId:guid}/exports", async (
        Guid memberId,
        [FromBody] ExportRequest request,
        HttpContext httpContext,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "api";
        var command = new ExportMemberDataCommand(memberId, actor, request.ExportType ?? "GDPR");
        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("ExportMemberData")
    .WithOpenApi();

app.MapPost("/members/{memberId:guid}/anonymize", async (
        Guid memberId,
        HttpContext httpContext,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "api";
        var command = new AnonymizeMemberDataCommand(memberId, actor);
        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Accepted() : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("AnonymizeMemberData")
    .WithOpenApi();

app.MapPost("/members/{memberId:guid}/tier/recalculate", async (
        Guid memberId,
        HttpContext httpContext,
        ISender sender) =>
    {
        var actor = httpContext.User?.Identity?.Name ?? "system";
        var command = new RecalculateTierCommand(memberId, actor);
        var result = await sender.Send(command);
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("RecalculateTier")
    .WithOpenApi();

app.MapGet("/members/{memberId:guid}/balances", async (
        Guid memberId,
        ISender sender) =>
    {
        var result = await sender.Send(new GetMemberBalancesQuery(memberId));
        return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.Error!.Message, statusCode: result.Error.StatusCode);
    })
    .WithName("GetMemberBalances")
    .WithOpenApi();

app.Run();

public sealed record RegisterMemberRequest(string Email, string FirstName, string LastName);
public sealed record AwardPointsRequest(decimal Amount, string Currency, Guid CampaignId, string Reason);
public sealed record KycResultRequest(bool Approved, string? Reason);
public sealed record AssignTierRequest(string Tier, decimal TierPoints, DateTimeOffset? TierExpiresAt, string Reason);
public sealed record UpdateMemberRequest(string? Email, string? FirstName, string? LastName, string? Locale, string? MarketingOptInStatus);
public sealed record LinkMemberUserRequest(Guid IdentityUserId);
public sealed record LinkWalletAccountRequest(Guid WalletAccountId);
public sealed record ReferralLinkRequest(string ReferralCode);
public sealed record UpsertAttributesRequest(IDictionary<string, string>? Attributes, string? Source);
public sealed record UpsertPreferencesRequest(IDictionary<string, string>? Preferences);
public sealed record SuspensionRequest(string Reason, DateTimeOffset? ExpiresAt);
public sealed record ExportRequest(string? ExportType);
