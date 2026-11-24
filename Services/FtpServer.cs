using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SimpleFtp.Services;

sealed class FtpServer : IFileServer
{
    readonly string root, user, pass;
    readonly int port;
    readonly ActivityHub hub;
    readonly ConcurrentDictionary<TcpClient, byte> clients = new();
    TcpListener? lis;
    CancellationTokenSource? cts;

    public FtpServer(string root, string user, string pass, int port, ActivityHub hub)
    {
        this.root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        this.user = user; this.pass = pass; this.port = port; this.hub = hub;
    }

    void log(string s) => hub.Log("ftp " + s);

    static bool NetDrop(Exception e) =>
        e is SocketException or ObjectDisposedException or OperationCanceledException
        || (e is IOException && e.InnerException is SocketException);

    static async Task Pump(Stream src, Stream dst, Xfer x, CancellationToken t)
    {
        var buf = new byte[65536];
        int n;
        while ((n = await src.ReadAsync(buf, t)) > 0)
        {
            await dst.WriteAsync(buf.AsMemory(0, n), t);
            Interlocked.Add(ref x.Bytes, n);
        }
    }

    public void Start()
    {
        cts = new CancellationTokenSource();
        lis = new TcpListener(IPAddress.Any, port);
        lis.Start();
        _ = AcceptLoop(cts.Token);
    }

    public void Stop()
    {
        cts?.Cancel();
        try { lis?.Stop(); } catch { }
        foreach (var c in clients.Keys) { try { c.Close(); } catch { } }
        var sw = System.Diagnostics.Stopwatch.StartNew();   // let sessions finish their cleanup (temp files etc.)
        while (!clients.IsEmpty && sw.ElapsedMilliseconds < 3000) Thread.Sleep(20);
    }

    async Task AcceptLoop(CancellationToken t)
    {
        try
        {
            while (!t.IsCancellationRequested)
            {
                var c = await lis!.AcceptTcpClientAsync(t);
                clients[c] = 0;
                _ = Task.Run(() => Session(c, t));
            }
        }
        catch { }
    }

    (string virt, string full)? Map(string cwd, string arg) => Sandbox.Map(root, cwd, arg);

    // Treat ::ffff:1.2.3.4 and 1.2.3.4 as the same address.
    static IPAddress? Normalize(IPAddress? a) => a != null && a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a;

