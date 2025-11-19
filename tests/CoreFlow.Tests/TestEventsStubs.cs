using System;
using System.Collections.Generic;
using Charisma.Contracts.Events;

namespace CoreFlow.Tests
{
    public static class TestEventsStubs
    {
        public static JournalEntryPostedEvent DummyJournalEntryPostedEvent()
        {
            return new JournalEntryPostedEvent(
                Guid.NewGuid(),
                "journal-1",
                "member-1",
                100m,
                new List<LedgerPostingDto>(),
                DateTimeOffset.UtcNow,
                "reason"
            );
        }

        public static ReservationCreatedEvent DummyReservationCreatedEvent()
        {
            return new ReservationCreatedEvent(
                Guid.NewGuid(),
                Guid.NewGuid(),
                100m,
                "USD",
                "reason",
                DateTimeOffset.UtcNow,
                "idemp-1"
            );
        }
    }
}
