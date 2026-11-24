using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SimpleFtp.Views;

// A borderless form wearing a Ubuntu "Ambiance" title bar: the window buttons sit on the LEFT (close, minimise,
// maximise) and the whole frame is drawn by us. Derived forms build their content, then call InitChrome() last so the
// title bar docks to the very top. Dragging, double-click-to-maximise and edge resizing are all handled here.
class ChromeForm : Form
{
    protected const int TitleH = 32;
    const int Grip = 6;            // how far from an edge counts as "grab to resize"
    const int Frame = 3;           // thin visible border / resize gutter on the sides and bottom

    readonly bool allowResize;
    protected TitleBar? Chrome;

    protected ChromeForm(bool resizable)
    {
        allowResize = resizable;
        FormBorderStyle = FormBorderStyle.None;
        Padding = new Padding(Frame, 0, Frame, Frame);   // gutter so the edges can be grabbed to resize
        BackColor = Color.FromArgb(42, 40, 38);          // the frame colour (peeks through as a 3px border)
        DoubleBuffered = true;
    }

    // Call this AFTER the content controls have been added, so the bar lands at the top and content fills the rest.
    protected void InitChrome(bool showMinMax)
    {
        Chrome = new TitleBar(this, showMinMax) { Dock = DockStyle.Top, Height = TitleH };
        Controls.Add(Chrome);
    }

    public void SetChrome(Color top, Color bottom, Color text, Color accent, Color frame)
    {
        BackColor = frame;
        Chrome?.SetColors(top, bottom, text, accent);
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Chrome?.Invalidate(); }

    // A fixed-size dialog overrides this to report the size its content needs. ChromeForm applies it AFTER Windows has
    // finished DPI-scaling the controls (on load, and again whenever the window is dragged to a monitor with a
    // different scale), so the window always fits its content exactly. Sizing in the constructor instead measures the
    // content at 96 DPI, before scaling, which on a high-DPI screen leaves the window the wrong size ("zoomed in").
    protected virtual Size? MeasureContent() => null;

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        ApplyMeasuredSize();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        ApplyMeasuredSize();
    }

    void ApplyMeasuredSize()
    {
        if (MeasureContent() is not { } want) return;
        // never grow past the screen it is on, so the title bar and buttons stay reachable (the body scrolls instead).
        var wa = Screen.FromHandle(Handle).WorkingArea;
        ClientSize = new Size(Math.Min(want.Width, wa.Width), Math.Min(want.Height, wa.Height));
        // and keep the whole window on-screen: CenterParent can otherwise push a tall dialog's bottom (its OK / Cancel
        // row) under the taskbar or off the screen entirely.
        var b = Bounds;
        int x = Math.Min(Math.Max(b.X, wa.Left), wa.Right - b.Width);
        int y = Math.Min(Math.Max(b.Y, wa.Top), wa.Bottom - b.Height);
        if (x != b.X || y != b.Y) Location = new Point(x, y);
    }

    // ----- window commands the title bar calls -----
    public void DoMinimize() => WindowState = FormWindowState.Minimized;
    public bool CanMaximize => allowResize;
    public void ToggleMaximize()
    {
        if (!allowResize) return;
        WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
    }

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    // Native-move: lets Windows do the drag (and Aero snap) when the title bar is pressed.
    public void BeginDrag()
    {
        if (WindowState == FormWindowState.Maximized) return;
        ReleaseCapture();
        SendMessage(Handle, 0xA1 /*WM_NCLBUTTONDOWN*/, (IntPtr)0x2 /*HTCAPTION*/, IntPtr.Zero);
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_NCHITTEST = 0x0084, WM_GETMINMAXINFO = 0x0024;
        if (m.Msg == WM_NCHITTEST && allowResize && WindowState == FormWindowState.Normal)
        {
            int lp = (int)m.LParam;
            var p = PointToClient(new Point(unchecked((short)(lp & 0xFFFF)), unchecked((short)((lp >> 16) & 0xFFFF))));
            bool l = p.X <= Grip, r = p.X >= ClientSize.Width - Grip, t = p.Y <= Grip, b = p.Y >= ClientSize.Height - Grip;
            int code =
                t && l ? 13 : t && r ? 14 : b && l ? 16 : b && r ? 17 :   // HTTOPLEFT / TOPRIGHT / BOTTOMLEFT / BOTTOMRIGHT
                l ? 10 : r ? 11 : t ? 12 : b ? 15 : 0;                    // HTLEFT / RIGHT / TOP / BOTTOM
            if (code != 0) { m.Result = (IntPtr)code; return; }
        }
        else if (m.Msg == WM_GETMINMAXINFO && allowResize)
        {
            var mmi = Marshal.PtrToStructure<MINMAXINFO>(m.LParam);
            var scr = Screen.FromHandle(Handle);
            mmi.ptMaxPosition = new Point(scr.WorkingArea.Left - scr.Bounds.Left, scr.WorkingArea.Top - scr.Bounds.Top);
            mmi.ptMaxSize = new Point(scr.WorkingArea.Width, scr.WorkingArea.Height);
            mmi.ptMinTrackSize = new Point(Math.Max(MinimumSize.Width, 200), Math.Max(MinimumSize.Height, 160));
            Marshal.StructureToPtr(mmi, m.LParam, false);
        }
        base.WndProc(ref m);
    }

