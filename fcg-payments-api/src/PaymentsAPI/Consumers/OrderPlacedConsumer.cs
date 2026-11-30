using System.Globalization;
using System.Text.Json;
using Amazon.SimpleNotificationService;
using Amazon.SimpleNotificationService.Model;
using FCG.Shared.Events;

namespace PaymentsAPI.Consumers;

public class OrderPlacedConsumer
{
    private readonly IAmazonSimpleNotificationService _sns;
    private readonly ILogger<OrderPlacedConsumer> _logger;
    private readonly IConfiguration _configuration;

    public OrderPlacedConsumer(
        IAmazonSimpleNotificationService sns,
        ILogger<OrderPlacedConsumer> logger,
        IConfiguration configuration)
    {
        _sns = sns;
        _logger = logger;
        _configuration = configuration;
    }

    public async Task ProcessAsync(OrderPlacedEvent order, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "[PAYMENTS] Processing order {OrderId} - UserId: {UserId}, GameId: {GameId}, Price: {Price}",
            order.OrderId, order.UserId, order.GameId, order.Price);

        var status = SimulatePayment(order.Price);

        _logger.LogInformation(
            "[PAYMENTS] Order {OrderId} result: {Status}",
            order.OrderId, status);

        var paymentEvent = new PaymentProcessedEvent
        {
            OrderId = order.OrderId,
            UserId = order.UserId,
            GameId = order.GameId,
            Status = status,
            ProcessedAt = DateTime.UtcNow
        };

        var topicArn = _configuration["SNS:PaymentProcessedTopicArn"];
        if (string.IsNullOrWhiteSpace(topicArn))
        {
            _logger.LogWarning("[PAYMENTS] SNS:PaymentProcessedTopicArn is not configured; skipping publish for order {OrderId}.", order.OrderId);
            return;
        }

        await _sns.PublishAsync(new PublishRequest
        {
            TopicArn = topicArn,
            Message = JsonSerializer.Serialize(paymentEvent)
        }, cancellationToken);
    }

    private PaymentStatus SimulatePayment(decimal price)
    {
        var rejectThreshold = double.TryParse(
            _configuration["Payment:RejectProbability"],
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var p) ? p : 0.2;

        return Random.Shared.NextDouble() > rejectThreshold
            ? PaymentStatus.Approved
            : PaymentStatus.Rejected;
    }
}
