using System.Reactive.Linq;
using Dock.Model.Core;
using Genie.App.Docking;
using Genie.Core;
using Genie.Core.Dialogs;
using Genie.Core.Layout;
using Genie.Core.Shunts;
using ReactiveUI;

namespace Genie.App.ViewModels;

/// <summary>
/// The server-dialog and stream/window routing glue, extracted verbatim from
/// <see cref="MainWindowViewModel"/> (public #606, server dialogs + stream
/// routing slice): the server-driven dialog windows (#156 Phase 1 — state-
/// engine subscription, per-profile mapping resolution, the first-seen
/// chooser, window lifecycle), the plugin/named-window seam (SetWindow /
/// EchoToWindow / #link / #img / #clear / #window / #comment routing into
/// stream buffers, plugin panels, or Main), and <c>#shunt</c> delivery.
/// </summary>
/// <remarks>
/// What is deliberately NOT here: the reserved-window tables
/// (<c>ReservedWindowNames</c>, <c>BuiltInWindowToolId</c> — host state,
/// reached through injected delegates behind same-named shims),
/// <c>IsStreamPanelVisible</c> (it reads the host's per-panel visibility
/// flags, which are dock/layout state), the Window-menu toggle lists, and the
/// <c>ServerDialogWindowFor</c> shell on the host — the headless suite calls
/// it as a static on MainWindowViewModel, so that forwarder stays while the
/// body lives here.
/// </remarks>
public sealed class WindowRoutingViewModel
{
    private readonly Func<IFactory?>       _dockFactory;
    private readonly Func<string?, bool>   _isReservedWindow;
    private readonly Func<string, string?> _builtInWindowToolId;

    private GameTextViewModel   GameText       { get; }
    private StreamTabsViewModel StreamTabs     { get; }
    private HealingViewModel    Healing        { get; }
    private SceneViewModel      Scene          { get; }
    private WindowSettingsStore WindowSettings { get; }

    /// <summary>The host's dock factory — same-named shim so moved bodies stay verbatim.</summary>
    private IFactory? DockFactory => _dockFactory();

    private bool IsReservedWindow(string? name) => _isReservedWindow(name);

    /// <summary>Dock-tool id for a reserved built-in window name — the table is
    /// host state; see <c>MainWindowViewModel.BuiltInWindowToolId</c>.</summary>
    private string? BuiltInWindowToolId(string name) => _builtInWindowToolId(name);

    public WindowRoutingViewModel(
        Func<IFactory?>       dockFactory,
        GameTextViewModel     gameText,
        StreamTabsViewModel   streamTabs,
        HealingViewModel      healing,
        SceneViewModel        scene,
        WindowSettingsStore   windowSettings,
        Func<string?, bool>   isReservedWindow,
        Func<string, string?> builtInWindowToolId)
    {
        _dockFactory         = dockFactory;
        GameText             = gameText;
        StreamTabs           = streamTabs;
        Healing              = healing;
        Scene                = scene;
        WindowSettings       = windowSettings;
        _isReservedWindow    = isReservedWindow;
        _builtInWindowToolId = builtInWindowToolId;
    }

