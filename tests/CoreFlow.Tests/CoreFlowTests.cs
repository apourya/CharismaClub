using System;
using System.Threading;
using System.Threading.Tasks;
using Charisma.Common;
using Charisma.Contracts.Events;
using Charisma.MemberService.Application.Members;
using Charisma.MemberService.Infrastructure;
using Charisma.RewardsService.Application.Rewards;
using Charisma.RewardsService.Infrastructure;
using Charisma.TokenLedgerService.Application.Ledger;
using Charisma.TokenLedgerService.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

using RewardsLedgerClient = Charisma.RewardsService.Application.Ledger.ILedgerClient;
using MemberLedgerClient = Charisma.MemberService.Application.Members.ILedgerClient;
using RewardsRedeemCommand = Charisma.RewardsService.Application.Rewards.RedeemRewardCommand;

namespace Charisma.CoreFlow.Tests;

public class CoreFlowTests : IDisposable
{
    private readonly MemberDbContext _memberDbContext;
    private readonly LedgerDbContext _ledgerDbContext;
    private readonly RewardsDbContext _rewardsDbContext;
    private readonly IHasher _hasher = new Sha256Hasher();
    private readonly InProcessLedgerClient _inProcessLedgerClient;

    public CoreFlowTests()
    {
        _memberDbContext = new MemberDbContext(
            new DbContextOptionsBuilder<MemberDbContext>()
                .UseInMemoryDatabase($"member-tests-{Guid.NewGuid()}")
                .Options);

        _ledgerDbContext = new LedgerDbContext(
            new DbContextOptionsBuilder<LedgerDbContext>()
                .UseInMemoryDatabase($"ledger-tests-{Guid.NewGuid()}")
                .Options);

        _rewardsDbContext = new RewardsDbContext(
            new DbContextOptionsBuilder<RewardsDbContext>()
                .UseInMemoryDatabase($"rewards-tests-{Guid.NewGuid()}")
                .Options);

        _inProcessLedgerClient = new InProcessLedgerClient(_ledgerDbContext, _hasher);
    }

    [Fact]
    public async Task Register_award_reserve_and_redeem_reward_successfully()
    {
        var registerHandler = new RegisterMemberHandler(_memberDbContext, _hasher);
        var registerResult = await registerHandler.Handle(new RegisterMemberCommand(
            "member@test.dev",
            "Test",
            "Member",
            "idemp-register"), CancellationToken.None);

        Assert.True(registerResult.IsSuccess, "member registration should succeed");
        var memberId = registerResult.Value!.MemberId;

        var awardHandler = new AwardPointsHandler(_inProcessLedgerClient);
        var awardResult = await awardHandler.Handle(new AwardPointsCommand(
            memberId,
            150,
            "POINT",
            Guid.NewGuid(),
            "welcome bonus",
            "award-idemp"), CancellationToken.None);

        Assert.True(awardResult.IsSuccess, "minting points should work");

        var createRewardHandler = new CreateRewardHandler(_rewardsDbContext, _hasher);
        var rewardResult = await createRewardHandler.Handle(new CreateRewardCommand(
            "Charisma Hoodie",
            25,
            50,
            "POINT",
            "reward-create"), CancellationToken.None);

        Assert.True(rewardResult.IsSuccess, "reward creation should succeed");
        var rewardId = rewardResult.Value!.RewardId;

        var reserveHandler = new ReserveRewardHandler(_rewardsDbContext, _hasher, _inProcessLedgerClient);
        var reserveResult = await reserveHandler.Handle(new ReserveRewardCommand(
            rewardId,
            memberId,
            2,
            "Hoodie x2",
            DateTimeOffset.UtcNow.AddHours(1),
            "reserve-idemp"), CancellationToken.None);

        Assert.True(reserveResult.IsSuccess, "reservation should succeed");
        Assert.Equal(100, reserveResult.Value!.TotalCost);
        Assert.Equal("ACTIVE", reserveResult.Value.Status);
        Assert.Equal(2, reserveResult.Value.Quantity);

        var redeemHandler = new RedeemRewardHandler(_rewardsDbContext, _hasher, _inProcessLedgerClient);
        var redeemResult = await redeemHandler.Handle(new RewardsRedeemCommand(
            reserveResult.Value.ReservationId,
            "redeem-idemp"), CancellationToken.None);

        Assert.True(redeemResult.IsSuccess, "redemption should succeed");
        Assert.NotEqual(Guid.Empty, redeemResult.Value!.CaptureJournalId);

        var ledgerReservation = await _ledgerDbContext.Reservations.FirstAsync(x => x.Id == reserveResult.Value.LedgerReservationId);
        Assert.Equal("CAPTURED", ledgerReservation.Status);

        var rewardReservation = await _rewardsDbContext.Reservations.FirstAsync(x => x.Id == reserveResult.Value.ReservationId);
        Assert.Equal("CAPTURED", rewardReservation.Status);
        Assert.Equal(100, rewardReservation.TotalCost);
        Assert.NotNull(rewardReservation.RedeemedAt);
    }

