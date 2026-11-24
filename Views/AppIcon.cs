using System.Reflection;

namespace SimpleFtp.Views;

// Loads the bundled application icon (app.ico) once so every window can show it.
static class AppIcon
{
    static Icon? cached;
    static bool tried;

    public static Icon? Shared
    {
        get
        {
            if (tried) return cached;
            tried = true;
            try
            {
                var asm = typeof(AppIcon).Assembly;
                // logical resource name = RootNamespace + file name
                var name = asm.GetManifestResourceNames()
                              .FirstOrDefault(n => n.EndsWith("app.ico", StringComparison.OrdinalIgnoreCase));
                if (name is null) return cached;
                using var s = asm.GetManifestResourceStream(name);
                if (s is not null) cached = new Icon(s);
            }
            catch { /* fall back to the default window icon */ }
            return cached;
        }
    }

    // Set it on a form if we have one; harmless if we don't.
    public static void Apply(Form form)
    {
        var ico = Shared;
        if (ico is not null) form.Icon = ico;
    }
}
