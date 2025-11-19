namespace Charisma.TokenLedgerService.Domain.Journal;

public sealed class JournalEntry
{
    private readonly List<LedgerPosting> _postings = new();

    private JournalEntry(Guid id, string reference, string currency, string description)
    {
        Id = id;
        Reference = reference;
        Currency = currency;
        Description = description;
        OccurredAt = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; }
    public string Reference { get; }
    public string Currency { get; }
    public string Description { get; }
    public DateTimeOffset OccurredAt { get; }
    public IReadOnlyCollection<LedgerPosting> Postings => _postings;

    public static JournalEntry Create(string reference, string currency, string description)
        => new(Guid.NewGuid(), reference, currency.ToUpperInvariant(), description);

    public void AddPosting(LedgerPosting posting) => _postings.Add(posting);

    public void EnsureBalanced()
    {
        var debit = _postings.Where(p => p.Direction == "DEBIT").Sum(p => p.Amount);
        var credit = _postings.Where(p => p.Direction == "CREDIT").Sum(p => p.Amount);

        if (debit != credit)
        {
            throw new InvalidOperationException($"Unbalanced journal entry {Id}: debit {debit} != credit {credit}");
        }
    }
}

