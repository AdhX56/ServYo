using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SimpleFtp.Services;

// Lightweight runtime anti-tampering: makes ServYo quit if someone attaches a debugger or a profiler while it runs,
// which are the usual ways to read a .NET program's code out of memory. This is a deterrent, not a guarantee -
// a determined person can still bypass it. It is compiled only into Release builds, so debugging your own dev
// build still works. For real strength, run the published exe through a protector (see PROTECTION.md).
static class Guard
{
    [DllImport("kernel32.dll")] static extern bool IsDebuggerPresent();
    [DllImport("kernel32.dll")] static extern bool CheckRemoteDebuggerPresent(IntPtr handle, ref bool present);

    public static void Enforce()
    {
#if !DEBUG
        try
        {
            if (Tripped()) Environment.FailFast(null);

            // keep watching: a debugger / dumper can also be attached a few seconds after start
            var t = new Thread(() =>
            {
                while (true)
                {
                    if (Tripped()) Environment.FailFast(null);
                    Thread.Sleep(1500);
                }
            })
            { IsBackground = true, Name = "g" };
            t.Start();
        }
        catch { /* never let the guard crash normal start-up */ }
#endif
    }

    static bool Tripped()
    {
        try
        {
            if (Debugger.IsAttached || IsDebuggerPresent()) return true;
            bool remote = false;
            CheckRemoteDebuggerPresent(Process.GetCurrentProcess().Handle, ref remote);
            if (remote) return true;
            // a CLR profiler is the usual tool for dumping managed assemblies out of a live process
            foreach (var v in new[] { "COR_ENABLE_PROFILING", "CORECLR_ENABLE_PROFILING" })
                if (Environment.GetEnvironmentVariable(v) == "1") return true;
        }
        catch { }
        return false;
    }
}
