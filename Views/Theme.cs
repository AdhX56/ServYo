using System.Runtime.InteropServices;
using SimpleFtp.Services;

namespace SimpleFtp.Views;

// Colours for the pieces of a log line (see LogTokenizer). IpHues: every client address gets its own hue, so you can
// follow one device through the log at a glance.
sealed record LogColors(
    Color Time, Color[] IpHues, Color Port, Color Url, Color User, Color Path, Color Size, Color Arrow, Color Hash,
    Color CommandFore, Color CommandBack, Color BadgeFtp, Color BadgeSftp, Color BadgeScp,
    Color Good, Color Warn, Color Bad);

sealed record Palette(Color Back, Color Field, Color Text, Color Muted, Color LogBack, Color LogInk, Color LedOff, bool Dark, LogColors Log);

static class Themes
{
    public static readonly Palette Light = new(
        SystemColors.Control, Color.White, SystemColors.ControlText, Color.FromArgb(88, 104, 126),
        Color.White, Color.FromArgb(40, 44, 52), Color.FromArgb(206, 209, 214), false,
        new LogColors(
            Time: Color.FromArgb(150, 156, 168),
            IpHues: [Color.FromArgb(0, 138, 138), Color.FromArgb(36, 99, 200), Color.FromArgb(176, 52, 140),
                     Color.FromArgb(190, 98, 20), Color.FromArgb(30, 140, 70), Color.FromArgb(112, 72, 190)],
            Port: Color.FromArgb(200, 110, 0), Url: Color.FromArgb(30, 100, 200), User: Color.FromArgb(140, 60, 180),
            Path: Color.FromArgb(24, 110, 150), Size: Color.FromArgb(170, 110, 0), Arrow: Color.FromArgb(120, 130, 150),
            Hash: Color.FromArgb(130, 140, 160), CommandFore: Color.FromArgb(60, 70, 90), CommandBack: Color.FromArgb(232, 236, 242),
            BadgeFtp: Color.FromArgb(37, 115, 200), BadgeSftp: Color.FromArgb(0, 150, 150), BadgeScp: Color.FromArgb(130, 80, 200),
            Good: Color.FromArgb(34, 160, 90), Warn: Color.FromArgb(200, 120, 10), Bad: Color.FromArgb(214, 69, 65)));

    public static readonly Palette Dark = new(
        Color.FromArgb(32, 35, 42), Color.FromArgb(45, 49, 58), Color.FromArgb(225, 228, 234), Color.FromArgb(150, 160, 176),
        Color.FromArgb(24, 26, 32), Color.FromArgb(222, 225, 232), Color.FromArgb(74, 79, 92), true,
        new LogColors(
            Time: Color.FromArgb(110, 118, 134),
            IpHues: [Color.FromArgb(80, 200, 200), Color.FromArgb(110, 160, 255), Color.FromArgb(240, 120, 200),
                     Color.FromArgb(255, 170, 90), Color.FromArgb(120, 220, 140), Color.FromArgb(180, 140, 255)],
            Port: Color.FromArgb(255, 176, 70), Url: Color.FromArgb(110, 170, 255), User: Color.FromArgb(200, 140, 240),
            Path: Color.FromArgb(110, 200, 230), Size: Color.FromArgb(240, 190, 90), Arrow: Color.FromArgb(150, 160, 176),
            Hash: Color.FromArgb(120, 130, 146), CommandFore: Color.FromArgb(190, 200, 215), CommandBack: Color.FromArgb(44, 48, 58),
            BadgeFtp: Color.FromArgb(45, 110, 200), BadgeSftp: Color.FromArgb(0, 140, 140), BadgeScp: Color.FromArgb(120, 80, 190),
            Good: Color.FromArgb(80, 210, 130), Warn: Color.FromArgb(255, 190, 80), Bad: Color.FromArgb(255, 110, 100)));

