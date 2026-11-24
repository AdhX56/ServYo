using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace SimpleFtp.Services;

sealed class SftpServer : IFileServer
{
    readonly string root, user, pass;
    readonly int port;
    readonly ActivityHub hub;
    readonly ConcurrentDictionary<TcpClient, byte> clients = new();
    TcpListener? lis;
    ECDsa? hostKey;
    volatile bool stopping;

    public SftpServer(string root, string user, string pass, int port, ActivityHub hub)
    {
        this.root = Sandbox.NormalizeRoot(root);
        this.user = user; this.pass = pass; this.port = port; this.hub = hub;
    }

    public void Start()
    {
        hostKey = LoadHostKey();
        lis = new TcpListener(IPAddress.Any, port);
        lis.Start();
        stopping = false;
        var fp = Convert.ToBase64String(SHA256.HashData(SshSession.HostBlob(hostKey))).TrimEnd('=');
        hub.Log($"sftp host key SHA256:{fp}");
        new Thread(AcceptLoop) { IsBackground = true }.Start();
    }

    public void Stop()
    {
        stopping = true;
        try { lis?.Stop(); } catch { }
        foreach (var c in clients.Keys) { try { c.Close(); } catch { } }
        var sw = System.Diagnostics.Stopwatch.StartNew();   // let sessions finish their cleanup (temp files etc.)
        while (!clients.IsEmpty && sw.ElapsedMilliseconds < 3000) Thread.Sleep(20);
    }

    void AcceptLoop()
    {
        while (!stopping)
        {
            TcpClient c;
            try { c = lis!.AcceptTcpClient(); } catch { break; }
            clients[c] = 0;
            new Thread(() => RunSession(c)) { IsBackground = true }.Start();
        }
    }

    void RunSession(TcpClient c)
    {
        var who = c.Client.RemoteEndPoint?.ToString() ?? "?";
        hub.Log($"sftp connect {who}");
        try
        {
            c.NoDelay = true;
            using var s = new SshSession(c, hostKey!, root, user, pass, who, hub);
            s.Run();
        }
        catch (Exception e)
        {
            if (!stopping && e is not (EndOfStreamException or IOException or ObjectDisposedException or SocketException))
                hub.Log($"sftp error {who}: {e.Message}");
        }
        finally
        {
            clients.TryRemove(c, out _);
            try { c.Close(); } catch { }
            hub.Log($"sftp disconnect {who}");
        }
    }

