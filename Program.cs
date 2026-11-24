using SimpleFtp.Services;
using SimpleFtp.ViewModels;
using SimpleFtp.Views;

namespace SimpleFtp;

static class Program
{
    [STAThread]
    static void Main()
    {
        Guard.Enforce();   // quit if a debugger / profiler is attached (Release only); a deterrent, see PROTECTION.md
        ApplicationConfiguration.Initialize();
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

        // composition root
        MainForm? form = null;
        var hub = new ActivityHub();
        var viewModel = new MainViewModel(
            hub,
            new ServerFactory(hub),
            new WinFormsDialogService(() => form),
            new WinFormsClipboardService(),
            new NetworkInfo(),
            new JsonSettingsStore(),
            new WindowsFirewall(),
            TimeProvider.System,
            SynchronizationContext.Current);

        form = new MainForm(viewModel);
        Application.Run(form);
    }
}
