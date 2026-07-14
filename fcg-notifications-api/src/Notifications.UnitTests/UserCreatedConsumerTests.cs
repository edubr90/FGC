using FCG.Shared.Events;
using MassTransit;
using Microsoft.Extensions.Logging;
using Moq;
using NotificationsAPI.Consumers;
using NUnit.Framework;
using NUnit.Framework.Internal.Execution;

namespace Notifications.UnitTests;

[TestFixture]
public class UserCreatedConsumerTests
{
    private Mock<ILogger<UserCreatedConsumer>> _loggerMock = null!;
    private UserCreatedConsumer _consumer = null!;

    [SetUp]
    public void SetUp()
    {
        _loggerMock = new Mock<ILogger<UserCreatedConsumer>>();
        _consumer = new UserCreatedConsumer(_loggerMock.Object);
    }

    [Test]
    public async Task Consume_ShouldLogWelcomeEmail()
    {
        var evt = new UserCreatedEvent
        {
            UserId = Guid.NewGuid(),
            Name = "Test User",
            Email = "test@fcg.com",
            CreatedAt = DateTime.UtcNow
        };

        var contextMock = new Mock<ConsumeContext<UserCreatedEvent>>();
        contextMock.Setup(c => c.Message).Returns(evt);

        await _consumer.Consume(contextMock.Object);

        _loggerMock.Verify(
            l => l.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Welcome email sent")),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }
}
