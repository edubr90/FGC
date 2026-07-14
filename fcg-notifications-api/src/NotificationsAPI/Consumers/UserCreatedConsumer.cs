using FCG.Shared.Events;
using MassTransit;

namespace NotificationsAPI.Consumers;

public class UserCreatedConsumer : IConsumer<UserCreatedEvent>
{
    private readonly ILogger<UserCreatedConsumer> _logger;

    public UserCreatedConsumer(ILogger<UserCreatedConsumer> logger) => _logger = logger;

    public Task Consume(ConsumeContext<UserCreatedEvent> context)
    {
        var evt = context.Message;
        _logger.LogInformation(
            "[NOTIFICATION] Welcome email sent to {Email} (UserId: {UserId}, Name: {Name})",
            evt.Email, evt.UserId, evt.Name);

        return Task.CompletedTask;
    }
}
