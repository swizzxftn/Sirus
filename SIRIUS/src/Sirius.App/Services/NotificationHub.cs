namespace Sirius.App.Services;

public enum NotificationKind
{
    Info,
    Success,
    Warning,
    Error
}

public sealed record NotificationMessage(string Title, string Message, NotificationKind Kind);

public sealed class NotificationHub
{
    public event EventHandler<NotificationMessage>? Raised;

    public void Info(string title, string message) => Raise(new NotificationMessage(title, message, NotificationKind.Info));
    public void Success(string title, string message) => Raise(new NotificationMessage(title, message, NotificationKind.Success));
    public void Warning(string title, string message) => Raise(new NotificationMessage(title, message, NotificationKind.Warning));
    public void Error(string title, string message) => Raise(new NotificationMessage(title, message, NotificationKind.Error));

    private void Raise(NotificationMessage message) => Raised?.Invoke(this, message);
}