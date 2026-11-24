using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace SimpleFtp.Views;

static class Tint
{
    public static Color Lighten(Color c, float f) => Color.FromArgb(c.A,
        (int)(c.R + (255 - c.R) * f), (int)(c.G + (255 - c.G) * f), (int)(c.B + (255 - c.B) * f));
    public static Color Darken(Color c, float f) => Color.FromArgb(c.A,
        (int)(c.R * (1 - f)), (int)(c.G * (1 - f)), (int)(c.B * (1 - f)));
}

enum IconKind { None, Play, Stop, Folder, Copy, Check, Cross, Gear, Trash, Shield, Dash, Dots, ArrowUp, ArrowDown }

// Vector icons drawn on a 16 x 16 design grid. Everything stays at least 1 unit inside the edge, so nothing is ever
// clipped, and unlike font glyphs (check marks, arrows, bullets) they look the same on every Windows font setup.
static class Icons
{
    public static void Draw(Graphics g, IconKind kind, RectangleF bounds, Color color)
    {
        if (kind == IconKind.None || bounds.Width < 4 || bounds.Height < 4) return;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float size = Math.Min(bounds.Width, bounds.Height);
        g.TranslateTransform(bounds.X + (bounds.Width - size) / 2f, bounds.Y + (bounds.Height - size) / 2f);
        g.ScaleTransform(size / 16f, size / 16f);
        using var pen = new Pen(color, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var brush = new SolidBrush(color);
        switch (kind)
        {
            case IconKind.Play:
                g.FillPolygon(brush, new PointF[] { new(4.5f, 2.5f), new(13f, 8f), new(4.5f, 13.5f) });
                break;
            case IconKind.Stop:
                g.FillRectangle(brush, 3.5f, 3.5f, 9f, 9f);
                break;
            case IconKind.Folder:
                g.FillPolygon(brush, new PointF[] { new(1.5f, 3.5f), new(6.2f, 3.5f), new(8f, 5.5f), new(14.5f, 5.5f), new(14.5f, 13f), new(1.5f, 13f) });
                break;
            case IconKind.Copy:
                g.DrawRectangle(pen, 6f, 2f, 7.5f, 8.5f);
                g.DrawRectangle(pen, 2.5f, 5.5f, 7.5f, 8.5f);
                break;
            case IconKind.Check:
                g.DrawLines(pen, new PointF[] { new(3f, 8.5f), new(6.5f, 12f), new(13f, 4.5f) });
                break;
            case IconKind.Cross:
                g.DrawLine(pen, 4f, 4f, 12f, 12f);
                g.DrawLine(pen, 12f, 4f, 4f, 12f);
                break;
            case IconKind.Gear:
                g.DrawEllipse(pen, 4.8f, 4.8f, 6.4f, 6.4f);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    float cx = 8f + (float)Math.Cos(a) * 4.6f, cy = 8f + (float)Math.Sin(a) * 4.6f;
                    float ex = 8f + (float)Math.Cos(a) * 6.4f, ey = 8f + (float)Math.Sin(a) * 6.4f;
                    g.DrawLine(pen, cx, cy, ex, ey);
                }
                break;
            case IconKind.Trash:
                g.DrawLine(pen, 3f, 4.5f, 13f, 4.5f);
                g.DrawLines(pen, new PointF[] { new(6.2f, 4.5f), new(6.2f, 2.5f), new(9.8f, 2.5f), new(9.8f, 4.5f) });
                g.DrawLines(pen, new PointF[] { new(4.5f, 6.5f), new(5.2f, 13.5f), new(10.8f, 13.5f), new(11.5f, 6.5f) });
                break;
            case IconKind.Shield:
                g.DrawPolygon(pen, new PointF[] { new(8f, 1.8f), new(13.2f, 3.8f), new(13.2f, 8f), new(8f, 14.2f), new(2.8f, 8f), new(2.8f, 3.8f) });
                g.DrawLines(pen, new PointF[] { new(5.4f, 8f), new(7.3f, 9.9f), new(10.8f, 5.9f) });
                break;
            case IconKind.Dash:
                g.DrawLine(pen, 3.5f, 8f, 12.5f, 8f);
                break;
            case IconKind.Dots:
                foreach (var x in new[] { 3.6f, 8f, 12.4f }) g.FillEllipse(brush, x - 1.5f, 6.5f, 3f, 3f);
                break;
            case IconKind.ArrowUp:
                g.DrawLine(pen, 8f, 13f, 8f, 3.5f);
                g.DrawLines(pen, new PointF[] { new(4f, 7.2f), new(8f, 3.2f), new(12f, 7.2f) });
                break;
            case IconKind.ArrowDown:
                g.DrawLine(pen, 8f, 3f, 8f, 12.5f);
                g.DrawLines(pen, new PointF[] { new(4f, 8.8f), new(8f, 12.8f), new(12f, 8.8f) });
                break;
        }
        g.Restore(state);
    }

