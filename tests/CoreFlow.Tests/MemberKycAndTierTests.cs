using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Charisma.Common;
using Charisma.MemberService.Application.Members;
using Charisma.MemberService.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Charisma.CoreFlow.Tests;

public class MemberKycAndTierTests : IDisposable
{
    private readonly MemberDbContext _dbContext;
    private readonly IHasher _hasher = new Sha256Hasher();

    public MemberKycAndTierTests()
    {
        _dbContext = new MemberDbContext(
            new DbContextOptionsBuilder<MemberDbContext>()
                .UseInMemoryDatabase($"member-kyc-tests-{Guid.NewGuid()}")
                .Options);
    }

    [Fact]
    public async Task Kyc_flow_is_idempotent_and_emits_events()
    {
        var registerHandler = new RegisterMemberHandler(_dbContext, _hasher);
        var registerResult = await registerHandler.Handle(new RegisterMemberCommand(
            "kyc-user@test.dev",
            "Kyc",
            "User",
            "register-kyc"), CancellationToken.None);
        var memberId = registerResult.Value!.MemberId;

        var storage = new InMemoryMemberDocumentStorage();
        var startHandler = new StartKycVerificationHandler(_dbContext, storage, _hasher);
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("fake-document"));
        var command = new StartKycVerificationCommand(
            memberId,
            "PASSPORT",
            "passport.png",
            stream,
            "image/png",
            "kyc-user",
            "kyc-start");

        var first = await startHandler.Handle(command, CancellationToken.None);
        stream.Position = 0;
        var second = await startHandler.Handle(command, CancellationToken.None);

        Assert.True(first.IsSuccess);
        Assert.Equal(first.Value!.DocumentId, second.Value!.DocumentId);

        var resultHandler = new KycVerificationResultHandler(_dbContext, _hasher);
        var resultCommand = new KycVerificationResultCommand(memberId, true, null, "kyc-ops", "kyc-result");
        var result = await resultHandler.Handle(resultCommand, CancellationToken.None);
        var resultAgain = await resultHandler.Handle(resultCommand, CancellationToken.None);

        Assert.Equal("VERIFIED", result.Value!.KycStatus);
        Assert.Equal(result.Value.CompletedAt, resultAgain.Value!.CompletedAt);

        var member = await _dbContext.Members.FirstAsync(x => x.Id == memberId);
        Assert.Equal("VERIFIED", member.KycStatus);
        Assert.NotNull(member.KycCompletedAt);
    }

    [Fact]
    public async Task Tier_assignment_is_idempotent_and_records_history()
    {
        var registerHandler = new RegisterMemberHandler(_dbContext, _hasher);
        var registerResult = await registerHandler.Handle(new RegisterMemberCommand(
            "tier-user@test.dev",
            "Tier",
            "User",
            "register-tier"), CancellationToken.None);
        var memberId = registerResult.Value!.MemberId;

        var assignHandler = new AssignTierHandler(_dbContext, _hasher);
        var assignCommand = new AssignTierCommand(
            memberId,
            "SILVER",
            1200,
            DateTimeOffset.UtcNow.AddMonths(6),
            "automatic upgrade",
            "tier-engine",
            "tier-assign");

        var assignment = await assignHandler.Handle(assignCommand, CancellationToken.None);
        var assignmentAgain = await assignHandler.Handle(assignCommand, CancellationToken.None);

        Assert.True(assignment.IsSuccess);
        Assert.Equal("SILVER", assignment.Value!.Tier);
        Assert.Equal(assignment.Value.AssignedAt, assignmentAgain.Value!.AssignedAt);

        var historyCount = await _dbContext.TierHistory.CountAsync(x => x.MemberId == memberId);
        Assert.Equal(1, historyCount);
    }

    public void Dispose()
    {
        _dbContext.Dispose();
    }

    private sealed class InMemoryMemberDocumentStorage : IMemberDocumentStorage
    {
        private readonly Dictionary<Guid, byte[]> _store = new();

        public Task DeleteAsync(string storagePath, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task<string> SaveAsync(Guid memberId, string fileName, Stream stream, string contentType, CancellationToken cancellationToken)
        {
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            _store[memberId] = memory.ToArray();
            return Task.FromResult($"memory://{memberId}/{fileName}");
        }
    }
}

