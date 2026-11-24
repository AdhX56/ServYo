using System.Windows.Input;

namespace SimpleFtp.Views;

// The few helpers that connect controls to view-model properties and commands. The views contain no other glue.
static class Bindings
{
    public static void TwoWay(Control c, string prop, object source, string member) =>
        c.DataBindings.Add(new Binding(prop, source, member, true, DataSourceUpdateMode.OnPropertyChanged));

    public static void OneWay(Control c, string prop, object source, string member, Func<object?, object?>? convert = null)
    {
        var b = new Binding(prop, source, member, convert != null, DataSourceUpdateMode.Never);
        if (convert != null) b.Format += (_, e) => e.Value = convert(e.Value);
        c.DataBindings.Add(b);
    }

    // Click runs the command; the button is enabled while the command says it can run.
    public static void Command(ButtonBase button, ICommand command)
    {
        void Sync() => button.Enabled = command.CanExecute(null);
        button.Click += (_, _) => { if (command.CanExecute(null)) command.Execute(null); };
        command.CanExecuteChanged += (_, _) =>
        {
            if (button.IsHandleCreated && button.InvokeRequired) button.BeginInvoke(Sync); else Sync();
        };
        Sync();
    }
}
