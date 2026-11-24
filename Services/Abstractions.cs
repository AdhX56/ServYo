using SimpleFtp.ViewModels;

namespace SimpleFtp.Services;

public interface IFileServer
{
    void Start();
    void Stop();
}

public interface IServerFactory
{
    IFileServer CreateFtp(string root, string user, string pass, int port);
    IFileServer CreateSftp(string root, string user, string pass, int port);
}

interface IDialogService
{
    string? PickFolder(string initial);
    void ShowError(string message);
    bool Confirm(string message);
    bool ShowSettings(SettingsViewModel settings);   // true = the person pressed OK
    bool Ask(string message);                          // plain Yes / No question, Yes is the default
}

public interface IClipboardService
{
    bool TrySetText(string text);
}

public interface INetworkInfo
{
    string LocalIp();
}

public interface ISettingsStore
{
    AppSettings Load();
    void Save(AppSettings settings);
}

public interface IFirewallService
{
    IReadOnlyList<FirewallRule> RulesFor(int? ftpPort, int? sftpPort);
    bool Exists(FirewallRule rule);
    FirewallResult Add(IReadOnlyList<FirewallRule> rules);
    FirewallResult Remove(IReadOnlyList<FirewallRule> rules);
}
