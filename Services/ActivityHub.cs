using System.Collections.Concurrent;

namespace SimpleFtp.Services;

enum Proto { FTP, SFTP, SCP }

// Send    = server sends a file to the client   (client download)
// Receive = server receives a file from client  (client upload)
enum Dir { Send, Receive }

enum Outcome { Running, Done, Cancelled, Failed }

// Basic permissions. Download / listing is always allowed once logged in; these gate the write actions.
[Flags]
enum Rights { None = 0, Upload = 1, Delete = 2, Rename = 4, MakeDir = 8, All = Upload | Delete | Rename | MakeDir }

// The level shown to the user per account. Maps to a set of Rights. Public because AppSettings persists it.
public enum Access { Full, Upload, ReadOnly }

static class AccessExtensions
{
    public static Rights ToRights(this Access a) => a switch
    {
        Access.Full => Rights.All,
        Access.Upload => Rights.Upload | Rights.MakeDir,   // may upload and make folders, but not delete or rename
        _ => Rights.None,                                   // read-only: download and list only
    };
}

static class OutcomeExtensions
{
    // C# 14 extension member
    extension(Outcome o)
    {
        public string Word => o switch
        {
            Outcome.Done => "completed",
            Outcome.Cancelled => "cancelled",
            Outcome.Failed => "failed",
            _ => "running",
        };
    }
}

sealed class Xfer
{
    public int Id;
    public Proto Proto;
    public Dir Dir;
    public string Name = "";
    public long Bytes;                         // updated with Interlocked.Add
    public long Total;                         // total bytes expected, 0 when unknown (gives an indeterminate bar)
    public volatile Outcome State = Outcome.Running;
}

// Shared by both servers and the UI: logging, anonymous settings, login + transfer events.
sealed class ActivityHub
{
    public Action<string> LogSink = _ => { };
    public volatile bool AnonEnabled;
    public volatile Rights AnonRights = Rights.None;   // anonymous: read-only by default
    public volatile Rights UserRights = Rights.All;    // the logged-in account: full access by default
    public volatile bool ScpEnabled = true;   // SCP rides on the SSH (SFTP) port
    public readonly ConcurrentDictionary<int, Xfer> Active = new();

    public event Action<Proto, bool, string>? LoginEvent;   // proto, ok, user
    public event Action<Xfer>? XferEvent;                   // fired on start and on end

    int nextId;

    public void Log(string s) => LogSink(s);

    public static bool IsAnonName(string? u) =>
        u != null && (u.Equals("anonymous", StringComparison.OrdinalIgnoreCase) || u.Equals("ftp", StringComparison.OrdinalIgnoreCase));

    static string Pre(Proto p) => p switch { Proto.SFTP => "sftp ", Proto.SCP => "scp ", _ => "ftp " };
    static string Verb(Dir d) => d == Dir.Send ? "download" : "upload";

    public void Login(Proto p, bool ok, string user, string who)
    {
        LogSink($"{Pre(p)}login {(ok ? "ok" : "FAILED")}: {user} from {who}");
        LoginEvent?.Invoke(p, ok, user);
    }

    public Xfer Begin(Proto p, Dir d, string name)
    {
        var x = new Xfer { Id = Interlocked.Increment(ref nextId), Proto = p, Dir = d, Name = name };
        Active[x.Id] = x;
        LogSink($"{Pre(p)}{Verb(d)} {name}");
        XferEvent?.Invoke(x);
        return x;
    }

    public void End(Xfer x, Outcome o)
    {
        lock (x)
        {
            if (x.State != Outcome.Running) return;
            x.State = o;
        }
        Active.TryRemove(x.Id, out _);
        LogSink($"{Pre(x.Proto)}{Verb(x.Dir)} {o.Word}: {x.Name} ({Fmt(Interlocked.Read(ref x.Bytes))})");
        XferEvent?.Invoke(x);
    }

    public static string Fmt(long b)
    {
        if (b < 1024) return b + " B";
        double v = b / 1024.0;
        string[] u = { "KB", "MB", "GB", "TB" };
        int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return v.ToString(v >= 100 ? "0" : "0.0", System.Globalization.CultureInfo.InvariantCulture) + " " + u[i];
    }
}
