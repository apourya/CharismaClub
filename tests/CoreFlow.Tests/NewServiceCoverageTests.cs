using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Charisma.AdminService.Application.Admin;
using Charisma.AdminService.Infrastructure;
using Charisma.CampaignService.Application.Campaigns;
using Charisma.CampaignService.Infrastructure;
using Charisma.Common;
using Charisma.NotificationService.Application.Notifications;
using Charisma.NotificationService.Infrastructure;
using Charisma.VoucherService.Application.Vouchers;
using Charisma.VoucherService.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Charisma.CoreFlow.Tests;

public class NewServiceCoverageTests
{
    private readonly IHasher _hasher = new Sha256Hasher();

    [Fact]
    public async Task Campaign_create_and_start_are_idempotent()
    {
        await using var db = new CampaignDbContext(
            new DbContextOptionsBuilder<CampaignDbContext>()
                .UseInMemoryDatabase($"campaign-tests-{Guid.NewGuid()}")
                .Options);

        var createHandler = new CreateCampaignHandler(db, _hasher);
        var command = new CreateCampaignCommand(
            "Welcome push",
            "Boost for bronze tier",
            5_000,
            "POINT",
            "tier=BRONZE",
            50,
            "cmp-key");

        var first = await createHandler.Handle(command, CancellationToken.None);
        var second = await createHandler.Handle(command, CancellationToken.None);

        Assert.True(first.IsSuccess);
        Assert.Equal(first.Value!.CampaignId, second.Value!.CampaignId);

        var startHandler = new StartCampaignHandler(db, _hasher);
        var startCmd = new StartCampaignCommand(first.Value.CampaignId, "cmp-start");
        var startResult = await startHandler.Handle(startCmd, CancellationToken.None);
        var startAgain = await startHandler.Handle(startCmd, CancellationToken.None);

        Assert.Equal("ACTIVE", startResult.Value!.Status);
        Assert.Equal(startResult.Value.CampaignId, startAgain.Value!.CampaignId);
    }

    [Fact]
    public async Task Notification_template_and_send_use_idempotency()
    {
        await using var db = new NotificationDbContext(
            new DbContextOptionsBuilder<NotificationDbContext>()
                .UseInMemoryDatabase($"notification-tests-{Guid.NewGuid()}")
                .Options);

        var upsertHandler = new UpsertTemplateHandler(db, _hasher);
        var upsertCommand = new UpsertTemplateCommand(
            "welcome",
            "en-US",
            "EMAIL",
            "Welcome!",
            "Hello {{firstName}}",
            "template-key");

        var upsertOnce = await upsertHandler.Handle(upsertCommand, CancellationToken.None);
        var upsertTwice = await upsertHandler.Handle(upsertCommand, CancellationToken.None);

        Assert.Equal(upsertOnce.Value!.TemplateId, upsertTwice.Value!.TemplateId);

        var sendHandler = new SendNotificationHandler(db, _hasher);
        var sendCommand = new SendNotificationCommand(
            Guid.NewGuid(),
            "welcome",
            "en-US",
            "EMAIL",
            new Dictionary<string, string> { ["firstName"] = "Demo" },
            "send-key");

        var sendOnce = await sendHandler.Handle(sendCommand, CancellationToken.None);
        var sendTwice = await sendHandler.Handle(sendCommand, CancellationToken.None);

        Assert.True(sendOnce.IsSuccess);
        Assert.Equal(sendOnce.Value!.NotificationId, sendTwice.Value!.NotificationId);
    }

    [Fact]
    public async Task Admin_adjustment_requires_approval_above_threshold()
    {
        await using var db = new AdminDbContext(
            new DbContextOptionsBuilder<AdminDbContext>()
                .UseInMemoryDatabase($"admin-tests-{Guid.NewGuid()}")
                .Options);

        var createHandler = new CreateAdjustmentRequestHandler(db, _hasher);
        var createCmd = new CreateAdjustmentRequestCommand(
            Guid.NewGuid(),
            1_500,
            "POINT",
            "large top-up",
            Guid.NewGuid(),
            "adj-key");

        var result = await createHandler.Handle(createCmd, CancellationToken.None);
        Assert.Equal("REQUIRES_APPROVAL", result.Value!.Status);

        var approveHandler = new ApproveAdjustmentHandler(db, _hasher);
        var approveCmd = new ApproveAdjustmentCommand(result.Value.AdjustmentId, Guid.NewGuid(), "adj-approve");
        var approveResult = await approveHandler.Handle(approveCmd, CancellationToken.None);

        Assert.Equal("APPROVED", approveResult.Value!.Status);
        Assert.NotNull(approveResult.Value.ApprovedAt);
    }

    [Fact]
    public async Task Voucher_redeem_is_idempotent()
    {
        await using var db = new VoucherDbContext(
            new DbContextOptionsBuilder<VoucherDbContext>()
                .UseInMemoryDatabase($"voucher-tests-{Guid.NewGuid()}")
                .Options);

        var batchHandler = new GenerateVoucherBatchHandler(db, _hasher);
        var batchResult = await batchHandler.Handle(new GenerateVoucherBatchCommand(
            "WELCOME-",
            2,
            null,
            DateTimeOffset.UtcNow.AddDays(30),
            1,
            "batch-key"), CancellationToken.None);

        Assert.True(batchResult.IsSuccess);
        var batchId = batchResult.Value!.BatchId;

        var issueHandler = new IssueVoucherToMemberHandler(db, _hasher);
        var issueResult = await issueHandler.Handle(new IssueVoucherToMemberCommand(
            batchId,
            Guid.NewGuid(),
            "issue-key"), CancellationToken.None);

        Assert.True(issueResult.IsSuccess);
        var code = issueResult.Value!.Code;
        var memberId = issueResult.Value.MemberId!.Value;

        var redeemHandler = new RedeemVoucherHandler(db, _hasher);
        var redeemCommand = new RedeemVoucherCommand(code, memberId, "redeem-key");
        var firstRedeem = await redeemHandler.Handle(redeemCommand, CancellationToken.None);
        var secondRedeem = await redeemHandler.Handle(redeemCommand, CancellationToken.None);

        Assert.True(firstRedeem.IsSuccess);
        Assert.Equal(firstRedeem.Value!.VoucherId, secondRedeem.Value!.VoucherId);
        Assert.Equal(firstRedeem.Value.RedeemedAt, secondRedeem.Value!.RedeemedAt);
    }
}


