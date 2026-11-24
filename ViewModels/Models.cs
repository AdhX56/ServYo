namespace SimpleFtp.ViewModels;

enum CopyState { Idle, Copied, Failed }
enum LogKind { Info, Muted, Good, Warn, Bad }
enum TransferKind { Idle, Busy, Done, Cancelled, Failed }
enum FirewallState { Unknown, Checking, Open, Closed, Error }

sealed record LogEntry(DateTimeOffset Time, string Text, LogKind Kind, IReadOnlyList<LogToken> Tokens);

// What the window needs to know to dress itself. A record, so an unchanged value raises no notification.
sealed record Appearance(Services.ThemeMode Theme, Services.AccentColor Accent, bool AlwaysOnTop);

// Marshals work back onto the UI thread (or runs it inline when there is no UI, e.g. in tests).
sealed class UiThread(SynchronizationContext? context)
{
    public void Post(Action action)
    {
        if (context == null) { action(); return; }
        try { context.Post(_ => action(), null); } catch { }
    }
}

// Lets the firewall view model ask which ports are currently selected without knowing about the server view model.
interface IPortSource
{
    int? FtpPortNumber { get; }    // null = FTP off or the port text is not valid
    int? SftpPortNumber { get; }   // SCP shares this port
}
