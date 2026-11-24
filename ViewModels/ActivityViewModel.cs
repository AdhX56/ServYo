using SimpleFtp.Services;

namespace SimpleFtp.ViewModels;

// The LEDs, arrows and the one-line transfer status. Listens to the hub; knows nothing about controls.
sealed class ActivityViewModel : ViewModelBase, IDisposable
{
    const int TickMs = 150;

    readonly ActivityHub hub;
    readonly AppSettingsService settings;
    readonly TimeProvider time;
    readonly UiThread ui;
    readonly ITimer ticker;
    int ticks;
    DateTimeOffset loginOkUntil, loginFailUntil, doneUntil, cancelUntil, failUntil, rxUntil, txUntil, lastUntil;
    string lastText = "";
    TransferKind lastKind;

    public ActivityViewModel(ActivityHub hub, AppSettingsService settings, TimeProvider time, UiThread ui)
    {
        this.hub = hub; this.settings = settings; this.time = time; this.ui = ui;
        hub.LoginEvent += (_, ok, _) => ui.Post(() => OnLogin(ok));
        hub.XferEvent += x => ui.Post(() => OnXfer(x));
        ticker = time.CreateTimer(_ => ui.Post(Update), null, TimeSpan.FromMilliseconds(TickMs), TimeSpan.FromMilliseconds(TickMs));
    }

    // LED speed scales every LED timing: Fast = the original 450 ms blink, Normal is a bit slower, Slow slower still.
    double Scale => settings.Current.LedSpeed switch { LedSpeed.Fast => 1.0, LedSpeed.Slow => 2.6, _ => 1.8 };
    TimeSpan HoldLogin => TimeSpan.FromSeconds(4 * Scale);
    TimeSpan HoldResult => TimeSpan.FromSeconds(settings.Current.ResultSeconds);
    TimeSpan HoldArrow => TimeSpan.FromMilliseconds(900 * Scale);
    int PulseTicks => Math.Max(1, (int)Math.Round(3 * Scale));   // ticks per half blink

    public bool LoginOkLit { get; private set => SetProperty(ref field, value); }
    public bool LoginFailLit { get; private set => SetProperty(ref field, value); }
    public bool BusyLit { get; private set => SetProperty(ref field, value); }
    public bool BusyPulse { get; private set => SetProperty(ref field, value); }
    public bool DoneLit { get; private set => SetProperty(ref field, value); }
    public bool CancelLit { get; private set => SetProperty(ref field, value); }
    public bool FailLit { get; private set => SetProperty(ref field, value); }
    public bool RxLit { get; private set => SetProperty(ref field, value); }
    public bool TxLit { get; private set => SetProperty(ref field, value); }
    public string TransferText { get; private set => SetProperty(ref field, value); } = "Idle";
    public TransferKind TransferKind { get; private set => SetProperty(ref field, value); }

    // Progress bar: Active while anything is transferring; Value is 0..1 when every active transfer knows its size,
    // otherwise Indeterminate (an animated bar) because the total is unknown (e.g. an FTP upload).
    public bool ProgressActive { get; private set => SetProperty(ref field, value); }
    public double ProgressValue { get; private set => SetProperty(ref field, value); }
    public bool ProgressIndeterminate { get; private set => SetProperty(ref field, value); }

    // Called when the servers stop: everything goes dark.
    public void Reset()
    {
        hub.Active.Clear();
        loginOkUntil = loginFailUntil = doneUntil = cancelUntil = failUntil = rxUntil = txUntil = lastUntil = DateTimeOffset.MinValue;
        Update();
    }

    void OnLogin(bool ok)
    {
        var until = time.GetUtcNow() + HoldLogin;
        loginOkUntil = ok ? until : DateTimeOffset.MinValue;
        loginFailUntil = ok ? DateTimeOffset.MinValue : until;
        Update();
    }

    void OnXfer(Xfer x)
    {
        var now = time.GetUtcNow();
        if (x.State == Outcome.Running)
        {
            doneUntil = cancelUntil = failUntil = lastUntil = DateTimeOffset.MinValue;
        }
        if (x.Dir == Dir.Receive) rxUntil = now + HoldArrow; else txUntil = now + HoldArrow;

        if (x.State != Outcome.Running)
        {
            var until = now + HoldResult;
            switch (x.State)
            {
                case Outcome.Done: doneUntil = until; lastKind = TransferKind.Done; break;
                case Outcome.Cancelled: cancelUntil = until; lastKind = TransferKind.Cancelled; break;
                default: failUntil = until; lastKind = TransferKind.Failed; break;
            }
            var word = x.State.Word;
            lastText = $"{char.ToUpperInvariant(word[0])}{word[1..]}: {x.Name}  ({ActivityHub.Fmt(Interlocked.Read(ref x.Bytes))})";
            lastUntil = until;
        }
        Update();
    }

    void Update()
    {
        ticks++;
        var now = time.GetUtcNow();
        var active = hub.Active.Values.ToArray();
        bool busy = active.Length > 0;

        LoginOkLit = now < loginOkUntil;
        LoginFailLit = now < loginFailUntil;
        BusyLit = busy;
        BusyPulse = (ticks / PulseTicks) % 2 == 0;
        DoneLit = !busy && now < doneUntil;
        CancelLit = !busy && now < cancelUntil;
        FailLit = !busy && now < failUntil;
        RxLit = active.Any(a => a.Dir == Dir.Receive) || now < rxUntil;
        TxLit = active.Any(a => a.Dir == Dir.Send) || now < txUntil;

        ProgressActive = busy;
        if (busy && active.All(a => a.Total > 0))
        {
            long done = 0, total = 0;
            foreach (var a in active) { done += Interlocked.Read(ref a.Bytes); total += a.Total; }
            ProgressValue = total > 0 ? Math.Clamp(done / (double)total, 0, 1) : 0;
            ProgressIndeterminate = false;
        }
        else
        {
            ProgressIndeterminate = busy;   // transferring but size unknown -> animated bar
            if (!busy) ProgressValue = 0;
        }

        if (busy)
        {
            var parts = active.Take(2).Select(a =>
                $"{(a.Dir == Dir.Send ? "Sending" : "Receiving")} {a.Name}  {ActivityHub.Fmt(Interlocked.Read(ref a.Bytes))}");
            var text = string.Join("   |   ", parts);
            if (active.Length > 2) text += $"   (+{active.Length - 2} more)";
            TransferText = text;
            TransferKind = TransferKind.Busy;
        }
        else if (now < lastUntil)
        {
            TransferText = lastText;
            TransferKind = lastKind;
        }
        else
        {
            TransferText = "Idle";
            TransferKind = TransferKind.Idle;
        }
    }

    public void Dispose() => ticker.Dispose();
}
