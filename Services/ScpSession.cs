using System.Globalization;
using System.Text;

namespace SimpleFtp.Services;

// SCP = the classic "scp -t" (client uploads) / "scp -f" (client downloads) protocol that runs over an SSH exec channel.
// It lives inside the authenticated SSH session, so it shares the sandbox, the anonymous read-only rule and the
// write-to-temp-then-rename upload behaviour with the SFTP code. Modern OpenSSH clients talk SFTP for scp by default
// (that already worked); this is what `scp -O`, older clients and many embedded devices use.
sealed partial class SshSession
{
    sealed record ScpCmd(bool Sink, bool Recursive, bool Preserve, bool TargetMustBeDir, List<string> Paths);

    sealed class ScpProtocolException(string message) : Exception(message);

    bool scpOn, clientEof;

    // ---------------- command line ----------------
    static ScpCmd? ParseScp(string command)
    {
        var t = Shell(command.Trim());
        if (t.Count == 0) return null;
        var exe = t[0].Replace('\\', '/');
        if (exe[(exe.LastIndexOf('/') + 1)..] != "scp") return null;

        bool sink = false, source = false, rec = false, pre = false, dir = false, opts = true;
        var paths = new List<string>();
        for (int i = 1; i < t.Count; i++)
        {
            var a = t[i];
            if (opts && a == "--") { opts = false; continue; }
            if (opts && a.Length > 1 && a[0] == '-')
            {
                foreach (var ch in a[1..])
                {
                    switch (ch)
                    {
                        case 't': sink = true; break;
                        case 'f': source = true; break;
                        case 'r': rec = true; break;
                        case 'p': pre = true; break;
                        case 'd': dir = true; break;
                    }
                }
                continue;
            }
            paths.Add(a);
        }
        if (sink == source || paths.Count == 0) return null;   // exactly one of -t / -f
        if (sink && paths.Count != 1) return null;
        return new ScpCmd(sink, rec, pre, dir, paths);
    }

