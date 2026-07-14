using FCG.Shared.Events;
using MassTransit;

namespace NotificationsAPI.Consumers;

public class PaymentProcessedConsumer : IConsumer<PaymentProcessedEvent>
{
    private readonly ILogger<PaymentProcessedConsumer> _logger;

    public PaymentProcessedConsumer(ILogger<PaymentProcessedConsumer> logger) => _logger = logger;

    public Task Consume(ConsumeContext<PaymentProcessedEvent> context)
    {
        var evt = context.Message;

        if (evt.Status == PaymentStatus.Approved)
        {
            _logger.LogInformation(
                "[NOTIFICATION] Purchase confirmation email sent - UserId: {UserId}, GameId: {GameId}, OrderId: {OrderId}",
                evt.UserId, evt.GameId, evt.OrderId);
        }
        else
        {
            _logger.LogInformation(
                "[NOTIFICATION] Payment rejected - UserId: {UserId}, GameId: {GameId}, OrderId: {OrderId}",
                evt.UserId, evt.GameId, evt.OrderId);
        }

        return Task.CompletedTask;
    }
}