    public static Bitmap Render(IconKind kind, int px, Color color)
    {
        var bmp = new Bitmap(px, px);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        Draw(g, kind, new RectangleF(0, 0, px, px), color);
        return bmp;
    }
}

// A small standalone icon (used for the firewall and transfer status lines).
sealed class IconBox : Control
{
    public IconBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(22, 22);
        TabStop = false;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public IconKind Icon { get; set { if (field == value) return; field = value; Invalidate(); } }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color IconColor { get; set { field = value; Invalidate(); } } = Color.Gray;

    protected override void OnPaint(PaintEventArgs e) =>
        Icons.Draw(e.Graphics, Icon, new RectangleF(2, 2, Width - 4, Height - 4), IconColor);
}

// Round status light. Lit = coloured with a glow, unlit = soft grey.
sealed class Led : Control
{
    public Led()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(22, 22);
        TabStop = false;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color LitColor { get; set { field = value; Invalidate(); } } = Color.Gray;
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool Lit { get; set { if (field == value) return; field = value; Invalidate(); } }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color OffColor { get; set { field = value; Invalidate(); } } = Color.FromArgb(206, 209, 214);
    // When true the lit colour is shown lighter (used to make the "in progress" LED pulse).
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool Pulse { get; set { if (field == value) return; field = value; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var color = Pulse ? Tint.Lighten(LitColor, 0.45f) : LitColor;
        var full = new Rectangle(1, 1, Width - 3, Height - 3);
        if (Lit)
        {
            using var glow = new SolidBrush(Color.FromArgb(70, color));
            g.FillEllipse(glow, full);
        }
        var inner = Rectangle.Inflate(full, -4, -4);
        var fill = Lit ? color : OffColor;
        using (var b = new SolidBrush(fill)) g.FillEllipse(b, inner);
        using (var p = new Pen(Tint.Darken(fill, 0.25f), 1.4f)) g.DrawEllipse(p, inner);
        if (Lit)
        {
            using var hl = new SolidBrush(Color.FromArgb(130, Color.White));
            g.FillEllipse(hl, inner.X + inner.Width / 5, inner.Y + inner.Height / 7, inner.Width / 3, inner.Height / 4);
        }
    }
}

// Big arrow that lights up while data moves in that direction.
sealed class ArrowLed : Control
{
    readonly bool down;

    public ArrowLed(bool down, Color litColor)
    {
        this.down = down; LitColor = litColor;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(26, 30);
        TabStop = false;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool Lit { get; set { if (field == value) return; field = value; Invalidate(); } }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color LitColor { get; set { field = value; Invalidate(); } }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color OffColor { get; set { field = value; Invalidate(); } } = Color.FromArgb(206, 209, 214);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float pad = 2.5f, w = Width - 1 - pad, h = Height - 1 - pad, cx = (w + pad) / 2, sw = (w - pad) * 0.2f;
        var pts = new PointF[]
        {
            new(cx, pad), new(w, h * 0.52f), new(cx + sw, h * 0.52f), new(cx + sw, h),
            new(cx - sw, h), new(cx - sw, h * 0.52f), new(pad, h * 0.52f),
        };
        if (down) for (int i = 0; i < pts.Length; i++) pts[i].Y = h + pad - pts[i].Y;
        var fill = Lit ? LitColor : OffColor;
        using var b = new SolidBrush(fill);
        g.FillPolygon(b, pts);
        using var p = new Pen(Tint.Darken(fill, 0.25f), 1.2f) { LineJoin = LineJoin.Round };
        g.DrawPolygon(p, pts);
    }
}

// Ubuntu "Ambiance" style progress bar: a rounded trough with an orange gradient fill, a glossy top highlight and
// animated diagonal candy-stripes. Determinate when Value is set; Indeterminate fills the whole bar and just animates.
sealed class ProgressBarAmbiance : Control
{
    readonly System.Windows.Forms.Timer anim;
    float phase;
    Color accent = Color.FromArgb(221, 72, 20), track = Color.FromArgb(206, 203, 198);
    bool active, indet;
    double val;

