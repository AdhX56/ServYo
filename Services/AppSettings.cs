namespace SimpleFtp.Services;

public enum ThemeMode { Ubuntu, Light, Dark }
public enum AccentColor { Orange, Blue, Teal, Purple, Pink }
public enum LedSpeed { Fast, Normal, Slow }   // Fast = the original timing
public enum FirewallMode { Off, Manual, Auto } // Manual = ask before adding rules, Auto = add them without asking

// Everything the Settings window edits, plus the server fields remembered between runs. Saved as JSON.
// The password is never written to disk.
public sealed class AppSettings
{
    // appearance
    public ThemeMode Theme { get; set; } = ThemeMode.Ubuntu;
    public AccentColor Accent { get; set; } = AccentColor.Orange;
    public bool AlwaysOnTop { get; set; }

    // activity LEDs
    public LedSpeed LedSpeed { get; set; } = LedSpeed.Normal;
    public int ResultSeconds { get; set; } = 8;          // how long Completed / Cancelled / Failed stay lit

    // log
    public int LogFontSize { get; set; } = 10;
    public int LogMaxLines { get; set; } = 1000;
    public bool LogTimestamps { get; set; } = true;
    public bool LogAutoScroll { get; set; } = true;

    // Windows Firewall: open the chosen FTP / SFTP / SCP ports so clients are not blocked. Auto = add the rules
    // automatically when the server starts (Windows still shows one administrator prompt).
    public FirewallMode Firewall { get; set; } = FirewallMode.Auto;
    public bool FirewallRemoveOnStop { get; set; }       // delete the rules this run added when the server stops

    public bool AutoStartServer { get; set; }            // start the server automatically when ServYo opens (off by default)

    // remembered between runs (null = never saved, use the built-in default)
    public bool RememberServer { get; set; } = true;
    public string? Folder { get; set; }
    public string? Username { get; set; }
    public string? FtpPort { get; set; }
    public string? SftpPort { get; set; }
    public bool? FtpEnabled { get; set; }
    public bool? SftpEnabled { get; set; }
    public bool? ScpEnabled { get; set; }
    public bool? AnonymousEnabled { get; set; }
    public Access? AnonAccess { get; set; }              // what anonymous logins may do
    public Access? UserAccess { get; set; }              // what the logged-in account may do (permission control)

    public AppSettings Clone() => (AppSettings)MemberwiseClone();

    // Keeps a hand-edited or old settings file inside sane limits.
    public void Normalize()
    {
        if (!Enum.IsDefined(Theme)) Theme = ThemeMode.Ubuntu;
        if (!Enum.IsDefined(Accent)) Accent = AccentColor.Orange;
        if (!Enum.IsDefined(LedSpeed)) LedSpeed = LedSpeed.Normal;
        if (!Enum.IsDefined(Firewall)) Firewall = FirewallMode.Auto;
        ResultSeconds = Math.Clamp(ResultSeconds, 2, 30);
        LogFontSize = Math.Clamp(LogFontSize, 8, 18);
        LogMaxLines = Math.Clamp(LogMaxLines, 100, 5000);
    }
}
