namespace Charisma.TokenLedgerService.Domain.Accounts;

public sealed class LedgerAccount
{
    private LedgerAccount(Guid id, Guid ownerId, string currency, string kind)
    {
        Id = id;
        OwnerId = ownerId;
        Currency = currency.ToUpperInvariant();
        Kind = kind;
    }

    public Guid Id { get; }
    public Guid OwnerId { get; }
    public string Currency { get; }
    public string Kind { get; }

    public static LedgerAccount CreateWallet(Guid ownerId, string currency, string kind = "WALLET")
    {
        return new LedgerAccount(Guid.NewGuid(), ownerId, currency, kind);
    }
}

