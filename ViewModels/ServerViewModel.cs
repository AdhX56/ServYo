using System.Windows.Input;
using SimpleFtp.Services;

namespace SimpleFtp.ViewModels;

// Everything about running the servers: the form fields, Start / Stop, and the addresses to connect to.
sealed class ServerViewModel : ViewModelBase, IPortSource, IDisposable
{
    static readonly TimeSpan CopyFlash = TimeSpan.FromMilliseconds(1300);

    readonly ActivityHub hub;
    readonly IServerFactory servers;
    readonly IDialogService dialogs;
    readonly IClipboardService clipboard;
    readonly INetworkInfo network;
    readonly TimeProvider time;
    readonly UiThread ui;
    readonly RelayCommand toggleCmd, browseCmd, copyFtpCmd, copySftpCmd, copyScpCmd;
    IFileServer? ftp, sftp;
    ITimer? ftpCopyReset, sftpCopyReset, scpCopyReset;

    public ServerViewModel(ActivityHub hub, IServerFactory servers, IDialogService dialogs, IClipboardService clipboard,
                           INetworkInfo network, TimeProvider time, UiThread ui)
    {
        this.hub = hub; this.servers = servers; this.dialogs = dialogs; this.clipboard = clipboard;
        this.network = network; this.time = time; this.ui = ui;

        toggleCmd = new RelayCommand(Toggle);
        browseCmd = new RelayCommand(Browse, () => !IsRunning);
        copyFtpCmd = new RelayCommand(() => Copy(FtpAddress, s => FtpCopyState = s, ref ftpCopyReset), () => HasFtpAddress);
        copySftpCmd = new RelayCommand(() => Copy(SftpAddress, s => SftpCopyState = s, ref sftpCopyReset), () => HasSftpAddress);
        copyScpCmd = new RelayCommand(() => Copy(ScpAddress, s => ScpCopyState = s, ref scpCopyReset), () => HasScpAddress);
    }

    // The servers are up (ftp port / sftp port are null when that server is off) or down again.
    public event Action<int?, int?>? Started;
    public event Action? Stopped;

    public ICommand ToggleCommand => toggleCmd;
    public ICommand BrowseCommand => browseCmd;
    public ICommand CopyFtpCommand => copyFtpCmd;
    public ICommand CopySftpCommand => copySftpCmd;
    public ICommand CopyScpCommand => copyScpCmd;

    // ---------------- form fields (two-way) ----------------
    public string Folder { get; set => SetProperty(ref field, value); } = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    public string Username { get; set => SetProperty(ref field, value); } = "user";
    public string Password { get; set => SetProperty(ref field, value); } = "pass";
    public bool ShowPassword { get; set => SetProperty(ref field, value); }
    public bool FtpEnabled { get; set => SetProperty(ref field, value); } = true;
    public bool SftpEnabled
    {
        get;
        set { if (SetProperty(ref field, value)) OnPropertyChanged(nameof(ScpEditable)); }
    } = true;

    // Classic SCP protocol (scp -O, older clients). Modern scp clients use SFTP and only need the SFTP server.
    public bool ScpEnabled { get; set => SetProperty(ref field, value); } = true;
    public string FtpPort { get; set => SetProperty(ref field, value); } = "2121";
    public string SftpPort { get; set => SetProperty(ref field, value); } = "2222";

    public bool AnonymousEnabled
    {
        get;
        set { if (SetProperty(ref field, value)) OnPropertyChanged(nameof(AnonAccessEditable)); }
    } = false;   // off by default: only the username / password account may connect

    // The permission choices shown in the drop-downs.
    public IReadOnlyList<Access> AccessLevels { get; } = Enum.GetValues<Access>();

    // What anonymous logins may do (read-only by default).
    public Access AnonAccess { get; set => SetProperty(ref field, value); } = Access.ReadOnly;

    // What the logged-in account may do (full access by default). Read-only = download / list only.
    public Access UserAccess { get; set => SetProperty(ref field, value); } = Access.Full;