    [Fact]
    public async Task Cancelling_reservation_releases_inventory_and_ledger_hold()
    {
        var registerHandler = new RegisterMemberHandler(_memberDbContext, _hasher);
        var memberResult = await registerHandler.Handle(new RegisterMemberCommand(
            "cancel@test.dev",
            "Cancel",
            "Case",
            "idemp-cancel-register"), CancellationToken.None);
        var memberId = memberResult.Value!.MemberId;

        var awardHandler = new AwardPointsHandler(_inProcessLedgerClient);
        var awardResult = await awardHandler.Handle(new AwardPointsCommand(
            memberId,
            80,
            "POINT",
            Guid.NewGuid(),
            "cancel scenario",
            "award-cancel"), CancellationToken.None);
        Assert.True(awardResult.IsSuccess);

        var createRewardHandler = new CreateRewardHandler(_rewardsDbContext, _hasher);
        var rewardResult = await createRewardHandler.Handle(new CreateRewardCommand(
            "Charisma Cap",
            10,
            40,
            "POINT",
            "reward-cancel"), CancellationToken.None);
        var rewardId = rewardResult.Value!.RewardId;

        var reserveHandler = new ReserveRewardHandler(_rewardsDbContext, _hasher, _inProcessLedgerClient);
        var reserveResult = await reserveHandler.Handle(new ReserveRewardCommand(
            rewardId,
            memberId,
            1,
            "Cap x1",
            DateTimeOffset.UtcNow.AddMinutes(30),
            "reserve-cancel"), CancellationToken.None);
        Assert.True(reserveResult.IsSuccess);

        var cancelHandler = new CancelRewardReservationHandler(_rewardsDbContext, _inProcessLedgerClient, _hasher);
        var cancelResult = await cancelHandler.Handle(new CancelRewardReservationCommand(
            reserveResult.Value!.ReservationId,
            "member changed mind",
            "cancel-reservation"), CancellationToken.None);

        Assert.True(cancelResult.IsSuccess, "cancellation should succeed");

        var ledgerReservation = await _ledgerDbContext.Reservations.FirstAsync(x => x.Id == reserveResult.Value.LedgerReservationId);
        Assert.Equal("RELEASED", ledgerReservation.Status);

        var reward = await _rewardsDbContext.Rewards.FirstAsync(x => x.Id == rewardId);
        Assert.Equal(10, reward.Inventory);
    }

    public void Dispose()
    {
        _memberDbContext.Dispose();
        _ledgerDbContext.Dispose();
        _rewardsDbContext.Dispose();
    }

    [Fact]
    public async Task Ledger_reservation_rejects_when_insufficient_funds()
    {
        var memberId = Guid.NewGuid();
        var mintHandler = new MintPointsHandler(_ledgerDbContext, _hasher);
        await mintHandler.Handle(new MintPointsCommand(
            memberId,
            25,
            "POINT",
            "seed points",
            "mint-seed",
            new CorrelationContext(Guid.NewGuid(), Guid.NewGuid())), CancellationToken.None);

        var reserveHandler = new ReservePointsHandler(_ledgerDbContext, _hasher);
        var result = await reserveHandler.Handle(new ReservePointsCommand(
            memberId,
            50,
            "POINT",
            "too much",
            DateTimeOffset.UtcNow.AddMinutes(5),
            "reserve-overdraft",
            new CorrelationContext(Guid.NewGuid(), Guid.NewGuid())), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal("ERR_INSUFFICIENT_FUNDS", result.Error?.Code);
    }

    private sealed class InProcessLedgerClient :
        MemberLedgerClient,
        RewardsLedgerClient
    {
        private readonly LedgerDbContext _dbContext;
        private readonly IHasher _hasher;

        public InProcessLedgerClient(LedgerDbContext dbContext, IHasher hasher)
        {
            _dbContext = dbContext;
            _hasher = hasher;
        }

        public Task<Result<JournalEntryPostedEvent>> MintAsync(Guid memberId, decimal amount, string currency, string reason, string idempotencyKey, CancellationToken cancellationToken)
        {
            var handler = new MintPointsHandler(_dbContext, _hasher);
            return handler.Handle(new MintPointsCommand(
                memberId,
                amount,
                currency,
                reason,
                idempotencyKey,
                new CorrelationContext(Guid.NewGuid(), Guid.NewGuid())), cancellationToken);
        }

        public Task<Result<ReservationCreatedEvent>> ReserveAsync(Guid memberId, decimal amount, string currency, string reason, DateTimeOffset expiresAt, string idempotencyKey, CancellationToken cancellationToken)
        {
            var handler = new ReservePointsHandler(_dbContext, _hasher);
            return handler.Handle(new ReservePointsCommand(
                memberId,
                amount,
                currency,
                reason,
                expiresAt,
                idempotencyKey,
                new CorrelationContext(Guid.NewGuid(), Guid.NewGuid())), cancellationToken);
        }

        Task<Result<ReservationCreatedEvent>> RewardsLedgerClient.ReservePointsAsync(Guid memberId, decimal amount, string currency, string reason, DateTimeOffset expiresAt, string idempotencyKey, CancellationToken cancellationToken)
            => ReserveAsync(memberId, amount, currency, reason, expiresAt, idempotencyKey, cancellationToken);

        public Task<Result<JournalEntryPostedEvent>> CaptureReservationAsync(Guid reservationId, string idempotencyKey, CancellationToken cancellationToken)
        {
            var handler = new CaptureReservationHandler(_dbContext, _hasher);
            return handler.Handle(new CaptureReservationCommand(reservationId, idempotencyKey, new CorrelationContext(Guid.NewGuid(), Guid.NewGuid())), cancellationToken);
        }

        Task<Result<ReservationReleasedEvent>> RewardsLedgerClient.ReleaseReservationAsync(Guid reservationId, string idempotencyKey, CancellationToken cancellationToken)
        {
            var handler = new ReleaseReservationHandler(_dbContext, _hasher);
            return handler.Handle(new ReleaseReservationCommand(reservationId, idempotencyKey, new CorrelationContext(Guid.NewGuid(), Guid.NewGuid())), cancellationToken);
        }
    }
}


