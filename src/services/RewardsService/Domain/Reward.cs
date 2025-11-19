namespace Charisma.RewardsService.Domain;

public sealed class Reward
{
    public Reward(Guid id, string name, int inventory, decimal cost, string currency)
    {
        Id = id;
        Name = name;
        Inventory = inventory;
        Cost = cost;
        Currency = currency;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; }
    public string Name { get; private set; }
    public int Inventory { get; private set; }
    public decimal Cost { get; private set; }
    public string Currency { get; private set; }
    public DateTimeOffset CreatedAt { get; }

    public bool CanReserve(int quantity) => Inventory >= quantity;

    public void Reserve(int quantity)
    {
        if (!CanReserve(quantity))
        {
            throw new InvalidOperationException("Insufficient inventory");
        }

        Inventory -= quantity;
    }
}