    static ECDsa LoadHostKey()
    {
        var dir = AppPaths.Dir();
        var file = Path.Combine(dir, "host_key.bin");
        bool unreadable = false;
        if (File.Exists(file))
        {
            byte[]? bytes = null;
            try { bytes = File.ReadAllBytes(file); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { unreadable = true; }
            if (bytes != null)
            {
                var k = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                try { k.ImportPkcs8PrivateKey(bytes, out _); return k; }
                catch
                {
                    k.Dispose();
                    // corrupt: keep a copy instead of silently destroying it
                    try { File.Move(file, file + ".bad-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true); } catch { }
                }
            }
        }
        var nk = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        if (!unreadable)   // if the existing key is merely locked, use a temporary key and leave the file alone
        {
            try
            {
                var tmp = file + ".tmp";
                File.WriteAllBytes(tmp, nk.ExportPkcs8PrivateKey());
                File.Move(tmp, file, true);
            }
            catch { }
        }
        return nk;
    }
}

// ---------- wire helpers ----------
sealed class W
{
    readonly MemoryStream m = new();
    public W U8(byte b) { m.WriteByte(b); return this; }
    public W Bool(bool b) => U8(b ? (byte)1 : (byte)0);
    public W U32(uint v) { Span<byte> s = stackalloc byte[4]; BinaryPrimitives.WriteUInt32BigEndian(s, v); m.Write(s); return this; }
    public W U64(ulong v) { Span<byte> s = stackalloc byte[8]; BinaryPrimitives.WriteUInt64BigEndian(s, v); m.Write(s); return this; }
    public W Raw(ReadOnlySpan<byte> b) { m.Write(b); return this; }
    public W Str(ReadOnlySpan<byte> b) { U32((uint)b.Length); m.Write(b); return this; }
    public W Str(string s) => Str(Encoding.UTF8.GetBytes(s));
    public W MPint(byte[] b)
    {
        int i = 0;
        while (i < b.Length && b[i] == 0) i++;
        var t = b[i..];
        if (t.Length == 0) return U32(0);
        if ((t[0] & 0x80) != 0) { U32((uint)t.Length + 1); U8(0); return Raw(t); }
        return Str(t);
    }
    public byte[] ToArray() => m.ToArray();
}

sealed class R
{
    readonly byte[] d;
    int p;
    public R(byte[] data) { d = data; }
    public int Left => d.Length - p;
    public byte U8() { if (Left < 1) throw new InvalidDataException(); return d[p++]; }
    public bool Bool() => U8() != 0;
    public uint U32() { if (Left < 4) throw new InvalidDataException(); var v = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(p)); p += 4; return v; }
    public ulong U64() { if (Left < 8) throw new InvalidDataException(); var v = BinaryPrimitives.ReadUInt64BigEndian(d.AsSpan(p)); p += 8; return v; }
    public byte[] Bytes()
    {
        var n = U32();
        if (n > (uint)Left) throw new InvalidDataException();
        var r = d[p..(p + (int)n)];
        p += (int)n;
        return r;
    }
    public string Str() => Encoding.UTF8.GetString(Bytes());
    public void Skip(int n) { if (n > Left) throw new InvalidDataException(); p += n; }
}

sealed class Ctr : IDisposable
{
    readonly Aes aes;
    readonly byte[] ctr, ks = new byte[16];
    int pos = 16;
    public Ctr(byte[] key, byte[] iv) { aes = Aes.Create(); aes.Key = key; ctr = (byte[])iv.Clone(); }
    public void Apply(Span<byte> data)
    {
        for (int i = 0; i < data.Length; i++)
        {
            if (pos == 16)
            {
                aes.EncryptEcb(ctr, ks, PaddingMode.None);
                pos = 0;
                for (int j = 15; j >= 0; j--) if (++ctr[j] != 0) break;
            }
            data[i] ^= ks[pos++];
        }
    }
    public void Dispose() => aes.Dispose();
}

sealed class SftpHandle
{
    public FileStream? Fs;
    public Xfer? X;
    public bool Failed;
    public long MaxOff, Len;
    public List<FileSystemInfo>? Items;
    public int Idx;
    public string Path = "";
    public string? Final;     // when set, Path is a temp file that replaces Final once the upload is closed successfully
    public DateTime? Mtime;   // requested by FSETSTAT; applied after the file is closed so closing doesn't overwrite it
}

// ---------- one SSH connection ----------
sealed partial class SshSession : IDisposable
{
    const string KexAlg = "ecdh-sha2-nistp256", HostAlg = "ecdsa-sha2-nistp256", MacAlg = "hmac-sha2-256", Banner = "SSH-2.0-ServYo";
    static readonly string[] Ciphers = { "aes128-ctr", "aes256-ctr" };

    readonly TcpClient tcp;
    readonly NetworkStream ns;
    readonly ECDsa hostKey;
    readonly string root, user, pass, who;
    readonly ActivityHub hub;
    readonly byte[] vs = Encoding.ASCII.GetBytes(Banner);
    byte[] vc = Array.Empty<byte>();
    uint seqIn, seqOut;
    Ctr? encIn, encOut;
    byte[]? macIn, macOut, sessionId;
    bool authed;
    Rights rights = Rights.All;
    bool chanOpen, sftpOn;
    uint clientChan, clientWin, clientMax;
    readonly List<byte> inbuf = new();
    bool processing;
    readonly Dictionary<string, SftpHandle> handles = new();
    int nextHandle = 1;

    public SshSession(TcpClient tcp, ECDsa hostKey, string root, string user, string pass, string who, ActivityHub hub)
    {
        this.tcp = tcp; this.hostKey = hostKey; this.root = root; this.user = user; this.pass = pass; this.who = who; this.hub = hub;
        ns = tcp.GetStream();
        ns.ReadTimeout = Timeout.Infinite;   // never drop an idle client
    }

    public void Dispose()
    {
        foreach (var h in handles.Values)
        {
            try { h.Fs?.Dispose(); } catch { }
            if (h.Final != null) { try { File.Delete(h.Path); } catch { } }   // unfinished replace-upload: original stays untouched
            if (h.X != null) hub.End(h.X, Outcome.Cancelled);   // connection dropped mid-transfer
        }
        handles.Clear();
        encIn?.Dispose();
        encOut?.Dispose();
    }

    public static byte[] HostBlob(ECDsa k)
    {
        var q = k.ExportParameters(false).Q;
        var pt = new byte[65];
        pt[0] = 4;
        Fix32(q.X!).CopyTo(pt, 1);
        Fix32(q.Y!).CopyTo(pt, 33);
        return new W().Str(HostAlg).Str("nistp256").Str(pt).ToArray();
    }

    static byte[] Fix32(byte[] b)
    {
        if (b.Length == 32) return b;
        var r = new byte[32];
        if (b.Length > 32) Array.Copy(b, b.Length - 32, r, 0, 32);
        else Array.Copy(b, 0, r, 32 - b.Length, b.Length);
        return r;
    }

    public void Run()
    {
        ns.Write(Encoding.ASCII.GetBytes(Banner + "\r\n"));
        vc = ReadIdent();
        Kex(ReadKexInit());
        while (Handle(ReadPacket())) { }
    }

    // ----- transport -----
    byte[] ReadIdent()
    {
        for (int n = 0; n < 32; n++)
        {
            var sb = new List<byte>();
            while (true)
            {
                int b = ns.ReadByte();
                if (b < 0) throw new EndOfStreamException();
                if (b == '\n') break;
                if (b != '\r') sb.Add((byte)b);
                if (sb.Count > 255) throw new InvalidDataException("ident too long");
            }
            var s = Encoding.ASCII.GetString(sb.ToArray());
            if (s.StartsWith("SSH-"))
            {
                if (!(s.StartsWith("SSH-2.0-") || s.StartsWith("SSH-1.99-"))) throw new InvalidDataException("unsupported ssh version");
                return sb.ToArray();
            }
        }
        throw new InvalidDataException("no ident");
    }

    byte[] ReadKexInit()
    {
        while (true)
        {
            var p = ReadPacket();
            if (p[0] == 20) return p;
            if (p[0] == 1) throw new EndOfStreamException();
            if (p[0] is 2 or 3 or 4) continue;
            throw new InvalidDataException("expected kexinit");
        }
    }

    void ReadExact(byte[] b, int off, int n)
    {
        while (n > 0)
        {
            int k = ns.Read(b, off, n);
            if (k <= 0) throw new EndOfStreamException();
            off += k; n -= k;
        }
    }

    static byte[] Mac(byte[] key, uint seq, byte[] pkt)
    {
        var buf = new byte[4 + pkt.Length];
        BinaryPrimitives.WriteUInt32BigEndian(buf, seq);
        pkt.CopyTo(buf, 4);
        return HMACSHA256.HashData(key, buf);
    }

    void Send(byte[] payload)
    {
        int block = encOut != null ? 16 : 8;
        int pad = block - ((5 + payload.Length) % block);
        if (pad < 4) pad += block;
        var pkt = new byte[5 + payload.Length + pad];
        BinaryPrimitives.WriteUInt32BigEndian(pkt, (uint)(1 + payload.Length + pad));
        pkt[4] = (byte)pad;
        payload.CopyTo(pkt, 5);
        RandomNumberGenerator.Fill(pkt.AsSpan(5 + payload.Length));
        if (encOut != null)
        {
            var mac = Mac(macOut!, seqOut, pkt);
            encOut.Apply(pkt);
            var o = new byte[pkt.Length + mac.Length];
            pkt.CopyTo(o, 0);
            mac.CopyTo(o, pkt.Length);
            ns.Write(o);
        }
        else ns.Write(pkt);
        seqOut++;
    }

    byte[] ReadPacket()
    {
        int block = encIn != null ? 16 : 8;
        var first = new byte[block];
        ReadExact(first, 0, block);
        encIn?.Apply(first);
        uint len = BinaryPrimitives.ReadUInt32BigEndian(first);
        if (len < 6 || len > 262144) throw new InvalidDataException("bad packet length");
        int total = (int)len + 4;
        if (total % block != 0 || total < block) throw new InvalidDataException("bad packet alignment");
        var pkt = new byte[total];
        first.CopyTo(pkt, 0);
        ReadExact(pkt, block, total - block);
        if (encIn != null)
        {
            encIn.Apply(pkt.AsSpan(block));
            var mac = new byte[32];
            ReadExact(mac, 0, 32);
            if (!CryptographicOperations.FixedTimeEquals(mac, Mac(macIn!, seqIn, pkt))) throw new InvalidDataException("bad mac");
        }
        seqIn++;
        int pad = pkt[4];
        int plen = (int)len - pad - 1;
        if (pad < 4 || plen < 1) throw new InvalidDataException("bad padding");
        return pkt[5..(5 + plen)];
    }

    static string Pick(string[] client, string[] server)
    {
        foreach (var c in client) if (server.Contains(c)) return c;
        throw new InvalidDataException("no common algorithm");
    }

    void Kex(byte[] ic)
    {
        var r = new R(ic);
        r.U8(); r.Skip(16);
        var kexL = r.Str().Split(',');
        var hostL = r.Str().Split(',');
        var encCS = r.Str().Split(',');
        var encSC = r.Str().Split(',');
        var macCS = r.Str().Split(',');
        var macSC = r.Str().Split(',');
        var compCS = r.Str().Split(',');
        var compSC = r.Str().Split(',');
        r.Str(); r.Str();
        bool follows = r.Bool();
        if (!kexL.Contains(KexAlg) || !hostL.Contains(HostAlg) || !macCS.Contains(MacAlg) || !macSC.Contains(MacAlg)
            || !compCS.Contains("none") || !compSC.Contains("none"))
            throw new InvalidDataException("no common algorithms");
        var cipherCS = Pick(encCS, Ciphers);
        var cipherSC = Pick(encSC, Ciphers);
        bool skipNext = follows && (kexL[0] != KexAlg || hostL[0] != HostAlg);

        var isPayload = new W().U8(20).Raw(RandomNumberGenerator.GetBytes(16))
            .Str(KexAlg).Str(HostAlg).Str(string.Join(",", Ciphers)).Str(string.Join(",", Ciphers))
            .Str(MacAlg).Str(MacAlg).Str("none").Str("none").Str("").Str("").Bool(false).U32(0).ToArray();
        Send(isPayload);
        if (skipNext) ReadPacket();

        var init = ReadPacket();
        if (init[0] != 30) throw new InvalidDataException("expected ecdh init");
        var r2 = new R(init);
        r2.U8();
        var qc = r2.Bytes();
        if (qc.Length != 65 || qc[0] != 4) throw new InvalidDataException("bad client key");

        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var pq = ecdh.ExportParameters(false).Q;
        var qs = new byte[65];
        qs[0] = 4;
        Fix32(pq.X!).CopyTo(qs, 1);
        Fix32(pq.Y!).CopyTo(qs, 33);

        var peerParams = new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = qc[1..33], Y = qc[33..65] }
        };
        using var peer = ECDiffieHellman.Create(peerParams);
        var kRaw = ecdh.DeriveRawSecretAgreement(peer.PublicKey);
        var kEnc = new W().MPint(kRaw).ToArray();

        var ksBlob = HostBlob(hostKey);
        var h = SHA256.HashData(new W().Str(vc).Str(vs).Str(ic).Str(isPayload).Str(ksBlob).Str(qc).Str(qs).Raw(kEnc).ToArray());
        byte[] sig;
        lock (hostKey) sig = hostKey.SignData(h, HashAlgorithmName.SHA256);
        var sigBlob = new W().Str(HostAlg).Str(new W().MPint(sig[..32]).MPint(sig[32..]).ToArray()).ToArray();
        Send(new W().U8(31).Str(ksBlob).Str(qs).Str(sigBlob).ToArray());
        sessionId ??= h;
        var sid = sessionId;

        byte[] Derive(byte x, int n)
        {
            var res = new List<byte>(SHA256.HashData(new W().Raw(kEnc).Raw(h).U8(x).Raw(sid).ToArray()));
            while (res.Count < n)
                res.AddRange(SHA256.HashData(new W().Raw(kEnc).Raw(h).Raw(res.ToArray()).ToArray()));
            return res.Take(n).ToArray();
        }

        int klCS = cipherCS == "aes256-ctr" ? 32 : 16;
        int klSC = cipherSC == "aes256-ctr" ? 32 : 16;
        var ivCS = Derive((byte)'A', 16);
        var ivSC = Derive((byte)'B', 16);
        var keyCS = Derive((byte)'C', klCS);
        var keySC = Derive((byte)'D', klSC);
        var macKeyCS = Derive((byte)'E', 32);
        var macKeySC = Derive((byte)'F', 32);

        Send(new byte[] { 21 });
        encOut?.Dispose();
        encOut = new Ctr(keySC, ivSC);
        macOut = macKeySC;

        var nk = ReadPacket();
        if (nk[0] != 21) throw new InvalidDataException("expected newkeys");
        encIn?.Dispose();
        encIn = new Ctr(keyCS, ivCS);
        macIn = macKeyCS;
    }