    /// <summary>
    /// Deliver a <c>#shunt</c>-matched main-window line (public #248) to its
    /// target, through the same names <c>#echo &gt;Window</c> resolves: a stream
    /// window's buffer, or a named window created on first use. Where the line
    /// goes when the target is closed is decided by <see cref="ShuntRouter"/>
    /// (a closed stream follows its IfClosed chain; anything else, and a Drop,
    /// stays in Main). Returns false when the line was NOT delivered elsewhere,
    /// which keeps a moved line in the main window. Runs on the UI thread (the
    /// GameText subscription observes on it), so it touches the dock directly.
    /// </summary>
    internal bool DeliverShunt(string window, ShuntedLine line)
    {
        var f = DockFactory as GenieDockFactory;
        var decision = ShuntRouter.Resolve(
            window,
            isStream:   id => StreamTabs.TryGetBuffer(id) is not null,
            isReserved: IsReservedWindow,
            // No dock yet (startup) → streams count as open (their buffers exist
            // and fill regardless); a named window can't be created without one.
            isOpen:     name => StreamTabs.TryGetBuffer(name) is not null
                ? f is null || f.IsToolVisible(name)
                : f is not null && (f.TryGetPluginWindow(name) is null ||
                                    f.IsToolVisible(GenieDockFactory.PluginWindowId(name))),
            store:      WindowSettings);

        switch (decision.Kind)
        {
            case ShuntSinkKind.Stream when StreamTabs.TryGetBuffer(decision.Target!) is { } buf:
                buf.Add(line.Text, line.Bolds, line.Links, line.Presets);
                return true;
            case ShuntSinkKind.Window when f is not null:
                // show:false — like a directed #echo, a shunted line creates
                // (and on first sight shows) the window, but never re-opens one
                // the user closed; the router already sent those to Main.
                f.GetOrCreatePluginWindow(decision.Target!, show: false).AppendLine(line.Text);
                return true;
            default:
                return false;
        }
    }

    // ── Server-driven dialog windows (#156 Phase 1) ──────────────────────────

    /// <summary>
    /// Drive the server-driven dialog windows from the state engine (#156
    /// Phase 1). Every change is resolved against the per-profile mapping: a
    /// dialog nobody has decided about prompts once and renders nothing
    /// meanwhile, while the engine keeps merging its content so whatever the
    /// user picks opens up to date.
    /// </summary>
    internal void AttachServerDialogs(GenieCore core)
    {
        core.ServerDialogs.Changes.Subscribe(change =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => OnServerDialogChanged(core, change)));

