namespace Asterion.Services.Notifications.Delivery;

public interface INotificationSender
{
    bool CanHandle(DeliveryTarget target);

    /// <returns>ID of the sent message, null if the sender can't tell</returns>
    Task<ulong?> SendAsync(DeliveryTarget target, NotificationContent content, CancellationToken ct);
}
