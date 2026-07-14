using FCG.Shared.Events;
using MassTransit;
using Microsoft.Extensions.Logging;
using Moq;
using NotificationsAPI.Consumers;
using NUnit.Framework;
using NUnit.Framework.Internal.Execution;

namespace Notifications.UnitTests;

[TestFixture]
public class PaymentProcessedConsumerTests
{
    private Mock<ILogger<PaymentProcessedConsumer>> _loggerMock = null!;
    private PaymentProcessedConsumer _consumer = null!;

    [SetUp]
    public void SetUp()
    {
        _loggerMock = new Mock<ILogger<PaymentProcessedConsumer>>();
        _consumer = new PaymentProcessedConsumer(_loggerMock.Object);
    }

    [Test]
    public async Task Consume_Approved_ShouldLogConfirmationEmail()
    {
        var evt = new PaymentProcessedEvent
        {
            OrderId = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            GameId = Guid.NewGuid(),
            Status = PaymentStatus.Approved,
            ProcessedAt = DateTime.UtcNow
        };

        var contextMock = new Mock<ConsumeContext<PaymentProcessedEvent>>();
        contextMock.Setup(c => c.Message).Returns(evt);

        await _consumer.Consume(contextMock.Object);

        _loggerMock.Verify(
            l => l.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Purchase confirmation")),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Test]
    public async Task Consume_Rejected_ShouldLogRejectionMessage()
    {
        var evt = new PaymentProcessedEvent
        {
            OrderId = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            GameId = Guid.NewGuid(),
            Status = PaymentStatus.Rejected,
            ProcessedAt = DateTime.UtcNow
        };

        var contextMock = new Mock<ConsumeContext<PaymentProcessedEvent>>();
        contextMock.Setup(c => c.Message).Returns(evt);

        await _consumer.Consume(contextMock.Object);

        _loggerMock.Verify(
            l => l.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Payment rejected")),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }
}
