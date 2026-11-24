using SimpleFtp.ViewModels;

namespace SimpleFtp.Views;

// Settings window. Pure view: every control is bound to SettingsViewModel, which edits its own copy of the settings.
sealed class SettingsForm : ChromeForm
{
    readonly ComboBox theme = NewCombo(), accent = NewCombo(), ledSpeed = NewCombo(), firewall = NewCombo();
    readonly NumericUpDown resultSecs = NewNum(2, 30, 1), logFont = NewNum(8, 18, 1), logLines = NewNum(100, 5000, 100);
    readonly CheckBox onTop = new() { Text = "Keep window on top", AutoSize = true };
    readonly CheckBox stamps = new() { Text = "Show time in log lines", AutoSize = true };
    readonly CheckBox follow = new() { Text = "Auto-scroll log to newest line", AutoSize = true };
    readonly CheckBox fwRemove = new() { Text = "Remove firewall rules when the server stops", AutoSize = true };
    readonly CheckBox autostart = new() { Text = "Start the server automatically when ServYo opens", AutoSize = true };
    readonly CheckBox remember = new() { Text = "Remember folder, username, ports and options", AutoSize = true };
    readonly TableLayoutPanel grid;
    readonly TableLayoutPanel bar;
    // About: the creator name and e-mail are hidden until the user asks for them, and even then only after a 20s wait.
    const string ContactDetails = "Adham Allam\nadhamallam56@gmail.com";
    readonly ColorButton showEmailBtn = new(Color.FromArgb(88, 104, 126)) { Text = "Show contact details", MinimumSize = new Size(175, 30) };
    readonly Label emailLabel = new() { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(10, 6, 3, 0), Visible = false };
    System.Windows.Forms.Timer? emailTimer;
    int emailCountdown;

