using System.Threading.Tasks;

namespace Charisma.Common;

public interface IEventPublisher
{
    Task PublishAsync<TEvent>(TEvent @event);
}

public class NullEventPublisher : IEventPublisher
{
    public Task PublishAsync<TEvent>(TEvent @event) => Task.CompletedTask;
}
