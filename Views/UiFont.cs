using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace SimpleFtp.Views;

// Loads the bundled Ubuntu / Ubuntu Mono fonts (embedded .ttf resources) so the UI matches Ubuntu even though the
// fonts are not installed on Windows. Falls back to Segoe UI / Consolas if anything goes wrong.
static class UiFont
{
    static readonly PrivateFontCollection col = new();
    static readonly List<IntPtr> pinned = new();   // kept alive for the app's lifetime
    static FontFamily? uiFam, monoFam;
    static bool loaded;

    static void Load()
    {
        if (loaded) return;
        loaded = true;
        try
        {
            var asm = typeof(UiFont).Assembly;
            foreach (var name in asm.GetManifestResourceNames())
            {
                if (!name.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)) continue;
                using var s = asm.GetManifestResourceStream(name);
                if (s == null) continue;
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                var bytes = ms.ToArray();
                var p = Marshal.AllocCoTaskMem(bytes.Length);
                Marshal.Copy(bytes, 0, p, bytes.Length);
                pinned.Add(p);
                col.AddMemoryFont(p, bytes.Length);
            }
            foreach (var f in col.Families)
            {
                if (f.Name.Equals("Ubuntu", StringComparison.OrdinalIgnoreCase)) uiFam = f;
                else if (f.Name.Equals("Ubuntu Mono", StringComparison.OrdinalIgnoreCase)) monoFam = f;
            }
        }
        catch { /* fall back to system fonts */ }
    }

    public static Font Ui(float size, FontStyle style = FontStyle.Regular) => Make(mono: false, "Segoe UI", size, style);
    public static Font Mono(float size, FontStyle style = FontStyle.Regular) => Make(mono: true, "Consolas", size, style);

    static Font Make(bool mono, string fallback, float size, FontStyle style)
    {
        Load();
        var family = mono ? monoFam : uiFam;
        if (family != null)
        {
            try { return new Font(family, size, family.IsStyleAvailable(style) ? style : FontStyle.Regular); }
            catch { /* fall through to the system font */ }
        }
        return new Font(fallback, size, style);
    }
}