        // A decision changed under an existing window — the settings grid,
        // #dialogs forget, or the first-seen chooser itself — so apply it now
        // rather than on the server's next delta.
        core.DialogMappings.Changed += id =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => ReapplyServerDialog(core, id));
        core.DialogMappings.Reloaded += () =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => ReconcileServerDialogWindows(core));
        core.Config.ConfigChanged += field =>
        {
            if (field == Genie.Core.Config.ConfigFieldUpdated.ServerDialogs)
                Avalonia.Threading.Dispatcher.UIThread.Post(() => ReconcileServerDialogWindows(core));
        };
    }

    /// <summary>
    /// Bring one dialog's window in line with its current mapping: hidden when
    /// it should not render (ignored, forgotten and awaiting a new answer, or
    /// the <c>serverdialogs</c> master toggle off), otherwise re-rendered from
    /// the engine's state. A forgotten dialog is NOT prompted for here — the
    /// chooser comes up on DR's next delta, not while the user is mid-edit in
    /// Configuration.
    /// </summary>
    private void ReapplyServerDialog(GenieCore core, string dialogId)
    {
        if (DockFactory is not GenieDockFactory factory) return;
        var state = core.ServerDialogs.Get(dialogId);
        var how   = core.DialogMappings.Resolve(dialogId, state?.Location);

        // A different answer about WHERE it goes: forget where the old answer
        // put it, so the window actually moves. An auto-open-only edit keeps
        // the user's placement.
        // A window that was on screen comes straight back in its new place,
        // whatever its auto-open setting says.
        var reshow = false;
        var key = PlacementKey(how);
        if (_serverDialogPlacementKeys.TryGetValue(dialogId, out var was) && was != key)
        {
            reshow = factory.IsToolVisible(GenieDockFactory.ServerDialogId(dialogId));
            factory.ResetServerDialogPlacement(dialogId);
        }
        _serverDialogPlacementKeys[dialogId] = key;

        if (!core.Config.ServerDialogs || !how.ShouldRender)
        {
            factory.HideServerDialog(dialogId);
            return;
        }
        if (state is not null)
            OnServerDialogChanged(core,
                new ServerDialogChange(dialogId, ServerDialogChangeKind.Data, state));
        if (reshow) factory.ExposeServerDialog(dialogId);
    }

    /// <summary>
    /// Re-check every dialog window at once — after the mapping table reloads
    /// at connect (windows restored from a saved layout may belong to dialogs
    /// this profile ignores) and when <c>serverdialogs</c> flips. Turning it
    /// back on re-renders everything the engine buffered meanwhile.
    /// </summary>
    private void ReconcileServerDialogWindows(GenieCore core)
    {
        if (DockFactory is not GenieDockFactory factory) return;

        foreach (var (dockId, _, _) in factory.ServerDialogWindows())
        {
            var dialogId = dockId.Substring(GenieDockFactory.ServerDialogPrefix.Length);
            // A window restored from a saved layout has no engine state until
            // DR sends the dialog; only hide it here, never re-render.
            var how = core.DialogMappings.Resolve(dialogId, core.ServerDialogs.Get(dialogId)?.Location);
            if (!core.Config.ServerDialogs || !how.ShouldRender)
                factory.HideServerDialog(dialogId);
        }

        if (!core.Config.ServerDialogs) return;
        foreach (var state in core.ServerDialogs.Snapshot())
            OnServerDialogChanged(core,
                new ServerDialogChange(state.Id, ServerDialogChangeKind.Data, state));
    }

    private readonly HashSet<string> _hookedServerDialogs = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The mode (and target window) each dialog was last rendered
    /// under, to tell a placement change from an auto-open-only edit.</summary>
    private readonly Dictionary<string, string> _serverDialogPlacementKeys = new(StringComparer.OrdinalIgnoreCase);

    private static string PlacementKey(ServerDialogDisposition how) =>
        how.Mode == ServerDialogMode.ExistingWindow
            ? $"{how.Mode}|{how.Target?.Trim().ToLowerInvariant()}"
            : how.Mode.ToString();

    private async void OnServerDialogChanged(GenieCore core, ServerDialogChange change)
    {
        try
        {
            if (change.Kind == ServerDialogChangeKind.Reset)
            {
                _hookedServerDialogs.Clear();
                Healing.ClearDialogs();
                return;
            }
            if (change.State is null || DockFactory is not GenieDockFactory factory) return;

            // Master toggle off: no windows, no choosers. The engine keeps
            // merging, so turning it back on opens every dialog up to date.
            if (!core.Config.ServerDialogs) return;

            var state = change.State;
            var how   = core.DialogMappings.Resolve(state.Id, state.Location);

            if (how.NeedsPrompt)
            {
                await PromptForServerDialog(core, state);
                return;
            }
            if (!how.ShouldRender) return;

            // Lifecycle only moves an existing window; it never creates one.
            if (change.Kind == ServerDialogChangeKind.Closed)
            {
                factory.HideServerDialog(state.Id);
                return;
            }

            var vm = ServerDialogWindowFor(factory, state, how);
            _serverDialogPlacementKeys[state.Id] = PlacementKey(how);

            vm.SeparatorChar = core.Config.SeparatorChar;
            HookServerDialog(core, factory, vm);
            vm.Apply(state);

            if (change.Kind == ServerDialogChangeKind.Exposed && !how.CreateHidden)
                factory.ExposeServerDialog(state.Id);
        }
        catch (Exception ex)
        {
            // A dialog we cannot render must never take the session down.
            GameText.AddSystemLine(
                $"[dialogs] could not render '{change.DialogId}': {ex.Message}");
        }
    }

    /// <summary>
    /// Get (creating on first sight) a dialog's window under its resolved
    /// disposition, showing it only when that says to. AutoOpen off means
    /// populate silently and let the Window menu open it; DR having closed the
    /// dialog likewise shouldn't re-surface it. "Where DR suggests" reads the
    /// server's placement hints, "Existing window" goes beside the chosen
    /// window; "Its own window" keeps the right-column default. A quiet default
    /// (another character's injuries, public #263) is created hidden, not even
    /// shown the first time: the Healing window carries what it holds.
    /// </summary>
    internal static ServerDialogViewModel ServerDialogWindowFor(
        GenieDockFactory factory, ServerDialogState state, ServerDialogDisposition how)
    {
        var show      = how.AutoOpen && state.IsOpen;
        var placement = how.Mode switch
        {
            ServerDialogMode.WhereDrProposes =>
                ServerDialogPlacement.From(state.Location, state.Width, state.Height),
            ServerDialogMode.ExistingWindow  => ServerDialogPlacement.With(how.Target),
            _                                => ServerDialogPlacement.Default,
        };
        return factory.GetOrCreateServerDialog(state.Id, state.Title, show, placement,
                                               revealOnCreate: !how.CreateHidden);
    }

    /// <summary>Wire one dialog VM's outputs once: a resolved command goes
    /// through the normal user-command path (identical trust model to a
    /// <c>&lt;d cmd&gt;</c> link), a url: through the existing WebLinkSafety
    /// prompt.</summary>
    private void HookServerDialog(GenieCore core, GenieDockFactory factory, ServerDialogViewModel vm)
    {
        if (!_hookedServerDialogs.Add(vm.DialogId)) return;

        // Another character's injuries: merge the empath's own touch/perceive
        // readings, since DR's dialog filters by the viewer's display mode.
        if (vm.Bespoke is OtherInjuriesViewModel other)
        {
            other.AttachReadings(
                patient => core.State.PatientHealth.TryGetValue(patient, out var h) ? h : null,
                core.GameEvents.OfType<Genie.Core.Events.PatientHealthEvent>()
                    .Select(e => e.Health)
                    .ObserveOn(RxApp.MainThreadScheduler));
            // ...and hand it to the Healing window, which shows its bar and
            // buttons and right-click transfers for the same patient (public #263).
            Healing.AttachDialog(other);
        }

        vm.ActionRequested += action =>
        {
            switch (action.Kind)
            {
                case ServerDialogActionKind.GameCommand:
                    core.Commands.ProcessInput(action.Value);
                    break;
                case ServerDialogActionKind.WebLink:
                    Highlighting.DefaultHighlights.OnUrlClicked?.Invoke(action.Value);
                    break;
            }
        };

        vm.CloseRequested += () => factory.HideServerDialog(vm.DialogId);
    }

    /// <summary>
    /// Ask, once, where a newly described dialog should live. Claiming the
    /// prompt first is what keeps a burst of dialogData from stacking identical
    /// choosers; the window is modal to the main window but the game loop runs
    /// on regardless, and the engine keeps buffering this dialog's content.
    /// </summary>
    private async Task PromptForServerDialog(GenieCore core, ServerDialogState state)
    {
        if (!core.DialogMappings.TryClaimPrompt(state.Id)) return;

        var owner = (Avalonia.Application.Current?.ApplicationLifetime
                        as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is null) return;

        var prompt = new Views.ServerDialogPromptDialog(state);
        var mode   = await prompt.ShowDialog<ServerDialogMode?>(owner);

        if (mode is null or ServerDialogMode.AskLater)
        {
            core.DialogMappings.DeferForSession(state.Id);
            return;
        }

        core.DialogMappings.Set(new ServerDialogMapping
        {
            Id       = state.Id,
            Mode     = mode.Value,
            AutoOpen = prompt.AutoOpen,
            Title    = state.Title,
        });
        core.SaveDialogMappings();
        // Set raised DialogMappings.Changed, and ReapplyServerDialog renders
        // whatever accumulated while we were asking.
    }

    // ── Plugin / named-window routing ────────────────────────────────────────

    /// <summary>Wire the host's plugin-window seam to the dock factory. Both
    /// callbacks marshal to the UI thread — they fire from parser/plugin threads
    /// and mutate the dock tree.</summary>
    internal void AttachPluginWindows(GenieCore core)
    {
        // SetWindow(name, content) → replace the panel's contents (snapshot
        // style — how the Experience/Inventory plugins re-render).
        // #367: record which named windows are a plugin's, so the Window menu
        // can list them apart from script windows. Posted ahead of the write
        // that creates the panel (same UI-thread queue, same order).
        core.PluginWindowWritten += window =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (DockFactory is GenieDockFactory f && !string.IsNullOrWhiteSpace(window))
                    f.MarkPluginOwned(window);
            });

        core.SetPluginWindow += (window, content) =>
        {
            if (IsReservedWindow(window)) return;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (DockFactory is GenieDockFactory f)
                {
                    f.MarkPluginOwned(window);   // SetWindow is plugin/extension-only (#367)
                    f.GetOrCreatePluginWindow(window).SetContent(content);
                }
            });
        };

        // EchoToWindow(text, name, color) → append a line (log style). Also
        // covers script `#echo >name …`, which previously had no subscriber.
        // show:false — appended lines create the panel on first sight but must
        // not re-open it on every line if the user closed it.
        // A reserved name never spawns a duplicate plugin panel, but the text
        // must still land somewhere (Genie 4 never ate a directed echo):
        // stream names append to their buffers, everything else — main/game
        // plus the non-text panels (mapper, vitals, experience, …) — falls
        // back to the main game window, keeping the echo colour.
        core.EchoToWindow += (text, window, color) =>
        {
            var buf = window?.Trim().ToLowerInvariant() switch
            {
                "logons"       => StreamTabs.Logons,
                "talk"         => StreamTabs.Talk,
                "whispers"     => StreamTabs.Whispers,
                "thoughts"     => StreamTabs.Thoughts,
                "combat"       => StreamTabs.Combat,
                "familiar"     => StreamTabs.Familiar,
                "death"        => StreamTabs.Death,
                "assess"       => StreamTabs.Assess,
                "atmospherics" => StreamTabs.Atmospherics,
                "ooc"          => StreamTabs.Ooc,
                "conversation" => StreamTabs.Conversation,
                "group"        => StreamTabs.Group,
                "log"          => StreamTabs.Log,
                "itemlog"      => StreamTabs.ItemLog,
                _              => null,
            };
            if (buf is not null)
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (string.IsNullOrEmpty(color)) buf.Add(text);
                    else buf.AddColoredEcho(text, color);
                });
                return;
            }
            if (IsReservedWindow(window))
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (GameText.DisplaySettings?.ShowEchoText == false) return;
                    GameText.AddEcho(text, color, mono: false);
                });
                return;
            }
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (DockFactory is GenieDockFactory f)
                    f.GetOrCreatePluginWindow(window!, show: false).AppendLine(text, color);
            });
        };

        // #link [>window] {text} {command} → a clickable menu line. Clicking
        // runs {command} through the same OnLinkClicked → ProcessInput path the
        // game's own <d cmd> links use. A custom >window renders the link INTO
        // that window (next to its #echo text) so a mm_train-style menu is
        // self-contained; no/reserved/log target falls back to Main. (Stream
        // buffers — log/itemlog — can't render links, so those go to Main too.)
        core.EchoLinkLine += (text, command, window) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                var w = window?.Trim();
                if (!string.IsNullOrEmpty(w) &&
                    !w.Equals("main", StringComparison.OrdinalIgnoreCase) &&
                    !w.Equals("game", StringComparison.OrdinalIgnoreCase) &&
                    w.ToLowerInvariant() is not ("log" or "itemlog") &&
                    !IsReservedWindow(w) &&
                    DockFactory is GenieDockFactory f)
                {
                    f.GetOrCreatePluginWindow(w, show: false).AppendLink(text, command);
                    return;
                }
                GameText.AddLink(text, command);
            });

        // #img [>window] <file> (public #361). Genie 4's un-redirected #img went to
        // the Portrait window, replacing its picture, and fell back to Main when
        // Portrait was closed (FormMain.AddImage + FindIfClosed) — Portrait is
        // hidden by default, so a plain #img normally lands inline in Main.
        // >portrait / >scene name that panel explicitly, same fallback. A custom
        // >window gets an inline picture line (created hidden, like #echo);
        // main/game and the other reserved panels — stream windows included,
        // whose buffers can't draw pictures — fall back to Main, as #link does.
        core.EchoImageLine += request =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                var w = request.Window?.Trim();
                var portrait = string.IsNullOrEmpty(w) ||
                               w.Equals("portrait", StringComparison.OrdinalIgnoreCase) ||
                               w.Equals("scene", StringComparison.OrdinalIgnoreCase);
                var f = DockFactory as GenieDockFactory;
                if (portrait)
                {
                    if (f?.IsToolVisible("scene") == true) { Scene.ShowScriptImage(request.Path); return; }
                }
                else if (!w!.Equals("main", StringComparison.OrdinalIgnoreCase) &&
                         !w.Equals("game", StringComparison.OrdinalIgnoreCase) &&
                         !IsReservedWindow(w) && f is not null)
                {
                    f.GetOrCreatePluginWindow(w, show: false).AppendImage(request);
                    return;
                }
                GameText.AddImage(request);
            });

        // #clear [>window] → empty a window. No target clears Main; a custom
        // >window clears that plugin/menu window (mm_train redraws its menu with
        // "#clear >Menu" before rebuilding). Reserved built-in panels are left
        // alone; log/itemlog clear their line buffers.
        core.ClearWindow += window =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                var w = window?.Trim();
                if (string.IsNullOrEmpty(w) ||
                    w.Equals("main", StringComparison.OrdinalIgnoreCase) ||
                    w.Equals("game", StringComparison.OrdinalIgnoreCase))
                { GameText.Clear(); return; }

                switch (w.ToLowerInvariant())
                {
                    case "log":     StreamTabs.Log.Lines.Clear();     return;
                    case "itemlog": StreamTabs.ItemLog.Lines.Clear(); return;
                }
                if (IsReservedWindow(w)) return;
                if (DockFactory is GenieDockFactory f)
                    f.GetOrCreatePluginWindow(w, show: false).Clear();
            });

        // #window <add|open|show|close|hide|remove|clear> "name" → named-window
        // lifecycle for menu scripts (mm_train adds+opens a window, writes to it,
        // then removes it). add/open/show create + reveal the panel; close/hide/
        // remove hide it; clear empties it. A reserved built-in name operates on
        // the real panel via its dock-tool id — `#window show Assess` (uber.cmd)
        // must reveal the Assess stream window, not spawn an empty duplicate
        // plugin panel (and must still work to REopen one the user closed).
        // Only main/game stays untouchable (BuiltInWindowToolId → null).
        core.WindowCommandRequested += (sub, window) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                var w = window?.Trim();
                if (string.IsNullOrEmpty(w) || DockFactory is not GenieDockFactory f)
                    return;
                if (IsReservedWindow(w))
                {
                    if (BuiltInWindowToolId(w) is not string toolId) return;
                    switch (sub.Trim().ToLowerInvariant())
                    {
                        case "add":
                        case "open":
                        case "show":
                            f.SetToolVisibility(toolId, true);
                            break;
                        case "close":
                        case "hide":
                        case "remove":
                            f.SetToolVisibility(toolId, false);
                            break;
                        case "clear":
                            switch (toolId)
                            {
                                case "log":     StreamTabs.Log.Lines.Clear();     break;
                                case "itemlog": StreamTabs.ItemLog.Lines.Clear(); break;
                            }
                            break;
                    }
                    return;
                }
                switch (sub.Trim().ToLowerInvariant())
                {
                    case "add":
                    case "open":
                    case "show":
                        f.GetOrCreatePluginWindow(w, show: true);
                        break;
                    case "clear":
                        f.GetOrCreatePluginWindow(w, show: false).Clear();
                        break;
                    case "close":
                    case "hide":
                    case "remove":
                        f.SetToolVisibility(GenieDockFactory.PluginWindowId(w), false);
                        break;
                }
            });

        // #comment <window> <text> (#179): annotate a panel's title bar, e.g.
        // `#comment Room 69. 120` → "Room (69. 120)". Blank text clears it.
        core.WindowCommentRequested += (window, comment) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (DockFactory is GenieDockFactory f)
                    f.SetWindowComment(window?.Trim() ?? "", comment ?? "");
            });
    }
}
