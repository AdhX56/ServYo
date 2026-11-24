using SimpleFtp.Services;
using SimpleFtp.ViewModels;

namespace SimpleFtp.Views;

sealed class WinFormsDialogService(Func<IWin32Window?> owner) : IDialogService
{
    public string? PickFolder(string initial)
    {
        using var d = new FolderBrowserDialog { SelectedPath = initial };
        return d.ShowDialog(owner()) == DialogResult.OK ? d.SelectedPath : null;
    }

    public void ShowError(string message)
    {
        if (owner() is { } w) MessageBox.Show(w, message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        else MessageBox.Show(message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    public bool ShowSettings(SettingsViewModel settings)
    {
        using var f = new SettingsForm(settings);
        var r = owner() is { } w ? f.ShowDialog(w) : f.ShowDialog();
        return r == DialogResult.OK;
    }

    public bool Ask(string message)
    {
        var result = owner() is { } w
            ? MessageBox.Show(w, message, "Windows Firewall", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1)
            : MessageBox.Show(message, "Windows Firewall", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
        return result == DialogResult.Yes;
    }

    public bool Confirm(string message)
    {
        var result = owner() is { } w
            ? MessageBox.Show(w, message, "Confirm", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
            : MessageBox.Show(message, "Confirm", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        return result == DialogResult.Yes;
    }
}

sealed class WinFormsClipboardService : IClipboardService
{
    public bool TrySetText(string text)
    {
        try { Clipboard.SetText(text); return true; }
        catch { return false; }
    }
}