    // ---------------- state ----------------
    public bool IsRunning
    {
        get;
        private set
        {
            if (!SetProperty(ref field, value)) return;
            OnPropertyChanged(nameof(IsIdle));
            OnPropertyChanged(nameof(StartStopText));
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(AnonAccessEditable));
            OnPropertyChanged(nameof(ScpEditable));
            browseCmd.RaiseCanExecuteChanged();
        }
    }

    public bool IsIdle => !IsRunning;
    public bool AnonAccessEditable => IsIdle && AnonymousEnabled;
    public bool ScpEditable => IsIdle && SftpEnabled;
    public string StartStopText => IsRunning ? "Stop" : "Start";
    public string StatusText => IsRunning ? "Running" : "Stopped";

    public string FtpAddress
    {
        get;
        private set { if (SetProperty(ref field, value)) { OnPropertyChanged(nameof(HasFtpAddress)); copyFtpCmd.RaiseCanExecuteChanged(); } }
    } = "";

    public string SftpAddress
    {
        get;
        private set { if (SetProperty(ref field, value)) { OnPropertyChanged(nameof(HasSftpAddress)); copySftpCmd.RaiseCanExecuteChanged(); } }
    } = "";

    public string ScpAddress
    {
        get;
        private set { if (SetProperty(ref field, value)) { OnPropertyChanged(nameof(HasScpAddress)); copyScpCmd.RaiseCanExecuteChanged(); } }
    } = "";

    public bool HasFtpAddress => FtpAddress.Length > 0;
    public bool HasSftpAddress => SftpAddress.Length > 0;
    public bool HasScpAddress => ScpAddress.Length > 0;

    public CopyState FtpCopyState { get; private set => SetProperty(ref field, value); }
    public CopyState SftpCopyState { get; private set => SetProperty(ref field, value); }
    public CopyState ScpCopyState { get; private set => SetProperty(ref field, value); }

    // ports as numbers (for the firewall); null when that server is off or the text is not a valid port
    public int? FtpPortNumber => FtpEnabled && TryPort(FtpPort, out var p) ? p : null;
    public int? SftpPortNumber => SftpEnabled && TryPort(SftpPort, out var p) ? p : null;

    // ---------------- remembered fields ----------------
    public void Restore(AppSettings s)
    {
        if (!s.RememberServer) return;
        if (!string.IsNullOrWhiteSpace(s.Folder) && Directory.Exists(s.Folder)) Folder = s.Folder;
        if (!string.IsNullOrEmpty(s.Username)) Username = s.Username;
        if (s.FtpPort != null && TryPort(s.FtpPort, out _)) FtpPort = s.FtpPort;
        if (s.SftpPort != null && TryPort(s.SftpPort, out _)) SftpPort = s.SftpPort;
        if (s.FtpEnabled is { } a) FtpEnabled = a;
        if (s.SftpEnabled is { } b) SftpEnabled = b;
        if (s.ScpEnabled is { } c) ScpEnabled = c;
        if (s.AnonymousEnabled is { } d) AnonymousEnabled = d;
        if (s.AnonAccess is { } e) AnonAccess = e;
        if (s.UserAccess is { } f) UserAccess = f;
    }

    public void Remember(AppSettings s)
    {
        s.Folder = Folder; s.Username = Username; s.FtpPort = FtpPort; s.SftpPort = SftpPort;
        s.FtpEnabled = FtpEnabled; s.SftpEnabled = SftpEnabled; s.ScpEnabled = ScpEnabled;
        s.AnonymousEnabled = AnonymousEnabled; s.AnonAccess = AnonAccess;
        s.UserAccess = UserAccess;
    }

    public static void Forget(AppSettings s)
    {
        s.Folder = s.Username = s.FtpPort = s.SftpPort = null;
        s.FtpEnabled = s.SftpEnabled = s.ScpEnabled = s.AnonymousEnabled = null;
        s.AnonAccess = s.UserAccess = null;
    }

    // ---------------- commands ----------------
    void Browse()
    {
        var picked = dialogs.PickFolder(Folder);
        if (picked != null) Folder = picked;
    }

    void Toggle()
    {
        if (IsRunning)
        {
            if (!ConfirmStopIfBusy()) return;
            StopAll();
            hub.Log("stopped");
            return;
        }

        var folder = Folder.Trim().Trim('"');
        if (!Directory.Exists(folder)) { dialogs.ShowError("Folder does not exist"); return; }
        if (Username.Length == 0 || Password.Length == 0) { dialogs.ShowError("Username and password required"); return; }
        if (!FtpEnabled && !SftpEnabled) { dialogs.ShowError("Enable FTP or SFTP"); return; }
        int fp = 0, sp = 0;
        if (FtpEnabled && !TryPort(FtpPort, out fp)) { dialogs.ShowError("Bad FTP port"); return; }
        if (SftpEnabled && !TryPort(SftpPort, out sp)) { dialogs.ShowError("Bad SFTP port"); return; }
        if (FtpEnabled && SftpEnabled && fp == sp) { dialogs.ShowError("Ports must differ"); return; }

        hub.AnonEnabled = AnonymousEnabled;
        hub.ScpEnabled = SftpEnabled && ScpEnabled;
        hub.AnonRights = AnonAccess.ToRights();
        hub.UserRights = UserAccess.ToRights();

        var ip = network.LocalIp();
        string ftpUrl = "", sftpUrl = "", scpCmd = "";
        string which = "";
        try
        {
            if (FtpEnabled)
            {
                which = "FTP";
                ftp = servers.CreateFtp(folder, Username, Password, fp);
                ftp.Start();
                ftpUrl = $"ftp://{ip}:{fp}";
            }
            if (SftpEnabled)
            {
                which = "SFTP";
                sftp = servers.CreateSftp(folder, Username, Password, sp);
                sftp.Start();
                // WinSCP-friendly session URLs: paste straight into WinSCP's address bar
                // (host, port, protocol and user are filled in; WinSCP then asks for the password).
                var userPart = string.IsNullOrEmpty(Username) ? "" : $"{Uri.EscapeDataString(Username)}@";
                sftpUrl = $"sftp://{userPart}{ip}:{sp}";
                if (hub.ScpEnabled) scpCmd = $"scp://{userPart}{ip}:{sp}";
            }
        }
        catch (Exception e)
        {
            StopServers();
            dialogs.ShowError($"{which} server could not start: {e.Message}");
            return;
        }

        FtpAddress = ftpUrl;
        SftpAddress = sftpUrl;
        ScpAddress = scpCmd;
        IsRunning = true;
        hub.Log("started");
        if (hub.AnonEnabled) hub.Log($"anonymous login enabled ({AnonAccess switch { Access.Full => "full access", Access.Upload => "can upload", _ => "read-only" }})");
        Started?.Invoke(FtpEnabled ? fp : null, SftpEnabled ? sp : null);
    }

    // Asks before cancelling transfers that are still running. True = fine to stop / close.
    public bool ConfirmStopIfBusy()
    {
        var n = hub.Active.Count;
        if (n == 0) return true;
        return dialogs.Confirm($"{n} transfer{(n == 1 ? " is" : "s are")} still in progress and will be cancelled.\n" +
                               "Unfinished uploads will not replace existing files.\n\nStop anyway?");
    }

    static bool TryPort(string text, out int port) => int.TryParse(text, out port) && port is >= 1 and <= 65535;

    void StopAll()
    {
        StopServers();
        IsRunning = false;
        FtpAddress = SftpAddress = ScpAddress = "";
        Stopped?.Invoke();
    }

    public void StopServers()
    {
        ftp?.Stop(); ftp = null;
        sftp?.Stop(); sftp = null;
    }

    void Copy(string text, Action<CopyState> set, ref ITimer? reset)
    {
        set(clipboard.TrySetText(text) ? CopyState.Copied : CopyState.Failed);
        reset?.Dispose();
        reset = time.CreateTimer(_ => ui.Post(() => set(CopyState.Idle)), null, CopyFlash, Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        ftpCopyReset?.Dispose();
        sftpCopyReset?.Dispose();
        scpCopyReset?.Dispose();
        StopServers();
    }
}
