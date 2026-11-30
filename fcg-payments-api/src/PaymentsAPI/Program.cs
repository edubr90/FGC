using Amazon.SimpleNotificationService;
using Amazon.SQS;
using PaymentsAPI.Consumers;
using PaymentsAPI.Workers;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDefaultAWSOptions(builder.Configuration.GetAWSOptions());
builder.Services.AddAWSService<IAmazonSQS>();
builder.Services.AddAWSService<IAmazonSimpleNotificationService>();
builder.Services.AddScoped<OrderPlacedConsumer>();
builder.Services.AddHostedService<SqsOrderPlacedWorker>();
builder.Services.AddControllers();

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "PaymentsAPI" }));
app.MapControllers();

app.Run();
