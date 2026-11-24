using System.ComponentModel;
using System.Diagnostics;

namespace SimpleFtp.Services;

// One Windows Firewall inbound rule. Port rules open a single TCP port; a program rule (Port = null) opens
// every TCP port for this exe, which FTP passive-mode data connections need (they use random ports).
public sealed record FirewallRule(string Name, int? Port, string? Program)
{
    // The same command the app runs, shown to the person if they choose to do it by hand.
    public string AddCommand => Port is { } p
        ? $"netsh advfirewall firewall add rule name=\"{Name}\" dir=in action=allow protocol=TCP localport={p}"
        : $"netsh advfirewall firewall add rule name=\"{Name}\" dir=in action=allow protocol=TCP program=\"{Program}\"";

    public string DeleteCommand => $"netsh advfirewall firewall delete rule name=\"{Name}\"";
}

public sealed record FirewallResult(bool Ok, string Message);

sealed class WindowsFirewall : IFirewallService
{
    const int UacCancelled = 1223;   // ERROR_CANCELLED

    public IReadOnlyList<FirewallRule> RulesFor(int? ftpPort, int? sftpPort)
    {
        var list = new List<FirewallRule>();
        var exe = Environment.ProcessPath;
        if (ftpPort is { } f)
        {
            list.Add(new FirewallRule($"ServYo FTP {f}", f, null));
            // passive data connections: any port, but only for this program
            if (exe != null && IsSafe(exe)) list.Add(new FirewallRule("ServYo FTP data (passive)", null, exe));
        }
        if (sftpPort is { } s) list.Add(new FirewallRule($"ServYo SFTP/SCP {s}", s, null));
        return list;
    }

    // Looking a rule up needs no admin rights. netsh exits 0 when the rule exists.
    public bool Exists(FirewallRule rule)
    {
        try
        {
            var psi = new ProcessStartInfo("netsh", $"advfirewall firewall show rule name=\"{rule.Name}\"")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            using var p = Process.Start(psi)!;
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit(10000);
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    public FirewallResult Add(IReadOnlyList<FirewallRule> rules) =>
        RunElevated(rules.Select(r => r.AddCommand), " && ", "added");

    public FirewallResult Remove(IReadOnlyList<FirewallRule> rules) =>
        RunElevated(rules.Select(r => r.DeleteCommand), " & ", "removed");

    // netsh needs admin rights, so it runs through the "runas" verb: Windows shows one UAC prompt for the whole batch
    // (or none if the app is already elevated).
    static FirewallResult RunElevated(IEnumerable<string> commands, string joiner, string verb)
    {
        var chain = string.Join(joiner, commands);
        if (chain.Length == 0) return new FirewallResult(true, "nothing to do");
        try
        {
            var psi = new ProcessStartInfo("cmd.exe", $"/s /c \"{chain}\"")
            {
                Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden
            };
            using var p = Process.Start(psi);
            if (p == null) return new FirewallResult(false, "could not start netsh");
            if (!p.WaitForExit(30000)) return new FirewallResult(false, "netsh timed out");
            return p.ExitCode == 0
                ? new FirewallResult(true, $"rules {verb}")
                : new FirewallResult(false, $"netsh exited with code {p.ExitCode}");
        }
        catch (Win32Exception e) when (e.NativeErrorCode == UacCancelled)
        {
            return new FirewallResult(false, "administrator permission was declined");
        }
        catch (Exception e)
        {
            return new FirewallResult(false, e.Message);
        }
    }

    // The command runs through cmd.exe, so refuse paths with characters it would treat specially.
    static bool IsSafe(string s) => s.IndexOfAny(['"', '&', '%', '^', '|', '<', '>']) < 0;
}
