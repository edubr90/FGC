using System.Text.Json;
using Amazon.SQS;
using Amazon.SQS.Model;
using FCG.Shared.Events;
using PaymentsAPI.Consumers;

namespace PaymentsAPI.Workers;

public class SqsOrderPlacedWorker : BackgroundService
{
    private readonly IAmazonSQS _sqs;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SqsOrderPlacedWorker> _logger;
    private readonly string _queueUrl;

    public SqsOrderPlacedWorker(
        IAmazonSQS sqs,
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<SqsOrderPlacedWorker> logger)
    {
        _sqs = sqs;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _queueUrl = configuration["SQS:OrderPlacedQueueUrl"] ?? string.Empty;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(_queueUrl))
        {
            _logger.LogWarning("[PAYMENTS] SQS:OrderPlacedQueueUrl not configured. SQS worker is idle.");
            return;
        }

        _logger.LogInformation("[PAYMENTS] SQS worker polling {QueueUrl}", _queueUrl);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var response = await _sqs.ReceiveMessageAsync(new ReceiveMessageRequest
                {
                    QueueUrl = _queueUrl,
                    MaxNumberOfMessages = 5,
                    WaitTimeSeconds = 20
                }, stoppingToken);

                foreach (var message in response.Messages)
                {
                    try
                    {
                        var order = JsonSerializer.Deserialize<OrderPlacedEvent>(
                            message.Body,
                            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                        if (order is not null)
                        {
                            using var scope = _scopeFactory.CreateScope();
                            var consumer = scope.ServiceProvider.GetRequiredService<OrderPlacedConsumer>();
                            await consumer.ProcessAsync(order, stoppingToken);
                        }

                        await _sqs.DeleteMessageAsync(_queueUrl, message.ReceiptHandle, stoppingToken);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "[PAYMENTS] Failed processing SQS message {MessageId}", message.MessageId);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[PAYMENTS] Error polling SQS queue.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}
