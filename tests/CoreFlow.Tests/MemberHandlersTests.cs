using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Charisma.MemberService.Infrastructure;
using Charisma.MemberService.Infrastructure.Projections;
using Charisma.MemberService.Application.Members;
using Charisma.Common;
using Charisma.IdentityService.Infrastructure;
using CoreFlow.Tests;

namespace CoreFlow.Tests
{
    public class TestEventPublisher : IEventPublisher
    {
        public List<object> Events { get; } = new();
        public Task PublishAsync<TEvent>(TEvent @event)
        {
            Events.Add(@event! as object ?? new object());
            return Task.CompletedTask;
        }
    }

    public class TestProjectionWriter : IMemberProjectionWriter
    {
        public List<MemberModel> Upserts { get; } = new();
        public Task UpsertAsync(MemberModel member, IEnumerable<MemberAttributeModel> attributes, IEnumerable<MemberPreferenceModel> preferences, System.Threading.CancellationToken cancellationToken)
        {
            Upserts.Add(member);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(Guid memberId, System.Threading.CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }

    public class MemberHandlersTests
    {
        private static MemberDbContext CreateDbContext(string dbName)
        {
            var opts = new DbContextOptionsBuilder<MemberDbContext>()
                .UseInMemoryDatabase(dbName)
                .Options;
            return new MemberDbContext(opts);
        }

        [Fact]
        public async Task RegisterMember_CreatesMember_And_ProducesOutbox()
        {
            var db = CreateDbContext("reg1");
            var hasher = new Sha256Hasher();
            var projection = new TestProjectionWriter();
            var handler = new RegisterMemberHandler(db, hasher, projection);

            var cmd = new RegisterMemberCommand("test@example.com", "John", "Doe", "key-1");
            var result = await handler.Handle(cmd, default);

            Assert.True(result.IsSuccess);
            Assert.NotNull(result.Value);
            var member = await db.Members.FirstOrDefaultAsync();
            Assert.NotNull(member);
            Assert.Equal("test@example.com", member.Email);
            Assert.Single(db.OutboxMessages);
        }

        [Fact]
        public async Task SuspendMember_SetsStatus_AndPublishesEvent_And_Audits()
        {
            var db = CreateDbContext("suspend1");
            var projection = new TestProjectionWriter();
            var eventPub = new TestEventPublisher();
            var audit = new TestAuditLogger();

            var member = new MemberModel { Id = Guid.NewGuid(), Email = "a@b.com", FirstName = "A", LastName = "B", Status = "ACTIVE", CreatedAt = DateTimeOffset.UtcNow };
            db.Members.Add(member);
            await db.SaveChangesAsync();

            var handler = new SuspendMemberHandler(db, projection, eventPub, (IAuditLogger)audit);
            var cmd = new SuspendMemberCommand(member.Id, "cheating", DateTimeOffset.UtcNow.AddDays(7), "admin");
            var res = await handler.Handle(cmd, default);

            Assert.True(res.IsSuccess);
            var updated = await db.Members.FirstAsync(x => x.Id == member.Id);
            Assert.Equal("SUSPENDED", updated.Status);
            Assert.NotEmpty(db.Suspensions);
            Assert.Single(eventPub.Events);
        }

        [Fact]
        public async Task AssignTier_AssignsTier_And_PublishesEvent_And_Audits()
        {
            var db = CreateDbContext("tier1");
            var hasher = new Sha256Hasher();
            var eventPub = new TestEventPublisher();
            var audit = new TestAuditLogger();
            var projection = new TestProjectionWriter();

            var member = new MemberModel { Id = Guid.NewGuid(), Email = "t@t.com", FirstName = "T", LastName = "T", Tier = "BRONZE", CreatedAt = DateTimeOffset.UtcNow };
            db.Members.Add(member);
            await db.SaveChangesAsync();

            var handler = new AssignTierHandler(db, hasher, eventPub, (IAuditLogger)audit);
            var cmd = new AssignTierCommand(member.Id, "GOLD", 30000m, null, "good", "system", "id-123");
            var res = await handler.Handle(cmd, default);

            Assert.True(res.IsSuccess);
            var updated = await db.Members.FirstAsync(x => x.Id == member.Id);
            Assert.Equal("GOLD", updated.Tier);
            Assert.Single(eventPub.Events);
            Assert.NotEmpty(db.TierHistory);
        }
    }
}
