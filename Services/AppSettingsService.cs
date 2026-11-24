namespace SimpleFtp.Services;

// Single owner of the live AppSettings. View models read Current and listen to Changed instead of sharing a mutable object.
sealed class AppSettingsService
{
    readonly ISettingsStore store;

    public AppSettingsService(ISettingsStore store)
    {
        this.store = store;
        Current = store.Load();
    }

    public AppSettings Current { get; private set; }
    public event Action? Changed;

    public void Apply(AppSettings s)
    {
        s.Normalize();
        Current = s;
        Changed?.Invoke();
    }

    // Writes the settings to disk. The server fields (folder, ports...) are filled in by the caller, or wiped when
    // "remember" is off. The password is never part of AppSettings.
    public void Save(Action<AppSettings> remember, Action<AppSettings> forget)
    {
        var s = Current.Clone();
        if (s.RememberServer) remember(s); else forget(s);
        store.Save(s);
    }
}
