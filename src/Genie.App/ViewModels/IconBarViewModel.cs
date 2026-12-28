using System;
using System.Reactive.Linq;
using Genie.Core;
using Genie.Core.Events;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;

namespace Genie.App.ViewModels;

/// <summary>
/// Backs the Icon Bar strip (Genie 4 ComponentIconBar parity, issue #26) —
/// character status chips fed by <see cref="IndicatorEvent"/>. One posture
/// chip resolved in Genie 4's priority order (dead &gt; standing &gt; kneeling
/// &gt; sitting &gt; prone) plus a chip per condition flag. Poisoned/Diseased
/// are a Genie 5 bonus — the parser has always carried them but Genie 4's bar
/// had no slot. Rendering is text chips (no image assets); the strip itself
/// lives in MainWindow.axaml below the vitals status bar, toggled via
/// Layout ▸ Icon Bar (<c>DisplaySettings.ShowIconBar</c>).
/// </summary>
public sealed class IconBarViewModel : ReactiveObject
{
    // Raw posture flags — DR sends each as its own indicator; the chip shows
    // the highest-priority active one (G4 UpdateStatusBox order).
    private bool _dead, _standing, _kneeling, _sitting, _prone;

    /// <summary>The posture chip's label, empty when no posture flag is set
    /// (pre-login / no indicator seen yet) — empty collapses the chip.</summary>
    [Reactive] public string PostureText { get; private set; } = "";

    [Reactive] public bool Stunned   { get; private set; }
    [Reactive] public bool Bleeding  { get; private set; }
    [Reactive] public bool Hidden    { get; private set; }
    [Reactive] public bool Invisible { get; private set; }
    [Reactive] public bool Webbed    { get; private set; }
    [Reactive] public bool Joined    { get; private set; }
    [Reactive] public bool Poisoned  { get; private set; }
    [Reactive] public bool Diseased  { get; private set; }

    /// <summary>True while the Rundmolen postal service has announced mail that
    /// hasn't been collected, rejected or dismissed
    /// (<see cref="Genie.Core.Extensions.Builtin.MailNoticeExtension"/>). Not an
    /// indicator from the server: Genie remembers the one-line notice. Shown as the
    /// MAIL chip on the hands strip (<c>Views/MailChipView</c>), not on the Icon Bar.</summary>
    [Reactive] public bool MailWaiting { get; private set; }

    /// <summary>The MAIL chip: walk to the post office in the current map zone.
    /// Runs <c>#goto</c>, so the walk is the same attended one a typed
    /// <c>#goto</c> starts.</summary>
    public ReactiveCommand<System.Reactive.Unit, System.Reactive.Unit> GoToPostOfficeCommand { get; }

    /// <summary>The MAIL chip's ✕: clear the reminder without collecting.</summary>
    public ReactiveCommand<System.Reactive.Unit, System.Reactive.Unit> DismissMailCommand { get; }

    /// <summary>What every map zone with an office calls the room
    /// ("Crossing, Rundmolen Post Office", "Shard, Rundmolen Post Office", …);
    /// <c>#goto</c> matches it as a title substring within the current zone.</summary>
    public const string PostOfficeRoomTitle = "Rundmolen Post Office";

    private GenieCore? _core;

    public IconBarViewModel()
    {
        GoToPostOfficeCommand = ReactiveCommand.Create(
            () => _core?.ProcessInput("#goto " + PostOfficeRoomTitle));
        DismissMailCommand    = ReactiveCommand.Create(
            () => _core?.Scripts.MailNotice.Dismiss());
    }

    /// <summary>Subscribe to the persistent core's indicator stream. Called once
    /// from WireCore — the relay observable survives reconnects, so no re-attach
    /// is needed per connect.</summary>
    public void Attach(GenieCore core)
    {
        _core = core;
        var mail = core.Scripts.MailNotice;
        mail.Changed += () => Avalonia.Threading.Dispatcher.UIThread.Post(
            () => MailWaiting = mail.Waiting);
        MailWaiting = mail.Waiting;

        core.GameEvents
            .OfType<IndicatorEvent>()
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(e => Apply(e.IndicatorId, e.Visible));
    }

    private void Apply(string id, bool on)
    {
        switch (id)
        {
            case "IconDEAD":     _dead     = on; UpdatePosture(); break;
            case "IconSTANDING": _standing = on; UpdatePosture(); break;
            case "IconKNEELING": _kneeling = on; UpdatePosture(); break;
            case "IconSITTING":  _sitting  = on; UpdatePosture(); break;
            case "IconPRONE":    _prone    = on; UpdatePosture(); break;

            case "IconSTUNNED":   Stunned   = on; break;
            case "IconBLEEDING":  Bleeding  = on; break;
            case "IconHIDDEN":    Hidden    = on; break;
            case "IconINVISIBLE": Invisible = on; break;
            case "IconWEBBED":    Webbed    = on; break;
            case "IconJOINED":    Joined    = on; break;
            case "IconPOISONED":  Poisoned  = on; break;
            case "IconDISEASED":  Diseased  = on; break;
        }
    }

    private void UpdatePosture() => PostureText =
        _dead     ? "DEAD"     :
        _standing ? "STANDING" :
        _kneeling ? "KNEELING" :
        _sitting  ? "SITTING"  :
        _prone    ? "PRONE"    : "";
}
