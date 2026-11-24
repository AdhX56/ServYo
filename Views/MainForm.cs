using System.Runtime.InteropServices;
using SimpleFtp.Services;
using SimpleFtp.ViewModels;

namespace SimpleFtp.Views;

// Pure view: builds the controls, binds them to the view models (vm.Server, vm.Activity, vm.Firewall, vm.Log) and paints.
// The only logic here is how things look: colours, fonts, which icon goes with which state.
sealed class MainForm : ChromeForm
{
    static readonly Color Green = Color.FromArgb(34, 160, 90);
    static readonly Color Red = Color.FromArgb(214, 69, 65);
    static readonly Color Blue = Color.FromArgb(37, 115, 200);
    static readonly Color Amber = Color.FromArgb(235, 145, 20);
    static readonly Color Slate = Color.FromArgb(88, 104, 126);

    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref Point p);
    const int WM_SETREDRAW = 0x000B, EM_GETSCROLLPOS = 0x04DD, EM_SETSCROLLPOS = 0x04DE;

    readonly MainViewModel vm;
    Palette pal = Themes.Ambiance;
    Color accent = Blue;
    TableLayoutPanel content = null!;   // the form body below the title bar
    int viewLines;   // lines currently shown in the log box
    Font? fReg, fBold, fItalic, fUnder;   // log fonts for each text style

    readonly TextBox folder = new(), user = new(), pass = new(),
                     ftpPort = new() { Width = 70, ReadOnly = true }, sftpPort = new() { Width = 70, ReadOnly = true };
    readonly CheckBox showPw = new() { Text = "Show", AutoSize = true };
    readonly CheckBox ftpOn = new() { Text = "FTP", AutoSize = true };
    readonly CheckBox sftpOn = new() { Text = "SFTP", AutoSize = true };
    readonly CheckBox scpOn = new() { Text = "SCP", AutoSize = true };
    readonly CheckBox anonOn = new() { Text = "Allow anonymous login", AutoSize = true };
    readonly ComboBox userAccess = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    readonly ComboBox anonAccess = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    readonly ColorButton ftpPortBtn = new(Slate) { Text = "FTP port", MinimumSize = new Size(94, 28) };
    readonly ColorButton sftpPortBtn = new(Slate) { Text = "SFTP port", MinimumSize = new Size(94, 28) };
    readonly ColorButton allPortsBtn = new(Blue) { Text = "All ports", MinimumSize = new Size(94, 28) };
    readonly ColorButton randPortBtn = new(Blue) { Text = "R", Font = UiFont.Ui(10f, FontStyle.Bold), MinimumSize = new Size(40, 28) };
    readonly ColorButton browse = new(Slate) { Text = "Browse", Icon = IconKind.Folder, MinimumSize = new Size(110, 30) };
    readonly ColorButton btn = new(Green) { Text = "Start", Icon = IconKind.Play, Height = 46 };
    readonly Led statusLed = new() { LitColor = Green };
    readonly Label status = new() { AutoSize = true, Font = UiFont.Ui(10f, FontStyle.Bold) };
    readonly Label ftpTag = new() { Text = "FTP", AutoSize = true };
    readonly Label sftpTag = new() { Text = "SFTP", AutoSize = true };
    readonly Label scpTag = new() { Text = "SCP", AutoSize = true };
    readonly TextBox ftpAddr = new() { ReadOnly = true, BackColor = Color.White, Font = UiFont.Mono(10.5f) };
    readonly TextBox sftpAddr = new() { ReadOnly = true, BackColor = Color.White, Font = UiFont.Mono(10.5f) };
    readonly TextBox scpAddr = new() { ReadOnly = true, BackColor = Color.White, Font = UiFont.Mono(10.5f) };
    readonly ColorButton ftpCopy = new(Blue) { Text = "Copy", Icon = IconKind.Copy, MinimumSize = new Size(110, 30) };
    readonly ColorButton sftpCopy = new(Blue) { Text = "Copy", Icon = IconKind.Copy, MinimumSize = new Size(110, 30) };
    readonly ColorButton scpCopy = new(Blue) { Text = "Copy", Icon = IconKind.Copy, MinimumSize = new Size(110, 30) };
    readonly ColorButton helpBtn = new(Slate) { Text = "Help", MinimumSize = new Size(90, 30) };
    readonly ColorButton settingsBtn = new(Slate) { Text = "Settings", Icon = IconKind.Gear, MinimumSize = new Size(110, 30) };
    readonly ColorButton fwBtn = new(Blue) { Text = "Allow in Firewall", Icon = IconKind.Shield, MinimumSize = new Size(170, 30) };
    readonly IconBox fwIcon = new();
    readonly Label fwText = new() { AutoSize = false, AutoEllipsis = true, Height = 26, TextAlign = ContentAlignment.MiddleLeft };
    readonly ColorButton clearBtn = new(Slate) { Text = "Clear", Icon = IconKind.Trash, MinimumSize = new Size(100, 28) };
    readonly ColorButton copyLogBtn = new(Blue) { Text = "Copy log", Icon = IconKind.Copy, MinimumSize = new Size(120, 28) };
    readonly Led ledLoginOk = new() { LitColor = Green }, ledLoginFail = new() { LitColor = Red }, ledBusy = new() { LitColor = Blue },
                 ledDone = new() { LitColor = Green }, ledCancel = new() { LitColor = Amber }, ledFail = new() { LitColor = Red };
    readonly ArrowLed arrowRx = new(true, Green), arrowTx = new(false, Blue);
    readonly IconBox xferIcon = new();
    readonly Label xferText = new() { AutoSize = false, AutoEllipsis = true, Height = 26, TextAlign = ContentAlignment.MiddleLeft };
    readonly ProgressBarAmbiance progress = new() { Dock = DockStyle.Top, Height = 18, Margin = new Padding(3, 4, 3, 2) };
    readonly Label logTitle = new() { Text = "Log", AutoSize = true, Font = UiFont.Ui(10f, FontStyle.Bold) };
    readonly ContextMenuStrip logMenu = new();
    readonly RichTextBox log = new()
    {
        ReadOnly = true, Font = UiFont.Mono(9.5f), BackColor = Color.White, HideSelection = false,
        BorderStyle = BorderStyle.FixedSingle, DetectUrls = false, WordWrap = true, ScrollBars = RichTextBoxScrollBars.Vertical,
    };

    public MainForm(MainViewModel viewModel) : base(resizable: true)
    {
        vm = viewModel;
        Text = "ServYo - FTP / SFTP / SCP Server";
        AppIcon.Apply(this);
        Font = UiFont.Ui(10f);
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(680, 860);
        MinimumSize = new Size(640, 780);

        BuildLayout();
        InitChrome(showMinMax: true);   // title bar last, so it docks to the very top
        BuildLogMenu();
        BindAll();
        ApplyLook();
        FormClosing += (_, e) =>
        {
            // ask before killing running transfers (but never block a Windows shutdown)
            if (e.CloseReason != CloseReason.WindowsShutDown && !vm.ConfirmStopIfBusy()) { e.Cancel = true; return; }
            vm.Dispose();
        };
        Shown += (_, _) => { if (vm.AutoStartServer && !vm.Server.IsRunning) vm.Server.ToggleCommand.Execute(null); };
    }

    // Opens the port dialog for one protocol or for both, and applies the result to the server fields.
    void ChangePorts(PortScope scope)
    {
        var srv = vm.Server;
        using var d = new PortsDialog(scope, srv.FtpPort, srv.SftpPort, vm.Appearance.Theme, vm.Appearance.Accent);
        if (d.ShowDialog(this) != DialogResult.OK) return;
        if (d.FtpPort is { } f) srv.FtpPort = f.ToString();
        if (d.SftpPort is { } s) srv.SftpPort = s.ToString();
    }

    // "R" button: pick new free, far ports for FTP and SFTP so they never clash with something already listening.
    void RandomizePorts()
    {
        var srv = vm.Server;
        var (f, s) = FreePort.RandomPair();
        srv.FtpPort = f.ToString();
        srv.SftpPort = s.ToString();
        randPortBtn.Flash(Green, null, 250);   // brief visual confirmation
    }

    // ---------------- bindings ----------------
    void BindAll()
    {
        var srv = vm.Server;
        var act = vm.Activity;
        var fw = vm.Firewall;
        var lg = vm.Log;

        // two-way: form fields
        Bindings.TwoWay(folder, nameof(TextBox.Text), srv, nameof(srv.Folder));
        Bindings.TwoWay(user, nameof(TextBox.Text), srv, nameof(srv.Username));
        Bindings.TwoWay(pass, nameof(TextBox.Text), srv, nameof(srv.Password));
        Bindings.TwoWay(ftpPort, nameof(TextBox.Text), srv, nameof(srv.FtpPort));
        Bindings.TwoWay(sftpPort, nameof(TextBox.Text), srv, nameof(srv.SftpPort));
        Bindings.TwoWay(showPw, nameof(CheckBox.Checked), srv, nameof(srv.ShowPassword));
        Bindings.TwoWay(ftpOn, nameof(CheckBox.Checked), srv, nameof(srv.FtpEnabled));
        Bindings.TwoWay(sftpOn, nameof(CheckBox.Checked), srv, nameof(srv.SftpEnabled));
        Bindings.TwoWay(scpOn, nameof(CheckBox.Checked), srv, nameof(srv.ScpEnabled));
        Bindings.TwoWay(anonOn, nameof(CheckBox.Checked), srv, nameof(srv.AnonymousEnabled));
        Bindings.TwoWay(userAccess, nameof(ComboBox.SelectedItem), srv, nameof(srv.UserAccess));
        Bindings.TwoWay(anonAccess, nameof(ComboBox.SelectedItem), srv, nameof(srv.AnonAccess));

        // one-way: enabled / visual state
        foreach (Control c in new Control[] { folder, user, pass, ftpPort, sftpPort, ftpOn, sftpOn, anonOn, userAccess, ftpPortBtn, sftpPortBtn, allPortsBtn, randPortBtn })
            Bindings.OneWay(c, nameof(Control.Enabled), srv, nameof(srv.IsIdle));
        Bindings.OneWay(anonAccess, nameof(Control.Enabled), srv, nameof(srv.AnonAccessEditable));
        ftpPortBtn.Click += (_, _) => ChangePorts(PortScope.Ftp);
        sftpPortBtn.Click += (_, _) => ChangePorts(PortScope.Sftp);
        allPortsBtn.Click += (_, _) => ChangePorts(PortScope.All);
        randPortBtn.Click += (_, _) => RandomizePorts();
        Bindings.OneWay(scpOn, nameof(Control.Enabled), srv, nameof(srv.ScpEditable));
        Bindings.OneWay(pass, nameof(TextBox.UseSystemPasswordChar), srv, nameof(srv.ShowPassword), v => !(bool)v!);

        Bindings.OneWay(btn, nameof(Button.Text), srv, nameof(srv.StartStopText));
        Bindings.OneWay(btn, nameof(ColorButton.BaseColor), srv, nameof(srv.IsRunning), v => (bool)v! ? Red : Green);
        Bindings.OneWay(btn, nameof(ColorButton.Icon), srv, nameof(srv.IsRunning), v => (bool)v! ? IconKind.Stop : IconKind.Play);
        Bindings.OneWay(status, nameof(Label.Text), srv, nameof(srv.StatusText));
        Bindings.OneWay(status, nameof(Label.ForeColor), srv, nameof(srv.IsRunning), v => (bool)v! ? Green : pal.Muted);
        Bindings.OneWay(statusLed, nameof(Led.Lit), srv, nameof(srv.IsRunning));

        Bindings.OneWay(ftpAddr, nameof(TextBox.Text), srv, nameof(srv.FtpAddress));
        Bindings.OneWay(sftpAddr, nameof(TextBox.Text), srv, nameof(srv.SftpAddress));
        Bindings.OneWay(scpAddr, nameof(TextBox.Text), srv, nameof(srv.ScpAddress));
        BindCopyButton(ftpCopy, srv, nameof(srv.FtpCopyState));
        BindCopyButton(sftpCopy, srv, nameof(srv.SftpCopyState));
        BindCopyButton(scpCopy, srv, nameof(srv.ScpCopyState));

        // activity indicators
        Bindings.OneWay(ledLoginOk, nameof(Led.Lit), act, nameof(act.LoginOkLit));
        Bindings.OneWay(ledLoginFail, nameof(Led.Lit), act, nameof(act.LoginFailLit));
        Bindings.OneWay(ledBusy, nameof(Led.Lit), act, nameof(act.BusyLit));
        Bindings.OneWay(ledBusy, nameof(Led.Pulse), act, nameof(act.BusyPulse));
        Bindings.OneWay(ledDone, nameof(Led.Lit), act, nameof(act.DoneLit));
        Bindings.OneWay(ledCancel, nameof(Led.Lit), act, nameof(act.CancelLit));
        Bindings.OneWay(ledFail, nameof(Led.Lit), act, nameof(act.FailLit));
        Bindings.OneWay(arrowRx, nameof(ArrowLed.Lit), act, nameof(act.RxLit));
        Bindings.OneWay(arrowTx, nameof(ArrowLed.Lit), act, nameof(act.TxLit));
        Bindings.OneWay(xferText, nameof(Label.Text), act, nameof(act.TransferText));
        Bindings.OneWay(xferText, nameof(Label.ForeColor), act, nameof(act.TransferKind), v => XferColor((TransferKind)v!));
        Bindings.OneWay(xferIcon, nameof(IconBox.IconColor), act, nameof(act.TransferKind), v => XferColor((TransferKind)v!));
        Bindings.OneWay(xferIcon, nameof(IconBox.Icon), act, nameof(act.TransferKind), v => XferIcon((TransferKind)v!));
        Bindings.OneWay(progress, nameof(ProgressBarAmbiance.Active), act, nameof(act.ProgressActive));
        Bindings.OneWay(progress, nameof(ProgressBarAmbiance.Value), act, nameof(act.ProgressValue));
        Bindings.OneWay(progress, nameof(ProgressBarAmbiance.Indeterminate), act, nameof(act.ProgressIndeterminate));

        // firewall
        Bindings.OneWay(fwText, nameof(Label.Text), fw, nameof(fw.StatusText));
        Bindings.OneWay(fwText, nameof(Label.ForeColor), fw, nameof(fw.State), v => FirewallColor((FirewallState)v!));
        Bindings.OneWay(fwIcon, nameof(IconBox.IconColor), fw, nameof(fw.State), v => FirewallColor((FirewallState)v!));
        Bindings.OneWay(fwIcon, nameof(IconBox.Icon), fw, nameof(fw.State), v => FirewallIcon((FirewallState)v!));
        Bindings.OneWay(fwBtn, nameof(Button.Text), fw, nameof(fw.IsBusy), v => (bool)v! ? "Working..." : "Allow in Firewall");

        // log copy button
        Bindings.OneWay(copyLogBtn, nameof(Button.Text), lg, nameof(lg.CopyState), v => CopyText(v, "Copy log"));
        Bindings.OneWay(copyLogBtn, nameof(ColorButton.BaseColor), lg, nameof(lg.CopyState), v => CopyColor(v));
        Bindings.OneWay(copyLogBtn, nameof(ColorButton.Icon), lg, nameof(lg.CopyState), v => CopyIcon(v));

        // commands
        Bindings.Command(btn, srv.ToggleCommand);
        Bindings.Command(browse, srv.BrowseCommand);
        Bindings.Command(ftpCopy, srv.CopyFtpCommand);
        Bindings.Command(sftpCopy, srv.CopySftpCommand);
        Bindings.Command(scpCopy, srv.CopyScpCommand);
        Bindings.Command(settingsBtn, vm.OpenSettingsCommand);
        helpBtn.Click += (_, _) => { using var h = new HelpForm(vm.Appearance.Theme, vm.Appearance.Accent); h.ShowDialog(this); };
        Bindings.Command(fwBtn, fw.AllowNowCommand);
        Bindings.Command(clearBtn, lg.ClearCommand);
        Bindings.Command(copyLogBtn, lg.CopyAllCommand);
        browse.Click += (_, _) => browse.Flash(Green, null, 250);   // purely visual click feedback

        // address rows appear only when there is an address (Visible bindings are unreliable in WinForms)
        srv.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(srv.HasFtpAddress) or nameof(srv.HasSftpAddress) or nameof(srv.HasScpAddress)) ApplyAddressVisibility();
        };
        ApplyAddressVisibility();

        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.Appearance)) ApplyLook(); };
        lg.Added += AppendLog;
        lg.Cleared += () => { log.Clear(); viewLines = 0; };
        lg.Reset += () => { if (log.IsHandleCreated) RebuildLog(); };
    }

    void BindCopyButton(ColorButton b, object source, string member)
    {
        Bindings.OneWay(b, nameof(Button.Text), source, member, v => CopyText(v, "Copy"));
        Bindings.OneWay(b, nameof(ColorButton.BaseColor), source, member, v => CopyColor(v));
        Bindings.OneWay(b, nameof(ColorButton.Icon), source, member, v => CopyIcon(v));
    }

    // Theme, accent colour, LED / log colours and fonts. Runs at start-up and whenever settings change.
    void ApplyLook()
    {
        var a = vm.Appearance;
        pal = Themes.For(a.Theme);
        accent = Themes.Accent(a.Accent);
        TopMost = a.AlwaysOnTop;

        Themes.Apply(this, pal);
        content.BackColor = pal.Back;   // the form's own BackColor is the thin window frame; the body uses the palette
        Themes.StyleToggles(content, pal, accent);
        foreach (var l in new[] { ledLoginOk, ledLoginFail, ledBusy, ledDone, ledCancel, ledFail, statusLed }) l.OffColor = pal.LedOff;
        arrowRx.OffColor = arrowTx.OffColor = pal.LedOff;
        ledBusy.LitColor = accent;
        arrowTx.LitColor = accent;
        progress.Accent = accent;
        progress.Track = pal.LedOff;

        status.ForeColor = vm.Server.IsRunning ? Green : pal.Muted;
        xferText.ForeColor = xferIcon.IconColor = XferColor(vm.Activity.TransferKind);
        fwText.ForeColor = fwIcon.IconColor = FirewallColor(vm.Firewall.State);
        fwBtn.BaseColor = accent;
        ftpCopy.BaseColor = CopyColor(vm.Server.FtpCopyState);
        sftpCopy.BaseColor = CopyColor(vm.Server.SftpCopyState);
        scpCopy.BaseColor = CopyColor(vm.Server.ScpCopyState);
        copyLogBtn.BaseColor = CopyColor(vm.Log.CopyState);

        logMenu.BackColor = pal.Field;
        logMenu.ForeColor = pal.Text;
        log.BackColor = pal.LogBack;
        log.ForeColor = pal.LogInk;
        SetLogFonts(vm.Log.FontSize);
        var (ct, cb, ctext) = Themes.Chrome(vm.Appearance.Theme);
        SetChrome(ct, cb, ctext, accent, cb);
        if (log.IsHandleCreated) RebuildLog();   // re-render existing lines in the new colours / font / time format
    }

    void ApplyAddressVisibility()
    {
        var s = vm.Server;
        ftpTag.Visible = ftpAddr.Visible = ftpCopy.Visible = s.HasFtpAddress;
        sftpTag.Visible = sftpAddr.Visible = sftpCopy.Visible = s.HasSftpAddress;
        scpTag.Visible = scpAddr.Visible = scpCopy.Visible = s.HasScpAddress;
    }

    // ---------------- state -> look ----------------
    static string CopyText(object? v, string idle) => (CopyState)v! switch { CopyState.Copied => "Copied", CopyState.Failed => "Failed", _ => idle };
    Color CopyColor(object? v) => (CopyState)v! switch { CopyState.Copied => Green, CopyState.Failed => Red, _ => accent };
    static IconKind CopyIcon(object? v) => (CopyState)v! switch { CopyState.Copied => IconKind.Check, CopyState.Failed => IconKind.Cross, _ => IconKind.Copy };

    Color XferColor(TransferKind k) => k switch
    {
        TransferKind.Busy => accent,
        TransferKind.Done => Green,
        TransferKind.Cancelled => Amber,
        TransferKind.Failed => Red,
        _ => pal.Muted,
    };

    static IconKind XferIcon(TransferKind k) => k switch
    {
        TransferKind.Busy => IconKind.Dots,
        TransferKind.Done => IconKind.Check,
        TransferKind.Cancelled => IconKind.Stop,
        TransferKind.Failed => IconKind.Cross,
        _ => IconKind.Dash,
    };

    Color FirewallColor(FirewallState s) => s switch
    {
        FirewallState.Open => Green,
        FirewallState.Closed => Amber,
        FirewallState.Error => Red,
        FirewallState.Checking => accent,
        _ => pal.Muted,
    };

    static IconKind FirewallIcon(FirewallState s) => s switch
    {
        FirewallState.Open => IconKind.Check,
        FirewallState.Closed => IconKind.Cross,
        FirewallState.Error => IconKind.Cross,
        FirewallState.Checking => IconKind.Dots,
        _ => IconKind.Dash,
    };

    // ---------------- log ----------------
    void SetLogFonts(int size)
    {
        var old = new[] { fReg, fBold, fItalic, fUnder };
        fReg = UiFont.Mono(size);
        fBold = new Font(fReg, FontStyle.Bold);
        fItalic = new Font(fReg, FontStyle.Italic);
        fUnder = new Font(fReg, FontStyle.Underline);
        log.Font = fReg;
        foreach (var f in old) f?.Dispose();
    }

    Font StyleFont(FontStyle s) => s switch
    {
        FontStyle.Bold => fBold ?? log.Font,
        FontStyle.Italic => fItalic ?? log.Font,
        FontStyle.Underline => fUnder ?? log.Font,
        _ => fReg ?? log.Font,
    };

    // Colour of a whole line's plain text.
    Color KindColor(LogKind k) => k switch
    {
        LogKind.Bad => pal.Log.Bad, LogKind.Warn => pal.Log.Warn, LogKind.Good => pal.Log.Good, LogKind.Muted => pal.Muted, _ => pal.LogInk,
    };

    // The little coloured bar at the start of each line: tells you the kind of line before you read it.
    Color Gutter(LogKind k) => k switch
    {
        LogKind.Bad => pal.Log.Bad, LogKind.Warn => pal.Log.Warn, LogKind.Good => pal.Log.Good, LogKind.Muted => pal.LedOff, _ => accent,
    };

    static (Color, Color?, FontStyle) St(Color fore, Color? back, FontStyle style) => (fore, back, style);

    // Each IP address gets a stable hue, so one device is easy to follow through the log.
    Color IpHue(string ip)
    {
        int h = 17;
        foreach (char c in ip) h = unchecked(h * 31 + c);
        var hues = pal.Log.IpHues;
        return hues[(h & 0x7fffffff) % hues.Length];
    }

    (Color fore, Color? back, FontStyle style) TokenStyle(LogToken t, LogKind line)
    {
        var c = pal.Log;
        var lineColor = KindColor(line);
        return t.Kind switch
        {
            TokenKind.Time => St(c.Time, null, FontStyle.Regular),
            TokenKind.Badge => St(Color.White, t.Text.ToLowerInvariant() switch { "sftp" => c.BadgeSftp, "scp" => c.BadgeScp, _ => c.BadgeFtp }, FontStyle.Bold),
            TokenKind.Ip => St(IpHue(t.Text), null, FontStyle.Bold),
            TokenKind.Port => St(c.Port, null, FontStyle.Regular),
            TokenKind.Url => St(c.Url, null, FontStyle.Underline),
            TokenKind.User => St(c.User, null, FontStyle.Bold),
            TokenKind.Path => St(c.Path, null, FontStyle.Italic),
            TokenKind.Size => St(c.Size, null, FontStyle.Bold),
            TokenKind.Verb => St(line == LogKind.Info ? pal.LogInk : lineColor, null, FontStyle.Bold),
            TokenKind.Good => St(c.Good, null, FontStyle.Bold),
            TokenKind.Bad => St(c.Bad, null, FontStyle.Bold),
            TokenKind.Warn => St(c.Warn, null, FontStyle.Bold),
            TokenKind.Arrow => St(c.Arrow, null, FontStyle.Bold),
            TokenKind.Command => St(c.CommandFore, c.CommandBack, FontStyle.Regular),
            TokenKind.Hash => St(c.Hash, null, FontStyle.Italic),
            _ => St(lineColor, null, FontStyle.Regular),
        };
    }

    void Put(string text, Color fore, Color? back, FontStyle style)
    {
        log.SelectionStart = log.TextLength;
        log.SelectionLength = 0;
        log.SelectionColor = fore;
        log.SelectionBackColor = back ?? pal.LogBack;
        log.SelectionFont = StyleFont(style);
        log.SelectedText = text;
    }

    void WriteLine(LogEntry e)
    {
        Put(" ", pal.LogInk, Gutter(e.Kind), FontStyle.Regular);
        Put(" ", pal.LogInk, null, FontStyle.Regular);
        if (vm.Log.ShowTimestamps) Put($"{e.Time:HH:mm:ss}  ", pal.Log.Time, null, FontStyle.Regular);
        foreach (var t in e.Tokens)
        {
            var (fore, back, style) = TokenStyle(t, e.Kind);
            Put(t.Kind == TokenKind.Badge ? $" {t.Text.ToUpperInvariant()} " : t.Text, fore, back, style);
        }
        Put("\n", pal.LogInk, null, FontStyle.Regular);
    }

    void AppendLog(LogEntry entry)
    {
        try
        {
            // the view model already trimmed its copy; once the box has drifted 100 lines over, rebuild it from that copy
            if (viewLines >= vm.Log.MaxLines + 100) { RebuildLog(); return; }

            bool follow = vm.Log.AutoScroll;
            var pos = Point.Empty;
            if (!follow) SendMessage(log.Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref pos);
            WriteLine(entry);
            viewLines++;
            if (follow)
            {
                log.SelectionStart = log.TextLength;
                log.ScrollToCaret();
            }
            else SendMessage(log.Handle, EM_SETSCROLLPOS, IntPtr.Zero, ref pos);   // stay where the user is reading
        }
        catch { }
    }

    void RebuildLog()
    {
        SendMessage(log.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);   // no flicker while re-adding lines
        try
        {
            log.Clear();
            foreach (var e in vm.Log.Entries) WriteLine(e);
            viewLines = vm.Log.Entries.Count;
            log.SelectionStart = log.TextLength;
            log.ScrollToCaret();
        }
        catch { }
        finally
        {
            SendMessage(log.Handle, WM_SETREDRAW, new IntPtr(1), IntPtr.Zero);
            log.Invalidate();
        }
    }

    // Right-click menu on the log: copy the selection, copy everything, select all, clear.
    void BuildLogMenu()
    {
        var copy = new ToolStripMenuItem("Copy selection") { ShortcutKeyDisplayString = "Ctrl+C" };
        var copyAll = new ToolStripMenuItem("Copy whole log");
        var selectAll = new ToolStripMenuItem("Select all") { ShortcutKeyDisplayString = "Ctrl+A" };
        var clear = new ToolStripMenuItem("Clear log");
        copy.Click += (_, _) => vm.Log.CopySelectionCommand.Execute(log.SelectedText);
        copyAll.Click += (_, _) => vm.Log.CopyAllCommand.Execute(null);
        selectAll.Click += (_, _) => log.SelectAll();
        clear.Click += (_, _) => vm.Log.ClearCommand.Execute(null);
        logMenu.Items.AddRange(new ToolStripItem[] { copy, copyAll, selectAll, new ToolStripSeparator(), clear });
        logMenu.Opening += (_, _) =>
        {
            copy.Enabled = vm.Log.CopySelectionCommand.CanExecute(log.SelectedText);
            copyAll.Enabled = vm.Log.CopyAllCommand.CanExecute(null);
            clear.Enabled = vm.Log.ClearCommand.CanExecute(null);
        };
        log.ContextMenuStrip = logMenu;
    }

    // ---------------- layout ----------------
    void BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(12) };
        content = root;
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 7; i++) root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        // settings
        var set = NewGrid(3);
        set.ColumnStyles[1] = new ColumnStyle(SizeType.Percent, 100);
        AddLabel(set, "Folder", 0);
        folder.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        set.Controls.Add(folder, 1, 0);
        browse.Anchor = AnchorStyles.Left;
        set.Controls.Add(browse, 2, 0);
        AddLabel(set, "Username", 1);
        user.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        set.Controls.Add(user, 1, 1);
        set.SetColumnSpan(user, 2);
        AddLabel(set, "Password", 2);
        pass.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        set.Controls.Add(pass, 1, 2);
        showPw.Anchor = AnchorStyles.Left;
        set.Controls.Add(showPw, 2, 2);
        root.Controls.Add(set, 0, 0);

        // protocols + anonymous
        var opt = NewGrid(5);
        opt.ColumnStyles[4] = new ColumnStyle(SizeType.Percent, 100);
        ftpOn.Anchor = sftpOn.Anchor = ftpPort.Anchor = sftpPort.Anchor = AnchorStyles.Left;
        sftpOn.Margin = new Padding(24, 3, 3, 3);
        opt.Controls.Add(ftpOn, 0, 0);
        opt.Controls.Add(ftpPort, 1, 0);
        opt.Controls.Add(sftpOn, 2, 0);
        opt.Controls.Add(sftpPort, 3, 0);
        scpOn.Anchor = AnchorStyles.Left;
        scpOn.Margin = new Padding(24, 3, 3, 3);
        opt.Controls.Add(scpOn, 4, 0);

        // change-port buttons: one per protocol, plus one for both at once, and R to randomize to free ports
        var portsRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
        portsRow.Controls.Add(new Label { Text = "Change port:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 8, 10, 0) });
        foreach (var b in new[] { ftpPortBtn, sftpPortBtn, allPortsBtn, randPortBtn }) { b.Margin = new Padding(0, 0, 8, 0); portsRow.Controls.Add(b); }
        opt.Controls.Add(portsRow, 0, 1);
        opt.SetColumnSpan(portsRow, 5);

        userAccess.Items.AddRange(vm.Server.AccessLevels.Cast<object>().ToArray());
        anonAccess.Items.AddRange(vm.Server.AccessLevels.Cast<object>().ToArray());
        foreach (var cb in new[] { userAccess, anonAccess })
        {
            cb.FormattingEnabled = true;
            cb.Format += (_, e) => e.Value = e.ListItem is Access a
                ? a switch { Access.Full => "Full access", Access.Upload => "Can upload", _ => "Read only (download only)" }
                : e.Value;
        }

        var userPermRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0, 4, 0, 0) };
        userPermRow.Controls.Add(new Label { Text = "Logged-in user:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 7, 10, 0) });
        userAccess.Anchor = AnchorStyles.Left;
        userPermRow.Controls.Add(userAccess);
        opt.Controls.Add(userPermRow, 0, 2);
        opt.SetColumnSpan(userPermRow, 5);

        anonOn.Anchor = AnchorStyles.Left;
        opt.Controls.Add(anonOn, 0, 3);
        opt.SetColumnSpan(anonOn, 5);

        var anonPermRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(24, 2, 0, 0) };
        anonPermRow.Controls.Add(new Label { Text = "Anonymous:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 7, 10, 0) });
        anonAccess.Anchor = AnchorStyles.Left;
        anonPermRow.Controls.Add(anonAccess);
        opt.Controls.Add(anonPermRow, 0, 4);
        opt.SetColumnSpan(anonPermRow, 5);
        opt.Margin = new Padding(0, 4, 0, 0);
        root.Controls.Add(opt, 0, 1);

        // start / stop
        btn.Dock = DockStyle.Fill;
        btn.Font = UiFont.Ui(12f, FontStyle.Bold);
        btn.Margin = new Padding(0, 10, 0, 6);
        root.Controls.Add(btn, 0, 2);

        // firewall: the button opens the selected ports right now; the line beside it says whether they are open
        var fwRow = NewGrid(3);
        fwRow.ColumnStyles[2] = new ColumnStyle(SizeType.Percent, 100);
        fwBtn.Anchor = AnchorStyles.Left;
        fwBtn.Margin = new Padding(3, 3, 10, 3);
        fwIcon.Anchor = AnchorStyles.Left;
        fwIcon.Margin = new Padding(0, 0, 4, 0);
        fwText.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        fwRow.Controls.Add(fwBtn, 0, 0);
        fwRow.Controls.Add(fwIcon, 1, 0);
        fwRow.Controls.Add(fwText, 2, 0);
        fwRow.Margin = new Padding(0, 0, 0, 4);
        root.Controls.Add(fwRow, 0, 3);

        // addresses
        var addr = NewGrid(3);
        addr.ColumnStyles[1] = new ColumnStyle(SizeType.Percent, 100);
        var statusRow = Pair(statusLed, status);
        statusRow.Margin = new Padding(0);
        addr.Controls.Add(statusRow, 0, 0);
        addr.SetColumnSpan(statusRow, 2);
        var topRight = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0) };
        helpBtn.Margin = new Padding(0, 0, 8, 0);
        settingsBtn.Margin = new Padding(0);
        topRight.Controls.Add(helpBtn);
        topRight.Controls.Add(settingsBtn);
        addr.Controls.Add(topRight, 2, 0);
        AddAddrRow(addr, 1, ftpTag, ftpAddr, ftpCopy);
        AddAddrRow(addr, 2, sftpTag, sftpAddr, sftpCopy);
        AddAddrRow(addr, 3, scpTag, scpAddr, scpCopy);
        root.Controls.Add(addr, 0, 4);

        // activity
        var box = new GroupBox
        {
            Text = "Activity", Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 6, 10, 10), Margin = new Padding(0, 6, 0, 0),
        };
        var act = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 4, RowCount = 3,
        };
        for (int i = 0; i < 4; i++) act.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        for (int i = 0; i < 3; i++) act.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        act.Controls.Add(Pair(ledLoginOk, "Login OK"), 0, 0);
        act.Controls.Add(Pair(ledLoginFail, "Login failed"), 1, 0);
        act.Controls.Add(Pair(arrowRx, "Receiving"), 2, 0);
        act.Controls.Add(Pair(arrowTx, "Sending"), 3, 0);
        act.Controls.Add(Pair(ledBusy, "In progress"), 0, 1);
        act.Controls.Add(Pair(ledDone, "Completed"), 1, 1);
        act.Controls.Add(Pair(ledCancel, "Cancelled"), 2, 1);
        act.Controls.Add(Pair(ledFail, "Failed"), 3, 1);

        var xferRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, RowCount = 1,
            Margin = new Padding(3, 6, 3, 0),
        };
        xferRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        xferRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        xferIcon.Anchor = AnchorStyles.Left;
        xferIcon.Margin = new Padding(0, 0, 4, 0);
        xferText.Dock = DockStyle.Fill;
        xferText.Margin = new Padding(0);
        xferRow.Controls.Add(xferIcon, 0, 0);
        xferRow.Controls.Add(xferText, 1, 0);
        act.Controls.Add(xferRow, 0, 2);
        act.SetColumnSpan(xferRow, 4);
        box.Controls.Add(progress);   // added first => docks below the activity table
        box.Controls.Add(act);
        root.Controls.Add(box, 0, 5);

        // log toolbar: title on the left, Copy log and Clear on the right
        var bar = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 3, Margin = new Padding(0, 8, 0, 0) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        logTitle.Anchor = AnchorStyles.Left;
        copyLogBtn.Anchor = AnchorStyles.Right;
        clearBtn.Anchor = AnchorStyles.Right;
        bar.Controls.Add(logTitle, 0, 0);
        bar.Controls.Add(copyLogBtn, 1, 0);
        bar.Controls.Add(clearBtn, 2, 0);
        root.Controls.Add(bar, 0, 6);

        // log
        log.Dock = DockStyle.Fill;
        log.Margin = new Padding(0, 4, 0, 0);
        log.MinimumSize = new Size(0, 90);
        root.Controls.Add(log, 0, 7);

        ftpAddr.Enter += (_, _) => ftpAddr.SelectAll();
        sftpAddr.Enter += (_, _) => sftpAddr.SelectAll();
        scpAddr.Enter += (_, _) => scpAddr.SelectAll();
    }

    static TableLayoutPanel NewGrid(int cols)
    {
        var t = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = cols, Margin = new Padding(0),
        };
        for (int i = 0; i < cols; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        return t;
    }

    static void AddLabel(TableLayoutPanel t, string text, int row) =>
        t.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 3, 12, 3) }, 0, row);

    static void AddAddrRow(TableLayoutPanel t, int row, Label tag, TextBox box, ColorButton copy)
    {
        tag.Anchor = AnchorStyles.Left;
        tag.Margin = new Padding(3, 3, 12, 3);
        box.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        copy.Anchor = AnchorStyles.Left;
        t.Controls.Add(tag, 0, row);
        t.Controls.Add(box, 1, row);
        t.Controls.Add(copy, 2, row);
    }

    // indicator + caption side by side
    static TableLayoutPanel Pair(Control indicator, string text) =>
        Pair(indicator, new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0) });

    static TableLayoutPanel Pair(Control indicator, Control caption)
    {
        var t = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, RowCount = 1,
            Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 0, 4),
        };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        indicator.Anchor = AnchorStyles.Left;
        indicator.Margin = new Padding(0, 0, 6, 0);
        caption.Anchor = AnchorStyles.Left;
        t.Controls.Add(indicator, 0, 0);
        t.Controls.Add(caption, 1, 0);
        return t;
    }
}
