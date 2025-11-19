using System.Text;
using System.Text.Json;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.MemberService.Infrastructure;
using Charisma.MemberService.Infrastructure.Projections;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Charisma.MemberService.Application.Members;

public sealed record RegisterMemberCommand(
    string Email,
    string FirstName,
    string LastName,
    string IdempotencyKey,
    Guid? IdentityUserId = null,
    Guid? WalletAccountId = null,
    string? Locale = "en-US",
    string? ReferralCode = null) : IRequest<Result<MemberDto>>;

public sealed record MemberDto(
    Guid MemberId,
    string Email,
    string FirstName,
    string LastName,
    string Tier,
    string ReferralCode);

public sealed class RegisterMemberHandler : IRequestHandler<RegisterMemberCommand, Result<MemberDto>>
{
    private readonly MemberDbContext _dbContext;
    private readonly IHasher _hasher;
    private readonly IMemberProjectionWriter _projectionWriter;

    public RegisterMemberHandler(MemberDbContext dbContext, IHasher hasher, IMemberProjectionWriter projectionWriter)
    {
        _dbContext = dbContext;
        _hasher = hasher;
        _projectionWriter = projectionWriter;
    }

    public async Task<Result<MemberDto>> Handle(RegisterMemberCommand request, CancellationToken cancellationToken)
    {
        var hash = _hasher.ComputeHash($"{request.Email}:{request.IdempotencyKey}");
        var existingRecord = await _dbContext.IdempotencyRecords.FirstOrDefaultAsync(x =>
            x.Key == request.IdempotencyKey &&
            x.Service == "member_register", cancellationToken);

        if (existingRecord is not null)
        {
            if (existingRecord.Hash != hash)
                return Result<MemberDto>.Failure(Error.Conflict("Idempotency hash mismatch"));

            if (!string.IsNullOrWhiteSpace(existingRecord.ResponsePayload))
            {
                var dto = JsonSerializer.Deserialize<MemberDto>(existingRecord.ResponsePayload);
                if (dto is not null)
                {
                    return Result<MemberDto>.Success(dto);
                }
            }
        }
        else
        {
            _dbContext.IdempotencyRecords.Add(new IdempotencyRecordModel
            {
                Key = request.IdempotencyKey,
                Service = "member_register",
                Hash = hash,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var alreadyExists = await _dbContext.Members.AnyAsync(x => x.Email == request.Email.ToLower(), cancellationToken);
        if (alreadyExists)
        {
            return Result<MemberDto>.Failure(Error.Conflict("Email already registered"));
        }

        var member = new MemberModel
        {
            Id = Guid.NewGuid(),
            Email = request.Email.ToLowerInvariant(),
            FirstName = request.FirstName,
            LastName = request.LastName,
            Status = "ACTIVE",
            KycStatus = "NOT_STARTED",
            Tier = "BRONZE",
            ReferralCode = $"REF-{Guid.NewGuid().ToString()[..8]}",
            CreatedAt = DateTimeOffset.UtcNow,
            IdentityUserId = request.IdentityUserId,
            WalletAccountId = request.WalletAccountId,
            Locale = request.Locale ?? "en-US"
        };

        if (!string.IsNullOrWhiteSpace(request.ReferralCode))
        {
            var referrer = await _dbContext.Members.FirstOrDefaultAsync(x => x.ReferralCode == request.ReferralCode, cancellationToken);
            if (referrer is not null && referrer.Id != member.Id)
            {
                member.ReferredByMemberId = referrer.Id;
            }
        }

        await _dbContext.Members.AddAsync(member, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _dbContext.OutboxMessages.Add(new OutboxMessageModel
        {
            Id = Guid.NewGuid(),
            EventType = nameof(MemberRegisteredEvent),
            Payload = JsonSerializer.Serialize(new MemberRegisteredEvent(member.Id, member.Email, member.CreatedAt)),
            OccurredAt = DateTimeOffset.UtcNow,
            Topic = "members.registered"
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        var dtoResult = new MemberDto(member.Id, member.Email, member.FirstName, member.LastName, member.Tier, member.ReferralCode);

        var record = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Key == request.IdempotencyKey && x.Service == "member_register", cancellationToken);

        record.CompletedAt = DateTimeOffset.UtcNow;
        record.ResponsePayload = JsonSerializer.Serialize(dtoResult);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var attributes = await _dbContext.Attributes.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        var preferences = await _dbContext.Preferences.Where(x => x.MemberId == member.Id).ToListAsync(cancellationToken);
        await _projectionWriter.UpsertAsync(member, attributes, preferences, cancellationToken);

        return Result<MemberDto>.Success(dtoResult);
    }
}

public interface ILedgerClient
{
    Task<Result<JournalEntryPostedEvent>> MintAsync(Guid memberId, decimal amount, string currency, string reason, string idempotencyKey, CancellationToken cancellationToken);
    Task<Result<ReservationCreatedEvent>> ReserveAsync(Guid memberId, decimal amount, string currency, string reason, DateTimeOffset expiresAt, string idempotencyKey, CancellationToken cancellationToken);
}

public sealed class LedgerHttpClient : ILedgerClient
{
    private readonly HttpClient _httpClient;

    public LedgerHttpClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<Result<JournalEntryPostedEvent>> MintAsync(Guid memberId, decimal amount, string currency, string reason, string idempotencyKey, CancellationToken cancellationToken)
    {
        var request = new
        {
            MemberId = memberId,
            Amount = amount,
            Currency = currency,
            Reason = reason
        };

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "/ledger/mint");
        httpRequest.Content = new StringContent(JsonSerializer.Serialize(request), Encoding.UTF8, "application/json");
        httpRequest.Headers.Add(Headers.IdempotencyKey, idempotencyKey);

        var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return Result<JournalEntryPostedEvent>.Failure(Error.Validation($"Ledger rejected mint: {response.StatusCode}"));
        }

        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        var dto = JsonSerializer.Deserialize<JournalEntryPostedEvent>(content, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });
        return dto is null
            ? Result<JournalEntryPostedEvent>.Failure(Error.Validation("Ledger payload empty"))
            : Result<JournalEntryPostedEvent>.Success(dto);
    }

    public async Task<Result<ReservationCreatedEvent>> ReserveAsync(Guid memberId, decimal amount, string currency, string reason, DateTimeOffset expiresAt, string idempotencyKey, CancellationToken cancellationToken)
    {
        var payload = new
        {
            MemberId = memberId,
            Amount = amount,
            Currency = currency,
            Reason = reason,
            ExpiresAt = expiresAt
        };

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "/ledger/reservations");
        httpRequest.Headers.Add(Headers.IdempotencyKey, idempotencyKey);
        httpRequest.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return Result<ReservationCreatedEvent>.Failure(Error.Validation($"Ledger rejected reservation: {response.StatusCode}"));
        }

        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        var dto = JsonSerializer.Deserialize<ReservationCreatedEvent>(content, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });
        return dto is null
            ? Result<ReservationCreatedEvent>.Failure(Error.Validation("Ledger payload empty"))
            : Result<ReservationCreatedEvent>.Success(dto);
    }
}

