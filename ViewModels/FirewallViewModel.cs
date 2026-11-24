using System.Windows.Input;
using SimpleFtp.Services;

namespace SimpleFtp.ViewModels;

// Windows Firewall: shows whether the selected ports are open, opens them on request ("Allow in Firewall" button) or
// automatically / after asking when the servers start, depending on the setting.
sealed class FirewallViewModel : ViewModelBase, IDisposable
{
    static readonly TimeSpan RefreshDelay = TimeSpan.FromMilliseconds(500);

    readonly IFirewallService firewall;
    readonly IDialogService dialogs;
    readonly AppSettingsService settings;
    readonly IPortSource ports;
    readonly TimeProvider time;
    readonly UiThread ui;
    readonly Action<string> log;
    readonly RelayCommand allowCmd;
    List<FirewallRule> added = new();   // rules this run created (only these are removed on stop)
    ITimer? debounce;
    int version;

    public FirewallViewModel(IFirewallService firewall, IDialogService dialogs, AppSettingsService settings,
                             IPortSource ports, TimeProvider time, UiThread ui, Action<string> log)
    {
        this.firewall = firewall; this.dialogs = dialogs; this.settings = settings; this.ports = ports;
        this.time = time; this.ui = ui; this.log = log;
        allowCmd = new RelayCommand(() => _ = AllowNowAsync(), () => !IsBusy && HasPorts);
    }

    public ICommand AllowNowCommand => allowCmd;

    public FirewallState State { get; private set => SetProperty(ref field, value); }
    public string StatusText { get; private set => SetProperty(ref field, value); } = "Firewall: not checked yet";

    public bool IsBusy
    {
        get;
        private set { if (SetProperty(ref field, value)) allowCmd.RaiseCanExecuteChanged(); }
    }

    bool HasPorts => ports.FtpPortNumber != null || ports.SftpPortNumber != null;

    // The ports or protocols changed: re-check shortly (waits until typing pauses).
    public void ScheduleRefresh()
    {
        allowCmd.RaiseCanExecuteChanged();
        debounce?.Dispose();
        debounce = time.CreateTimer(_ => ui.Post(() => _ = RefreshAsync()), null, RefreshDelay, Timeout.InfiniteTimeSpan);
    }

    public async Task RefreshAsync()
    {
        var mine = ++version;
        allowCmd.RaiseCanExecuteChanged();
        var rules = firewall.RulesFor(ports.FtpPortNumber, ports.SftpPortNumber);
        if (rules.Count == 0)
        {
            State = FirewallState.Unknown;
            StatusText = "Firewall: enable FTP or SFTP with a valid port";
            return;
        }
        State = FirewallState.Checking;
        StatusText = "Firewall: checking...";
        try
        {
            var missing = await Task.Run(() => rules.Where(r => !firewall.Exists(r)).ToList());
            if (mine != version) return;   // a newer check is already running
            var text = PortText(rules);
            if (missing.Count == 0) { State = FirewallState.Open; StatusText = $"Firewall: {text} allowed"; }
            else { State = FirewallState.Closed; StatusText = $"Firewall: {text} not allowed yet"; }
        }
        catch
        {
            if (mine != version) return;
            State = FirewallState.Error;
            StatusText = "Firewall: could not check";
        }
    }

    // The "Allow in Firewall" button: always automatic, whatever the Settings mode says.
    public async Task AllowNowAsync()
    {
        var rules = firewall.RulesFor(ports.FtpPortNumber, ports.SftpPortNumber);
        if (rules.Count == 0) return;
        IsBusy = true;
        try
        {
            var missing = await Task.Run(() => rules.Where(r => !firewall.Exists(r)).ToList());
            if (missing.Count == 0) log("firewall: ports already allowed");
            else await AddAsync(missing);
        }
        catch (Exception e) { log($"firewall: adding rules failed ({e.Message}), other devices may be blocked"); }
        finally { IsBusy = false; }
        await RefreshAsync();
    }

    // Runs when the servers start: Off does nothing, Manual asks first, Auto just does it.
    public async Task EnsureOpenAsync(int? ftpPort, int? sftpPort)
    {
        var mode = settings.Current.Firewall;
        try
        {
            if (mode != FirewallMode.Off)
            {
                var rules = firewall.RulesFor(ftpPort, sftpPort);
                var missing = await Task.Run(() => rules.Where(r => !firewall.Exists(r)).ToList());
                if (missing.Count == 0) log("firewall: ports already allowed");
                else if (mode == FirewallMode.Manual && !AskFirst(missing))
                {
                    log("firewall: not changed, other devices may be blocked. To allow it yourself, run as administrator:");
                    foreach (var r in missing) log("  " + r.AddCommand);
                }
                else
                {
                    IsBusy = true;
                    try { await AddAsync(missing); } finally { IsBusy = false; }
                }
            }
        }
        catch (Exception e) { log($"firewall: adding rules failed ({e.Message}), other devices may be blocked"); }
        await RefreshAsync();
    }

    bool AskFirst(List<FirewallRule> missing)
    {
        var extra = missing.Any(r => r.Port == null) ? "\n(FTP passive mode also needs ServYo itself to be allowed.)" : "";
        return dialogs.Ask($"Allow port {PortText(missing, false)} through Windows Firewall so other devices can connect?{extra}\n\n" +
                           "Windows will ask for administrator permission.");
    }

    async Task AddAsync(List<FirewallRule> missing)
    {
        var result = await Task.Run(() => firewall.Add(missing));
        if (result.Ok)
        {
            added.AddRange(missing);
            log("firewall: allowed " + string.Join(", ", missing.Select(r => r.Port is { } p ? $"port {p}" : "ServYo passive data")));
        }
        else log($"firewall: adding rules failed ({result.Message}), other devices may be blocked");
    }

    // Servers stopped: remove the rules this run added, if the setting asks for it.
    public async Task CloseAsync()
    {
        var rules = TakeAdded();
        if (rules.Count == 0 || !settings.Current.FirewallRemoveOnStop) return;
        IsBusy = true;
        try { Report(await Task.Run(() => firewall.Remove(rules))); }
        finally { IsBusy = false; }
        await RefreshAsync();
    }

    // Same, for when the window is closing (nothing is left to await).
    public void CloseBlocking()
    {
        var rules = TakeAdded();
        if (rules.Count == 0 || !settings.Current.FirewallRemoveOnStop) return;
        Report(firewall.Remove(rules));
    }

    void Report(FirewallResult r) => log(r.Ok ? "firewall: rules removed" : $"firewall: removing rules failed ({r.Message})");

    List<FirewallRule> TakeAdded()
    {
        var r = added;
        added = new();
        return r;
    }

    static string PortText(IEnumerable<FirewallRule> rules, bool withWord = true)
    {
        var list = rules.Where(r => r.Port != null).Select(r => r.Port!.Value.ToString()).ToList();
        var joined = string.Join(", ", list);
        return withWord ? (list.Count == 1 ? $"port {joined}" : $"ports {joined}") : joined;
    }

    public void Dispose() => debounce?.Dispose();
}
