using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Genie.Core.Diagnostics;
using Genie.Core.Events;
using Genie.Core.Highlights;

namespace Genie.App.Highlighting;

/// <summary>
/// Resolves how incoming game text is coloured: player names, MonsterBold, the
/// user's highlight rules and the preset palette, plus clickable link spans.
///
/// <para>There are no built-in colour rules (public #396). Genie 3/4 coloured
/// only what the game styled and what the user configured; text nothing claims
/// keeps the window's normal foreground. Every colour applied here comes from
/// a user-editable source — name / highlight rules or a preset.</para>
/// </summary>
public static partial class DefaultHighlights
{

    /// <summary>
    /// Click dispatcher for &lt;d cmd&gt; links. Set by <c>MainWindowViewModel</c>
    /// at connect time so this static tokenizer doesn't need a GenieCore
    /// reference. Null until first connect, in which case the link still
    /// renders as styled but click is a no-op.
    /// <para>
    /// Signature is <c>(cmd, displayText)</c>: <c>cmd</c> is the value the
    /// server expects (with item-exist-IDs like <c>get #49489411 in
    /// #49489410</c>), <c>displayText</c> is the friendly text the user saw
    /// on screen (<c>a tapered cutlass</c>). The handler echoes <c>displayText</c>
    /// to the Game window so the player sees a readable echo instead of the
    /// raw IDs.
    /// </para>
    /// </summary>
    public static System.Action<string, string>? OnLinkClicked;

    /// <summary>
    /// Click dispatcher for <c>&lt;a href&gt;</c> URL links. Set by
    /// <c>MainWindowViewModel</c> at connect time. Passed the URL string —
    /// handler is expected to launch the OS-default browser
    /// (<c>Process.Start(url, UseShellExecute=true)</c>). Null until first
    /// connect; in that case the URL still renders styled but click is a no-op.
    /// </summary>
    public static System.Action<string>? OnUrlClicked;

    /// <summary>
    /// Sound dispatcher for highlight SFX. Set by <c>MainWindowViewModel</c> at
    /// connect time to route to <c>GenieCore.PlaySound</c> (which applies the
    /// PlaySounds gate + SoundDir resolution). Invoked once per line that a
    /// sound-carrying highlight matches. Null until connect → no sound.
    /// </summary>
    public static System.Action<string>? OnHighlightSound;

    /// <summary>
    /// TTS dispatcher for per-highlight speak. Set by <c>MainWindowViewModel</c>
    /// at connect time to route to the TTS engine at high priority (a speak-
    /// flagged highlight is a hand-picked alert, so it barges in over stream
    /// read-aloud). Invoked once per line a speak-carrying highlight matches,
    /// with the text to say. Null until connect → silent.
    /// </summary>
    public static System.Action<string>? OnHighlightSpeak;

    /// <summary>
    /// Master toggle that mirrors <c>GenieConfig.ShowLinks</c>. When false,
    /// link spans render as ordinary text (no underline, no cursor change,
    /// no click handler) — useful for users who find the underlines noisy.
    /// </summary>
    public static bool LinksEnabled = true;

    /// <summary>
    /// MonsterBold (#131). When true, DR's &lt;pushBold&gt; spans (creature names,
    /// combat hits) render bold + the <c>creatures</c> preset colour; when false
    /// they render as plain text. Mirrors <see cref="Genie.Core.Config.GenieConfig.MonsterBold"/>
    /// — set at connect (like <see cref="LinksEnabled"/>) and live from the
    /// Presets panel's MonsterBold checkbox. Gates the per-char bold mask below,
    /// so the whole effect (weight + colour) toggles from this one flag.
    /// </summary>
    public static bool MonsterBoldEnabled = true;

    /// <summary>Preset ids for link colours (public #396): <c>link</c> for game-command
    /// <c>&lt;d cmd&gt;</c> links, <c>url</c> for external <c>&lt;a href&gt;</c> links.</summary>
    public const string LinkPresetId = "link";
    public const string UrlPresetId  = "url";

    /// <summary>Stock palette used before a session connects (no
    /// <see cref="PresetEngine"/> yet), so link colours still come from the
    /// preset defaults rather than a second hardcoded copy.</summary>
    private static readonly Genie.Core.Presets.PresetEngine StockPresets = new();

