using Tmds.DBus.Protocol;

namespace GameSphere_desktop.Notices;

/// <summary>
/// A notice of the desktop, by the notification specification of freedesktop.org. With no actions. It is followed until
/// the service closes it, and closed by the app when it must go, so that there are never two.
/// </summary>
public sealed class LinuxNotifier(
    string? busAddress, IErrorLog log, TimeProvider? clock = null, Func<NoticeIcon, Task<string?>>? picture = null) : INotifier
{
    private const string Service = "org.freedesktop.Notifications";
    private const string ObjectPathName = "/org/freedesktop/Notifications";
    private const int LetTheSystemDecide = -1;
    private static readonly TimeSpan CallLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PictureLimit = TimeSpan.FromSeconds(3);
    // A bit more than a notice usually stays.
    private static readonly TimeSpan LongestShown = TimeSpan.FromSeconds(12);

    public async Task ShowAsync(Notice notice, CancellationToken close)
    {
        if (busAddress is null)
        {
            return;
        }

        // First, while still in the thread of the window, where it is drawn.
        var image = await PictureOfAsync(notice, close);
        try
        {
            using var bus = new DBusConnection(busAddress);
            await bus.ConnectAsync().AsTask().WaitAsync(CallLimit, close);
            var capabilities = await bus.CallMethodAsync(
                AskCapabilities(bus), static (message, _) => message.GetBodyReader().ReadArrayOfString()).WaitAsync(CallLimit, close);
            await ShowUntilClosedAsync(bus, notice.Title, Escape(BodyOf(notice), capabilities), image, close);
        }
        catch (Exception exception) when (exception is DBusExceptionBase or TimeoutException or IOException or InvalidOperationException
            or System.Net.Sockets.SocketException)
        {
            log.Write("Notices.Linux", exception);
        }
    }

    // The notice goes with or without it.
    private async Task<string> PictureOfAsync(Notice notice, CancellationToken close)
    {
        if (notice.Icon is not { } icon || picture is null)
        {
            return string.Empty;
        }

        try
        {
            return await picture(icon).WaitAsync(PictureLimit, close) ?? string.Empty;
        }
        catch (Exception exception) when (!close.IsCancellationRequested)
        {
            log.Write("Notices.Picture", exception);
            return string.Empty;
        }
    }

    // One sentence after the other.
    private static string BodyOf(Notice notice)
    {
        string[] parts =
        [
            .. new[] { notice.XpText is null ? null : notice.XpText + ".", notice.Body, notice.More, notice.Context }
                .Where(part => !string.IsNullOrEmpty(part)).Cast<string>(),
        ];
        return string.Join(' ', parts.Select((part, index) => index == parts.Length - 1 || part[^1] is '.' or '!' or '?' ? part : part + "."));
    }

    private async Task ShowUntilClosedAsync(DBusConnection bus, string title, string body, string image, CancellationToken close)
    {
        var gate = new Lock();
        var ended = new HashSet<uint>();
        var gone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        uint? shown = null;
        // Watched before it is shown, so that a quick closing is not missed.
        using var watch = await bus.WatchSignalAsync(Service, ObjectPathName, Service, "NotificationClosed",
            static (message, _) => message.GetBodyReader().ReadUInt32(),
            (Notification<uint> closed) =>
            {
                lock (gate)
                {
                    if (closed.HasValue)
                    {
                        ended.Add(closed.Value);
                    }

                    // Without the service nothing else will be heard.
                    if (!closed.HasValue || (shown is { } id && ended.Contains(id)))
                    {
                        gone.TrySetResult();
                    }
                }
            },
            ObserverFlags.EmitOnConnectionFailed, emitOnCapturedContext: false).AsTask().WaitAsync(CallLimit, close);

        // Not cancelled here, because without the number it could not be closed.
        var number = await bus.CallMethodAsync(Notify(bus, title, body, image), static (message, _) => message.GetBodyReader().ReadUInt32())
            .WaitAsync(CallLimit);
        lock (gate)
        {
            shown = number;
            if (ended.Contains(number))
            {
                return;
            }
        }

        try
        {
            await gone.Task.WaitAsync(LongestShown, clock ?? TimeProvider.System, close);
        }
        catch (Exception exception) when (exception is TimeoutException or OperationCanceledException)
        {
            await bus.CallMethodAsync(CloseNotification(bus, number)).WaitAsync(CallLimit);
        }
    }

    private static MessageBuffer CloseNotification(DBusConnection bus, uint number)
    {
        var writer = bus.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(Service, ObjectPathName, Service, "CloseNotification", "u");
            writer.WriteUInt32(number);
            return writer.CreateMessage();
        }
        finally
        {
            writer.Dispose();
        }
    }

    /// <summary>A service that reads markup would take a title with <c>&lt;</c> for one.</summary>
    public static string Escape(string text, IReadOnlyList<string> capabilities) => capabilities.Contains("body-markup")
        ? text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
        : text;

    private static MessageBuffer AskCapabilities(DBusConnection bus)
    {
        using var writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, ObjectPathName, Service, "GetCapabilities");
        return writer.CreateMessage();
    }

    private static MessageBuffer Notify(DBusConnection bus, string title, string body, string image)
    {
        var writer = bus.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(Service, ObjectPathName, Service, "Notify", "susssasa{sv}i");
            writer.WriteString("GameSphere");
            writer.WriteUInt32(0);
            writer.WriteString(image);
            writer.WriteString(title);
            writer.WriteString(body);
            writer.WriteArray(Array.Empty<string>());
            var hints = writer.WriteDictionaryStart();
            if (image.Length > 0)
            {
                writer.WriteDictionaryEntryStart();
                writer.WriteString("image-path");
                writer.WriteVariantString(image);
            }

            writer.WriteDictionaryEnd(hints);
            writer.WriteInt32(LetTheSystemDecide);
            return writer.CreateMessage();
        }
        finally
        {
            writer.Dispose();
        }
    }
}
