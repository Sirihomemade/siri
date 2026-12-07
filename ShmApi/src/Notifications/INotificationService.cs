namespace ShmApi.Notifications;

public interface INotificationService
{
    Task SendAsync(NotificationMessage notification, CancellationToken cancellationToken);
}
