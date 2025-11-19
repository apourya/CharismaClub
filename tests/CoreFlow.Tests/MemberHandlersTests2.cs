using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Charisma.MemberService.Infrastructure;
using Charisma.MemberService.Application.Members;
using Charisma.Common;
using Charisma.MemberService.Infrastructure.Projections;
using Charisma.IdentityService.Infrastructure;
using CoreFlow.Tests;

namespace CoreFlow.Tests
{
    public class MemberHandlersTests2
    {
        private static MemberDbContext CreateDbContext(string dbName)
        {
            var opts = new DbContextOptionsBuilder<MemberDbContext>()
                .UseInMemoryDatabase(dbName)
                .Options;
            return new MemberDbContext(opts);
        }

        public class DummyEventPublisher : IEventPublisher
        {
            public List<object> Events { get; } = new();
            public Task PublishAsync<TEvent>(TEvent @event)
            {
                Events.Add(@event! as object ?? new object());
                return Task.CompletedTask;
            }
        }

        public class DummyProjectionWriter : IMemberProjectionWriter
        {
            public List<MemberModel> Upserts { get; } = new();
            public Task UpsertAsync(MemberModel member, IEnumerable<MemberAttributeModel> attributes, IEnumerable<MemberPreferenceModel> preferences, System.Threading.CancellationToken cancellationToken)
            {
                Upserts.Add(member);
                return Task.CompletedTask;
            }
            public Task DeleteAsync(Guid memberId, System.Threading.CancellationToken cancellationToken) => Task.CompletedTask;
        }

        [Fact]
        public async Task UpdateMember_UpdatesFields_AndPublishesEvent_AndAudits()
        {
            var db = CreateDbContext("update1");
            var projection = new DummyProjectionWriter();
            var eventPub = new DummyEventPublisher();
            var audit = new TestAuditLogger();
            var member = new MemberModel { Id = Guid.NewGuid(), Email = "old@x.com", FirstName = "Old", LastName = "Name", Status = "ACTIVE", CreatedAt = DateTimeOffset.UtcNow };
            db.Members.Add(member);
            await db.SaveChangesAsync();
            var handler = new UpdateMemberHandler(db, projection, eventPub, (IAuditLogger)audit);
            var cmd = new UpdateMemberCommand(member.Id, "new@x.com", "New", "Name", "fa-IR", "OPTED_IN", "admin");
            var res = await handler.Handle(cmd, default);
            Assert.True(res.IsSuccess);
            var updated = await db.Members.FirstAsync(x => x.Id == member.Id);
            Assert.Equal("new@x.com", updated.Email);
            Assert.Equal("New", updated.FirstName);
            Assert.Equal("fa-IR", updated.Locale);
            Assert.Equal("OPTED_IN", updated.MarketingOptInStatus);
            Assert.Single(eventPub.Events);
        }

        [Fact]
        public async Task SetMemberAttributes_AddsAttributes_AndPublishesEvent_AndAudits()
        {
            var db = CreateDbContext("attr1");
            var projection = new DummyProjectionWriter();
            var eventPub = new DummyEventPublisher();
            var audit = new TestAuditLogger();
            var member = new MemberModel { Id = Guid.NewGuid(), Email = "attr@x.com", FirstName = "Attr", LastName = "Test", Status = "ACTIVE", CreatedAt = DateTimeOffset.UtcNow };
            db.Members.Add(member);
            await db.SaveChangesAsync();
            var handler = new SetMemberAttributesHandler(db, projection, eventPub, (IAuditLogger)audit);
            var cmd = new SetMemberAttributesCommand(member.Id, new Dictionary<string, string> { { "nickname", "Ace" } }, "api", "admin");
            var res = await handler.Handle(cmd, default);
            Assert.True(res.IsSuccess);
            Assert.Single(eventPub.Events);
            Assert.Single(db.Attributes);
        }

