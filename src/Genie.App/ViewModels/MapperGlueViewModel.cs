using System.Reactive;
using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Genie.App.Diagnostics;
using Genie.App.Settings;
using Genie.Core;
using ReactiveUI;

namespace Genie.App.ViewModels;

/// <summary>
/// The mapper glue around <see cref="MapperViewModel"/>, extracted verbatim
/// from <see cref="MainWindowViewModel"/> (public #606, mapper slice): the
/// <c>#mapper</c> command-bar dispatcher, the Maps-directory menu actions
/// (change + open folder), the Cross-Zone Connections editor launch, and the
/// map-canvas dialog round-trips (Edit Exit, Link Rooms) that
/// <see cref="MapperViewModel"/> raises as events.
/// </summary>
/// <remarks>
/// What is deliberately NOT here: <see cref="MapperViewModel"/> itself (the
/// map canvas/zone state — this type only glues it to the host), the Mapper's
/// dock/float behaviour (<c>ToggleMapperCommand</c>, <c>FloatMapperAfterLayout</c>,
/// <c>PendingMapperFloat</c> — layout work, and the headless suite executes the
/// toggle on the host), the constructor-time Mapper setup (directories, presets,
/// display attach), and the <c>automapper.panel</c> preset/layout colour sync.
/// </remarks>
public sealed class MapperGlueViewModel
{
    private readonly Func<GenieCore?>      _coreF;
    private readonly Action<string, string> _openFolder;
    private readonly Func<PathSettings>    _paths;
    private readonly string                _pathsPath;

    private MapperViewModel   Mapper   { get; }
    private GameTextViewModel GameText { get; }

    /// <summary>The live core — same-named shim so moved bodies stay verbatim.</summary>
    private GenieCore? _core => _coreF();

    /// <summary>The host's path settings — same-named shim so moved bodies stay verbatim.</summary>
    private PathSettings Paths => _paths();