    /// <summary>The foreground a link span paints with — the <c>link</c> preset for
    /// game-command links, the <c>url</c> preset for external URLs. Null when the
    /// preset is "Default"/unset: the link then keeps the surrounding text colour
    /// (still underlined). Shared with the AvaloniaEdit renderer's link element
    /// (<c>Controls.GameLinkGenerator</c>) so both paths colour links identically.</summary>
    internal static IBrush? LinkForeground(bool isUrl)
        => GetUserBrush(ThemedForeground(PresetEngine ?? StockPresets, isUrl ? UrlPresetId : LinkPresetId));

    /// <summary>
    /// The active theme's colours for the game-text presets (public #554), by
    /// preset id — set by <c>ThemeService</c> on every apply. Empty or null:
    /// stock colours.
    /// </summary>
    public static IReadOnlyDictionary<string, string>? ThemeTextColours { get; set; }

    /// <summary>
    /// The colour a preset paints with: its own, except that a preset still at
    /// its stock colour takes the theme's colour for it, when the theme has
    /// one. The stock text colours were picked for a dark panel (Silver room
    /// descriptions, Lime speech) and are unreadable on a light one; a colour
    /// the player chose is never replaced (#554).
    /// </summary>
    internal static string ThemedForeground(Genie.Core.Presets.PresetEngine presets, string presetId)
    {
        var colour = presets.GetForeground(presetId);
        if (ThemeTextColours is { Count: > 0 } theme && theme.TryGetValue(presetId, out var themed)
            && IsStockColour(presetId, colour))
            return themed;
        return colour;
    }

