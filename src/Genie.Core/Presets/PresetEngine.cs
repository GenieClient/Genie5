namespace Genie.Core.Presets;

public sealed class PresetEngine
{
    private readonly Dictionary<string, PresetRule> _presets = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyDictionary<string, PresetRule> Presets => _presets;

    public PresetEngine() { SetDefaults(); }

    /// <summary>
    /// Genie 4 / DR-Wrayth default preset palette. IDs match what the parser
    /// and AutoMapper emit so user themes can override per-token colours.
    /// </summary>
    public void SetDefaults()
    {
        // ── Game text streams ───────────────────────────────────────────────
        Set("roomdesc",         "Silver");
        Set("roomname",         "#FF8000");
        Set("speech",           "Lime");
        Set("whispers",         "Magenta");
        Set("thoughts",         "Cyan");
        Set("creatures",        "Gold");      // MonsterBold (#131) — bright gold, Wrayth/Genie 3-4 look
        Set("familiar",         "PaleGreen");
        Set("inputuser",        "Yellow");
        Set("inputother",       "GreenYellow");
        Set("scriptecho",       "Cyan");
        // Clickable links (public #396 — formerly hardcoded in DefaultHighlights).
        // Genie 5 additions: Genie 4 had no link colours. "Default" = text colour.
        Set("link",             "#80C0FF");   // <d cmd> game-command links
        Set("url",              "#8CD8A8");   // <a href> external URLs

        // ── Status bars ─────────────────────────────────────────────────────
        // Vitals bars (public #406): Genie 4's stock values (Lists/Globals.cs
        // SetDefaultPresets). Foreground = fill; background = the bar's label
        // text (public #461), none by default so the label keeps its own colour.
        Set("health",           "Maroon");
        Set("mana",             "Navy");
        Set("stamina",          "Green");
        Set("spirit",           "Purple");
        Set("concentration",    "Navy");
        // Each bar's track and border (Genie 5, #461; Genie 4 used the bar
        // preset's background). "Default" leaves the bar's normal track.
        foreach (var bar in VitalsPresets.All)
            Set(VitalsPresets.TrackOf(bar), "Default");
        // Roundtime countdown bar (public #404): Genie 4's stock MediumBlue fill,
        // no track.
        Set("roundtime",        "MediumBlue");
        // Roundtime badge (Genie 5, #404): the red Badge / Countdown Badge.
        // Foreground = the countdown fill, background = the badge. The border
        // is drawn between the two. Stock = the badge's original reds.
        Set("roundtime.badge",  "#A03030",  "#5A1A1A");
        Set("castbar",          "Magenta");

        // ── AutoMapper overlay ──────────────────────────────────────────────
        Set("automapper.line",      "Black", "White");
        Set("automapper.lineclimb", "Green", "White");
        Set("automapper.linego",    "Blue",  "White");
        Set("automapper.linestump", "Cyan",  "White");
        Set("automapper.node",      "White", "White");
        // "Mapped exits:" / "Mapped directions:" in the game window (#497):
        // Genie 4's fixed Cyan, now a preset so it can be recoloured.
        Set("automapper.exits",     "Cyan");
        // Session Insights "[advisor]" lines in the game window.
        Set("advisor",              "Gold");
        Set("automapper.panel",     "Black", "PaleGoldenrod");
        Set("automapper.path",      "Green", "LightGreen");

        // ── UI chrome (public #406) ─────────────────────────────────────────
        // Genie 4's stock values here (Black on #EEEEEE, White input, Silver
        // buttons, LightBlue hover/tick) were the Windows system chrome
        // colours. Genie 5's chrome comes from the theme, so the stock value
        // is "Default": follow the theme. A colour set here (Presets tab,
        // #preset, a Genie 4 import) paints that surface over the theme
        // (Controls/PresetChrome.cs). Picking a theme sets them back to Default.
        Set("ui.button",         "Default");
        Set("ui.menu",           "Default");
        Set("ui.menu.checked",   "Default");
        Set("ui.menu.highlight", "Default");
        Set("ui.status",         "Default");
        Set("ui.textbox",        "Default");
        Set("ui.window",         "Default");
    }

    private void Set(string id, string fg, string bg = "", bool highlightLine = false)
        => _presets[id] = new PresetRule
        {
            Id = id, ForegroundColor = fg, BackgroundColor = bg, HighlightLine = highlightLine,
            // Seeded defaults are app-wide: tag Global so a #257 split-save
            // writes them to the shared file, not into every profile.
            Scope = Persistence.RuleScope.Global,
        };

    /// <summary>Raised after any preset is applied or the palette is reset —
    /// a typed <c>#preset</c>, <c>#preset load</c>/<c>reset</c>, a picker, a
    /// profile load. Genie 4 repaints on a typed <c>#preset</c>
    /// (Command.cs EventPresetChanged → FormMain.PresetChanged); UI that paints
    /// from presets (bars, map, chrome) listens here. May be raised off the UI
    /// thread and many times in a row during a load, so listeners marshal and
    /// coalesce.</summary>
    public event Action? Changed;

    public void Apply(PresetRule rule)      { _presets[rule.Id] = rule; Changed?.Invoke(); }
    public void ResetToDefaults()           { _presets.Clear(); SetDefaults(); Changed?.Invoke(); }
    public PresetRule? Get(string id)       => _presets.TryGetValue(id, out var r) ? r : null;
    public string GetForeground(string id)  => _presets.TryGetValue(id, out var r) ? r.ForegroundColor : "Default";
    public string GetBackground(string id)  => _presets.TryGetValue(id, out var r) ? r.BackgroundColor : string.Empty;
    public bool GetHighlightLine(string id) => _presets.TryGetValue(id, out var r) && r.HighlightLine;
}
