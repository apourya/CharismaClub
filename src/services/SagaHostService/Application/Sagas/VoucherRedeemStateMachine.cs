using Charisma.SagaHostService.Application;
using MassTransit;
using MediatR;

namespace Charisma.SagaHostService.Application.Sagas;

public sealed class VoucherRedeemState : SagaStateMachineInstance
{
    public Guid CorrelationId { get; set; }
    public string CurrentState { get; set; } = string.Empty;
    public Guid MemberId { get; set; }
    public Guid RewardId { get; set; }
    public int Quantity { get; set; }
    public Guid SagaId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? LastError { get; set; }
}

public sealed class VoucherRedeemStateMachine : MassTransitStateMachine<VoucherRedeemState>
{
    public Event<VoucherRedeemRequested> RedeemRequested { get; private set; } = null!;

    public VoucherRedeemStateMachine(ISender mediator)
    {
        InstanceState(x => x.CurrentState);

        Event(() => RedeemRequested, cfg =>
        {
            cfg.CorrelateById(ctx => ctx.Message.CorrelationId);
            cfg.SetSagaFactory(context => new VoucherRedeemState
            {
                CorrelationId = context.Message.CorrelationId,
                MemberId = context.Message.MemberId,
                RewardId = context.Message.RewardId,
                Quantity = context.Message.Quantity,
                SagaId = Guid.NewGuid(),
                CreatedAt = DateTimeOffset.UtcNow
            });
        });

        Initially(
            When(RedeemRequested)
                .Then(context =>
                {
                    context.Saga.MemberId = context.Message.MemberId;
                    context.Saga.RewardId = context.Message.RewardId;
                })
                .ThenAsync(async context =>
                {
                    var command = new RedeemRewardSagaCommand(
                        context.Message.MemberId,
                        context.Message.RewardId,
                        context.Message.Quantity,
                        context.Message.Reason,
                        context.Message.IdempotencyKey,
                        context.Message.CorrelationId.ToString());

                    var result = await mediator.Send(command, context.CancellationToken);
                    if (result.IsSuccess)
                    {
                        context.Saga.CompletedAt = DateTimeOffset.UtcNow;
                    }
                    else
                    {
                        context.Saga.LastError = result.Error?.Message ?? "Redeem saga failed";
                    }
                })
                .Finalize());

        SetCompletedWhenFinalized();
    }
}

public sealed record VoucherRedeemRequested(Guid CorrelationId, Guid MemberId, Guid RewardId, int Quantity, string Reason, string IdempotencyKey);


