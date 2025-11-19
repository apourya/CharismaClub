using MassTransit;

namespace Charisma.SagaHostService.Application.Sagas;

public sealed class SettlementState : SagaStateMachineInstance
{
    public Guid CorrelationId { get; set; }
    public string CurrentState { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string Currency { get; set; } = "POINT";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
}

public sealed class SettlementStateMachine : MassTransitStateMachine<SettlementState>
{
    public Event<SettlementRunRequested> SettlementRequested { get; private set; } = null!;

    public SettlementStateMachine()
    {
        InstanceState(x => x.CurrentState);

        Event(() => SettlementRequested, cfg =>
        {
            cfg.CorrelateById(ctx => ctx.Message.CorrelationId);
            cfg.SetSagaFactory(context => new SettlementState
            {
                CorrelationId = context.Message.CorrelationId,
                Provider = context.Message.Provider,
                Currency = context.Message.Currency
            });
        });

        Initially(
            When(SettlementRequested)
                .Then(context => context.Saga.CreatedAt = DateTimeOffset.UtcNow)
                .Then(context => context.Saga.CompletedAt = DateTimeOffset.UtcNow)
                .Finalize());

        SetCompletedWhenFinalized();
    }

}

public sealed record SettlementRunRequested(Guid CorrelationId, string Provider, string Currency);