    public SettingsForm(SettingsViewModel vm) : base(resizable: false)
    {
        Text = "Settings";
        AppIcon.Apply(this);
        Font = UiFont.Ui(10f);
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        // Note: no AutoSize. A borderless AutoSize form with the custom title bar collapses its width to a
        // sliver, so the dialog is sized explicitly from its content at the end of the constructor.

        theme.Items.AddRange(vm.Themes.Cast<object>().ToArray());
        accent.Items.AddRange(vm.Accents.Cast<object>().ToArray());
        ledSpeed.Items.AddRange(vm.LedSpeeds.Cast<object>().ToArray());
        firewall.Items.AddRange(vm.FirewallModes.Cast<object>().ToArray());

        grid = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Padding = new Padding(14, 10, 14, 4), Dock = DockStyle.Top };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        Header(grid, "Appearance");
        Row(grid, "Theme", theme);
        Row(grid, "Accent colour", accent);
        Wide(grid, onTop);
        Header(grid, "Activity LEDs");
        Row(grid, "Blink / hold speed", ledSpeed);
        Row(grid, "Keep results lit (seconds)", resultSecs);
        Header(grid, "Log");
        Row(grid, "Font size", logFont);
        Row(grid, "Lines to keep", logLines);
        Wide(grid, stamps);
        Wide(grid, follow);
        Header(grid, "Windows Firewall");
        Row(grid, "Open server ports", firewall);
        Wide(grid, fwRemove);
        Header(grid, "General");
        Wide(grid, autostart);
        Wide(grid, remember);
        Header(grid, "About");
        Wide(grid, new Label
        {
            Text = "ServYo  -  version 1.0.0\n" +
                   "FTP / SFTP / SCP server for Windows.",
            AutoSize = true, Margin = new Padding(3, 0, 3, 4),
        });
        // creator name and e-mail stay hidden until the button is pressed, then appear only after a 20-second wait.
        var emailRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(3, 0, 3, 2) };
        emailRow.Controls.Add(showEmailBtn);
        emailRow.Controls.Add(emailLabel);
        Wide(grid, emailRow);
        showEmailBtn.Click += (_, _) => RevealEmailAfterWait();
        Wide(grid, new Label
        {
            Text = "Copyright (c) 2026. All rights reserved.",
            AutoSize = true, Margin = new Padding(3, 8, 3, 6),
        });

        var reset = new ColorButton(Color.FromArgb(88, 104, 126)) { Text = "Reset to defaults" };
        var ok = new ColorButton(Color.FromArgb(37, 115, 200)) { Text = "OK", Icon = IconKind.Check, MinimumSize = new Size(96, 32) };
        var cancel = new ColorButton(Color.FromArgb(88, 104, 126)) { Text = "Cancel", Icon = IconKind.Cross, MinimumSize = new Size(96, 32), DialogResult = DialogResult.Cancel };
        bar = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 4, Dock = DockStyle.Bottom, Padding = new Padding(14, 8, 14, 12) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.Controls.Add(reset, 0, 0);
        bar.Controls.Add(ok, 2, 0);
        bar.Controls.Add(cancel, 3, 0);

        // The settings grid lives in a scrolling body so that on a small or high-DPI screen the window can be capped to
        // the screen height while the title bar (top) and the button row (bottom) always stay visible and reachable.
        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        body.Controls.Add(grid);

        Controls.Add(body);    // dock order: Fill added first (lowest z) so it takes the space left by the docked bars
        Controls.Add(bar);     // bottom
        AcceptButton = ok;
        CancelButton = cancel;

        // bindings: control property <-> view-model property
        Bindings.TwoWay(theme, nameof(ComboBox.SelectedItem), vm, nameof(vm.Theme));
        Bindings.TwoWay(accent, nameof(ComboBox.SelectedItem), vm, nameof(vm.Accent));
        Bindings.TwoWay(ledSpeed, nameof(ComboBox.SelectedItem), vm, nameof(vm.LedSpeed));
        Bindings.TwoWay(firewall, nameof(ComboBox.SelectedItem), vm, nameof(vm.Firewall));
        Bindings.TwoWay(resultSecs, nameof(NumericUpDown.Value), vm, nameof(vm.ResultSeconds));
        Bindings.TwoWay(logFont, nameof(NumericUpDown.Value), vm, nameof(vm.LogFontSize));
        Bindings.TwoWay(logLines, nameof(NumericUpDown.Value), vm, nameof(vm.LogMaxLines));
        Bindings.TwoWay(onTop, nameof(CheckBox.Checked), vm, nameof(vm.AlwaysOnTop));
        Bindings.TwoWay(stamps, nameof(CheckBox.Checked), vm, nameof(vm.LogTimestamps));
        Bindings.TwoWay(follow, nameof(CheckBox.Checked), vm, nameof(vm.LogAutoScroll));
        Bindings.TwoWay(fwRemove, nameof(CheckBox.Checked), vm, nameof(vm.FirewallRemoveOnStop));
        Bindings.TwoWay(autostart, nameof(CheckBox.Checked), vm, nameof(vm.AutoStartServer));
        Bindings.TwoWay(remember, nameof(CheckBox.Checked), vm, nameof(vm.RememberServer));

        // commands
        Bindings.Command(reset, vm.ResetCommand);
        Bindings.Command(ok, vm.OkCommand);
        vm.CloseRequested += accepted => DialogResult = accepted ? DialogResult.OK : DialogResult.Cancel;

        var pal = Themes.For(vm.Theme);
        Themes.Apply(this, pal);
        grid.BackColor = bar.BackColor = body.BackColor = pal.Back;   // form BackColor is the frame; the body uses the palette
        Themes.StyleToggles(grid, pal, Themes.Accent(vm.Accent));
        InitChrome(showMinMax: false);               // a dialog: just the close button, added last so it docks on top
        var (ct, cb, ctext) = Themes.Chrome(vm.Theme);
        SetChrome(ct, cb, ctext, Themes.Accent(vm.Accent), cb);
    }

    // Size the dialog from its content (title bar + settings grid + button row) plus the frame padding. Run by
    // ChromeForm after DPI scaling, so the measurement is in real screen pixels; a little slack is left on the right
    // for the scroll bar that appears when the window has to be capped to a short screen.
    protected override Size? MeasureContent()
    {
        int w = Math.Max(grid.PreferredSize.Width, bar.PreferredSize.Width) + SystemInformation.VerticalScrollBarWidth;
        int h = (Chrome?.Height ?? 0) + grid.PreferredSize.Height + bar.PreferredSize.Height;
        return new Size(w + Padding.Horizontal, h + Padding.Vertical);
    }

    // Show the contact e-mail only after a deliberate 20-second wait, counted down on the button itself.
    void RevealEmailAfterWait()
    {
        if (emailLabel.Visible || emailTimer != null) return;   // already shown or already counting down
        emailCountdown = 20;
        showEmailBtn.Enabled = false;
        showEmailBtn.Text = $"Showing in {emailCountdown}s...";
        emailTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        emailTimer.Tick += (_, _) =>
        {
            emailCountdown--;
            if (emailCountdown > 0) { showEmailBtn.Text = $"Showing in {emailCountdown}s..."; return; }
            emailTimer?.Stop();
            emailTimer?.Dispose();
            emailTimer = null;
            emailLabel.Text = ContactDetails;
            emailLabel.Visible = true;
            showEmailBtn.Visible = false;
        };
        emailTimer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { emailTimer?.Stop(); emailTimer?.Dispose(); emailTimer = null; }
        base.Dispose(disposing);
    }

    static ComboBox NewCombo() => new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };

    static NumericUpDown NewNum(int min, int max, int step) =>
        new() { Minimum = min, Maximum = max, Increment = step, Width = 80 };

    static void Header(TableLayoutPanel t, string text)
    {
        var l = new Label { Text = text, AutoSize = true, Font = UiFont.Ui(10f, FontStyle.Bold), Margin = new Padding(3, 12, 3, 4) };
        t.Controls.Add(l);
        t.SetColumnSpan(l, 2);
    }

    static void Row(TableLayoutPanel t, string label, Control c)
    {
        t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 5, 18, 5) });
        c.Anchor = AnchorStyles.Left;
        t.Controls.Add(c);
    }

    static void Wide(TableLayoutPanel t, Control c)
    {
        c.Margin = new Padding(3, 4, 3, 4);
        t.Controls.Add(c);
        t.SetColumnSpan(c, 2);
    }
}
