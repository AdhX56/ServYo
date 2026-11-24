namespace SimpleFtp.Services;

// Where ServYo keeps its per-user data (the SSH host key and the saved settings): %AppData%\ServYo.
static class AppPaths
{
    const string FolderName = "ServYo";
    const string OldFolderName = "SimpleFtp";   // pre-rename location, migrated once

    // Returns the data folder, creating it on first use. If an older %AppData%\SimpleFtp folder
    // exists and the new one does not yet, it is renamed across so the host key and settings
    // survive the rebrand (clients keep trusting the same SSH key).
    public static string Dir()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var dir = Path.Combine(appData, FolderName);
        if (Directory.Exists(dir)) return dir;
        try
        {
            var old = Path.Combine(appData, OldFolderName);
            if (Directory.Exists(old)) { Directory.Move(old, dir); return dir; }
        }
        catch { /* locked or cross-volume: fall back to a fresh folder */ }
        Directory.CreateDirectory(dir);
        return dir;
    }
}
