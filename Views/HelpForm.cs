using SimpleFtp.Services;

namespace SimpleFtp.Views;

// One Help window that gathers every explanation, so the main window and Settings can stay clean with no description
// text next to the controls. Built like SettingsForm: a scrolling body, a Close button and the Ubuntu chrome.
sealed class HelpForm : ChromeForm
{
    readonly TableLayoutPanel grid;
    readonly TableLayoutPanel bar;

    public HelpForm(ThemeMode theme, AccentColor accentColor) : base(resizable: false)
    {
        Text = "ServYo Help";
        AppIcon.Apply(this);
        Font = UiFont.Ui(10f);
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        grid = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new Padding(16, 10, 16, 6), Dock = DockStyle.Top };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        Section("Protocols",
            "Tick FTP, SFTP and/or SCP, then press Start. Each protocol you turn on shows an address you can copy into your client.");
        Section("Ports",
            "Use the Change port buttons to set the FTP or SFTP port. The R button picks random high ports that are free right now, so they never clash with another program.");
        Section("Accounts",
            "Set a username and password for a private login; the password is never saved. The Logged-in user box sets what that account may do.");
        Section("Permissions",
            "Each login has a permission level. Full access allows everything. Can upload allows download, upload and new folders, but not delete or rename. Read only allows download and listing only. This is enforced on FTP, SFTP and SCP.");
        Section("Anonymous",
            "Allow anonymous login lets anyone connect as user “anonymous” with any password. The Anonymous box sets its permission level the same way, and starts at Read only.");
        Section("Windows Firewall",
            "Off does nothing, Manual asks first, Auto adds the rules when you press Start. Windows shows an administrator prompt when rules are added. The main window also has an Allow in Firewall button.");
        Section("Start automatically",
            "In Settings you can have the server start as soon as ServYo opens.");
        Section("Resume",
            "Interrupted transfers resume automatically on FTP and SFTP.");

        var close = new ColorButton(Color.FromArgb(37, 115, 200)) { Text = "Close", Icon = IconKind.Check, MinimumSize = new Size(96, 32), DialogResult = DialogResult.OK };
        bar = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Dock = DockStyle.Bottom, Padding = new Padding(16, 8, 16, 12) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.Controls.Add(close, 1, 0);

        // the help text lives in a scrolling body so the window can be capped to a short / high-DPI screen.
        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        body.Controls.Add(grid);
        Controls.Add(body);
        Controls.Add(bar);
        AcceptButton = close;
        CancelButton = close;

        var pal = Themes.For(theme);
        Themes.Apply(this, pal);
        grid.BackColor = bar.BackColor = body.BackColor = pal.Back;
        InitChrome(showMinMax: false);
        var (ct, cb, ctext) = Themes.Chrome(theme);
        SetChrome(ct, cb, ctext, Themes.Accent(accentColor), cb);

        void Section(string title, string text)
        {
            grid.Controls.Add(new Label { Text = title, AutoSize = true, Font = UiFont.Ui(10f, FontStyle.Bold), Margin = new Padding(3, 10, 3, 2) });
            grid.Controls.Add(new Label { Text = text, AutoSize = true, MaximumSize = new Size(470, 0), Margin = new Padding(3, 0, 3, 4) });
        }
    }

    // Sized by ChromeForm after DPI scaling (see ChromeForm.MeasureContent) so it is correct on any-DPI monitor.
    protected override Size? MeasureContent()
    {
        int w = Math.Max(grid.PreferredSize.Width, bar.PreferredSize.Width) + SystemInformation.VerticalScrollBarWidth;
        int h = (Chrome?.Height ?? 0) + grid.PreferredSize.Height + bar.PreferredSize.Height;
        return new Size(w + Padding.Horizontal, h + Padding.Vertical);
    }
}
