using System;
using System.Linq;
using System.Threading;
using Charisma.Common;
using Charisma.TokenLedgerService.Application.Ledger;
using Charisma.TokenLedgerService.Infrastructure;
using FsCheck.Xunit;
using Microsoft.EntityFrameworkCore;

namespace Charisma.CoreFlow.Tests;

public sealed class LedgerInvariantPropertyTests
{
    private readonly IHasher _hasher = new Sha256Hasher();

    [Property(MaxTest = 25)]
    public bool Mint_entries_are_always_balanced(decimal rawAmount)
    {
        var amount = Normalize(rawAmount);
        using var db = CreateDbContext();
        var handler = new MintPointsHandler(db, _hasher);

        var result = handler.Handle(new MintPointsCommand(
            Guid.NewGuid(),
            amount,
            "POINT",
            "property-mint",
            $"mint-{Guid.NewGuid():N}",
            new CorrelationContext(Guid.NewGuid(), Guid.NewGuid())),
            CancellationToken.None).GetAwaiter().GetResult();

        var journal = db.Journals.Include(x => x.Postings).Single();
        var debit = journal.Postings.Where(x => x.Direction == "DEBIT").Sum(x => x.Amount);
        var credit = journal.Postings.Where(x => x.Direction == "CREDIT").Sum(x => x.Amount);
        return result.IsSuccess && debit == credit;
    }

    [Property(MaxTest = 20)]
    public bool Capture_reservation_keeps_ledger_balanced(decimal rawAmount)
    {
        var amount = Normalize(rawAmount);
        using var db = CreateDbContext();
        var mintHandler = new MintPointsHandler(db, _hasher);
        var memberId = Guid.NewGuid();
        var idempotencyBase = Guid.NewGuid().ToString("N");

        mintHandler.Handle(new MintPointsCommand(
            memberId,
            amount,
            "POINT",
            "property-mint",
            $"mint-{idempotencyBase}",
            new CorrelationContext(Guid.NewGuid(), Guid.NewGuid())),
            CancellationToken.None).GetAwaiter().GetResult();

        var reserveHandler = new ReservePointsHandler(db, _hasher);
        var reserve = reserveHandler.Handle(new ReservePointsCommand(
            memberId,
            amount / 2,
            "POINT",
            "property-reserve",
            DateTimeOffset.UtcNow.AddMinutes(30),
            $"reserve-{idempotencyBase}",
            new CorrelationContext(Guid.NewGuid(), Guid.NewGuid())),
            CancellationToken.None).GetAwaiter().GetResult();

        var captureHandler = new CaptureReservationHandler(db, _hasher);
        var capture = captureHandler.Handle(new CaptureReservationCommand(
            reserve.Value!.ReservationId,
            $"capture-{idempotencyBase}",
            new CorrelationContext(Guid.NewGuid(), Guid.NewGuid())),
            CancellationToken.None).GetAwaiter().GetResult();

        var journal = db.Journals.Include(x => x.Postings)
            .OrderByDescending(x => x.OccurredAt)
            .First();

        var debit = journal.Postings.Where(x => x.Direction == "DEBIT").Sum(x => x.Amount);
        var credit = journal.Postings.Where(x => x.Direction == "CREDIT").Sum(x => x.Amount);

        return capture.IsSuccess && debit == credit;
    }

    private static LedgerDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<LedgerDbContext>()
            .UseInMemoryDatabase($"ledger-property-{Guid.NewGuid()}")
            .Options);

    private static decimal Normalize(decimal rawAmount)
    {
        var normalized = Math.Abs(rawAmount % 1000m);
        if (normalized < 1m)
        {
            normalized = 1m;
        }
        return decimal.Round(normalized, 2, MidpointRounding.AwayFromZero);
    }
}

