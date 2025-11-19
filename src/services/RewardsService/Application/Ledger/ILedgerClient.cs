using Charisma.Common;
using Charisma.Contracts.Events;

namespace Charisma.RewardsService.Application.Ledger;

public interface ILedgerClient
{
    Task<Result<ReservationCreatedEvent>> ReservePointsAsync(Guid memberId, decimal amount, string currency, string reason, DateTimeOffset expiresAt, string idempotencyKey, CancellationToken cancellationToken);
    Task<Result<JournalEntryPostedEvent>> CaptureReservationAsync(Guid reservationId, string idempotencyKey, CancellationToken cancellationToken);
    Task<Result<ReservationReleasedEvent>> ReleaseReservationAsync(Guid reservationId, string idempotencyKey, CancellationToken cancellationToken);
}