    public ProgressBarAmbiance()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Height = 18;
        TabStop = false;
        anim = new System.Windows.Forms.Timer { Interval = 33 };
        anim.Tick += (_, _) => { phase -= 0.9f; Invalidate(); };
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color Accent { get => accent; set { accent = value; Invalidate(); } }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color Track { get => track; set { track = value; Invalidate(); } }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool Active { get => active; set { if (active == value) return; active = value; if (active) anim.Start(); else anim.Stop(); Invalidate(); } }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool Indeterminate { get => indet; set { if (indet == value) return; indet = value; Invalidate(); } }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public double Value { get => val; set { val = Math.Clamp(value, 0, 1); Invalidate(); } }

    static GraphicsPath Round(RectangleF r, float rad)
    {
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        var p = new GraphicsPath();
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var full = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (full.Width <= 2 || full.Height <= 2) return;
        float rad = full.Height / 2f;

        using (var trackPath = Round(full, rad))
        {
            using (var tb = new LinearGradientBrush(full, Tint.Darken(track, 0.10f), track, 90f)) g.FillPath(tb, trackPath);
            using (var tp = new Pen(Tint.Darken(track, 0.22f))) g.DrawPath(tp, trackPath);
        }

        if (!active) return;
        float fillW = indet ? full.Width : (float)(full.Width * val);
        if (fillW <= 1) return;

        var fillR = new RectangleF(full.X, full.Y, fillW, full.Height);
        using var fillPath = Round(fillR, rad);
        var oldClip = g.Clip;
        g.SetClip(fillPath, System.Drawing.Drawing2D.CombineMode.Replace);

        using (var fb = new LinearGradientBrush(fillR, Tint.Lighten(accent, 0.22f), Tint.Darken(accent, 0.14f), 90f))
            g.FillRectangle(fb, fillR);

        // moving diagonal candy-stripes
        const int band = 12;
        float off = ((phase % (band * 2)) + band * 2) % (band * 2);
        using (var sb = new SolidBrush(Color.FromArgb(48, 255, 255, 255)))
            for (float x = fillR.Left - Height + off; x < fillR.Right + Height; x += band * 2)
                g.FillPolygon(sb, new[]
                {
                    new PointF(x, fillR.Bottom), new PointF(x + Height, fillR.Top),
                    new PointF(x + Height + band, fillR.Top), new PointF(x + band, fillR.Bottom),
                });

        // glossy top highlight
        var glossR = new RectangleF(fillR.X, fillR.Y, fillR.Width, fillR.Height * 0.5f);
        using (var hb = new LinearGradientBrush(glossR, Color.FromArgb(95, 255, 255, 255), Color.FromArgb(8, 255, 255, 255), 90f))
            g.FillRectangle(hb, glossR);

        g.Clip = oldClip;
        using (var fp = new Pen(Tint.Darken(accent, 0.28f))) g.DrawPath(fp, fillPath);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { anim.Stop(); anim.Dispose(); }
        base.Dispose(disposing);
    }
}

// Ubuntu "Ambiance" style button: a rounded vertical-gradient fill with a soft top sheen, a darker 1px border and
// hover / pressed states, plus the temporary "flash" colour after a click. The icon and text are drawn by us.
sealed class ColorButton : Button
{
    Color baseColor;
    IconKind icon;
    string? restoreText;
    System.Windows.Forms.Timer? flashTimer;
    bool hover, pressed;

