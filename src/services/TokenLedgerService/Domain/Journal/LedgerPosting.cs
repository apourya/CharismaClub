namespace Charisma.TokenLedgerService.Domain.Journal;

public sealed class LedgerPosting
{
    private LedgerPosting(Guid id, Guid accountId, decimal amount, string direction)
    {
        Id = id;
        AccountId = accountId;
        Amount = amount;
        Direction = direction;
    }

    public Guid Id { get; }
    public Guid AccountId { get; }
    public decimal Amount { get; }
    public string Direction { get; }

    public static LedgerPosting Debit(Guid accountId, decimal amount)
        => new(Guid.NewGuid(), accountId, Math.Abs(amount), "DEBIT");

    public static LedgerPosting Credit(Guid accountId, decimal amount)
        => new(Guid.NewGuid(), accountId, Math.Abs(amount), "CREDIT");
}

