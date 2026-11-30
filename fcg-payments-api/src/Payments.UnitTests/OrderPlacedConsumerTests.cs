using System.Text.Json;
using Amazon.SimpleNotificationService;
using Amazon.SimpleNotificationService.Model;
using FCG.Shared.Events;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using NUnit.Framework;
using PaymentsAPI.Consumers;

namespace Payments.UnitTests;

[TestFixture]
public class OrderPlacedConsumerTests
{
    private Mock<IAmazonSimpleNotificationService> _snsMock = null!;
    private Mock<ILogger<OrderPlacedConsumer>> _loggerMock = null!;

    [SetUp]
    public void SetUp()
    {
        _snsMock = new Mock<IAmazonSimpleNotificationService>();
        _snsMock.Setup(s => s.PublishAsync(It.IsAny<PublishRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PublishResponse { MessageId = "msg-1" });
        _loggerMock = new Mock<ILogger<OrderPlacedConsumer>>();
    }

    private static IConfiguration BuildConfig(string rejectProbability)
    {
        var mock = new Mock<IConfiguration>();
        mock.Setup(c => c["Payment:RejectProbability"]).Returns(rejectProbability);
        mock.Setup(c => c["SNS:PaymentProcessedTopicArn"]).Returns("arn:aws:sns:us-east-2:494717997541:fcg-challenge-payment-processed");
        return mock.Object;
    }

    [Test]
    public async Task ProcessAsync_ShouldPublishPaymentProcessedEventToSns()
    {
        var consumer = new OrderPlacedConsumer(_snsMock.Object, _loggerMock.Object, BuildConfig("0.0"));
        var order = BuildOrder();

        await consumer.ProcessAsync(order);

        _snsMock.Verify(s => s.PublishAsync(
            It.Is<PublishRequest>(r =>
                r.TopicArn == "arn:aws:sns:us-east-2:494717997541:fcg-challenge-payment-processed" &&
                r.Message.Contains(order.OrderId.ToString()) &&
                r.Message.Contains(order.UserId.ToString()) &&
                r.Message.Contains(order.GameId.ToString())),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task ProcessAsync_WithRejectProbability0_ShouldPublishApproved()
    {
        var consumer = new OrderPlacedConsumer(_snsMock.Object, _loggerMock.Object, BuildConfig("0.0"));
        var order = BuildOrder();
        PublishRequest? captured = null;
        _snsMock.Setup(s => s.PublishAsync(It.IsAny<PublishRequest>(), It.IsAny<CancellationToken>()))
            .Callback<PublishRequest, CancellationToken>((req, _) => captured = req)
            .ReturnsAsync(new PublishResponse { MessageId = "msg-1" });

        await consumer.ProcessAsync(order);

        Assert.That(captured, Is.Not.Null);
        var evt = JsonSerializer.Deserialize<PaymentProcessedEvent>(captured!.Message)!;
        Assert.That(evt.Status, Is.EqualTo(PaymentStatus.Approved));
    }

    [Test]
    public async Task ProcessAsync_WithRejectProbability1_ShouldPublishRejected()
    {
        var consumer = new OrderPlacedConsumer(_snsMock.Object, _loggerMock.Object, BuildConfig("1.1"));
        var order = BuildOrder();
        PublishRequest? captured = null;
        _snsMock.Setup(s => s.PublishAsync(It.IsAny<PublishRequest>(), It.IsAny<CancellationToken>()))
            .Callback<PublishRequest, CancellationToken>((req, _) => captured = req)
            .ReturnsAsync(new PublishResponse { MessageId = "msg-1" });

        await consumer.ProcessAsync(order);

        Assert.That(captured, Is.Not.Null);
        var evt = JsonSerializer.Deserialize<PaymentProcessedEvent>(captured!.Message)!;
        Assert.That(evt.Status, Is.EqualTo(PaymentStatus.Rejected));
    }

    private static OrderPlacedEvent BuildOrder() => new()
    {
        OrderId = Guid.NewGuid(),
        UserId = Guid.NewGuid(),
        GameId = Guid.NewGuid(),
        Price = 59.99m,
        PlacedAt = DateTime.UtcNow
    };
}
