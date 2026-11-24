using System.Windows.Input;
using SimpleFtp.Services;

namespace SimpleFtp.ViewModels;

// Backs the Settings window. It edits its own copy; the main view model only applies Result when OK was pressed.
sealed class SettingsViewModel : ViewModelBase
{
    readonly AppSettings working;
    readonly RelayCommand okCmd, cancelCmd, resetCmd;

    public SettingsViewModel(AppSettings workingCopy)
    {
        working = workingCopy;
        Result = workingCopy;
        okCmd = new RelayCommand(Ok);
        cancelCmd = new RelayCommand(() => CloseRequested?.Invoke(false));
        resetCmd = new RelayCommand(() => Load(new AppSettings()));
        Load(workingCopy);
    }

    public ICommand OkCommand => okCmd;
    public ICommand CancelCommand => cancelCmd;
    public ICommand ResetCommand => resetCmd;

    public event Action<bool>? CloseRequested;   // true = accepted
    public AppSettings Result { get; private set; }

    // choices for the drop-downs
    public IReadOnlyList<ThemeMode> Themes { get; } = Enum.GetValues<ThemeMode>();
    public IReadOnlyList<AccentColor> Accents { get; } = Enum.GetValues<AccentColor>();
    public IReadOnlyList<LedSpeed> LedSpeeds { get; } = Enum.GetValues<LedSpeed>();
    public IReadOnlyList<FirewallMode> FirewallModes { get; } = Enum.GetValues<FirewallMode>();

    public ThemeMode Theme { get; set => SetProperty(ref field, value); }
    public AccentColor Accent { get; set => SetProperty(ref field, value); }
    public bool AlwaysOnTop { get; set => SetProperty(ref field, value); }
    public LedSpeed LedSpeed { get; set => SetProperty(ref field, value); }
    public int ResultSeconds { get; set => SetProperty(ref field, value); }
    public int LogFontSize { get; set => SetProperty(ref field, value); }
    public int LogMaxLines { get; set => SetProperty(ref field, value); }
    public bool LogTimestamps { get; set => SetProperty(ref field, value); }
    public bool LogAutoScroll { get; set => SetProperty(ref field, value); }
    public FirewallMode Firewall { get; set => SetProperty(ref field, value); }
    public bool FirewallRemoveOnStop { get; set => SetProperty(ref field, value); }
    public bool AutoStartServer { get; set => SetProperty(ref field, value); }
    public bool RememberServer { get; set => SetProperty(ref field, value); }

    void Load(AppSettings src)
    {
        Theme = src.Theme; Accent = src.Accent; AlwaysOnTop = src.AlwaysOnTop;
        LedSpeed = src.LedSpeed; ResultSeconds = src.ResultSeconds;
        LogFontSize = src.LogFontSize; LogMaxLines = src.LogMaxLines;
        LogTimestamps = src.LogTimestamps; LogAutoScroll = src.LogAutoScroll;
        Firewall = src.Firewall; FirewallRemoveOnStop = src.FirewallRemoveOnStop;
        AutoStartServer = src.AutoStartServer; RememberServer = src.RememberServer;
    }

    void Ok()
    {
        var s = working;
        s.Theme = Theme; s.Accent = Accent; s.AlwaysOnTop = AlwaysOnTop;
        s.LedSpeed = LedSpeed; s.ResultSeconds = ResultSeconds;
        s.LogFontSize = LogFontSize; s.LogMaxLines = LogMaxLines;
        s.LogTimestamps = LogTimestamps; s.LogAutoScroll = LogAutoScroll;
        s.Firewall = Firewall; s.FirewallRemoveOnStop = FirewallRemoveOnStop;
        s.AutoStartServer = AutoStartServer; s.RememberServer = RememberServer;
        s.Normalize();
        Result = s;
        CloseRequested?.Invoke(true);
    }
}