#pragma warning disable CS0649   // filled by the OS via PtrToStructure
    struct MINMAXINFO { public Point r, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize; }
#pragma warning restore CS0649
}

// The dark Ambiance title bar: gradient background, centred title text, and three round window buttons on the left.
sealed class TitleBar : Control
{
    readonly ChromeForm form;
    readonly WindowButton close, min, max;
    readonly bool showMinMax;
    Color top = Color.FromArgb(75, 72, 68), bottom = Color.FromArgb(44, 42, 39), ink = Color.FromArgb(232, 228, 221);

    public TitleBar(ChromeForm form, bool showMinMax)
    {
        this.form = form;
        this.showMinMax = showMinMax;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 32;

        close = new WindowButton(WinBtn.Close) { Left = 8 };
        min = new WindowButton(WinBtn.Minimize);
        max = new WindowButton(WinBtn.Maximize);
        close.Click += (_, _) => form.Close();
        min.Click += (_, _) => form.DoMinimize();
        max.Click += (_, _) => form.ToggleMaximize();
        Controls.Add(close);
        if (showMinMax)
        {
            Controls.Add(min);
            Controls.Add(max);
        }
        foreach (Control c in Controls)
        {
            c.MouseDoubleClick += (_, _) => { };   // swallow so a fast double click on a button doesn't maximise
        }

        MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) form.BeginDrag(); };
        MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) form.ToggleMaximize(); };
    }

    public void SetColors(Color topColor, Color bottomColor, Color text, Color accent)
    {
        top = topColor; bottom = bottomColor; ink = text;
        foreach (Control c in Controls) if (c is WindowButton b) { b.Ink = text; b.Accent = accent; b.Invalidate(); }
        Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (close is null) return;   // Height is set in the ctor before the buttons exist
        int d = 18, y = (Height - d) / 2, gap = 8, pad = 10;
        int x = Width - pad - d;                 // right-aligned: close is rightmost
        close.SetBounds(x, y, d, d);
        if (showMinMax)
        {
            x -= d + gap; max.SetBounds(x, y, d, d);
            x -= d + gap; min.SetBounds(x, y, d, d);   // left-to-right: minimise, maximise, close
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var br = new LinearGradientBrush(ClientRectangle, top, bottom, LinearGradientMode.Vertical))
            g.FillRectangle(br, ClientRectangle);
        using (var hi = new Pen(Color.FromArgb(40, 255, 255, 255)))
            g.DrawLine(hi, 0, 0, Width, 0);   // subtle top highlight line, like Ambiance

        var title = form.Text ?? "";
        if (title.Length > 0)
        {
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using var f = UiFont.Ui(9.5f, FontStyle.Bold);
            var sz = g.MeasureString(title, f);
            float tx = (Width - sz.Width) / 2f;
            float rightLimit = (showMinMax ? min.Left : close.Left) - 10;   // keep clear of the right-hand buttons
            if (tx + sz.Width > rightLimit) tx = rightLimit - sz.Width;
            if (tx < 12) tx = 12;
            using var tb = new SolidBrush(ink);
            g.DrawString(title, f, tb, tx, (Height - sz.Height) / 2f);
        }
    }
}

enum WinBtn { Close, Minimize, Maximize }

// One round Ambiance window button. Monochrome glyph on a soft disc; brightens on hover, and Close glows warm.
sealed class WindowButton : Control
{
    readonly WinBtn kind;
    bool hover, down;
    public Color Ink = Color.FromArgb(232, 228, 221);
    public Color Accent = Color.FromArgb(221, 72, 20);

    public WindowButton(WinBtn kind)
    {
        this.kind = kind;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(18, 18);
        TabStop = false;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);

        Color disc = kind == WinBtn.Close && (hover || down)
            ? Color.FromArgb(220, 90, 60)                                   // close lights up warm
            : hover || down ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(32, 255, 255, 255);
        using (var b = new SolidBrush(disc)) g.FillEllipse(b, r);
        using (var p = new Pen(Color.FromArgb(70, 0, 0, 0))) g.DrawEllipse(p, r);

        var glyph = kind == WinBtn.Close && (hover || down) ? Color.White : Ink;
        using var pen = new Pen(glyph, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float cx = Width / 2f, cy = Height / 2f, s = 3.1f;
        switch (kind)
        {
            case WinBtn.Close:
                g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
                g.DrawLine(pen, cx + s, cy - s, cx - s, cy + s);
                break;
            case WinBtn.Minimize:
                g.DrawLine(pen, cx - s, cy + s - 0.5f, cx + s, cy + s - 0.5f);
                break;
            case WinBtn.Maximize:
                g.DrawRectangle(pen, cx - s, cy - s, s * 2, s * 2);
                break;
        }
    }
}