    public ColorButton(Color c)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        ForeColor = Color.White;
        Cursor = Cursors.Hand;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowOnly;
        Padding = new Padding(10, 2, 10, 2);
        TextImageRelation = TextImageRelation.ImageBeforeText;
        ImageAlign = ContentAlignment.MiddleCenter;
        TextAlign = ContentAlignment.MiddleCenter;
        SetBase(c);
    }

    // The icon is drawn (not a font glyph) and sized from the button's font, so it scales with DPI and never clips.
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IconKind Icon { get => icon; set { if (icon == value) return; icon = value; UpdateImage(); } }

    void UpdateImage()
    {
        var old = Image;
        if (icon == IconKind.None) Image = null;
        else
        {
            int px = Math.Max(14, (int)Math.Round(Font.SizeInPoints * DeviceDpi / 72f * 1.1f));
            Image = Icons.Render(icon, px, ForeColor);
        }
        old?.Dispose();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UpdateImage(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); UpdateImage(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); UpdateImage(); }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color BaseColor { get => baseColor; set => SetBase(value); }

    public void SetBase(Color c)
    {
        baseColor = c;
        BackColor = c;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    static GraphicsPath RoundRect(RectangleF r, float rad)
    {
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        var p = new GraphicsPath();
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (r.Width <= 1 || r.Height <= 1) return;
        float rad = Math.Min(6f, r.Height / 2f);

        Color baseCol = BackColor;
        Color state = !Enabled ? Color.FromArgb(152, 152, 154)
                    : pressed ? Tint.Darken(baseCol, 0.22f)
                    : hover ? Tint.Lighten(baseCol, 0.13f)
                    : baseCol;

        using (var path = RoundRect(r, rad))
        {
            using (var b = new LinearGradientBrush(r, Tint.Lighten(state, 0.15f), Tint.Darken(state, 0.10f), 90f))
                g.FillPath(b, path);
            var oldClip = g.Clip;
            g.SetClip(path, CombineMode.Replace);
            var topR = new RectangleF(r.X, r.Y, r.Width, r.Height * 0.5f);
            using (var sh = new LinearGradientBrush(topR, Color.FromArgb(pressed ? 18 : 58, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                g.FillRectangle(sh, topR);
            g.Clip = oldClip;
            using (var bp = new Pen(Tint.Darken(baseCol, 0.32f))) g.DrawPath(bp, path);
        }

        var txt = Text ?? "";
        var img = Image;
        var tf = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        var txtSize = TextRenderer.MeasureText(g, txt, Font, Size.Empty, tf);
        int imgW = img?.Width ?? 0, imgH = img?.Height ?? 0;
        int gap = (imgW > 0 && txt.Length > 0) ? 7 : 0;
        int total = imgW + gap + txtSize.Width;
        int x = (int)Math.Round((Width - total) / 2.0);
        int cy = Height / 2;
        int dy = pressed ? 1 : 0;
        if (img != null) { g.DrawImage(img, x, cy - imgH / 2 + dy, imgW, imgH); x += imgW + gap; }
        var fore = Enabled ? ForeColor : Color.FromArgb(236, 236, 238);
        TextRenderer.DrawText(g, txt, Font, new Rectangle(x, cy - txtSize.Height / 2 + dy, txtSize.Width, txtSize.Height), fore, tf);
    }

    public void Flash(Color c, string? text = null, int ms = 1300)
    {
        if (flashTimer == null) restoreText = Text;
        flashTimer?.Stop();
        flashTimer?.Dispose();
        BackColor = c;
        if (text != null) Text = text;
        flashTimer = new System.Windows.Forms.Timer { Interval = ms };
        flashTimer.Tick += (_, _) =>
        {
            flashTimer?.Stop();
            flashTimer?.Dispose();
            flashTimer = null;
            if (restoreText != null) Text = restoreText;
            restoreText = null;
            BackColor = baseColor;
        };
        flashTimer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { flashTimer?.Stop(); flashTimer?.Dispose(); Image?.Dispose(); Image = null; }
        base.Dispose(disposing);
    }
}