    /// <summary>Whether <paramref name="colour"/> is the preset's stock colour,
    /// by name or by value (<c>Silver</c> = <c>#C0C0C0</c>).</summary>
    private static bool IsStockColour(string presetId, string colour)
    {
        var stock = StockPresets.GetForeground(presetId);
        if (string.Equals(stock, colour.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
        return Avalonia.Media.Color.TryParse(stock, out var a) && Avalonia.Media.Color.TryParse(colour.Trim(), out var b)
            && a == b;
    }

    // ── Tokenizer ─────────────────────────────────────────────────────────────

    // ── User-rule brush cache (parsed hex → IBrush) ──────────────────────────
    // User-defined rules supply colours as hex strings; parse once and reuse.
    private static readonly Dictionary<string, IBrush> UserBrushCache = new(StringComparer.OrdinalIgnoreCase);

    private static IBrush? GetUserBrush(string hex)
    {
        if (string.IsNullOrEmpty(hex)) return null;
        if (UserBrushCache.TryGetValue(hex, out var brush)) return brush;
        if (!Avalonia.Media.Color.TryParse(hex, out var c)) return null;
        brush = new SolidColorBrush(c);
        UserBrushCache[hex] = brush;
        return brush;
    }

    /// <summary>
    /// Active session's preset palette (<c>roomDesc</c>, <c>whisper</c>,
    /// <c>speech</c> … → colour). Set by <c>MainWindowViewModel</c> at connect,
    /// like <see cref="UserHighlights.Engine"/>. When set, <see cref="Tokenize"/>
    /// colours each line's preset spans as the BASE colour (highlights win on
    /// top). Null when no session is connected.
    /// </summary>
    public static Genie.Core.Presets.PresetEngine? PresetEngine { get; set; }

    /// <summary>
    /// The MonsterBold colour — the <c>creatures</c> preset resolved to a brush,
    /// or null when the preset is "Default"/unset (weight-only bold). The ONE
    /// source of truth for creature colouring (#236): the Main-window MonsterBold
    /// layer above and the Mobs panel's default row foreground both read it, so
    /// editing the preset moves every window together. Live updates ride
    /// <see cref="UserHighlights.RulesChanged"/> (the Presets panel fires it).
    /// </summary>
    public static IBrush? CreaturesPresetBrush =>
        PresetEngine is { } p ? GetUserBrush(ThemedForeground(p, "creatures")) : null;

    /// <summary>A preset's foreground as a brush, or null when there is no preset
    /// engine yet or the preset is "Default"/unparseable (caller keeps its own
    /// default colour). Used for whole-line preset colours such as the echo
    /// presets <c>inputuser</c> / <c>inputother</c> / <c>scriptecho</c> (#406).</summary>
    public static IBrush? PresetForeground(string presetId) =>
        PresetEngine is { } p ? GetUserBrush(ThemedForeground(p, presetId)) : null;

    /// <summary>The preset's background as a brush, or null when it has none
    /// (or no session engine is set). Used for the cast and roundtime bars'
    /// track (#406) and the vitals bars' label text (#461).</summary>
    public static IBrush? PresetBackground(string presetId) =>
        PresetEngine is { } p ? GetUserBrush(p.GetBackground(presetId)) : null;

    /// <summary>
    /// Active session's player-name highlight engine (#154). Set by
    /// <c>MainWindowViewModel</c> at connect, like <see cref="PresetEngine"/>.
    /// When set, <see cref="Tokenize"/> paints each name rule's foreground /
    /// background over its match positions as its own colour layer. Null when no
    /// session is connected. Repaint of already-visible lines is driven by
    /// <see cref="UserHighlights.RulesChanged"/> (the Names panel fires it).
    /// </summary>
    public static NameHighlightEngine? NameEngine { get; set; }

    /// <summary>Map an XML preset id to its palette key. The lookup is
    /// case-insensitive (so <c>roomDesc</c>→<c>roomdesc</c>, <c>roomName</c>→
    /// <c>roomname</c> resolve directly). DR emits a few preset ids in the
    /// singular while <see cref="Genie.Core.Presets.PresetEngine"/> keys them in
    /// the plural — <c>whisper</c>→<c>whispers</c> and <c>thought</c>→
    /// <c>thoughts</c> — so those two are remapped here. Without the thought
    /// mapping the thoughts stream rendered with the default colour instead of
    /// its palette colour.</summary>
    private static string MapPresetKey(string xmlId) => xmlId.ToLowerInvariant() switch
    {
        "whisper" => "whispers",
        "thought" => "thoughts",
        _         => xmlId,
    };

    /// <summary>
    /// Split <paramref name="text"/> into a sequence of styled <see cref="Inline"/>s.
    /// Each character is colored by the first layer that claims it (see
    /// <see cref="BuildStyleMap"/>); runs of identical-color characters collapse
    /// into a single <see cref="Run"/>. Unclaimed characters keep the default
    /// foreground.
    ///
    /// <paramref name="links"/> overlays clickable spans (from
    /// <c>&lt;d cmd="..."&gt;</c> markup): each span emits its own
    /// <see cref="Run"/> with underline + cursor and a pointer handler
    /// that calls <see cref="OnLinkClicked"/> on press.
    ///
    /// <paramref name="boldSpans"/> overlays bold styling (from
    /// <c>&lt;pushBold/&gt;</c> / <c>&lt;popBold/&gt;</c> markers). Bold
    /// ranges interact with color highlighting orthogonally — a colored
    /// substring inside a bold span gets both color and weight.
    /// </summary>
    public static IReadOnlyList<Inline> Tokenize(string text,
                                                 IReadOnlyList<LinkSpan>? links = null,
                                                 IReadOnlyList<BoldSpan>? boldSpans = null,
                                                 IReadOnlyList<PresetSpan>? presetSpans = null,
                                                 string window = "main",
                                                 int timestampPrefixLength = 0)
    {
        if (string.IsNullOrEmpty(text))
            return new[] { new Run(string.Empty) };

        var map = BuildStyleMap(text, links, boldSpans, presetSpans, window,
                                timestampPrefixLength);
        return EmitInlines(text, map);
    }

    /// <summary>
    /// The per-character style layers <see cref="BuildStyleMap"/> resolves for a
    /// line, before anything is committed to a particular renderer's element
    /// type. <see cref="Tokenize"/> turns these into Avalonia <see cref="Inline"/>s
    /// for the legacy per-line renderer; <c>Controls.GameTextColorizer</c> turns
    /// the same maps into AvaloniaEdit <c>ChangeLinePart</c> runs. Both consume
    /// one implementation of the highlight semantics — the maps ARE the contract.
    ///
    /// <para><see cref="Foreground"/> / <see cref="Background"/> / <see cref="Bold"/>
    /// are all <c>text.Length</c> long and indexed by character position; a null
    /// brush means "leave the renderer's default". <see cref="Links"/> is the
    /// validated, start-ordered link span list — empty when links are disabled or
    /// the line carries none. Characters inside a link span are NOT styled from
    /// the maps: a link paints as a link (see <see cref="MakeLinkRun"/>), which is
    /// why the emit pass skips those ranges.</para>
    /// </summary>
    public readonly record struct StyleMap(
        IBrush?[] Foreground,
        IBrush?[] Background,
        bool[] Bold,
        IReadOnlyList<LinkSpan> Links);

    /// <summary>
    /// Resolve every highlight layer for <paramref name="text"/> into per-character
    /// maps. This is <see cref="Tokenize"/> minus the final emit pass — same rules,
    /// same precedence, same side effects (highlight sound / TTS fire here, once per
    /// matching line, exactly as before).
    /// <para>Layer order, top to bottom: player names (#154, supreme) →
    /// MonsterBold colour (#131, above user rules per #235) → user highlight
    /// rules (#143) → preset spans (base). Earlier layers win: each writes only
    /// where the channel is still null. There is no built-in colour layer (#396).</para>
    /// </summary>
    public static StyleMap BuildStyleMap(string text,
                                         IReadOnlyList<LinkSpan>? links = null,
                                         IReadOnlyList<BoldSpan>? boldSpans = null,
                                         IReadOnlyList<PresetSpan>? presetSpans = null,
                                         string window = "main",
                                         int timestampPrefixLength = 0)
    {
        if (string.IsNullOrEmpty(text))
            return new StyleMap([], [], [], []);

        // #593: a window timestamp is display chrome, not game text. Name and
        // user-highlight rules match against the line AFTER the prefix, so an
        // anchored pattern (^You ...) or a BeginsWith rule fires exactly as it
        // does with timestamps off; matched spans are shifted back by the
        // prefix length when painted. Link/bold/preset spans already arrive
        // shifted (the append paths move them), so they keep indexing the
        // full stamped text.
        var matchOffset = Math.Clamp(timestampPrefixLength, 0, text.Length);
        var matchText   = matchOffset > 0 ? text[matchOffset..] : text;

        // Build a per-char color map. Null = use the default TextBlock foreground.
        var brushes = new IBrush?[text.Length];

        // Parallel per-char BACKGROUND map. Null = transparent (default). A
        // highlight/preset may set a background independently of its foreground,
        // so this tracks its own first-write-wins layer and splits runs alongside
        // foreground + bold in EmitStyledRange.
        var backgrounds = new IBrush?[text.Length];

        // Parallel per-char bold mask. Set true for every character that
        // falls inside a BoldSpan. Bold splits runs alongside color so a
        // partly-bold colored phrase emits two runs with the same brush
        // but different FontWeight.
        var bolds = new bool[text.Length];
        if (MonsterBoldEnabled && boldSpans is { Count: > 0 })
        {
            foreach (var span in boldSpans)
            {
                if (span.Length <= 0) continue;
                var spanStart = Math.Max(0, span.Start);
                var spanEnd   = Math.Min(text.Length, span.Start + span.Length);
                for (int i = spanStart; i < spanEnd; i++) bolds[i] = true;
            }
        }

        // ── Player-name highlights (#154) — SUPREME layer ─────────────
        // Name rules are the top colour layer (Genie 4 semantics): they paint
        // FIRST, before user string highlights and presets, so a
        // named player always shows their name colour even where another rule
        // would also match those characters. First-write-wins, foreground and
        // background painted independently. MatchAll yields non-overlapping
        // matches, longest-name-first.
        if (NameEngine is { Rules.Count: > 0 } nameEngine)
        {
            foreach (var (rule, start, length) in nameEngine.MatchAll(matchText))
            {
                var nameFg = GetUserBrush(rule.ForegroundColor);
                var nameBg = GetUserBrush(rule.BackgroundColor);
                if (nameFg is null && nameBg is null) continue;  // filter-only rule
                var end = Math.Min(matchOffset + start + length, text.Length);
                for (int i = matchOffset + start; i < end; i++)
                {
                    if (nameFg is not null && brushes[i]     is null) brushes[i]     = nameFg;
                    if (nameBg is not null && backgrounds[i] is null) backgrounds[i] = nameBg;
                }
            }
        }

        // ── MonsterBold (#131) — above user highlights (#235) ────────────
        // DR emphasises creature/NPC names and incoming combat/Events lines
        // with <pushBold>…</pushBold>; Wrayth and Genie 3/4 render that
        // "monster bold" in a distinct COLOUR, not just heavier weight, and it
        // PRE-EMPTS normal highlights — a cosmetic rule ("You also see…") must
        // never disguise a creature or an Events message. So the colour paints
        // right after names (a named player inside a bold line keeps their
        // name colour — names stay supreme) and before user rules.
        // Foreground only: a user rule's BACKGROUND still applies beneath it.
        // Set the `creatures` preset to Default in the Presets panel for
        // weight-only bold (colour off, and user rules colour bold text again).
        if (MonsterBoldEnabled && boldSpans is { Count: > 0 } && PresetEngine is { } mbPresets)
        {
            var mbBrush = GetUserBrush(ThemedForeground(mbPresets, "creatures"));
            if (mbBrush is not null)
                for (int i = 0; i < bolds.Length; i++)
                    if (bolds[i]) brushes[i] ??= mbBrush;
        }

        // ── User-defined highlights from the live HighlightEngine ─────
        // User rules paint after names but before presets: they win over a
        // preset's base colour on overlap (Genie 4 semantics) yet yield to a
        // name rule on the same characters (names are supreme, above).
        // Timed into the Highlights stage (no-op overhead when the overlay is
        // hidden). This is the render-path cost of user highlight rules.
        if (UserHighlights.Engine is { Enabled: true } engine)
        {
            void ApplyUserHighlights()
            {
                // RuleSnapshot, not Rules (#251): this runs on the UI render
                // path while `#highlight add` from a script mutates the engine
                // on the game thread — the snapshot array is a stable
                // point-in-time copy, never mutated in place.
                foreach (var rule in engine.RuleSnapshot)
                {
                    if (!rule.IsEnabled) continue;
                    if (engine.Classes is { } classes && !classes.IsActive(rule.ClassName)) continue;
                    // Per-window scope: an empty Windows set means "everywhere"
                    // (the default); otherwise the rule paints only in the
                    // windows it lists.
                    if (!rule.AppliesToWindow(window)) continue;

                    // A rule may carry a foreground, a background, a sound, or
                    // any mix — so we detect the match even with no brush at all
                    // (sound/TTS-only highlight) and paint each colour channel
                    // independently (foreground-only, background-only, or both).
                    var ruleBrush = GetUserBrush(rule.ForegroundColor);
                    var ruleBg    = GetUserBrush(rule.BackgroundColor);
                    var matched   = false;
                    foreach (var (start, length) in rule.GetMatchPositions(matchText))
                    {
                        matched = true;
                        if (ruleBrush is null && ruleBg is null) continue; // match-only (sound/TTS)
                        var end = Math.Min(matchOffset + start + length, text.Length);
                        for (int i = matchOffset + start; i < end; i++)
                        {
                            if (ruleBrush is not null && brushes[i]     is null) brushes[i]     = ruleBrush;
                            if (ruleBg    is not null && backgrounds[i] is null) backgrounds[i] = ruleBg;
                        }
                    }
                    // Optional per-highlight SFX, once per matching line.
                    if (matched && !string.IsNullOrEmpty(rule.SoundFile))
                        OnHighlightSound?.Invoke(rule.SoundFile);
                    // Optional per-highlight TTS, once per matching line:
                    // "*" speaks the whole line, anything else that text.
                    if (matched && !string.IsNullOrEmpty(rule.Speak))
                        OnHighlightSpeak?.Invoke(rule.Speak == "*" ? matchText : rule.Speak);
                }
            }

            if (UserHighlights.Metrics is { } metrics)
                metrics.Time(PipelineStage.Highlights, ApplyUserHighlights);
            else
                ApplyUserHighlights();
        }

        // ── Preset colours (base layer) ──────────────────────────────────
        // Apply preset span colours LAST with ??= so name / MonsterBold / user
        // highlights win where they fired; presets fill the remaining chars of
        // a preset region (room descriptions, whispers, speech, …) with their
        // palette colour. "Default"/unknown palette entries leave the text its
        // normal foreground.
        if (presetSpans is { Count: > 0 } && PresetEngine is { } presets)
        {
            foreach (var span in presetSpans)
            {
                if (span.Length <= 0) continue;
                var key   = MapPresetKey(span.PresetId);
                var brush = GetUserBrush(ThemedForeground(presets, key));
                var bg    = GetUserBrush(presets.GetBackground(key));
                if (brush is null && bg is null) continue;
                var ps = Math.Max(0, span.Start);
                var pe = Math.Min(text.Length, span.Start + span.Length);
                for (int i = ps; i < pe; i++)
                {
                    if (brush is not null) brushes[i]     ??= brush;
                    if (bg    is not null) backgrounds[i] ??= bg;
                }
            }
        }

        // Order link spans by start position so we can emit non-link runs
        // between them in a single forward pass. Filter out invalid spans
        // (out-of-bounds, zero-length) defensively — the parser shouldn't
        // emit any, but better than crashing the renderer.
        return new StyleMap(brushes, backgrounds, bolds, ValidLinks(text, links));
    }

    /// <summary>The link spans a renderer should draw: in bounds, non-empty and
    /// start-ordered — or none at all when links are switched off
    /// (<see cref="LinksEnabled"/>). Shared by the highlight map, the echo-line
    /// emitters and the AvaloniaEdit renderer so all of them agree.</summary>
    public static IReadOnlyList<LinkSpan> ValidLinks(string text, IReadOnlyList<LinkSpan>? links)
    {
        if (!LinksEnabled || links is not { Count: > 0 } || string.IsNullOrEmpty(text)) return [];
        var sorted = new List<LinkSpan>(links.Count);
        foreach (var span in links)
        {
            if (span.Length <= 0) continue;
            if (span.Start < 0 || span.Start >= text.Length) continue;
            if (span.Start + span.Length > text.Length) continue;
            sorted.Add(span);
        }
        sorted.Sort((a, b) => a.Start.CompareTo(b.Start));
        return sorted;
    }

    /// <summary>
    /// An unhighlighted line with clickable spans — echo lines (<c>#echo</c>, script
    /// output) carrying <c>{display:command}</c> inline links (public #362). Text
    /// between links comes from <paramref name="makeRun"/> so it keeps the echo
    /// line's own colour / font; each link is the same clickable inline game text
    /// uses.
    /// </summary>
    public static IReadOnlyList<Inline> PlainWithLinks(string text, IReadOnlyList<LinkSpan> validLinks,
                                                       Func<string, Run> makeRun)
    {
        var inlines = new List<Inline>();
        int cursor = 0;
        foreach (var link in validLinks)
        {
            if (link.Start < cursor) continue;   // overlapping — defensive
            if (link.Start > cursor) inlines.Add(makeRun(text[cursor..link.Start]));
            inlines.Add(MakeLinkRun(text.Substring(link.Start, link.Length), link.Command, link.IsUrl));
            cursor = link.Start + link.Length;
        }
        if (cursor < text.Length) inlines.Add(makeRun(text[cursor..]));
        return inlines;
    }

    /// <summary>
    /// The emit pass: walk <paramref name="map"/> and turn it into Avalonia
    /// <see cref="Inline"/>s. Unchanged from the original <see cref="Tokenize"/>
    /// tail — an empty <see cref="StyleMap.Links"/> behaves exactly as the old
    /// null <c>sortedLinks</c> did (no link boundary before <c>text.Length</c>,
    /// loop breaks after the first styled range).
    /// </summary>
    private static IReadOnlyList<Inline> EmitInlines(string text, StyleMap map)
    {
        var brushes     = map.Foreground;
        var backgrounds = map.Background;
        var bolds       = map.Bold;
        var sortedLinks = map.Links;

        var inlines = new List<Inline>();
        int cursor = 0;
        int linkIdx = 0;

        // Walk the text. At each link boundary, flush the run of styled
        // text leading up to it, then emit a single clickable Run for the
        // link itself, then continue past.
        while (cursor < text.Length)
        {
            int nextLinkStart = linkIdx < sortedLinks.Count
                ? sortedLinks[linkIdx].Start
                : text.Length;

            // Emit styled (non-link) runs up to nextLinkStart.
            EmitStyledRange(text, brushes, backgrounds, bolds, cursor, nextLinkStart, inlines);
            cursor = nextLinkStart;

            if (linkIdx >= sortedLinks.Count) break;

            var link = sortedLinks[linkIdx++];
            var end  = link.Start + link.Length;
            // Skip overlapping/embedded links (defensive — DR doesn't nest).
            if (end <= cursor) continue;
            var linkText = text.Substring(link.Start, link.Length);
            inlines.Add(MakeLinkRun(linkText, link.Command, link.IsUrl));
            cursor = end;
        }

        return inlines.Count == 0 ? new[] { new Run(text) } : inlines;
    }

    /// <summary>
    /// Emit a styled sequence of <see cref="Run"/>s for <paramref name="text"/>
    /// from <paramref name="start"/> (inclusive) to <paramref name="end"/>
    /// (exclusive). Runs break on a foreground change, a background change, OR a
    /// bold flip, so a partly-styled phrase emits separate runs. Foreground,
    /// background, and bold combine orthogonally.
    /// </summary>
    private static void EmitStyledRange(string text, IBrush?[] brushes, IBrush?[] backgrounds,
                                        bool[] bolds, int start, int end, List<Inline> inlines)
    {
        if (start >= end) return;
        int runStart = start;
        IBrush? currentBrush = brushes[start];
        IBrush? currentBg    = backgrounds[start];
        bool    currentBold  = bolds[start];
        for (int i = start + 1; i < end; i++)
        {
            if (!ReferenceEquals(brushes[i], currentBrush)
                || !ReferenceEquals(backgrounds[i], currentBg)
                || bolds[i] != currentBold)
            {
                inlines.Add(MakeRun(text.AsSpan(runStart, i - runStart).ToString(), currentBrush, currentBg, currentBold));
                runStart     = i;
                currentBrush = brushes[i];
                currentBg    = backgrounds[i];
                currentBold  = bolds[i];
            }
        }
        inlines.Add(MakeRun(text[runStart..end], currentBrush, currentBg, currentBold));
    }

    private static Run MakeRun(string text, IBrush? brush, IBrush? background = null, bool bold = false)
    {
        var run = new Run(text);
        if (brush is not null)      run.Foreground = brush;
        if (background is not null) run.Background = background;
        if (bold)                   run.FontWeight = FontWeight.Bold;
        return run;
    }

    /// <summary>
    /// Build a clickable inline. Avalonia's <see cref="Run"/> is a pure-text
    /// inline with no pointer events, so wrap a <see cref="TextBlock"/> in an
    /// <see cref="InlineUIContainer"/>. The TextBlock carries the underline,
    /// hand cursor, and click handler. We deliberately don't set FontFamily
    /// or FontSize — Avalonia inherits both from the visual parent (the
    /// SelectableTextBlock that hosts these inlines) so the link's text
    /// metrics align with the surrounding monospace flow.
    /// </summary>
    private static Inline MakeLinkRun(string text, string command, bool isUrl = false)
    {
        var tb = new TextBlock
        {
            Text             = text,
            TextDecorations  = TextDecorations.Underline,
            Cursor           = new Cursor(StandardCursorType.Hand),
            // Payload so a container that owns pointer input (the game window's
            // SelectableLinesControl, which suppresses this TextBlock's own press
            // handler to drive cross-line selection) can re-dispatch the click.
            // Other panels keep using the PointerPressed handler below.
            Tag              = new LinkPayload(command, text, isUrl),
        };
        // `link` / `url` preset colour; "Default" leaves Foreground unset so the
        // link inherits the surrounding text colour.
        if (LinkForeground(isUrl) is { } linkFg) tb.Foreground = linkFg;
        // Tooltip shows the URL for external links — safety hint before the
        // user clicks something that will leave the game window and open a
        // browser. Game-command links don't need a tooltip because the
        // on-screen text already shows what'll be sent.
        if (isUrl) ToolTip.SetTip(tb, command);

        tb.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(tb).Properties.IsLeftButtonPressed) return;
            if (isUrl)
            {
                // External URL — route to OS browser handler.
                OnUrlClicked?.Invoke(command);
            }
            else
            {
                // Game-command link — pass both the cmd (server-bound) and the
                // visible display text (Game-window echo). VM handler decides
                // what to do with each.
                OnLinkClicked?.Invoke(command, text);
            }
            e.Handled = true;
        };
        // #177: without an explicit baseline the InlineUIContainer sits its
        // child's box on the text baseline, lifting the link text above the
        // surrounding Runs (it read as superscript — obvious-paths links were
        // visibly raised). TextBottom aligns the child's bottom with the text
        // line's bottom; since the link uses the same inherited font/size as
        // the flow, that puts its glyphs on the same baseline as the rest.
        return new InlineUIContainer
        {
            Child             = tb,
            BaselineAlignment = BaselineAlignment.TextBottom,
        };
    }
}

/// <summary>
/// Data carried on a clickable link inline (via <see cref="Avalonia.Controls.Control.Tag"/>)
/// so a control that owns pointer input can re-dispatch the link without the
/// inline's own <c>PointerPressed</c> handler firing. <paramref name="Display"/>
/// is the visible link text (passed to <see cref="DefaultHighlights.OnLinkClicked"/>
/// as the echo override); <paramref name="Command"/> is the server-bound command.
/// </summary>
public sealed record LinkPayload(string Command, string Display, bool IsUrl);