    // Minimal POSIX-shell word splitting: spaces, 'single', "double" quotes and backslash escapes.
    static List<string> Shell(string s)
    {
        var res = new List<string>();
        var sb = new StringBuilder();
        bool any = false;
        char q = '\0';
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (q == '\'') { if (c == '\'') q = '\0'; else sb.Append(c); continue; }
            if (q == '"')
            {
                if (c == '"') q = '\0';
                else if (c == '\\' && i + 1 < s.Length && s[i + 1] is '"' or '\\' or '$' or '`') sb.Append(s[++i]);
                else sb.Append(c);
                continue;
            }
            if (c is '\'' or '"') { q = c; any = true; continue; }
            if (c == '\\' && i + 1 < s.Length) { sb.Append(s[++i]); any = true; continue; }
            if (char.IsWhiteSpace(c))
            {
                if (any || sb.Length > 0) { res.Add(sb.ToString()); sb.Clear(); any = false; }
                continue;
            }
            sb.Append(c);
        }
        if (any || sb.Length > 0) res.Add(sb.ToString());
        return res;
    }

    // "~" and "~/x" mean the shared root here, same as any other relative path.
    static string ScpPath(string p) => p == "~" ? "/" : p.StartsWith("~/", StringComparison.Ordinal) ? p[2..] : p;

    static string Join(string dirVirt, string name) => dirVirt.TrimEnd('/') + "/" + name;

    static bool GoodName(string n) =>
        n.Length is > 0 and <= 255 && n != "." && n != ".."
        && n.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && n.IndexOf('\\') < 0
        && !n.EndsWith('.') && !n.EndsWith(' ') && !Sandbox.IsTemp(n);

    // ---------------- driver ----------------
    void RunScp(ScpCmd c)
    {
        int code = 0;
        try
        {
            if (c.Sink) ScpSink(c); else ScpSource(c);
        }
        catch (ScpProtocolException e)
        {
            code = 1;
            hub.Log($"scp error: {e.Message}");
            try { ScpMsg(2, e.Message); } catch (Exception ex) when (ex is not (EndOfStreamException or ObjectDisposedException)) { }
        }
        catch (Exception e) when (e is not (EndOfStreamException or ObjectDisposedException or System.Net.Sockets.SocketException or IOException))
        {
            code = 1;
            hub.Log($"scp error: {e.Message}");
            try { ScpMsg(2, e.Message); } catch { }
        }
        ScpFinish(code);
    }

    void ScpFinish(int code) => CloseChannel(code);

    // ---------------- channel I/O ----------------
    // Pull packets until at least n bytes of channel data are buffered. False = client sent EOF / closed first.
    bool ScpFill(int n)
    {
        while (inbuf.Count < n)
        {
            if (clientEof) return false;
            if (!Handle(ReadPacket())) { clientEof = true; return false; }
        }
        return true;
    }

    void ScpAck() => SendChan(new byte[] { 0 });

    // kind 1 = warning (client skips this file and carries on), 2 = fatal (client gives up)
    void ScpMsg(byte kind, string msg) =>
        SendChan(Encoding.UTF8.GetBytes((char)kind + "scp: " + msg.Replace('\r', ' ').Replace('\n', ' ') + "\n"));

    string? ScpReadLine()
    {
        var sb = new List<byte>();
        while (true)
        {
            if (!ScpFill(1))
            {
                if (sb.Count == 0) return null;
                throw new EndOfStreamException();
            }
            byte b = inbuf[0];
            inbuf.RemoveAt(0);
            if (b == '\n') break;
            sb.Add(b);
            if (sb.Count > 4096) throw new ScpProtocolException("protocol line too long");
        }
        return Encoding.UTF8.GetString(sb.ToArray());
    }

    // Waits for the client's status byte. True = ok, false = it sent a warning, throws if it aborted.
    bool ScpWaitAck()
    {
        if (!ScpFill(1)) throw new EndOfStreamException();
        byte b = inbuf[0];
        inbuf.RemoveAt(0);
        if (b == 0) return true;
        if (b is not (1 or 2)) throw new ScpProtocolException("unexpected reply from client");
        var msg = ScpReadLine() ?? "";
        hub.Log($"scp client: {msg.Trim()}");
        if (b == 2) throw new EndOfStreamException("client aborted");
        return false;
    }

    // ---------------- upload (we are the sink: "scp -t") ----------------
    void ScpSink(ScpCmd c)
    {
        if ((rights & Rights.Upload) == 0)
        {
            hub.Log("scp denied (no permission)");
            hub.End(hub.Begin(Proto.SCP, Dir.Receive, c.Paths[0]), Outcome.Failed);
            ScpMsg(2, "permission denied");
            return;
        }

        var tp = Map(ScpPath(c.Paths[0])) ?? throw new ScpProtocolException("bad path");
        bool targetIsDir = Directory.Exists(tp.full);
        if (c.TargetMustBeDir && !targetIsDir) throw new ScpProtocolException($"{c.Paths[0]}: not a directory");

        var dirs = new Stack<(string virt, string full, DateTime? mtime)>();
        DateTime? pending = null;
        ScpAck();

        while (true)
        {
            var line = ScpReadLine();
            if (line == null) break;
            if (line.Length == 0) throw new ScpProtocolException("empty protocol line");
            char k = line[0];

            if (k is '\u0001' or '\u0002')
            {
                hub.Log($"scp client: {line[1..].Trim()}");
                if (k == '\u0002') break;
                continue;
            }

            if (k == 'T')   // T<mtime> 0 <atime> 0   (only with -p)
            {
                var p = line[1..].Split(' ');
                if (p.Length < 4 || !long.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out var mt))
                    throw new ScpProtocolException("bad time line");
                pending = DateTimeOffset.FromUnixTimeSeconds(Math.Clamp(mt, 0, 253402300799)).UtcDateTime;
                ScpAck();
                continue;
            }

            if (k == 'E')
            {
                if (dirs.Count == 0) { ScpAck(); break; }
                var done = dirs.Pop();
                if (done.mtime != null) { try { Directory.SetLastWriteTimeUtc(done.full, done.mtime.Value); } catch { } }
                ScpAck();
                continue;
            }

            if (k is not ('C' or 'D')) throw new ScpProtocolException("unknown protocol command");

            // C0644 <size> <name>   /   D0755 0 <name>
            int s1 = line.IndexOf(' ');
            int s2 = s1 < 0 ? -1 : line.IndexOf(' ', s1 + 1);
            if (s1 < 2 || s2 < 0 ||
                !long.TryParse(line.AsSpan(s1 + 1, s2 - s1 - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var size))
                throw new ScpProtocolException("bad file header");
            var name = line[(s2 + 1)..];
            var mtime = pending;
            pending = null;

            var cur = dirs.Count > 0 ? (virt: dirs.Peek().virt, full: dirs.Peek().full) : tp;
            bool top = dirs.Count == 0;

            if (k == 'D')
            {
                if (!c.Recursive) throw new ScpProtocolException("received directory without -r");
                if (dirs.Count >= 32) throw new ScpProtocolException("directories nested too deep");
                string virt;
                if (top && !targetIsDir) virt = tp.virt;   // scp -r dir host:newname  -> creates "newname"
                else
                {
                    if (!GoodName(name)) throw new ScpProtocolException($"{name}: invalid name");
                    virt = Join(cur.virt, name);
                }
                var mp = Map(virt) ?? throw new ScpProtocolException($"{name}: bad path");
                if (File.Exists(mp.full)) throw new ScpProtocolException($"{name}: not a directory");
                try
                {
                    bool existed = Directory.Exists(mp.full);
                    Directory.CreateDirectory(mp.full);
                    if (!existed) hub.Log($"scp mkdir {mp.virt}");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    throw new ScpProtocolException($"{name}: {e.Message}");
                }
                dirs.Push((mp.virt, mp.full, mtime));
                ScpAck();
                continue;
            }

            // file
            if (top && !targetIsDir)
            {
                ScpReceiveFile(tp.virt, size, mtime);   // scp file host:newname
            }
            else if (!GoodName(name))
            {
                ScpMsg(1, $"{name}: invalid name");
                hub.End(hub.Begin(Proto.SCP, Dir.Receive, Join(cur.virt, "?")), Outcome.Failed);
            }
            else ScpReceiveFile(Join(cur.virt, name), size, mtime);
        }

        while (dirs.Count > 0)   // client left without closing its directories
        {
            var d = dirs.Pop();
            if (d.mtime != null) { try { Directory.SetLastWriteTimeUtc(d.full, d.mtime.Value); } catch { } }
        }
    }

    void ScpReceiveFile(string virt, long size, DateTime? mtime)
    {
        var mp = Map(virt);
        if (mp == null) { ScpMsg(1, $"{virt}: bad path"); return; }
        var (v, full) = mp.Value;

        var x = hub.Begin(Proto.SCP, Dir.Receive, v);
        x.Total = size;                     // the SCP header gives the size up front
        var tmp = Sandbox.TempPath(full);   // upload goes to a hidden temp file, swapped in only when complete
        FileStream? fs = null;
        string? err = null;
        bool finished = false;
        try
        {
            try
            {
                if (Directory.Exists(full)) throw new IOException("is a directory");
                fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ScpMsg(1, $"{v}: {e.Message}");   // client skips the data of this file
                finished = true;
                hub.End(x, Outcome.Failed);
                return;
            }

            ScpAck();   // ready for the data
            long left = size;
            while (left > 0)
            {
                if (inbuf.Count == 0 && !ScpFill(1)) throw new EndOfStreamException();
                int n = (int)Math.Min(left, inbuf.Count);
                var chunk = inbuf.GetRange(0, n).ToArray();
                inbuf.RemoveRange(0, n);
                left -= n;
                if (err != null) continue;   // disk error: keep reading so the stream stays in sync, report at the end
                try { fs.Write(chunk, 0, n); Interlocked.Add(ref x.Bytes, n); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { err = e.Message; }
            }

            if (!ScpFill(1)) throw new EndOfStreamException();
            byte end = inbuf[0];
            inbuf.RemoveAt(0);
            if (end != 0)
            {
                if (end is not (1 or 2)) throw new ScpProtocolException("file data not terminated");
                err = "client reported an error: " + (ScpReadLine() ?? "").Trim();
            }

            try { fs.Dispose(); fs = null; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { err ??= e.Message; }

            if (err == null)
            {
                try { File.Move(tmp, full, true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { err = e.Message; }
            }
            if (err == null && mtime != null) { try { File.SetLastWriteTimeUtc(full, mtime.Value); } catch { } }

            if (err != null)
            {
                try { File.Delete(tmp); } catch { }
                ScpMsg(1, $"{v}: {err}");
                finished = true;
                hub.End(x, Outcome.Failed);
            }
            else
            {
                ScpAck();
                finished = true;
                hub.End(x, Outcome.Done);
            }
        }
        finally
        {
            try { fs?.Dispose(); } catch { }
            if (!finished)   // connection dropped mid-file: original stays untouched
            {
                try { File.Delete(tmp); } catch { }
                hub.End(x, Outcome.Cancelled);
            }
        }
    }

    // ---------------- download (we are the source: "scp -f") ----------------
    void ScpSource(ScpCmd c)
    {
        ScpWaitAck();   // client announces it is ready
        foreach (var arg in c.Paths)
        {
            var items = ScpExpand(ScpPath(arg));
            if (items.Count == 0)
            {
                ScpMsg(1, $"{arg}: No such file or directory");
                hub.End(hub.Begin(Proto.SCP, Dir.Send, arg), Outcome.Failed);
                continue;
            }
            foreach (var it in items) ScpSendItem(it.virt, it.full, c, 0);
        }
    }

    // A path, or (since there is no remote shell) a * / ? pattern in the last path component.
    List<(string virt, string full)> ScpExpand(string arg)
    {
        var res = new List<(string virt, string full)>();
        var direct = Map(arg);
        if (direct != null && (File.Exists(direct.Value.full) || Directory.Exists(direct.Value.full)))
        {
            res.Add(direct.Value);
            return res;
        }
        int slash = arg.LastIndexOf('/');
        var pat = arg[(slash + 1)..];
        if (pat.IndexOfAny(new[] { '*', '?' }) < 0) return res;
        var parent = Map(slash <= 0 ? "/" : arg[..slash]);
        if (parent == null || !Directory.Exists(parent.Value.full)) return res;
        try
        {
            foreach (var e in new DirectoryInfo(parent.Value.full).EnumerateFileSystemInfos().OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (Sandbox.IsTemp(e.Name) || !WildMatch(pat, e.Name)) continue;
                var m = Map(Join(parent.Value.virt, e.Name));
                if (m != null) res.Add(m.Value);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return res;
    }

    static bool WildMatch(string pat, string s)
    {
        int p = 0, i = 0, star = -1, mark = 0;
        while (i < s.Length)
        {
            if (p < pat.Length && pat[p] == '*') { star = p++; mark = i; }
            else if (p < pat.Length && (pat[p] == '?' || char.ToUpperInvariant(pat[p]) == char.ToUpperInvariant(s[i]))) { p++; i++; }
            else if (star >= 0) { p = star + 1; i = ++mark; }
            else return false;
        }
        while (p < pat.Length && pat[p] == '*') p++;
        return p == pat.Length;
    }

    // Sends one protocol line and waits for the client's answer. False = client refused it (skip this item).
    bool ScpLine(string line)
    {
        SendChan(Encoding.UTF8.GetBytes(line));
        return ScpWaitAck();
    }

    static string Unix(DateTime utc) =>
        Math.Max(0, new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeSeconds()).ToString(CultureInfo.InvariantCulture);

    void ScpFailSend(string virt) => hub.End(hub.Begin(Proto.SCP, Dir.Send, virt), Outcome.Failed);

    void ScpSendItem(string virt, string full, ScpCmd c, int depth)
    {
        var name = virt == "/" ? "root" : virt[(virt.LastIndexOf('/') + 1)..];

        if (Directory.Exists(full))
        {
            if (!c.Recursive) { ScpMsg(1, $"{name}: not a regular file"); ScpFailSend(virt); return; }
            if (depth >= 32) { ScpMsg(1, $"{name}: directories nested too deep"); return; }
            List<FileSystemInfo> kids;
            try
            {
                kids = new DirectoryInfo(full).EnumerateFileSystemInfos().Where(e => !Sandbox.IsTemp(e.Name))
                    .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ScpMsg(1, $"{name}: {e.Message}");
                ScpFailSend(virt);
                return;
            }
            if (c.Preserve)
            {
                var t = Unix(Directory.GetLastWriteTimeUtc(full));
                if (!ScpLine($"T{t} 0 {t} 0\n")) return;
            }
            if (!ScpLine($"D0755 0 {name}\n")) return;
            foreach (var kid in kids)
            {
                var m = Map(Join(virt, kid.Name));   // re-checked: symlinks pointing outside the root are skipped
                if (m != null) ScpSendItem(m.Value.virt, m.Value.full, c, depth + 1);
            }
            ScpLine("E\n");
            return;
        }

        FileStream fs;
        try { fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ScpMsg(1, $"{name}: {e.Message}");
            ScpFailSend(virt);
            return;
        }

        using (fs)
        {
            var x = hub.Begin(Proto.SCP, Dir.Send, virt);
            bool finished = false;
            try
            {
                long size = fs.Length;
                x.Total = size;
                if (c.Preserve)
                {
                    var t = Unix(File.GetLastWriteTimeUtc(full));
                    if (!ScpLine($"T{t} 0 {t} 0\n")) { finished = true; hub.End(x, Outcome.Failed); return; }
                }
                if (!ScpLine($"C0644 {size} {name}\n")) { finished = true; hub.End(x, Outcome.Failed); return; }

                var buf = new byte[32768];
                long left = size;
                bool padded = false;
                while (left > 0)
                {
                    int want = (int)Math.Min(buf.Length, left);
                    int n = 0;
                    try { n = fs.Read(buf, 0, want); } catch (IOException) { }
                    if (n <= 0) { Array.Clear(buf, 0, want); n = want; padded = true; }   // file shrank: pad so the stream stays in sync
                    SendChan(n == buf.Length ? buf : buf[..n]);
                    Interlocked.Add(ref x.Bytes, n);
                    left -= n;
                }
                if (padded) ScpMsg(1, $"{name}: file changed while sending"); else ScpAck();
                bool ok = ScpWaitAck();
                finished = true;
                hub.End(x, padded || !ok ? Outcome.Failed : Outcome.Done);
            }
            finally
            {
                if (!finished) hub.End(x, Outcome.Cancelled);   // client disconnected / aborted
            }
        }
    }
}