    static bool Eq(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(a)), SHA256.HashData(Encoding.UTF8.GetBytes(b)));

    bool AuthOk(bool anon, string name)
    {
        authed = true;
        rights = anon ? hub.AnonRights : hub.UserRights;
        ns.ReadTimeout = Timeout.Infinite;
        hub.Login(Proto.SFTP, true, name, who);
        Send(new byte[] { 52 });
        return true;
    }

    bool Auth(byte[] p)
    {
        if (authed) return true;
        var r = new R(p);
        r.U8();
        var u = r.Str(); var svc = r.Str(); var method = r.Str();
        if (svc == "ssh-connection")
        {
            bool anonOk = hub.AnonEnabled && ActivityHub.IsAnonName(u);
            if (method == "none" && anonOk) return AuthOk(true, "anonymous");
            if (method == "password")
            {
                r.Bool();
                var pw = r.Str();
                if (Eq(u, user) & Eq(pw, pass)) return AuthOk(false, u);
                if (anonOk) return AuthOk(true, "anonymous");
                hub.Login(Proto.SFTP, false, u, who);   // no delay, no lockout - retry freely
            }
        }
        Send(new W().U8(51).Str("password").Bool(false).ToArray());
        return true;
    }

    bool Handle(byte[] p)
    {
        switch (p[0])
        {
            case 1: return false;
            case 2: case 3: case 4: return true;
            case 5:
                {
                    var r = new R(p); r.U8();
                    var n = r.Str();
                    if (n != "ssh-userauth") throw new InvalidDataException("bad service");
                    Send(new W().U8(6).Str(n).ToArray());
                    return true;
                }
            case 20: Kex(p); return true;
            case 50: return Auth(p);
        }
        if (!authed) throw new InvalidDataException("not authenticated");

        switch (p[0])
        {
            case 80:
                {
                    var r = new R(p); r.U8(); r.Str();
                    if (r.Bool()) Send(new byte[] { 82 });
                    return true;
                }
            case 90:
                {
                    var r = new R(p); r.U8();
                    var type = r.Str(); var sender = r.U32(); var win = r.U32(); var max = r.U32();
                    if (type != "session" || chanOpen)
                    {
                        Send(new W().U8(92).U32(sender).U32(4).Str("not allowed").Str("en").ToArray());
                        return true;
                    }
                    chanOpen = true; clientChan = sender; clientWin = win; clientMax = Math.Min(max, 32768u);
                    Send(new W().U8(91).U32(sender).U32(0).U32(2 * 1024 * 1024).U32(32768).ToArray());
                    return true;
                }
            case 93:
                {
                    var r = new R(p); r.U8(); r.U32();
                    clientWin += r.U32();
                    return true;
                }
            case 94:
                {
                    var r = new R(p); r.U8(); r.U32();
                    var data = r.Bytes();
                    if (!chanOpen || !(sftpOn || scpOn)) return true;
                    inbuf.AddRange(data);
                    Send(new W().U8(93).U32(clientChan).U32((uint)data.Length).ToArray());
                    if (sftpOn) ProcessSftp();   // SCP reads inbuf itself (see ScpSession.cs)
                    return true;
                }
            case 96:   // client is done sending: for SFTP that means we are done too, so close like sshd does
                clientEof = true;
                if (sftpOn) CloseChannel(0);
                return true;
            case 97:
                if (chanOpen) { Send(new W().U8(97).U32(clientChan).ToArray()); chanOpen = false; }
                return false;
            case 98:
                {
                    var r = new R(p); r.U8(); r.U32();
                    var type = r.Str(); var want = r.Bool();
                    if (type == "subsystem" && r.Str() == "sftp")
                    {
                        sftpOn = true;
                        if (want) Send(new W().U8(99).U32(clientChan).ToArray());
                    }
                    else if (type == "exec")
                    {
                        // "scp -t ..." (upload to us) / "scp -f ..." (download from us). Nothing else is executed.
                        var cmd = r.Str();
                        var sc = ParseScp(cmd);
                        if (sc == null || !chanOpen || sftpOn || scpOn || !hub.ScpEnabled)
                        {
                            var shown = new string(cmd.Where(ch => !char.IsControl(ch)).Take(100).ToArray());
                            hub.Log(sc != null && !hub.ScpEnabled ? "scp denied (SCP is disabled)" : $"ssh command not supported (only sftp and scp): {shown}");
                            if (want) Send(new W().U8(100).U32(clientChan).ToArray());
                            return true;
                        }
                        scpOn = true;
                        if (want) Send(new W().U8(99).U32(clientChan).ToArray());
                        RunScp(sc);
                    }
                    else if (want) Send(new W().U8(100).U32(clientChan).ToArray());
                    return true;
                }
            default:
                Send(new W().U8(3).U32(seqIn - 1).ToArray());
                return true;
        }
    }

    // Ends the session channel the way sshd does: exit status, EOF, CLOSE. The client's own CLOSE in reply ends the session.
    void CloseChannel(int code)
    {
        if (!chanOpen) return;
        Send(new W().U8(98).U32(clientChan).Str("exit-status").Bool(false).U32((uint)code).ToArray());
        Send(new W().U8(96).U32(clientChan).ToArray());
        Send(new W().U8(97).U32(clientChan).ToArray());
        chanOpen = false;
    }

    void SendChan(byte[] data)
    {
        int off = 0;
        while (off < data.Length)
        {
            while (clientWin == 0)
                if (!Handle(ReadPacket())) throw new EndOfStreamException();
            if (clientMax == 0) throw new InvalidDataException("bad max packet");
            int n = (int)Math.Min(Math.Min((uint)(data.Length - off), clientWin), clientMax);
            Send(new W().U8(94).U32(clientChan).Str(data.AsSpan(off, n)).ToArray());
            clientWin -= (uint)n;
            off += n;
        }
    }

    // ----- SFTP v3 -----
    void SendSftp(byte[] body) => SendChan(new W().U32((uint)body.Length).Raw(body).ToArray());

    void Status(uint id, uint code, string msg = "") =>
        SendSftp(new W().U8(101).U32(id).U32(code).Str(msg).Str("en").ToArray());

    void ProcessSftp()
    {
        if (processing) return;
        processing = true;
        try
        {
            while (inbuf.Count >= 4)
            {
                uint len = ((uint)inbuf[0] << 24) | ((uint)inbuf[1] << 16) | ((uint)inbuf[2] << 8) | inbuf[3];
                if (len == 0 || len > 1_048_576) throw new InvalidDataException("bad sftp length");
                if (inbuf.Count < 4 + (long)len) break;
                var msg = inbuf.GetRange(4, (int)len).ToArray();
                inbuf.RemoveRange(0, 4 + (int)len);
                SftpMsg(msg);
            }
        }
        finally { processing = false; }
    }

    (string virt, string full)? Map(string path) => Sandbox.Map(root, "/", path);

    static (long? size, uint? mtime) ParseAttrs(R r)
    {
        uint f = r.U32();
        long? size = null; uint? mt = null;
        if ((f & 1) != 0) size = (long)r.U64();
        if ((f & 2) != 0) { r.U32(); r.U32(); }
        if ((f & 4) != 0) r.U32();
        if ((f & 8) != 0) { r.U32(); mt = r.U32(); }
        if ((f & 0x80000000) != 0)
        {
            uint c = r.U32();
            for (uint i = 0; i < c; i++) { r.Bytes(); r.Bytes(); }
        }
        return (size, mt);
    }

    static void Attrs(W w, FileSystemInfo e)
    {
        bool dir = e is DirectoryInfo;
        ulong size = 0; uint mt = 0;
        try
        {
            e.Refresh();
            if (e is FileInfo f) size = (ulong)f.Length;
            mt = (uint)Math.Max(0, new DateTimeOffset(e.LastWriteTimeUtc).ToUnixTimeSeconds());
        }
        catch { }
        w.U32(0xD).U64(size).U32(dir ? 0x41EDu : 0x81A4u).U32(mt).U32(mt);
    }

    static string LongName(FileSystemInfo e)
    {
        bool dir = e is DirectoryInfo;
        long size = 0;
        try { if (e is FileInfo f) size = f.Length; } catch { }
        return $"{(dir ? 'd' : '-')}rwxr-xr-x 1 ftp ftp {size,10} {e.LastWriteTime.ToString("MMM dd HH:mm", CultureInfo.InvariantCulture)} {e.Name}";
    }

    static FileSystemInfo? Info(string full) =>
        Directory.Exists(full) ? new DirectoryInfo(full) : File.Exists(full) ? new FileInfo(full) : null;

    string NewHandle(SftpHandle h)
    {
        var k = (nextHandle++).ToString();
        handles[k] = h;
        return k;
    }

    void SftpMsg(byte[] m)
    {
        var r = new R(m);
        byte t = r.U8();
        if (t == 1) { SendSftp(new W().U8(2).U32(3).ToArray()); return; }
        uint id = r.U32();
        try
        {
            {
                // permission gate: work out which right the request needs, then refuse if the account lacks it
                Rights need = t switch
                {
                    6 or 9 or 10 => Rights.Upload,   // WRITE, SETSTAT, FSETSTAT
                    13 or 15 => Rights.Delete,       // REMOVE, RMDIR
                    14 => Rights.MakeDir,            // MKDIR
                    18 => Rights.Rename,             // RENAME
                    _ => Rights.None,
                };
                string? openPath = null;
                if (t == 3)   // OPEN: only a write-mode open needs Upload
                {
                    var rp = new R(m); rp.U8(); rp.U32();
                    openPath = rp.Str(); uint fl = rp.U32();
                    if ((fl & (2u | 4u | 8u | 0x10u)) != 0) need = Rights.Upload;
                }
                if (need != Rights.None && (rights & need) == 0)
                {
                    if (need == Rights.Upload && openPath != null)
                    {
                        var mp0 = Map(openPath);
                        if (mp0 != null) hub.End(hub.Begin(Proto.SFTP, Dir.Receive, mp0.Value.virt), Outcome.Failed);
                    }
                    hub.Log("sftp denied (no permission)");
                    Status(id, 3, "permission denied");
                    return;
                }
            }
            switch (t)
            {
                case 3: // OPEN
                    {
                        var path = r.Str(); uint fl = r.U32(); ParseAttrs(r);
                        var mp = Map(path);
                        if (mp == null) { Status(id, 2, "bad path"); break; }
                        bool rd = (fl & 1) != 0, wr = (fl & 2) != 0, creat = (fl & 8) != 0, trunc = (fl & 0x10) != 0, excl = (fl & 0x20) != 0;
                        if (!rd && !wr) rd = true;
                        var mode = !wr ? FileMode.Open
                            : creat ? (excl ? FileMode.CreateNew : trunc ? FileMode.Create : FileMode.OpenOrCreate)
                            : trunc ? FileMode.Truncate : FileMode.Open;
                        var acc = rd && wr ? FileAccess.ReadWrite : wr ? FileAccess.Write : FileAccess.Read;
                        if (handles.Count >= 256) { Status(id, 4, "too many open handles"); break; }
                        // overwriting an existing file: write to a temp file, swap it in on CLOSE
                        string? final = null;
                        var openPath = mp.Value.full;
                        if (wr && !excl && (mode == FileMode.Create || mode == FileMode.Truncate) && File.Exists(openPath))
                        {
                            final = openPath;
                            openPath = Sandbox.TempPath(final);
                            mode = FileMode.CreateNew;
                        }
                        var fs = new FileStream(openPath, mode, acc, wr ? FileShare.Read : FileShare.ReadWrite | FileShare.Delete);
                        var hd = new SftpHandle { Fs = fs, Path = openPath, Final = final };
                        try { hd.Len = fs.Length; } catch { }
                        hd.X = hub.Begin(Proto.SFTP, wr ? Dir.Receive : Dir.Send, mp.Value.virt);
                        if (!wr) hd.X.Total = hd.Len;   // download: the file size is known, so the progress bar is determinate
                        var hk = NewHandle(hd);
                        SendSftp(new W().U8(102).U32(id).Str(hk).ToArray());
                        break;
                    }
                case 4: // CLOSE
                    {
                        var hk = r.Str();
                        if (handles.Remove(hk, out var x))
                        {
                            string? err = null;
                            try { x.Fs?.Dispose(); }                       // the final flush can fail (disk full)
                            catch (Exception ex) { x.Failed = true; err = ex.Message; }
                            if (x.Final != null)
                            {
                                var moved = false;
                                if (!x.Failed)
                                {
                                    try { File.Move(x.Path, x.Final, true); x.Path = x.Final; moved = true; }
                                    catch (Exception ex) { x.Failed = true; err = ex.Message; }
                                }
                                if (!moved) { try { File.Delete(x.Path); } catch { } }   // failed: drop the temp, original is intact
                            }
                            if (x.Mtime != null && !x.Failed)
                            {
                                try { File.SetLastWriteTimeUtc(x.Path, x.Mtime.Value); } catch { }
                            }
                            if (x.X != null)
                            {
                                var oc = x.Failed ? Outcome.Failed
                                    : x.X.Dir == Dir.Receive || x.MaxOff >= x.Len ? Outcome.Done : Outcome.Cancelled;
                                hub.End(x.X, oc);
                            }
                            if (x.Failed) { Status(id, 4, (err ?? "transfer failed").Replace('\r', ' ').Replace('\n', ' ')); break; }
                        }
                        Status(id, 0, "OK");
                        break;
                    }
                case 5: // READ
                    {
                        var hk = r.Str(); long off = (long)r.U64(); int len = (int)Math.Min(r.U32(), 32768u);
                        if (!handles.TryGetValue(hk, out var x) || x.Fs == null) { Status(id, 4, "bad handle"); break; }
                        var buf = new byte[len];
                        if (x.Fs.Position != off) x.Fs.Position = off;
                        int n = 0;
                        while (n < len) { int k = x.Fs.Read(buf, n, len - n); if (k == 0) break; n += k; }
                        if (x.X != null) { Interlocked.Add(ref x.X.Bytes, n); x.MaxOff = Math.Max(x.MaxOff, off + n); }
                        if (n == 0) Status(id, 1, "EOF");
                        else SendSftp(new W().U8(103).U32(id).Str(buf.AsSpan(0, n)).ToArray());
                        break;
                    }
                case 6: // WRITE
                    {
                        var hk = r.Str(); long off = (long)r.U64(); var data = r.Bytes();
                        if (!handles.TryGetValue(hk, out var x) || x.Fs == null) { Status(id, 4, "bad handle"); break; }
                        if (x.Fs.Position != off) x.Fs.Position = off;
                        x.Fs.Write(data, 0, data.Length);
                        if (x.X != null) Interlocked.Add(ref x.X.Bytes, data.Length);
                        Status(id, 0, "OK");
                        break;
                    }
                case 7: case 17: // LSTAT, STAT
                    {
                        var mp = Map(r.Str());
                        var fi = mp == null ? null : Info(mp.Value.full);
                        if (fi == null) { Status(id, 2, "no such file"); break; }
                        var w = new W().U8(105).U32(id);
                        Attrs(w, fi);
                        SendSftp(w.ToArray());
                        break;
                    }
                case 8: // FSTAT
                    {
                        var hk = r.Str();
                        if (!handles.TryGetValue(hk, out var x)) { Status(id, 4, "bad handle"); break; }
                        try { x.Fs?.Flush(); } catch { }
                        FileSystemInfo? fi = x.Fs != null ? new FileInfo(x.Path) : Directory.Exists(x.Path) ? new DirectoryInfo(x.Path) : null;
                        if (fi == null) { Status(id, 2, "no such file"); break; }
                        var w = new W().U8(105).U32(id);
                        Attrs(w, fi);
                        SendSftp(w.ToArray());
                        break;
                    }
                case 9: // SETSTAT
                    {
                        var mp = Map(r.Str());
                        var (_, mt) = ParseAttrs(r);
                        if (mp != null && mt != null)
                        {
                            try
                            {
                                var dt = DateTimeOffset.FromUnixTimeSeconds(mt.Value).UtcDateTime;
                                if (File.Exists(mp.Value.full)) File.SetLastWriteTimeUtc(mp.Value.full, dt);
                                else if (Directory.Exists(mp.Value.full)) Directory.SetLastWriteTimeUtc(mp.Value.full, dt);
                            }
                            catch { }
                        }
                        Status(id, 0, "OK");
                        break;
                    }
                case 10: // FSETSTAT
                    {
                        var hk = r.Str();
                        var (_, mt) = ParseAttrs(r);
                        if (mt != null && handles.TryGetValue(hk, out var x))
                        {
                            var dt = DateTimeOffset.FromUnixTimeSeconds(mt.Value).UtcDateTime;
                            if (x.Fs != null) x.Mtime = dt;   // applied on CLOSE
                            else { try { Directory.SetLastWriteTimeUtc(x.Path, dt); } catch { } }
                        }
                        Status(id, 0, "OK");
                        break;
                    }
                case 11: // OPENDIR
                    {
                        var mp = Map(r.Str());
                        if (mp == null || !Directory.Exists(mp.Value.full)) { Status(id, 2, "no such directory"); break; }
                        var items = new DirectoryInfo(mp.Value.full).EnumerateFileSystemInfos().Where(e => !Sandbox.IsTemp(e.Name)).ToList();
                        var hk = NewHandle(new SftpHandle { Items = items, Path = mp.Value.full });
                        SendSftp(new W().U8(102).U32(id).Str(hk).ToArray());
                        break;
                    }
                case 12: // READDIR
                    {
                        var hk = r.Str();
                        if (!handles.TryGetValue(hk, out var x) || x.Items == null) { Status(id, 4, "bad handle"); break; }
                        if (x.Idx >= x.Items.Count) { Status(id, 1, "EOF"); break; }
                        int cnt = Math.Min(100, x.Items.Count - x.Idx);
                        var w = new W().U8(104).U32(id).U32((uint)cnt);
                        for (int i = 0; i < cnt; i++)
                        {
                            var e = x.Items[x.Idx++];
                            w.Str(e.Name).Str(LongName(e));
                            Attrs(w, e);
                        }
                        SendSftp(w.ToArray());
                        break;
                    }
                case 13: // REMOVE
                    {
                        var mp = Map(r.Str());
                        if (mp != null && File.Exists(mp.Value.full))
                        {
                            File.Delete(mp.Value.full);
                            hub.Log($"sftp delete {mp.Value.virt}");
                            Status(id, 0, "OK");
                        }
                        else Status(id, 2, "no such file");
                        break;
                    }
                case 14: // MKDIR
                    {
                        var mp = Map(r.Str());
                        if (mp == null || Directory.Exists(mp.Value.full) || File.Exists(mp.Value.full)) { Status(id, 4, "cannot create"); break; }
                        Directory.CreateDirectory(mp.Value.full);
                        hub.Log($"sftp mkdir {mp.Value.virt}");
                        Status(id, 0, "OK");
                        break;
                    }
                case 15: // RMDIR
                    {
                        var mp = Map(r.Str());
                        if (mp != null && mp.Value.virt == "/") { Status(id, 3, "cannot remove the root folder"); break; }
                        if (mp == null || !Directory.Exists(mp.Value.full)) { Status(id, 2, "no such directory"); break; }
                        Directory.Delete(mp.Value.full, false);
                        hub.Log($"sftp rmdir {mp.Value.virt}");
                        Status(id, 0, "OK");
                        break;
                    }
                case 16: // REALPATH
                    {
                        var mp = Map(r.Str());
                        if (mp == null) { Status(id, 2, "bad path"); break; }
                        var w = new W().U8(104).U32(id).U32(1).Str(mp.Value.virt).Str(mp.Value.virt).U32(0);
                        SendSftp(w.ToArray());
                        break;
                    }
                case 18: // RENAME
                    {
                        var a = Map(r.Str()); var b = Map(r.Str());
                        if (a == null || b == null) { Status(id, 2, "bad path"); break; }
                        if (a.Value.virt == "/" || b.Value.virt == "/") { Status(id, 3, "cannot rename the root folder"); break; }
                        if (!Directory.Exists(a.Value.full) && !File.Exists(a.Value.full)) { Status(id, 2, "no such file"); break; }
                        var sameItem = string.Equals(a.Value.full, b.Value.full, StringComparison.OrdinalIgnoreCase);   // case-only rename
                        if (!sameItem && (File.Exists(b.Value.full) || Directory.Exists(b.Value.full)))
                        {
                            Status(id, 4, "destination already exists");   // SFTP v3: rename must not overwrite
                            break;
                        }
                        if (Directory.Exists(a.Value.full)) Directory.Move(a.Value.full, b.Value.full);
                        else File.Move(a.Value.full, b.Value.full);
                        hub.Log($"sftp rename {a.Value.virt} -> {b.Value.virt}");
                        Status(id, 0, "OK");
                        break;
                    }
                default:
                    Status(id, 8, "unsupported");
                    break;
            }
        }
        catch (Exception e) when (e is not (EndOfStreamException or ObjectDisposedException or SocketException))
        {
            try
            {
                var rr = new R(m); rr.U8(); rr.U32();
                if (t is 5 or 6)
                {
                    if (handles.TryGetValue(rr.Str(), out var hh)) hh.Failed = true;
                }
                else if (t == 3)
                {
                    var pth = rr.Str(); uint fl = rr.U32();
                    var mp = Map(pth);
                    if (mp != null) hub.End(hub.Begin(Proto.SFTP, (fl & 2) != 0 ? Dir.Receive : Dir.Send, mp.Value.virt), Outcome.Failed);
                }
            }
            catch { }
            uint code = e is FileNotFoundException or DirectoryNotFoundException ? 2u : e is UnauthorizedAccessException ? 3u : 4u;
            Status(id, code, e.Message.Replace('\r', ' ').Replace('\n', ' '));
        }
    }
}