    public MapperGlueViewModel(
        Func<GenieCore?>       core,
        MapperViewModel        mapper,
        GameTextViewModel      gameText,
        Action<string, string> openFolder,
        Func<PathSettings>     paths,
        string                 pathsPath)
    {
        _coreF      = core;
        Mapper      = mapper;
        GameText    = gameText;
        _openFolder = openFolder;
        _paths      = paths;
        _pathsPath  = pathsPath;

        // File -> Cross-Zone Connections...
        // Opens the meta-graph editor where users curate transit links
        // between zones (boats, climb-walls, etc.). The file lives at
        // {MapsDirectory}/ZoneConnections.xml — same dir as the zone
        // XMLs, so the community Maps repo absorbs it on `git pull`.
        ZoneConnectionsCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            var mapsDir = Mapper.MapsDirectory;
            if (string.IsNullOrWhiteSpace(mapsDir))
            {
                GameText.AddSystemLine("[mapper] No Maps directory set — pick one via File → Change Maps Directory first.");
                return;
            }
            var repo = new Genie.Core.Mapper.ZoneConnectionsRepository(
                System.IO.Path.Combine(mapsDir, "ZoneConnections.xml"));
            var vm = new ZoneConnectionsViewModel(repo, mapsDir);
            await ShowZoneConnectionsDialog.Handle(vm);
        });

        SetMapsDirectoryCommand = ReactiveCommand.CreateFromTask(SetMapsDirectoryAsync);
        OpenMapsFolderCommand   = ReactiveCommand.Create(OpenMapsFolder);
    }

    public Interaction<EditExitViewModel, bool>        ShowEditExitDialog        { get; } = new();
    public Interaction<LinkRoomsViewModel, bool>       ShowLinkRoomsDialog       { get; } = new();
    public Interaction<ZoneConnectionsViewModel, Unit> ShowZoneConnectionsDialog { get; } = new();

    public ReactiveCommand<Unit, Unit> ZoneConnectionsCommand  { get; }

    /// <summary>
    /// File → Maps Directory... — opens a folder picker so the user can point
    /// Genie at a different Maps location, e.g. their own <c>git clone</c> of
    /// GenieClient/Maps. Persists to <c>paths.json</c>, then re-scans the new
    /// directory for zones and rebuilds the auto-detect server-id index.
    /// </summary>
    public ReactiveCommand<Unit, Unit> SetMapsDirectoryCommand { get; }

    /// <summary>
    /// File → Open Maps Folder — opens the CURRENT Maps directory in the OS
    /// file browser so the user can see their XML zone files directly.
    /// Complements <see cref="SetMapsDirectoryCommand"/> (which is for
    /// *changing* the directory, not viewing it — a folder picker hides
    /// files which surprised users who clicked it expecting to see maps).
    /// </summary>
    public ReactiveCommand<Unit, Unit> OpenMapsFolderCommand   { get; }

    /// <summary>The core- and Mapper-event glue, subscribed once when the
    /// persistent core is built (the host's WireCore).</summary>
    internal void AttachCore(GenieCore core)
    {
        // #goto / #go2 … from the command bar or a script — resolve the room
        // against the active zone and start an attended walk. UI-thread-bound
        // because it touches the mapper VM + AutoWalk timer state.
        core.MapperGotoRequested     += args =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => Mapper.GotoByName(args));

        // #mapper save/load/clear/zone/color/allowdupes/record (#146) — reset is
        // handled in Core; the rest touch the mapper VM (zone files, canvas
        // colours), so run on the UI thread.
        core.MapperCommandRequested  += args =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() => HandleMapperCommand(args));

        // Mapper Edit-Exit requests — user right-clicks a map node, picks
        // "Edit Exit ▶ {verb}". MapperViewModel raises the event, we open
        // the dialog, and on save we ask the mapper to persist the zone.
        Mapper.EditExitRequested += (node, exit) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
            {
                var fromTitle = node.Title;
                var toTitle   = exit.DestinationId.HasValue
                                && core.AutoMapper.ActiveZone.Nodes.TryGetValue(exit.DestinationId.Value, out var toNode)
                    ? toNode.Title
                    : "(unknown)";
                var editVm = new EditExitViewModel(exit, fromTitle, toTitle);
                var ok = await ShowEditExitDialog.Handle(editVm);
                if (ok) Mapper.SaveCurrentZone();
            });

        // Mapper "Link to…": the target room was picked — ask for the command(s),
        // then create the link. The zone stays unsaved until the user saves.
        Mapper.LinkRoomsRequested += (from, to) =>
            Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
            {
                var dlg = new LinkRoomsViewModel($"#{from.Id}  {from.Title}", $"#{to.Id}  {to.Title}");
                if (await ShowLinkRoomsDialog.Handle(dlg))
                    Mapper.ApplyLink(from, to, dlg.Verb, dlg.AddReturn, dlg.ReturnVerb);
                else
                    Mapper.BeginLinkCommand.Execute(null).Subscribe();
            });
    }

    private void OpenMapsFolder()
    {
        var dir = Mapper.MapsDirectory;
        if (string.IsNullOrWhiteSpace(dir))
        {
            ErrorLog.Log("OpenMapsFolder", new InvalidOperationException(
                "Maps directory is not configured."));
            return;
        }

        // First-run users typically haven't pulled the Maps repo yet, so
        // OpenFolder creates the configured directory when missing.
        _openFolder(dir, "OpenMapsFolder");
    }

    private async Task SetMapsDirectoryAsync()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return;
        if (desktop.MainWindow?.StorageProvider is not { } sp) return;

        IStorageFolder? startLocation = null;
        if (Directory.Exists(Mapper.MapsDirectory))
        {
            try   { startLocation = await sp.TryGetFolderFromPathAsync(Mapper.MapsDirectory); }
            catch { /* picker just falls back to its default location */ }
        }

        var picked = await sp.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title              = "Choose Maps directory",
            AllowMultiple      = false,
            SuggestedStartLocation = startLocation,
        });

        var folder = picked?.FirstOrDefault();
        if (folder is null) return;

        var path = folder.Path.LocalPath;
        if (string.IsNullOrWhiteSpace(path)) return;

        Paths.MapsDirectory = path;
        try   { Paths.Save(_pathsPath); }
        catch (Exception ex) { ErrorLog.Log("SaveMapsDirectory", ex); }

        // Re-point the Mapper VM and re-scan. RefreshAvailableZones runs on the
        // current (UI) thread and is cheap; RebuildServerIdIndexAsync kicks
        // off a background scan. Both fire off the MapsDirectory change so
        // the auto-zone-detect index stays in sync with the new location.
        Mapper.MapsDirectory = path;
        Mapper.OnMapsDirectoryChanged();
    }

    // ── #mapper command bar handler ─────────────────────────────────────────

    /// <summary>#mapper save/load/clear/zone/color/allowdupes/record/path (#146, #498),
    /// dispatched on the UI thread from the command engine (`reset` is handled in
    /// Core). Unknown subcommands echo usage; nothing reaches the game.</summary>
    internal void HandleMapperCommand(string args)
    {
        void Echo(string m) => GameText.AddSystemLine(m);
        var parts = (args ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var sub   = parts.Length > 0 ? parts[0].ToLowerInvariant() : "";

        switch (sub)
        {
            case "save":
                Mapper.SaveCurrentZone();
                Echo($"[mapper] {Mapper.LoadStatus}");
                break;

            case "load":
                var reloaded = Mapper.ReloadActiveZone();
                Echo(reloaded is null ? "[mapper] No zone loaded." : $"[mapper] Reloaded {reloaded}.");
                break;

            // Second half of `#mapper reset` (Core already re-resolved the room).
            // Reload the zone from disk so arcs lost in memory come back — unless
            // Record mode holds unsaved work in memory (MapperViewModel decides).
            case "reset":
                if (Mapper.ReloadForReset() is { } resetMsg) Echo(resetMsg);
                break;

            case "clear":
                Mapper.ClearActiveZone();
                Echo("[mapper] Current zone cleared in memory — #mapper save to persist, or #mapper load to undo.");
                break;

            case "zone":
                if (parts.Length > 1)
                {
                    var target = string.Join(" ", parts.Skip(1));
                    Echo(Mapper.SwitchZone(target)
                        ? $"[mapper] Zone: {Mapper.ZoneName} (id {Mapper.DisplayedZoneId})"
                        : $"[mapper] No zone matching '{target}'.");
                }
                // DisplayedZoneId, not CurrentZoneId: this reports the map that
                // is loaded, and CurrentZoneId is deliberately held at the
                // character's zone while browsing (#273).
                else Echo($"[mapper] Current zone: {Mapper.ZoneName} (id {Mapper.DisplayedZoneId})");
                break;

            case "color":
            case "colour":
                HandleMapperColor(parts, Echo);
                break;

            case "allowdupes":
                var dup = parts.Length > 1 ? ParseOnOff(parts[1], Mapper.AllowDuplicate) : !Mapper.AllowDuplicate;
                Mapper.AllowDuplicate = dup;
                Echo($"[mapper] Allow duplicate rooms: {(dup ? "on" : "off")}");
                break;

            case "record":
                // Record (auto-map as you walk) = `automapperrecord`; `automapper`
                // is the mapper's on/off switch, as in Genie 4 (#401).
                var rec = parts.Length > 1 ? ParseOnOff(parts[1], _core!.Config.AutoMapperRecord) : !_core!.Config.AutoMapperRecord;
                _core.Config.SetSetting("automapperrecord", rec.ToString(), showException: false);
                Echo($"[mapper] Record (auto-map as you walk): {(rec ? "on" : "off")}");
                break;

            // Room tags — the write path for #goto @tag. `#mapper tag add bank`
            // tags the current room; `#mapper tags` lists the zone's tags.
            case "tag":
                Echo(Mapper.TagCommand(parts.Length > 1 ? parts[1] : "",
                                       parts.Length > 2 ? string.Join(" ", parts.Skip(2)) : ""));
                break;
            case "tags":
                Echo(Mapper.TagCommand("zone", ""));
                break;

            // Genie 4 `#automapper note <text>` (and its label/notes/labels
            // aliases): append a #goto note to the current room; bare = list.
            case "note": case "notes": case "label": case "labels":
                Echo(Mapper.NoteCommand(RestAfterFirstToken(args)));
                break;

            // Genie 4 `#mapper path <id>`: the path to a room, into $mapperpath (#498).
            case "path":
                Echo(Mapper.PathCommand(parts.Length > 1 ? parts[1] : ""));
                break;

            // Return portals (a connection marked "returns you to where you came from"):
            // show where each would take you now, or forget the remembered origins.
            case "portal": case "portals":
                if (parts.Length > 1 && parts[1].Equals("clear", StringComparison.OrdinalIgnoreCase))
                {
                    Mapper.PortalOrigins.Clear();
                    Echo("[mapper] Portal origins cleared.");
                }
                else if (Mapper.PortalOrigins.Origins.Count == 0)
                    Echo("[mapper] No portal origin remembered — a return portal is used only after you enter a zone through a portal.");
                else
                    foreach (var kv in Mapper.PortalOrigins.Origins)
                        Echo($"[mapper] Return portal in {kv.Key} → {kv.Value.Zone} room {kv.Value.Room}");
                break;

            // ── Genie 4's other #mapper subcommands (public #610) ────────────
            // Each has an answer of its own, so a trigger or alias imported
            // from Genie 4 says what to do instead of printing the usage line.

            // Server room ids the mapper is sure of, for the map files (public #499).
            case "ids":
                foreach (var line in Mapper.IdsCommand(parts.Length > 1 ? parts[1] : "")) Echo(line);
                break;

            // Place the character in a room by hand.
            case "roomid":
                Echo(Mapper.RoomIdCommand(parts.Length > 1 ? parts[1] : ""));
                break;

            // Genie 4 walked from #mapper too; Genie 5's walk is #goto.
            case "goto": case "go": case "g": case "walk": case "walkto":
                if (_core is { Config.AutoMapper: false }) { Echo(Genie.Core.Mapper.AutoMapperEngine.DisabledMessage); break; }
                if (parts.Length > 1) Mapper.GotoByName(RestAfterFirstToken(args));
                else Echo("[mapper] Usage: #goto <room id | label | title | @tag>");
                break;

            // Genie 4 read and set these; Genie 5 reads them, and `zone` switches maps.
            case "zoneid": case "id": case "zonename": case "name":
                Echo(parts.Length > 1
                    ? $"[mapper] #mapper {sub} does not rename a map in Genie 5. This one is {Mapper.ZoneName} (id {Mapper.DisplayedZoneId}); " +
                      "#mapper zone <id|name> shows another."
                    : $"[mapper] Current zone: {Mapper.ZoneName} (id {Mapper.DisplayedZoneId})");
                break;

            case "debug":
                var dbg = parts.Length > 1 ? ParseOnOff(parts[1], _core!.Config.MapperDebug) : !_core!.Config.MapperDebug;
                _core.Config.SetSetting("mapperdebug", dbg.ToString(), showException: false);
                Echo($"[mapper] Debug trace: {(dbg ? "on" : "off")} (#config mapperdebug)");
                break;

            case "lock": case "locknodes":
                Mapper.LockPositions = parts.Length > 1 ? ParseOnOff(parts[1], Mapper.LockPositions) : !Mapper.LockPositions;
                Echo($"[mapper] Lock room positions: {(Mapper.LockPositions ? "on" : "off")}");
                break;

            case "snap":
                Mapper.SnapToGrid = parts.Length > 1 ? ParseOnOff(parts[1], Mapper.SnapToGrid) : !Mapper.SnapToGrid;
                Echo($"[mapper] Snap to grid: {(Mapper.SnapToGrid ? "on" : "off")}");
                break;
            case "show": case "hide":
                Echo($"[mapper] #mapper {sub} is not in Genie 5: the map is a docked panel, opened and closed like the other panels.");
                break;
            case "find": case "locate":
                Echo($"[mapper] #mapper {sub} is not in Genie 5. #goto <title> walks to a room on this map by its title, and the mapper changes to the right map by itself when you arrive somewhere.");
                break;
            case "select":
                Echo("[mapper] #mapper select is not in Genie 5: select rooms on the map with the mouse.");
                break;
            case "delete":
                Echo("[mapper] #mapper delete is not in Genie 5: in Edit mode, select the room on the map and press Delete. It is left out of #mapper so a trigger cannot remove rooms.");
                break;
            case "timeout":
                Echo("[mapper] #mapper timeout is not in Genie 5: a walk waits for each room to arrive and has no timeout to set.");
                break;
            case "level": case "zoom":
                Echo($"[mapper] #mapper {sub} did nothing in Genie 4 and does nothing here.");
                break;

            default:   // includes Genie 4's `help`
                Echo("[mapper] Usage: #mapper reset | save | load | clear | zone [<id|name>] | roomid [<room id>] | ids [save] | " +
                     "color <colour> | color <bg|text> <colour> | allowdupes [on|off] | record [on|off] | lock [on|off] | snap [on|off] | " +
                     "tag add|remove <tag> | tag list | tags | note [<text>] | path <room id> | portal [clear] | debug [on|off]");
                break;
        }
    }

    private void HandleMapperColor(string[] parts, Action<string> echo)
    {
        // Genie 4's form, one argument: colour the room you are in (public #610).
        if (parts.Length == 2) { echo(Mapper.RoomColorCommand(parts[1])); return; }
        if (parts.Length < 3) { echo("[mapper] Usage: #mapper color <colour> | #mapper color <bg|text> <colour>"); return; }
        if (!Avalonia.Media.Color.TryParse(parts[2], out var c)) { echo($"[mapper] Not a colour: {parts[2]}"); return; }
        switch (parts[1].ToLowerInvariant())
        {
            case "bg": case "background": Mapper.MapBackground = c; echo($"[mapper] Map background: {parts[2]}"); break;
            case "text": case "fg": case "foreground": Mapper.MapTextColor = c; echo($"[mapper] Map text colour: {parts[2]}"); break;
            default: echo("[mapper] Usage: #mapper color <bg|text> <colour>"); break;
        }
    }

    /// <summary>Everything after the first whitespace-delimited token of
    /// <paramref name="args"/>, original spacing and case intact — for
    /// subcommands whose argument is free text (a room note).</summary>
    private static string RestAfterFirstToken(string? args)
    {
        var s = (args ?? string.Empty).TrimStart();
        var cut = s.IndexOfAny(new[] { ' ', '\t' });
        return cut < 0 ? string.Empty : s[(cut + 1)..].Trim();
    }

    /// <summary>Parse an on/off/toggle flag argument; anything unrecognised toggles.</summary>
    private static bool ParseOnOff(string token, bool current) => token.ToLowerInvariant() switch
    {
        "on" or "true" or "yes" or "1"  => true,
        "off" or "false" or "no" or "0" => false,
        _                               => !current,
    };
}