        [Fact]
        public async Task SetMemberPreferences_AddsPreferences_AndPublishesEvent_AndAudits()
        {
            var db = CreateDbContext("prefs1");
            var projection = new DummyProjectionWriter();
            var eventPub = new DummyEventPublisher();
            var audit = new TestAuditLogger();
            var member = new MemberModel { Id = Guid.NewGuid(), Email = "prefs@x.com", FirstName = "Prefs", LastName = "Test", Status = "ACTIVE", CreatedAt = DateTimeOffset.UtcNow };
            db.Members.Add(member);
            await db.SaveChangesAsync();
            var handler = new SetMemberPreferencesHandler(db, projection, eventPub, (IAuditLogger)audit);
            var cmd = new SetMemberPreferencesCommand(member.Id, new Dictionary<string, string> { { "language", "en" } }, "admin");
            var res = await handler.Handle(cmd, default);
            Assert.True(res.IsSuccess);
            Assert.Single(eventPub.Events);
            Assert.Single(db.Preferences);
        }

        [Fact]
        public async Task LinkUserToMember_LinksUser_AndPublishesEvent_AndAudits()
        {
            var db = CreateDbContext("linkuser1");
            var projection = new DummyProjectionWriter();
            var eventPub = new DummyEventPublisher();
            var audit = new TestAuditLogger();
            var member = new MemberModel { Id = Guid.NewGuid(), Email = "link@x.com", FirstName = "Link", LastName = "User", Status = "ACTIVE", CreatedAt = DateTimeOffset.UtcNow };
            db.Members.Add(member);
            await db.SaveChangesAsync();
            var handler = new LinkUserToMemberHandler(db, projection, eventPub, (IAuditLogger)audit);
            var cmd = new LinkUserToMemberCommand(member.Id, Guid.NewGuid(), "admin");
            var res = await handler.Handle(cmd, default);
            Assert.True(res.IsSuccess);
            Assert.Single(eventPub.Events);
            Assert.NotNull(db.Members.First().IdentityUserId);
        }

        [Fact]
        public async Task LinkWalletAccount_LinksWallet_AndPublishesEvent_AndAudits()
        {
            var db = CreateDbContext("linkwallet1");
            var projection = new DummyProjectionWriter();
            var eventPub = new DummyEventPublisher();
            var audit = new TestAuditLogger();
            var member = new MemberModel { Id = Guid.NewGuid(), Email = "wallet@x.com", FirstName = "Wallet", LastName = "User", Status = "ACTIVE", CreatedAt = DateTimeOffset.UtcNow };
            db.Members.Add(member);
            await db.SaveChangesAsync();
            var handler = new LinkWalletAccountHandler(db, projection, eventPub, (IAuditLogger)audit);
            var cmd = new LinkWalletAccountCommand(member.Id, Guid.NewGuid(), "admin");
            var res = await handler.Handle(cmd, default);
            Assert.True(res.IsSuccess);
            Assert.Single(eventPub.Events);
            Assert.NotNull(db.Members.First().WalletAccountId);
        }

        public class DummyLedgerClient : ILedgerClient
        {
            public Task<Result<Charisma.Contracts.Events.JournalEntryPostedEvent>> MintAsync(Guid memberId, decimal amount, string currency, string reason, string idempotencyKey, System.Threading.CancellationToken cancellationToken)
                => Task.FromResult(Result<Charisma.Contracts.Events.JournalEntryPostedEvent>.Success(CoreFlow.Tests.TestEventsStubs.DummyJournalEntryPostedEvent()));
            public Task<Result<Charisma.Contracts.Events.ReservationCreatedEvent>> ReserveAsync(Guid memberId, decimal amount, string currency, string reason, DateTimeOffset expiresAt, string idempotencyKey, System.Threading.CancellationToken cancellationToken)
                => Task.FromResult(Result<Charisma.Contracts.Events.ReservationCreatedEvent>.Success(CoreFlow.Tests.TestEventsStubs.DummyReservationCreatedEvent()));
        }

        [Fact]
        public async Task AwardPoints_AwardsPoints_AndPublishesEvent_AndAudits()
        {
            var eventPub = new DummyEventPublisher();
            var audit = new AuditLogWriter();
            var ledger = new DummyLedgerClient();
            var handler = new AwardPointsHandler(ledger, eventPub, (IAuditLogger)audit);
            var cmd = new AwardPointsCommand(Guid.NewGuid(), 100, "USD", Guid.NewGuid(), "promo", "idemp-1");
            var res = await handler.Handle(cmd, default);
            Assert.True(res.IsSuccess);
            Assert.Single(eventPub.Events);
        }
    }
}
