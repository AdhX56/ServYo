namespace SimpleFtp.Services;

static class Sandbox
{
    public const string TempSuffix = ".servyo-part";

    public static string NormalizeRoot(string r) =>
        Path.GetFullPath(r).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

    // Uploads that replace an existing file are written to a hidden temp file next to it and swapped in only
    // when complete, so an interrupted upload can never destroy the original.
    public static string TempPath(string target) =>
        Path.Combine(Path.GetDirectoryName(target)!, "~" + Guid.NewGuid().ToString("N") + TempSuffix);

    public static bool IsTemp(string name) => name.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase);

    // Maps a client path to a real path. Returns null if it would escape the root
    // (via "..", drive letters, UNC paths, or a symlink / junction that points outside the root).
    public static (string virt, string full)? Map(string root, string cwd, string arg)
    {
        var v = arg.StartsWith('/') ? arg : cwd.TrimEnd('/') + "/" + arg;
        var parts = new List<string>();
        foreach (var p in v.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (p == ".") continue;
            if (p == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); continue; }
            parts.Add(p);
        }
        try
        {
            var full = Path.GetFullPath(Path.Combine(root, string.Join(Path.DirectorySeparatorChar, parts)));
            var check = full.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!check.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
            if (!LinksStayInside(root, check)) return null;
            return ("/" + string.Join("/", parts), full);
        }
        catch { return null; }
    }

    // Walks the existing part of the path below the root; any symlink / junction must resolve to a place inside the root.
    static bool LinksStayInside(string root, string check)
    {
        try
        {
            var rel = check.Length > root.Length ? check[root.Length..].TrimEnd(Path.DirectorySeparatorChar) : "";
            if (rel.Length == 0) return true;
            var cur = root;
            foreach (var seg in rel.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                cur = Path.Combine(cur, seg);
                FileSystemInfo? info = Directory.Exists(cur) ? new DirectoryInfo(cur) : File.Exists(cur) ? new FileInfo(cur) : null;
                if (info == null) break;                       // the rest does not exist yet
                if ((info.Attributes & FileAttributes.ReparsePoint) == 0) continue;
                var target = info.ResolveLinkTarget(true);     // null for non-links (e.g. OneDrive placeholders)
                if (target == null) continue;
                var t = Path.GetFullPath(target.FullName).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!t.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }
        catch { return false; }   // cannot prove it is safe -> refuse
    }
}
