using System.Net.Http.Json;
using System.Text.Json;
using Notification.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Notification.Worker;

public class Worker(
    ILogger<Worker> logger,
    IConfiguration configuration) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMQ:HostName"] ?? "localhost",
            UserName = configuration["RabbitMQ:UserName"] ?? "guest",
            Password = configuration["RabbitMQ:Password"] ?? "guest"
        };

        var queueName = configuration["RabbitMQ:QueueName"] ?? "notification.jobs";
        var apiBaseUrl = configuration["CampaignApi:BaseUrl"] ?? "http://localhost:5297";

        await using var connection =
            await factory.CreateConnectionAsync(stoppingToken);

        await using var channel =
            await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: queueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: stoppingToken);

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: 1,
            global: false,
            cancellationToken: stoppingToken);

        using var httpClient = new HttpClient
        {
            BaseAddress = new Uri(apiBaseUrl)
        };

        var consumer = new AsyncEventingBasicConsumer(channel);

        consumer.ReceivedAsync += async (_, eventArgs) =>
        {
            var body = eventArgs.Body.ToArray();
            var job = JsonSerializer.Deserialize<SendNotificationJob>(body);

            if (job is null)
            {
                logger.LogError("Received an invalid notification job.");
                await channel.BasicNackAsync(
                    eventArgs.DeliveryTag,
                    multiple: false,
                    requeue: false,
                    cancellationToken: stoppingToken);
                return;
            }

            try
            {
                var success = !job.Recipient.StartsWith(
                    "fail@",
                    StringComparison.OrdinalIgnoreCase);

                var error = success ? null : "Simulated send failure";

                logger.LogInformation(
                    "Processing delivery {DeliveryId} for {Recipient}",
                    job.DeliveryId,
                    job.Recipient);

                await Task.Delay(500, stoppingToken);

                using var response = await httpClient.PostAsJsonAsync(
                    $"/internal/deliveries/{job.DeliveryId}/result",
                    new { success, error },
                    stoppingToken);

                response.EnsureSuccessStatusCode();

                await channel.BasicAckAsync(
                    eventArgs.DeliveryTag,
                    multiple: false,
                    cancellationToken: stoppingToken);

                logger.LogInformation(
                    "Delivery {DeliveryId} completed with success={Success}",
                    job.DeliveryId,
                    success);
            }
            catch (Exception exception)
            {
                logger.LogError(
                    exception,
                    "Could not process delivery {DeliveryId}; the job will be requeued",
                    job.DeliveryId);

                await channel.BasicNackAsync(
                    eventArgs.DeliveryTag,
                    multiple: false,
                    requeue: true,
                    cancellationToken: stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(
            queue: queueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation("Worker is waiting for jobs in queue {QueueName}", queueName);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}