    // Ubuntu 11.04/11.10 "Ambiance": warm light content under a dark aubergine title bar, with the Ubuntu orange accent.
    public static readonly Palette Ambiance = new(
        Color.FromArgb(237, 236, 234), Color.White, Color.FromArgb(58, 56, 53), Color.FromArgb(124, 118, 110),
        Color.White, Color.FromArgb(44, 42, 40), Color.FromArgb(203, 200, 195), false,
        new LogColors(
            Time: Color.FromArgb(150, 145, 138),
            IpHues: [Color.FromArgb(0, 138, 138), Color.FromArgb(36, 99, 200), Color.FromArgb(176, 52, 140),
                     Color.FromArgb(205, 86, 20), Color.FromArgb(30, 140, 70), Color.FromArgb(112, 72, 190)],
            Port: Color.FromArgb(205, 86, 20), Url: Color.FromArgb(30, 100, 200), User: Color.FromArgb(140, 60, 180),
            Path: Color.FromArgb(24, 110, 150), Size: Color.FromArgb(170, 110, 0), Arrow: Color.FromArgb(150, 130, 120),
            Hash: Color.FromArgb(150, 140, 130), CommandFore: Color.FromArgb(70, 64, 58), CommandBack: Color.FromArgb(238, 232, 226),
            BadgeFtp: Color.FromArgb(221, 72, 20), BadgeSftp: Color.FromArgb(0, 150, 150), BadgeScp: Color.FromArgb(130, 80, 200),
            Good: Color.FromArgb(55, 150, 70), Warn: Color.FromArgb(200, 120, 10), Bad: Color.FromArgb(204, 56, 40)));

    public static Palette For(ThemeMode m) => m switch { ThemeMode.Dark => Dark, ThemeMode.Light => Light, _ => Ambiance };

    // The custom window title bar: a top-to-bottom gradient plus its text colour. Ambiance is the dark aubergine bar.
    public static (Color top, Color bottom, Color text) Chrome(ThemeMode m) => m switch
    {
        ThemeMode.Dark => (Color.FromArgb(58, 61, 70), Color.FromArgb(36, 38, 45), Color.FromArgb(226, 229, 235)),
        ThemeMode.Light => (Color.FromArgb(232, 232, 236), Color.FromArgb(208, 208, 214), Color.FromArgb(50, 52, 58)),
        _ => (Color.FromArgb(75, 72, 68), Color.FromArgb(44, 42, 39), Color.FromArgb(232, 228, 221)),
    };

    public static Color Accent(AccentColor a) => a switch
    {
        AccentColor.Blue => Color.FromArgb(37, 115, 200),
        AccentColor.Teal => Color.FromArgb(0, 150, 150),
        AccentColor.Purple => Color.FromArgb(130, 80, 200),
        AccentColor.Pink => Color.FromArgb(200, 60, 140),
        _ => Color.FromArgb(221, 72, 20),   // Ubuntu orange #DD4814
    };

    // Makes check boxes and radio buttons use the accent (orange on Ubuntu) instead of the Windows-blue system accent.
    public static void StyleToggles(Control root, Palette p, Color accent)
    {
        Walk(root);
        void Walk(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is CheckBox cb)
                {
                    cb.FlatStyle = FlatStyle.Flat;
                    cb.FlatAppearance.CheckedBackColor = accent;
                    cb.FlatAppearance.BorderColor = p.Dark ? Color.FromArgb(120, 125, 136) : Color.FromArgb(160, 156, 150);
                }
                else if (c is RadioButton rb)
                {
                    rb.FlatStyle = FlatStyle.Flat;
                    rb.FlatAppearance.CheckedBackColor = accent;
                }
                Walk(c);
            }
        }
    }

    // Recolours a control tree. Coloured buttons and the log keep their own colours (the main form sets those).
    public static void Apply(Control root, Palette p)
    {
        root.BackColor = p.Back;
        root.ForeColor = p.Text;
        Walk(root);

        void Walk(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is TextBox or ComboBox or NumericUpDown)
                {
                    c.BackColor = p.Field;
                    c.ForeColor = p.Text;
                }
                Walk(c);
            }
        }
    }
}

static class DarkTitleBar
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void Set(Form f, bool dark)
    {
        try
        {
            if (!f.IsHandleCreated) return;
            int v = dark ? 1 : 0;
            if (DwmSetWindowAttribute(f.Handle, 20, ref v, sizeof(int)) != 0)   // Windows 11 / 10 20H1+
                DwmSetWindowAttribute(f.Handle, 19, ref v, sizeof(int));        // early Windows 10
        }
        catch { }
    }
}
