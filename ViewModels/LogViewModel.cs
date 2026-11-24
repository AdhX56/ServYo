using System.Text;
using System.Windows.Input;
using SimpleFtp.Services;

namespace SimpleFtp.ViewModels;

// Owns the log: the lines, their colour classification and tokens, trimming, and the copy / clear commands.
sealed class LogViewModel : ViewModelBase, IDisposable
{
    static readonly TimeSpan CopyFlash = TimeSpan.FromMilliseconds(1300);

    readonly AppSettingsService settings;
    readonly IClipboardService clipboard;
    readonly TimeProvider time;
    readonly UiThread ui;
    readonly List<LogEntry> entries = new();
    readonly RelayCommand clearCmd, copyAllCmd, copySelectionCmd;
    ITimer? copyReset;

    public LogViewModel(AppSettingsService settings, IClipboardService clipboard, TimeProvider time, UiThread ui)
    {
        this.settings = settings; this.clipboard = clipboard; this.time = time; this.ui = ui;
        clearCmd = new RelayCommand(Clear, () => entries.Count > 0);
        copyAllCmd = new RelayCommand(CopyAll, () => entries.Count > 0);
        copySelectionCmd = new RelayCommand(p => CopyText(p as string), p => p is string { Length: > 0 });
        settings.Changed += OnSettingsChanged;
    }

    public ICommand ClearCommand => clearCmd;
    public ICommand CopyAllCommand => copyAllCmd;
    public ICommand CopySelectionCommand => copySelectionCmd;   // parameter = the selected text

    public IReadOnlyList<LogEntry> Entries => entries;
    public bool ShowTimestamps => settings.Current.LogTimestamps;
    public bool AutoScroll => settings.Current.LogAutoScroll;
    public int FontSize => settings.Current.LogFontSize;
    public int MaxLines => settings.Current.LogMaxLines;

    public CopyState CopyState { get; private set => SetProperty(ref field, value); }

    public event Action<LogEntry>? Added;
    public event Action? Cleared;
    public event Action? Reset;   // settings changed: show every line again with the new format

    // Safe to call from any thread (the servers do).
    public void Write(string text) => ui.Post(() => Add(text));

    void Add(string text)
    {
        var e = new LogEntry(time.GetLocalNow(), text, Classify(text), LogTokenizer.Tokenize(text));
        entries.Add(e);
        Trim();
        if (entries.Count == 1) RaiseCommands();
        Added?.Invoke(e);
    }

    void Trim()
    {
        if (entries.Count > MaxLines) entries.RemoveRange(0, entries.Count - MaxLines);
    }

    void OnSettingsChanged()
    {
        Trim();
        OnPropertyChanged(nameof(ShowTimestamps));
        OnPropertyChanged(nameof(AutoScroll));
        OnPropertyChanged(nameof(FontSize));
        Reset?.Invoke();
    }

    void Clear()
    {
        entries.Clear();
        Cleared?.Invoke();
        RaiseCommands();
    }

    void RaiseCommands()
    {
        clearCmd.RaiseCanExecuteChanged();
        copyAllCmd.RaiseCanExecuteChanged();
    }

    public string Format(LogEntry e) => ShowTimestamps ? $"{e.Time:HH:mm:ss}  {e.Text}" : e.Text;

    // The whole log as plain text, one line per entry, in the format currently shown.
    public string PlainText()
    {
        var sb = new StringBuilder();
        foreach (var e in entries) sb.Append(Format(e)).Append("\r\n");
        return sb.ToString();
    }

    void CopyAll() => CopyText(PlainText());

    void CopyText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        CopyState = clipboard.TrySetText(text) ? CopyState.Copied : CopyState.Failed;
        copyReset?.Dispose();
        copyReset = time.CreateTimer(_ => ui.Post(() => CopyState = CopyState.Idle), null, CopyFlash, Timeout.InfiniteTimeSpan);
    }

    // Decides the base colour of a whole line.
    internal static LogKind Classify(string s)
    {
        if (s.StartsWith("firewall: not changed") || s.StartsWith("firewall: adding rules failed")) return s.Contains("failed") ? LogKind.Bad : LogKind.Warn;
        if (s.StartsWith("firewall: allowed") || s.StartsWith("firewall: ports already") || s.StartsWith("firewall: rules removed")) return LogKind.Good;
        if (s.StartsWith("  netsh")) return LogKind.Muted;
        if (s.Contains("FAILED") || s.Contains(" failed") || s.Contains("denied") || s.Contains("error")) return LogKind.Bad;
        if (s.Contains("cancelled")) return LogKind.Warn;
        if (s.Contains("login ok") || s.Contains("completed") || s == "started") return LogKind.Good;
        if (s.Contains("connect ") || s.Contains("disconnect ") || s.StartsWith("sftp host key")) return LogKind.Muted;
        return LogKind.Info;
    }

    public void Dispose()
    {
        settings.Changed -= OnSettingsChanged;
        copyReset?.Dispose();
    }
}