    async Task Session(TcpClient c, CancellationToken t)
    {
        IPEndPoint? remote = null;
        try { remote = c.Client.RemoteEndPoint as IPEndPoint; } catch { }
        var who = remote?.ToString() ?? "?";
        var peerIp = Normalize(remote?.Address);
        log($"connect {who}");
        TcpListener? pasv = null;
        IPEndPoint? active = null;
        try
        {
            using var ns = c.GetStream();
            using var rd = new StreamReader(ns, Encoding.UTF8);
            using var wr = new StreamWriter(ns, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\r\n" };
            string cwd = "/";
            string? uname = null, rnfr = null;
            long rest = 0;                       // restart offset set by REST, consumed by the next RETR / STOR
            bool authed = false, anon = false;

            async Task<TcpClient?> Data()
            {
                // only cancels when the server itself stops - no data-connection timeout
                using var to = CancellationTokenSource.CreateLinkedTokenSource(t);
                try
                {
                    if (pasv != null)
                    {
                        while (true)
                        {
                            var d = await pasv.AcceptTcpClientAsync(to.Token);
                            var src = Normalize((d.Client.RemoteEndPoint as IPEndPoint)?.Address);
                            if (peerIp == null || Equals(src, peerIp))
                            {
                                pasv.Stop(); pasv = null;
                                return d;
                            }
                            d.Close();   // someone else tried to grab our passive port
                        }
                    }
                    if (active != null)
                    {
                        var d = new TcpClient();
                        await d.ConnectAsync(active.Address, active.Port, to.Token);
                        return d;
                    }
                }
                catch { }
                return null;
            }

            async Task Transfer(Func<Stream, Task> work, Xfer? x = null)
            {
                try
                {
                    await wr.WriteLineAsync("150 Opening data connection");
                    var d = await Data();
                    if (d == null)
                    {
                        if (x != null) hub.End(x, Outcome.Failed);
                        await wr.WriteLineAsync("425 Cannot open data connection");
                        return;
                    }
                    var res = Outcome.Done;
                    try { using (d) { using var s = d.GetStream(); await work(s); } }
                    catch (Exception e)
                    {
                        res = t.IsCancellationRequested || NetDrop(e) ? Outcome.Cancelled : Outcome.Failed;
                    }
                    if (x != null) hub.End(x, res);
                    await wr.WriteLineAsync(res == Outcome.Done ? "226 Transfer complete"
                        : res == Outcome.Cancelled ? "426 Transfer aborted" : "451 Local error, transfer failed");
                }
                finally
                {
                    if (x != null) hub.End(x, Outcome.Cancelled);   // no-op when already finished
                }
            }

            await wr.WriteLineAsync("220 ServYo ready");

            while (!t.IsCancellationRequested)
            {
                var line = await rd.ReadLineAsync();
                if (line == null) break;
                var sp = line.IndexOf(' ');
                var cmd = (sp < 0 ? line : line[..sp]).ToUpperInvariant();
                var arg = sp < 0 ? "" : line[(sp + 1)..];

                var rights = authed ? (anon ? hub.AnonRights : hub.UserRights) : Rights.All;
                var need = cmd switch
                {
                    "STOR" => Rights.Upload,
                    "DELE" or "RMD" or "XRMD" => Rights.Delete,
                    "MKD" or "XMKD" => Rights.MakeDir,
                    "RNFR" or "RNTO" => Rights.Rename,
                    _ => Rights.None,
                };
                if (authed && need != Rights.None && (rights & need) == 0)
                {
                    if (cmd == "STOR") hub.End(hub.Begin(Proto.FTP, Dir.Receive, arg), Outcome.Failed);
                    log($"denied (no permission): {cmd} {arg}");
                    await wr.WriteLineAsync("550 Permission denied");
                    continue;
                }

                if (!authed && cmd is not ("USER" or "PASS" or "QUIT" or "FEAT" or "SYST" or "OPTS" or "NOOP"))
                {
                    await wr.WriteLineAsync("530 Please login");
                    continue;
                }

                try
                {
                    switch (cmd)
                    {
                        case "USER":
                            uname = arg;
                            await wr.WriteLineAsync("331 Password required");
                            break;
                        case "PASS":
                            anon = false;
                            if (uname == user && arg == pass) authed = true;
                            else if (hub.AnonEnabled && ActivityHub.IsAnonName(uname)) { authed = true; anon = true; }
                            else authed = false;
                            hub.Login(Proto.FTP, authed, anon ? "anonymous" : (uname ?? ""), who);
                            if (!authed)
                            {
                                await wr.WriteLineAsync("530 Login incorrect");   // no delay, no lockout - retry freely
                                break;
                            }
                            await wr.WriteLineAsync("230 Logged in");
                            break;
                        case "SYST": await wr.WriteLineAsync("215 UNIX Type: L8"); break;
                        case "FEAT":
                            await wr.WriteAsync("211-Features:\r\n UTF8\r\n SIZE\r\n EPSV\r\n REST STREAM\r\n211 End\r\n");
                            break;
                        case "REST":
                            if (long.TryParse(arg, out var off) && off >= 0) { rest = off; await wr.WriteLineAsync($"350 Restarting at {off}. Send RETR or STOR to resume"); }
                            else await wr.WriteLineAsync("501 Bad REST offset");
                            break;
                        case "OPTS": await wr.WriteLineAsync("200 OK"); break;
                        case "NOOP": await wr.WriteLineAsync("200 OK"); break;
                        case "TYPE": case "MODE": case "STRU": await wr.WriteLineAsync("200 OK"); break;
                        case "PWD": case "XPWD": await wr.WriteLineAsync($"257 \"{cwd}\""); break;
                        case "CWD": case "XCWD":
                            {
                                var m = Map(cwd, arg);
                                if (m != null && Directory.Exists(m.Value.full)) { cwd = m.Value.virt; await wr.WriteLineAsync("250 OK"); }
                                else await wr.WriteLineAsync("550 No such directory");
                                break;
                            }
                        case "CDUP":
                            {
                                var m = Map(cwd, "..");
                                if (m != null) cwd = m.Value.virt;
                                await wr.WriteLineAsync("250 OK");
                                break;
                            }
                        case "PASV":
                            {
                                pasv?.Stop();
                                pasv = new TcpListener(IPAddress.Any, 0);
                                pasv.Start();
                                var p = ((IPEndPoint)pasv.LocalEndpoint).Port;
                                var ip = ((IPEndPoint)c.Client.LocalEndPoint!).Address.MapToIPv4().ToString().Replace('.', ',');
                                await wr.WriteLineAsync($"227 Entering Passive Mode ({ip},{p / 256},{p % 256})");
                                break;
                            }
                        case "EPSV":
                            {
                                pasv?.Stop();
                                try
                                {
                                    pasv = new TcpListener(IPAddress.IPv6Any, 0);
                                    pasv.Server.DualMode = true;
                                    pasv.Start();
                                }
                                catch
                                {
                                    try { pasv?.Stop(); } catch { }
                                    pasv = new TcpListener(IPAddress.Any, 0);
                                    pasv.Start();
                                }
                                var p = ((IPEndPoint)pasv.LocalEndpoint).Port;
                                await wr.WriteLineAsync($"229 Entering Extended Passive Mode (|||{p}|)");
                                break;
                            }
                        case "PORT":
                            {
                                var n = arg.Split(',').Select(x => int.TryParse(x, out var v) ? v : -1).ToArray();
                                if (n.Length != 6 || n.Any(v => v is < 0 or > 255))
                                {
                                    await wr.WriteLineAsync("501 Bad PORT argument");
                                    break;
                                }
                                var target = new IPAddress(new byte[] { (byte)n[0], (byte)n[1], (byte)n[2], (byte)n[3] });
                                if (peerIp != null && !Equals(target, peerIp))
                                {
                                    await wr.WriteLineAsync("504 PORT must use your own address");   // blocks FTP bounce attacks
                                    break;
                                }
                                active = new IPEndPoint(target, n[4] * 256 + n[5]);
                                try { pasv?.Stop(); } catch { }
                                pasv = null;
                                await wr.WriteLineAsync("200 OK");
                                break;
                            }
                        case "LIST": case "NLST":
                            {
                                var a = arg;
                                while (a.StartsWith('-')) { var i = a.IndexOf(' '); a = i < 0 ? "" : a[(i + 1)..].TrimStart(); }
                                var m = Map(cwd, a);
                                if (m == null || !Directory.Exists(m.Value.full)) { await wr.WriteLineAsync("550 No such directory"); break; }
                                var dir = m.Value.full;
                                bool nlst = cmd == "NLST";
                                await Transfer(async s =>
                                {
                                    var sb = new StringBuilder();
                                    foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos())
                                    {
                                        if (Sandbox.IsTemp(e.Name)) continue;
                                        if (nlst) { sb.Append(e.Name).Append("\r\n"); continue; }
                                        bool isDir = e is DirectoryInfo;
                                        long size = e is FileInfo fi ? fi.Length : 0;
                                        sb.Append(isDir ? 'd' : '-').Append("rwxr-xr-x 1 ftp ftp ")
                                          .Append(size).Append(' ')
                                          .Append(e.LastWriteTime.ToString("MMM dd HH:mm", CultureInfo.InvariantCulture))
                                          .Append(' ').Append(e.Name).Append("\r\n");
                                    }
                                    var b = new UTF8Encoding(false).GetBytes(sb.ToString());
                                    await s.WriteAsync(b);
                                });
                                break;
                            }
                        case "RETR":
                            {
                                var m = Map(cwd, arg);
                                if (m == null || !File.Exists(m.Value.full)) { await wr.WriteLineAsync("550 No such file"); break; }
                                using var fs = new FileStream(m.Value.full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                                if (rest > 0) fs.Position = Math.Min(rest, fs.Length);   // resume download from the REST offset
                                rest = 0;
                                var x = hub.Begin(Proto.FTP, Dir.Send, m.Value.virt);
                                x.Total = fs.Length - fs.Position;
                                await Transfer(s => Pump(fs, s, x, t), x);
                                break;
                            }
                        case "STOR":
                            {
                                var m = Map(cwd, arg);
                                if (m == null || Directory.Exists(m.Value.full)) { await wr.WriteLineAsync("550 Bad path"); break; }
                                var target = m.Value.full;
                                if (!Directory.Exists(Path.GetDirectoryName(target))) { await wr.WriteLineAsync("550 No such directory"); break; }
                                var x = hub.Begin(Proto.FTP, Dir.Receive, m.Value.virt);
                                long resumeAt = rest; rest = 0;
                                if (resumeAt > 0)
                                {
                                    await Transfer(async s =>
                                    {
                                        // resume upload: write straight into the existing file at the REST offset (no temp swap)
                                        await using var fs = new FileStream(target, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
                                        fs.Position = Math.Min(resumeAt, fs.Length);
                                        await Pump(s, fs, x, t);
                                    }, x);
                                }
                                else
                                {
                                    await Transfer(async s =>
                                    {
                                        // write to a temp file and swap it in only when complete: an aborted upload never touches the original
                                        var tmp = Sandbox.TempPath(target);
                                        var done = false;
                                        try
                                        {
                                            await using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                                                await Pump(s, fs, x, t);
                                            File.Move(tmp, target, true);
                                            done = true;
                                        }
                                        finally
                                        {
                                            if (!done) { try { File.Delete(tmp); } catch { } }
                                        }
                                    }, x);
                                }
                                break;
                            }
                        case "SIZE":
                            {
                                var m = Map(cwd, arg);
                                if (m != null && File.Exists(m.Value.full)) await wr.WriteLineAsync($"213 {new FileInfo(m.Value.full).Length}");
                                else await wr.WriteLineAsync("550 No such file");
                                break;
                            }
                        case "DELE":
                            {
                                var m = Map(cwd, arg);
                                if (m != null && File.Exists(m.Value.full)) { File.Delete(m.Value.full); log($"delete {m.Value.virt}"); await wr.WriteLineAsync("250 Deleted"); }
                                else await wr.WriteLineAsync("550 No such file");
                                break;
                            }
                        case "MKD": case "XMKD":
                            {
                                var m = Map(cwd, arg);
                                if (m == null || File.Exists(m.Value.full) || Directory.Exists(m.Value.full)) await wr.WriteLineAsync("550 Cannot create directory");
                                else { Directory.CreateDirectory(m.Value.full); log($"mkdir {m.Value.virt}"); await wr.WriteLineAsync($"257 \"{m.Value.virt}\" created"); }
                                break;
                            }
                        case "RMD": case "XRMD":
                            {
                                var m = Map(cwd, arg);
                                if (m != null && m.Value.virt == "/") await wr.WriteLineAsync("550 Cannot remove the root folder");
                                else if (m != null && Directory.Exists(m.Value.full)) { Directory.Delete(m.Value.full, false); log($"rmdir {m.Value.virt}"); await wr.WriteLineAsync("250 Removed"); }
                                else await wr.WriteLineAsync("550 No such directory");
                                break;
                            }
                        case "RNFR":
                            {
                                var m = Map(cwd, arg);
                                if (m != null && m.Value.virt != "/" && (File.Exists(m.Value.full) || Directory.Exists(m.Value.full))) { rnfr = m.Value.full; await wr.WriteLineAsync("350 Ready for RNTO"); }
                                else await wr.WriteLineAsync("550 Not found");
                                break;
                            }
                        case "RNTO":
                            {
                                var m = Map(cwd, arg);
                                if (rnfr != null && m != null)
                                {
                                    if (Directory.Exists(rnfr)) Directory.Move(rnfr, m.Value.full); else File.Move(rnfr, m.Value.full);
                                    log($"rename {Path.GetFileName(rnfr)} -> {m.Value.virt}");
                                    await wr.WriteLineAsync("250 Renamed");
                                }
                                else await wr.WriteLineAsync("503 RNFR first");
                                rnfr = null;
                                break;
                            }
                        case "QUIT":
                            await wr.WriteLineAsync("221 Bye");
                            return;
                        default:
                            await wr.WriteLineAsync("502 Not implemented");
                            break;
                    }
                }
                catch (Exception e)
                {
                    await wr.WriteLineAsync("550 " + e.Message.Replace('\r', ' ').Replace('\n', ' '));
                }
            }
        }
        catch { }
        finally
        {
            try { pasv?.Stop(); } catch { }
            clients.TryRemove(c, out _);
            try { c.Close(); } catch { }
            log($"disconnect {who}");
        }
    }
}
