namespace Notification.Contracts;

public record SendNotificationJob(
    Guid DeliveryId,
    Guid CampaignId,
    string Recipient,
    string Subject,
    string Message);