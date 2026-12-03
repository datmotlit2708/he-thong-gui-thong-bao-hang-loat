using System.Text.Json;
using Notification.Contracts;
using RabbitMQ.Client;

namespace Campaign.Api.Services;

public class RabbitMqPublisher(
    IConfiguration configuration,
    ILogger<RabbitMqPublisher> logger)
{
    public async Task PublishAsync(
        SendNotificationJob job,
        CancellationToken cancellationToken = default)
    {
        var factory = new ConnectionFactory
        {
            HostName = configuration["RabbitMQ:HostName"] ?? "localhost",
            UserName = configuration["RabbitMQ:UserName"] ?? "guest",
            Password = configuration["RabbitMQ:Password"] ?? "guest"
        };

        var queueName = configuration["RabbitMQ:QueueName"] ?? "notification.jobs";

        await using var connection =
            await factory.CreateConnectionAsync(cancellationToken);

        await using var channel =
            await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await channel.QueueDeclareAsync(
            queue: queueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: cancellationToken);

        var body = JsonSerializer.SerializeToUtf8Bytes(job);
        var properties = new BasicProperties { Persistent = true };

        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: queueName,
            mandatory: true,
            basicProperties: properties,
            body: body,
            cancellationToken: cancellationToken);

        logger.LogInformation(
            "Published notification job {DeliveryId} to {QueueName}",
            job.DeliveryId,
            queueName);
    }
}