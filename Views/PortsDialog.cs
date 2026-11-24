using SimpleFtp.Services;

namespace SimpleFtp.Views;

enum PortScope { Ftp, Sftp, All }

// Small Ubuntu-chromed dialog for changing the FTP and/or SFTP port. Opened from the per-protocol and "All ports"
// buttons on the main window. FtpPort / SftpPort hold the chosen value (null for a field the dialog did not show).
sealed class PortsDialog : ChromeForm
{
    readonly NumericUpDown? ftp, sftp;
    readonly TableLayoutPanel grid;
    readonly TableLayoutPanel bar;

    public int? FtpPort => ftp != null ? (int)ftp.Value : null;
    public int? SftpPort => sftp != null ? (int)sftp.Value : null;

    public PortsDialog(PortScope scope, string ftpCur, string sftpCur, ThemeMode theme, AccentColor accentColor) : base(resizable: false)
    {
        Text = scope == PortScope.Ftp ? "FTP port" : scope == PortScope.Sftp ? "SFTP port" : "Change ports";
        AppIcon.Apply(this);
        Font = UiFont.Ui(10f);
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;

        grid = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Padding = new Padding(18, 16, 18, 6), Dock = DockStyle.Top };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        if (scope != PortScope.Sftp) ftp = AddRow(grid, "FTP port", ftpCur, 2121);
        if (scope != PortScope.Ftp) sftp = AddRow(grid, "SFTP / SCP port", sftpCur, 2222);

        int otherFtp = int.TryParse(ftpCur, out var fc) ? fc : 0;
        int otherSftp = int.TryParse(sftpCur, out var sc) ? sc : 0;

        // "R" = randomize: fills the shown field(s) with free, far ports that are not currently in use.
        var rnd = new ColorButton(Color.FromArgb(37, 115, 200)) { Text = "R", Font = UiFont.Ui(10f, FontStyle.Bold), MinimumSize = new Size(44, 32) };
        rnd.Click += (_, _) =>
        {
            if (ftp != null && sftp != null) { var (f, s) = FreePort.RandomPair(); ftp.Value = f; sftp.Value = s; }
            else if (ftp != null) ftp.Value = FreePort.Random(otherSftp);
            else if (sftp != null) sftp.Value = FreePort.Random(otherFtp);
        };

        var ok = new ColorButton(Themes.Accent(accentColor)) { Text = "OK", Icon = IconKind.Check, MinimumSize = new Size(96, 32) };
        var cancel = new ColorButton(Color.FromArgb(88, 104, 126)) { Text = "Cancel", Icon = IconKind.Cross, MinimumSize = new Size(96, 32), DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) =>
        {
            if (ftp != null && sftp != null && (int)ftp.Value == (int)sftp.Value)
            {
                MessageBox.Show(this, "The FTP and SFTP ports must be different.", "Ports", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
        };

        bar = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 4, Dock = DockStyle.Bottom, Padding = new Padding(18, 8, 18, 14) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.Controls.Add(rnd, 0, 0);
        bar.Controls.Add(ok, 2, 0);
        bar.Controls.Add(cancel, 3, 0);

        Controls.Add(bar);     // added last = laid out first, so the grid sits above the buttons
        Controls.Add(grid);
        AcceptButton = ok;
        CancelButton = cancel;

        var pal = Themes.For(theme);
        Themes.Apply(this, pal);
        grid.BackColor = bar.BackColor = pal.Back;
        InitChrome(showMinMax: false);
        var (ct, cb, ctext) = Themes.Chrome(theme);
        SetChrome(ct, cb, ctext, Themes.Accent(accentColor), cb);
    }

    // Sized by ChromeForm after DPI scaling (see ChromeForm.MeasureContent) so it is correct on any-DPI monitor.
    protected override Size? MeasureContent()
    {
        int w = Math.Max(grid.PreferredSize.Width, bar.PreferredSize.Width);
        int h = (Chrome?.Height ?? 0) + grid.PreferredSize.Height + bar.PreferredSize.Height;
        return new Size(w + Padding.Horizontal, h + Padding.Vertical);
    }

    static NumericUpDown AddRow(TableLayoutPanel t, string label, string current, int fallback)
    {
        t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 18, 8) });
        var n = new NumericUpDown { Minimum = 1, Maximum = 65535, Width = 100, Anchor = AnchorStyles.Left, Font = UiFont.Ui(10f) };
        n.Value = int.TryParse(current, out var v) && v >= 1 && v <= 65535 ? v : fallback;
        t.Controls.Add(n);
        return n;
    }
}
