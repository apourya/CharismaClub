using MassTransit;

namespace Charisma.SagaHostService.Application.Sagas;

public sealed class ChargebackState : SagaStateMachineInstance
{
    public Guid CorrelationId { get; set; }
    public string CurrentState { get; set; } = string.Empty;
    public Guid MemberId { get; set; }
    public Guid TransactionId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
}

public sealed class ChargebackStateMachine : MassTransitStateMachine<ChargebackState>
{
    public Event<ChargebackRequested> ChargebackRequested { get; private set; } = null!;

    public ChargebackStateMachine()
    {
        InstanceState(x => x.CurrentState);

        Event(() => ChargebackRequested, cfg =>
        {
            cfg.CorrelateById(context => context.Message.CorrelationId);
            cfg.SetSagaFactory(context => new ChargebackState
            {
                CorrelationId = context.Message.CorrelationId,
                MemberId = context.Message.MemberId,
                TransactionId = context.Message.TransactionId,
                Reason = context.Message.Reason
            });
        });

        Initially(
            When(ChargebackRequested)
                .Then(context => context.Saga.CompletedAt = DateTimeOffset.UtcNow)
                .Finalize());

        SetCompletedWhenFinalized();
    }
}

public sealed record ChargebackRequested(Guid CorrelationId, Guid MemberId, Guid TransactionId, string Reason);


