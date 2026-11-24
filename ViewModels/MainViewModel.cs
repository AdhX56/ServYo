using System.Windows.Input;
using SimpleFtp.Services;

namespace SimpleFtp.ViewModels;

// The shell. It owns the child view models (Server, Activity, Log, Firewall), connects them to each other and to the
// settings, and exposes what only the window itself needs (appearance, the Settings command).
sealed class MainViewModel : ViewModelBase, IDisposable
{
    readonly AppSettingsService settings;
    readonly IDialogService dialogs;
    readonly RelayCommand openSettingsCmd;

    public MainViewModel(ActivityHub hub, IServerFactory servers, IDialogService dialogs, IClipboardService clipboard,
                         INetworkInfo network, ISettingsStore store, IFirewallService firewall, TimeProvider time,
                         SynchronizationContext? uiContext)
    {
        this.dialogs = dialogs;
        var ui = new UiThread(uiContext);
        settings = new AppSettingsService(store);

        Log = new LogViewModel(settings, clipboard, time, ui);
        hub.LogSink = Log.Write;
        Server = new ServerViewModel(hub, servers, dialogs, clipboard, network, time, ui);
        Activity = new ActivityViewModel(hub, settings, time, ui);
        Firewall = new FirewallViewModel(firewall, dialogs, settings, Server, time, ui, Log.Write);

        Server.Restore(settings.Current);
        Appearance = AppearanceOf(settings.Current);
        openSettingsCmd = new RelayCommand(OpenSettings);

        Server.Started += OnStarted;
        Server.Stopped += OnStopped;
        Server.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ServerViewModel.FtpPort) or nameof(ServerViewModel.SftpPort)
                or nameof(ServerViewModel.FtpEnabled) or nameof(ServerViewModel.SftpEnabled))
                Firewall.ScheduleRefresh();
        };
        settings.Changed += OnSettingsChanged;

        Firewall.ScheduleRefresh();   // show the current state of the default ports right away
    }

    public ServerViewModel Server { get; }
    public ActivityViewModel Activity { get; }
    public LogViewModel Log { get; }
    public FirewallViewModel Firewall { get; }

    public ICommand OpenSettingsCommand => openSettingsCmd;
    public Appearance Appearance { get; private set => SetProperty(ref field, value); }
    public bool AutoStartServer => settings.Current.AutoStartServer;

    static Appearance AppearanceOf(AppSettings s) => new(s.Theme, s.Accent, s.AlwaysOnTop);

    void OpenSettings()
    {
        var editor = new SettingsViewModel(settings.Current.Clone());
        if (dialogs.ShowSettings(editor)) settings.Apply(editor.Result);
    }

    void OnSettingsChanged()
    {
        Appearance = AppearanceOf(settings.Current);
        Persist();
        Firewall.ScheduleRefresh();
    }

    void OnStarted(int? ftpPort, int? sftpPort)
    {
        Persist();
        _ = Firewall.EnsureOpenAsync(ftpPort, sftpPort);
    }

    void OnStopped()
    {
        Activity.Reset();
        _ = Firewall.CloseAsync();
    }

    void Persist() => settings.Save(Server.Remember, ServerViewModel.Forget);   // the password is deliberately never saved

    // Asks before cancelling transfers that are still running. True = fine to stop / close.
    public bool ConfirmStopIfBusy() => Server.ConfirmStopIfBusy();

    public void Dispose()
    {
        settings.Changed -= OnSettingsChanged;
        Persist();
        Activity.Dispose();
        Server.Dispose();
        Firewall.CloseBlocking();
        Firewall.Dispose();
        Log.Dispose();
    }
}
