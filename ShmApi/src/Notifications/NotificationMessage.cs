namespace ShmApi.Notifications;

public sealed record NotificationMessage(string Recipient, string Subject, string Body);
