using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Linq;
using System.Text;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Genie.App.Highlighting;
using Genie.App.Settings;
using Genie.Core;
using Genie.Core.Events;
using Genie.Core.Layout;
using ReactiveUI;

namespace Genie.App.ViewModels;

/// <summary>A main-window game line on its way to a <c>#shunt</c> target
/// (public #248): the displayed (post-substitute) text plus the spans that
/// still apply to it (null when a substitute rewrote the line).</summary>
public readonly record struct ShuntedLine(
    string                      Text,
    IReadOnlyList<LinkSpan>?    Links,
    IReadOnlyList<BoldSpan>?    Bolds,
    IReadOnlyList<PresetSpan>?  Presets);

public class GameTextViewModel : ReactiveObject, Controls.IScrollHoldSink, Controls.ICopyOnSelectSwitch
{
    // Scrollback cap — how many rendered lines to keep before trimming the
    // oldest. Read live from GenieConfig.ScrollbackLines (already clamped to
    // [100, 100000]) via this provider, set in Attach, so a runtime
    // #config scrollbacklines takes effect immediately instead of only after
    // the next reconnect — same live-read pattern as TtsService's voice-dir
    // provider.
    private Func<int>? _maxLinesProvider;
    private int MaxLines => _maxLinesProvider?.Invoke() ?? 2000;

    // Copy-on-select switch for the game window's drag selection
    // (Controls.LineSelection asks at each mouse release). Read live from
    // GenieConfig.CopyOnSelect through a provider set in Attach, like MaxLines,
    // so #config copyonselect applies to the next drag. Off before Attach: the
    // saved setting is not read yet, and one saved as off must not be ignored.
    private Func<bool>? _copyOnSelectProvider;
    public bool CopyOnSelect => _copyOnSelectProvider?.Invoke() ?? false;

    // Tracks whether the most recently appended line was a game prompt, so the
    // PromptEvent subscription can dedup consecutive prompts (Genie 4's
    // LastRowWasPrompt). Set by AddLine; only the prompt path passes true.
    private bool _lastLineWasPrompt;

    // Live player status, mirrored from <indicator> XML (IndicatorEvent), used
    // by the promptforce composer to reconstruct the prompt's status letters
    // even when DR sends a bare ">". Roundtime ("R") is read live from
    // GameState.Combat at compose time, not stored here.
    private bool _stKneeling, _stSitting, _stProne, _stStunned, _stHidden,
                 _stInvisible, _stWebbed, _stBleeding, _stJoined, _stDead;

    // Game text, prompts, indicators and echoes reach the UI thread through
    // this one queue, so they are shown in the order the core raised them.
    // With a queue per kind, a busy UI thread showed a script's commands
    // together and the game's replies after them (public #452). Stream
    // windows use it too, for the lines they copy into this window.
    private UiQueue? _uiQueue;
    public UiQueue UiQueue => _uiQueue ??= new UiQueue();

    public ObservableCollection<TextLine> Lines { get; } = [];

    /// <summary>Live per-window settings for the main game window ("game-text"),
    /// assigned by <see cref="Genie.App.Docking.GameTextDocument"/>. The instance
    /// is mutated in place by the Layout tab, so reading
    /// <see cref="WindowSettings.Timestamp"/> at append time always reflects the
    /// latest toggle (#90).</summary>
    public WindowSettings? Settings { get; set; }

    /// <summary>Live Names engine (assigned in <see cref="Attach"/>), used by the
    /// <see cref="NameListOnly"/> filter.</summary>
    public Genie.Core.Highlights.NameHighlightEngine? Names { get; set; }

    /// <summary>Genie 4 "Name List Only" — when true the main game feed only
    /// shows lines mentioning a name in the player's Names list. Toggled from the
    /// window right-click menu; mirrors <see cref="WindowSettings.NameListOnly"/>.
    /// Applies to game text only (echoes / prompts / script lines pass through so
    /// the window stays usable while filtered).</summary>
    public bool NameListOnly { get; set; }

    /// <summary>
    /// Concat every visible line into a single newline-separated string and
    /// push it to the OS clipboard. Workaround for the Avalonia
    /// <see cref="Avalonia.Controls.SelectableTextBlock"/> limitation that
    /// each rendered line is its own selection-island — drag-selecting across
    /// the <c>exp all</c> dump stops at the first line. Bound to Ctrl+Shift+C
    /// via <c>MainWindow.KeyBindings</c>. (Full visual multi-line drag-select
    /// is on the backlog as a custom selection-model refactor; this is the
    /// pragmatic "I want to paste the whole dump elsewhere" path.)
    /// </summary>
    public ReactiveCommand<Unit, Unit> CopyAllCommand { get; }

    public GameTextViewModel()
    {
        CopyAllCommand = ReactiveCommand.CreateFromTask(CopyAllToClipboardAsync);
    }

    private async System.Threading.Tasks.Task CopyAllToClipboardAsync()
    {
        if (Lines.Count == 0) return;
        var sb = new StringBuilder(Lines.Count * 64);
        foreach (var line in Lines)
            sb.AppendLine(line.Text);
        var top = (Application.Current?.ApplicationLifetime
                       as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (top?.Clipboard is { } cb)
        {
            await cb.SetTextAsync(sb.ToString());
            AddSystemLine($"[copied {Lines.Count} line(s) to clipboard]");
        }
    }

    /// <summary>
    /// Per-tag visibility filters — set by <see cref="MainWindowViewModel"/>
    /// before <see cref="Attach"/> fires. When non-null, lines are filtered
    /// at the subscription site based on their category (Game / Echo /
    /// System-Script). Null = no filtering (designer / unit-test default).
    /// </summary>
    public DisplaySettings? DisplaySettings { get; set; }

    /// <summary>
    /// Delivers a <c>#shunt</c>-matched line (public #248) to the rule's target
    /// window. Arguments: target window name, the line. Returns true when the
    /// line landed somewhere other than the main window — false means "not
    /// delivered" (a closed target, a non-text panel), and the line stays in
    /// Main so a move can never make it vanish. Set by
    /// <see cref="MainWindowViewModel"/>, which owns the windows; null (tests,
    /// designer) disables shunting.
    /// </summary>
    public Func<string, ShuntedLine, bool>? DeliverShunt { get; set; }

    /// <summary>Run the shunt pass for one main-stream line. True = a MOVE was
    /// delivered elsewhere, so the caller must not add it to Main.</summary>
    private bool TryShunt(GenieCore core, string text,
                          IReadOnlyList<LinkSpan>? links,
                          IReadOnlyList<BoldSpan>? bolds,
                          IReadOnlyList<PresetSpan>? presets)
    {
        // Common case: no rules. Skip the metrics wrapper entirely.
        if (DeliverShunt is not { } deliver || core.Shunts.Rules.Count == 0) return false;
        var rule = core.Metrics.Time(Genie.Core.Diagnostics.PipelineStage.Shunts,
                                     () => core.Shunts.Match(text));
        if (rule is null) return false;
        var delivered = deliver(rule.Window, new ShuntedLine(text, links, bolds, presets));
        return delivered && !rule.Copy;
    }

    // ── Multi-line highlight context (public #22) ──────────────────────────
    // Highlights paint at render time, so a multiline highlight cannot read the
    // engine's history the way triggers do — by then later lines have arrived.
    // Instead each GAME line is stamped, on arrival, with the preceding lines it
    // may match against (TextLine.Context: a small array of string refs). Only
    // game text feeds the ring — echoes and prompts are not game lines — and
    // stamping happens only while the master toggle is on AND a multiline
    // highlight rule exists, so the default cost is one reference push.
    private readonly Genie.Core.Rules.LineRing _highlightContext = new();
    private Genie.Core.Highlights.HighlightEngine? _highlights;

    public void Attach(GenieCore core)
    {
        _highlights = core.Highlights;
        // Scrollback cap read live from config — see MaxLines.
        _maxLinesProvider = () => core.Config?.ScrollbackLines ?? 2000;
        // Copy-on-select read live from config — see CopyOnSelect.
        _copyOnSelectProvider = () => core.Config?.CopyOnSelect ?? true;

        // Live Names engine for the "Name List Only" right-click filter.
        Names = core.NameHighlights;

        // ── Main-stream game text ──────────────────────────────────────────
        // Genie 4 applies the substitute pass first, then the gag check —
        // so a substitute can rewrite a line to one that a gag matches
        // (rare, but the canonical ordering). #shunt (public #248, new in
        // Genie 5) runs third: substitute → gag → shunt.
        //
        // Link spans (from <d cmd="..."> in the XML) are carried through
        // unchanged ONLY when no substitute fired — substituting would
        // shift offsets and invalidate the spans. When a sub fires we drop
        // the links rather than try to remap; clickable text is a UX bonus,
        // not a correctness requirement.
        core.GameEvents
            .OfType<TextEvent>()
            .Where(e => e.Stream == "main")
            .InTurn(UiQueue)
            .Subscribe(e =>
            {
                // DR's bare re-send of a talk/whispers line already shown via
                // its own stream (DrXmlParser.TextEvent.DuplicateEcho) — Core
                // consumers (triggers/scripts) still need the event, but a
                // display sink would just be showing the same line twice.
                if (e.DuplicateEcho) return;
                // Timed into their own stages for the perf overlay (zero overhead
                // when disabled). Substitute pass first, then the gag check.
                var text = core.Metrics.Time(Genie.Core.Diagnostics.PipelineStage.Substitutes,
                                             () => core.Substitutes.Apply(e.Text));
                if (core.Metrics.Time(Genie.Core.Diagnostics.PipelineStage.Gags,
                                      () => core.Gags.ShouldGag(text))) return;
                // Substituting shifts offsets, so drop spans if a sub fired —
                // they refer to positions in the original text. Same rule for
                // link and bold spans.
                var unchanged = ReferenceEquals(text, e.Text);
                var links     = unchanged ? e.Links       : null;
                var bolds     = unchanged ? e.BoldSpans   : null;
                var presets   = unchanged ? e.PresetSpans : null;
                // #shunt (public #248): after substitutes (the pattern sees the
                // text you would have read) and after gags (a gagged line is
                // gone, so it is never shunted). A MOVE that was delivered
                // elsewhere ends here; a COPY, or a move whose target is closed
                // (DeliverShunt returns false), carries on into Main. Runs
                // before the main-window-only view filters below, so hiding
                // game text or Name List Only never starves a shunt window.
                if (TryShunt(core, text, links, bolds, presets)) return;
                if (DisplaySettings?.ShowGameText == false) return;
                // Name List Only: drop game lines that don't mention a tracked
                // name. Guarded on a non-empty Names list so the toggle never
                // blanks the window when no names are configured (see StreamBuffer).
                if (NameListOnly && Names is { Rules.Count: > 0 } && Names.Match(e.Text) is null)
                    return;
                // Condensed mode (Genie 4): drop blank / whitespace-only lines
                // from the main window so output reads compact. Read live so a
                // #config condensed change applies immediately. Room text is on
                // its own stream, so it's naturally exempt (Genie 4 kept it).
                if (core.Config?.Condensed == true && string.IsNullOrWhiteSpace(text)) return;
                AddLine(text, StreamColor.Main, links, bolds, presets, mono: e.Mono);
            });

        // ── Game prompt ───────────────────────────────────────────────────
        // DR sends a <prompt> after every server batch (steady-state ">"), so
        // rendering every one would flood the window. We mirror Genie 4:
        //   • dedup — never show two prompt lines in a row; a prompt only
        //     reappears once real output has arrived since the last one
        //     (AddLine resets _lastLineWasPrompt for every non-prompt line), and
        //   • promptbreak — when false, suppress the standalone prompt line
        //     entirely so output flows uninterrupted (default true = show it).
        // The displayed string is the status letters followed by Config.Prompt
        // ("> "), so a bare ">" renders as "> " and "R>" renders as "R> ".
        //   • promptforce off — show the server's own indicator letters as-is
        //     (the chars before ">"), so the prompt mirrors exactly what DR sent.
        //   • promptforce on (default) — reconstruct the letters from the live
        //     <indicator> state + roundtime, so the prompt is always accurate
        //     even when DR sends a bare ">" while separately flagging hidden/RT.
        // Read live so #config prompt / promptbreak / promptforce apply at once.
        core.GameEvents
            .OfType<PromptEvent>()
            .InTurn(UiQueue)
            .Subscribe(e =>
            {
                if (DisplaySettings?.ShowGameText == false) return;
                if (core.Config?.PromptBreak == false) return; // promptbreak off → no prompt line
                if (_lastLineWasPrompt) return;                // dedup back-to-back prompts
                var promptStr = core.Config?.Prompt ?? "> ";
                var status = core.Config?.PromptForce == true
                    ? ComposeStatusLetters(core)
                    : (e.Indicator ?? string.Empty).TrimEnd('>', ' ');
                AddLine(status + promptStr, StreamColor.Main, isPrompt: true);
            });

        // ── Player status (for the promptforce composer) ──────────────────
        // Mirror <indicator> XML into local flags. VitalsViewModel keeps its
        // own copies for the status bar. GameState.ActiveStatuses now covers
        // all ten (incl. Invisible/Joined), but the prompt composer wants the
        // values as individual bools, so we keep this lightweight local mirror
        // rather than project the HashSet on every prompt.
        core.GameEvents
            .OfType<IndicatorEvent>()
            .InTurn(UiQueue)
            .Subscribe(e =>
            {
                switch (e.IndicatorId.ToUpperInvariant())
                {
                    case "ICONKNEELING":  _stKneeling  = e.Visible; break;
                    case "ICONSITTING":   _stSitting   = e.Visible; break;
                    case "ICONPRONE":     _stProne     = e.Visible; break;
                    case "ICONSTUNNED":   _stStunned   = e.Visible; break;
                    case "ICONHIDDEN":    _stHidden    = e.Visible; break;
                    case "ICONINVISIBLE": _stInvisible = e.Visible; break;
                    case "ICONWEBBED":    _stWebbed    = e.Visible; break;
                    case "ICONBLEEDING":  _stBleeding  = e.Visible; break;
                    case "ICONJOINED":    _stJoined    = e.Visible; break;
                    case "ICONDEAD":      _stDead      = e.Visible; break;
                }
            });

        // ── Local echoes: typed commands, script output, Genie messages ────
        // ClassifiedEchoLine carries every EchoLine and ScriptOutputLine line
        // with what produced it, and each is coloured by its Genie 4 preset
        // (public #406): typed commands `inputuser`, script-sent commands
        // `inputother`, script output and Genie messages `scriptecho`.
        // Filtering is unchanged:
        //   • script lines (commands + output) → the "Script Lines" toggle;
        //   • other lines → a bracketed system tag ([plugin] …, [layout] …) is
        //     grouped with Script, anything else (typed commands, #echo) with Echo.
        Observable.FromEvent<Action<string, EchoKind>, (string Msg, EchoKind Kind)>(
                rx => (t, k) => rx((t, k)),
                h => core.ClassifiedEchoLine += h,
                h => core.ClassifiedEchoLine -= h)
            .InTurn(UiQueue)
            .Subscribe(t =>
            {
                var scriptLine = t.Kind is EchoKind.ScriptCommand or EchoKind.ScriptEcho
                              || t.Msg.StartsWith("[", StringComparison.Ordinal);
                if (scriptLine ? DisplaySettings?.ShowScriptText == false
                               : DisplaySettings?.ShowEchoText   == false) return;
                AddEchoLine(t.Msg, t.Kind.PresetId());
            });

        // ── Styled #echo (colour / mono, no >window) ──────────────────────
        // `#echo Yellow foo` / `#echo mono foo` from the command bar or a
        // script: a main-window line carrying an explicit colour and/or a
        // monospaced font. Governed by the same Echo-text filter as a plain
        // #echo; rendered via the explicit-style path on TextLine.
        Observable.FromEvent<Action<string, string?, bool>, (string Msg, string? Color, bool Mono)>(
                rx => (t, c, m) => rx((t, c, m)),
                h => core.EchoStyledLine += h,
                h => core.EchoStyledLine -= h)
            .InTurn(UiQueue)
            .Subscribe(t =>
            {
                if (DisplaySettings?.ShowEchoText == false) return;
                AddEcho(t.Msg, t.Color, t.Mono);
            });

        // ── Highlight-rule changes: re-tokenize already-rendered lines so
        // newly added rules repaint visible text, not just future lines.
        Highlighting.UserHighlights.RulesChanged += RetokenizeAllLines;
    }

    /// <summary>
    /// Force every existing <see cref="TextLine"/> to be re-tokenized by
    /// replacing it with a fresh instance carrying identical content. The
    /// <see cref="ObservableCollection{T}"/> raises Replace events, the
    /// ItemsControl re-binds each item, and <see cref="TextLine.Inlines"/>
    /// is re-evaluated against the current rule set.
    /// </summary>
    private void RetokenizeAllLines()
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            for (int i = 0; i < Lines.Count; i++)
            {
                // `with { }` clones the record — a NEW instance (so the Replace
                // event fires and Inlines re-evaluates) that keeps Links,
                // BoldSpans, PresetSpans, Mono and Window. The old
                // text+color-only rebuild stripped links and monster bold from
                // the whole scrollback on every rule apply (public #232 sweep).
                Lines[i] = Lines[i] with { };
            }
        });
    }

    /// <summary>
    /// Build the prompt's status-letter prefix from the live indicator flags
    /// and current roundtime — the promptforce path. Letter order matches
    /// Genie 4 (Core/Game.cs prompt composition): K s P S H I W ! J R. A dead
    /// character shows "DEAD" instead of letters (Genie 4 special case).
    /// Returns "" when nothing is active, so a bare prompt renders as just
    /// the configured prompt string ("> ").
    /// </summary>
    private string ComposeStatusLetters(GenieCore core)
        // Same letters and order as $prompt (PromptStatus, public #564), from
        // this view's own indicator mirror (read on the UI thread).
        => PromptStatus.Letters(s => s switch
           {
               Genie.Core.Models.CharacterStatus.Dead      => _stDead,
               Genie.Core.Models.CharacterStatus.Kneeling  => _stKneeling,
               Genie.Core.Models.CharacterStatus.Sitting   => _stSitting,
               Genie.Core.Models.CharacterStatus.Prone     => _stProne,
               Genie.Core.Models.CharacterStatus.Stunned   => _stStunned,
               Genie.Core.Models.CharacterStatus.Hidden    => _stHidden,
               Genie.Core.Models.CharacterStatus.Invisible => _stInvisible,
               Genie.Core.Models.CharacterStatus.Webbed    => _stWebbed,
               Genie.Core.Models.CharacterStatus.Bleeding  => _stBleeding,
               Genie.Core.Models.CharacterStatus.Joined    => _stJoined,
               _                         => false,
           }, core.State?.Combat.InRoundTime == true);

    private void AddLine(string text, StreamColor color,
                         IReadOnlyList<LinkSpan>? links = null,
                         IReadOnlyList<BoldSpan>? bolds = null,
                         IReadOnlyList<PresetSpan>? presets = null,
                         bool isPrompt = false,
                         bool mono = false,
                         string? echoPreset = null)
    {
        // #90: per-window timestamp. When the "game-text" window has the Layout-
        // tab "prepend timestamp to each line" toggle on, stamp each content line
        // as it arrives. Bare prompts are skipped (a stamped ">" is just noise).
        // The link/bold/preset spans are ABSOLUTE offsets into the text, so they
        // must be shifted right by the prefix length or highlights and clickable
        // links would land on the wrong characters.
        // #362: Genie 4 {display:command} inline links — game text, #echo, script
        // output and diagnostics alike, as Genie 4 runs it beside highlights. Before
        // the timestamp, so the prefix shift below moves the new spans too.
        if (!isPrompt && Genie.Core.Parsing.InlineClickMarkup.MightContain(text))
            (text, links, bolds, presets) = Genie.Core.Parsing.InlineClickMarkup.Apply(text, links, bolds, presets);

        if (!isPrompt && Settings?.Timestamp == true)
        {
            var prefix = WindowTimestamp.Prefix();
            var shift  = prefix.Length;
            text    = prefix + text;
            links   = links?.Select(s   => s with { Start = s.Start + shift }).ToList();
            bolds   = bolds?.Select(s   => s with { Start = s.Start + shift }).ToList();
            presets = presets?.Select(s => s with { Start = s.Start + shift }).ToList();
        }
        IReadOnlyList<string>? context = null;
        if (!isPrompt && color != StreamColor.System)
        {
            if (_highlights is { MultiLineEnabled: true, HasMultiLineRules: true } hl)
            {
                if (_highlightContext.Depth != hl.MultiLineDepth) _highlightContext.Depth = hl.MultiLineDepth;
                if (_highlightContext.Count > 0)
                {
                    // Snapshot the PRECEDING lines (oldest first) before pushing
                    // this one — the tail of the joined buffer is the line itself.
                    var ctx = new string[_highlightContext.Count];
                    for (int i = 0; i < ctx.Length; i++) ctx[i] = _highlightContext.At(i);
                    context = ctx;
                }
            }
            _highlightContext.Push(text);
        }
        Lines.Add(new TextLine(text, color, links, bolds, presets, Mono: mono, EchoPreset: echoPreset, Context: context));
        TrimScrollback();
        // Only a prompt line arms the dedup; every other line clears it so the
        // next prompt is allowed through (Genie 4 LastRowWasPrompt semantics).
        _lastLineWasPrompt = isPrompt;
    }

    // ── Scroll-hold trim deferral (#293 follow-up) ─────────────────────────
    // The viewport compensation can hold the view still across trims, but only
    // until the lines being READ are themselves trimmed — at the cap a busy
    // stream eats the reader's scrollback in seconds. So while the game view
    // is held (paused or rolled back — AutoScrollBehavior.TrimHoldSink sets
    // this), trims defer: the buffer grows past the cap and nothing vanishes
    // above the reader. An emergency ceiling (2× cap, at least cap+1000) still
    // trims during an extreme hold so an AFK pause can't grow memory forever —
    // those trims are viewport-compensated like any others. Returning to the
    // bottom trims the excess back to the cap in one catch-up pass.
    private bool _viewHeld;
    public bool ViewHeld
    {
        get => _viewHeld;
        set
        {
            if (_viewHeld == value) return;
            _viewHeld = value;
            if (!value) TrimScrollback();   // catch up; guarded for reentrancy below
        }
    }

    private int TrimCap
    {
        get
        {
            var maxLines = MaxLines;
            return _viewHeld ? Math.Max(maxLines * 2, maxLines + 1000) : maxLines;
        }
    }

    /// <summary>
    /// Drop oldest lines when over the scrollback cap. Trimming is deferred when
    /// a <see cref="ObservableCollection{T}.CollectionChanged"/> is already in
    /// flight (Avalonia ItemsControl / nested Add) — mutating inside that event
    /// throws <c>Cannot change ObservableCollection during a CollectionChanged event</c>.
    /// </summary>
    private void TrimScrollback()
    {
        if (Lines.Count <= TrimCap) return;
        try
        {
            while (Lines.Count > TrimCap)
                Lines.RemoveAt(0);
        }
        catch (InvalidOperationException ex)
            when (ex.Message.Contains("CollectionChanged", StringComparison.Ordinal))
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                while (Lines.Count > TrimCap)
                    Lines.RemoveAt(0);
            });
        }
    }

    /// <summary>
    /// Add a line that originated from a side stream (logons, talk, whispers, …)
    /// when its tool is closed. Prefixes the stream name in brackets so the
    /// reader can tell what channel it came from.
    /// </summary>
    public void AddStreamLine(string stream, string text)
        => AddLine($"[{stream}] {text}", StreamColor.Main);

    /// <summary>
    /// Echo a side-stream line into the main window because that stream's
    /// "Also show in Main window" (<c>WindowSettings.EchoToMain</c>) toggle is
    /// on. Unlike <see cref="AddStreamLine"/> (the panel-<i>closed</i> path)
    /// this adds no bracket prefix, so the line reads inline as ordinary main
    /// text — matching Genie 4's per-stream "show in main". The stream's own
    /// panel still receives the line separately.
    /// <para>
    /// #187: the parser's span metadata (bold / link / preset) rides along so
    /// the echoed line renders identically to a native main-stream line — most
    /// visibly, the combat stream's <c>&lt;pushBold&gt;</c> hit result shows in
    /// the gold monster-bold colour instead of plain white. <see cref="AddLine"/>
    /// shifts the (absolute) span offsets for the timestamp prefix when the
    /// game-window Timestamp toggle is on.
    /// </para>
    /// </summary>
    public void EchoStreamToMain(string text,
                                 IReadOnlyList<BoldSpan>? bolds = null,
                                 IReadOnlyList<LinkSpan>? links = null,
                                 IReadOnlyList<PresetSpan>? presets = null)
        => AddLine(text, StreamColor.Main, links, bolds, presets);

    /// <summary>
    /// Add a client-side system / diagnostic line — recorder status, internal
    /// notices, etc. Uses the System colour so it visually distinguishes from
    /// game text.
    /// </summary>
    public void AddSystemLine(string text)
        => AddLine(text, StreamColor.System, echoPreset: EchoKindPresets.ScriptEcho);

    /// <summary>A local echo line coloured by <paramref name="presetId"/>
    /// (<c>inputuser</c> / <c>inputother</c> / <c>scriptecho</c>, public #406).</summary>
    private void AddEchoLine(string text, string presetId)
        => AddLine(text, StreamColor.System, echoPreset: presetId);

    /// <summary>
    /// Add a styled <c>#echo</c> line to the main window — an explicit colour
    /// (named or <c>#rrggbb</c>) and/or a monospaced font (Genie 4 <c>#echo</c>
    /// colour / <c>mono</c> options). Renders as a single plain run carrying the
    /// requested style; unparseable colours fall back to the default echo colour.
    /// </summary>
    /// <summary>
    /// Add a Genie 4 <c>#link</c> clickable menu line to the main window — the
    /// whole line is a link (a single <see cref="LinkSpan"/> covering it) that
    /// runs <paramref name="command"/> via the normal link-click path when
    /// clicked. Goes through <see cref="AddLine"/> so timestamping shifts the
    /// span correctly and the scrollback cap applies.
    /// </summary>
    public void AddLink(string text, string command)
        => AddLine(text, StreamColor.Main,
                   links: new[] { new LinkSpan(0, text.Length, command) });

    /// <summary>
    /// Add a Genie 4 <c>#img</c> picture line to the main window (public #361).
    /// The line's text is the <c>[image: name.png]</c> placeholder, so it behaves
    /// like any other line: it counts as one line against the scrollback cap, is
    /// timestamp-prefixed like text when the window's Time Stamp toggle is on, is
    /// written to the session log / Auto Log as the placeholder, and copies as the
    /// placeholder. A file that fails to decode reports on a system line.
    /// </summary>
    public void AddImage(Genie.Core.Commanding.ImageRequest request)
    {
        var text = request.Placeholder;
        if (Settings?.Timestamp == true) text = WindowTimestamp.Prefix() + text;
        Lines.Add(new TextLine(text, StreamColor.System, Image: new InlineImage(request, AddSystemLine)));
        TrimScrollback();
        _lastLineWasPrompt = false;
    }

    /// <summary>Empty the main game window (Genie 4 <c>#clear</c>).</summary>
    public void Clear() { Lines.Clear(); _highlightContext.Clear(); }

    public void AddEcho(string text, string? color, bool mono)
    {
        // #362: styled echoes carry {display:command} inline links too.
        IReadOnlyList<LinkSpan>? links = null;
        if (Genie.Core.Parsing.InlineClickMarkup.MightContain(text))
            (text, links, _, _) = Genie.Core.Parsing.InlineClickMarkup.Apply(text);
        if (Settings?.Timestamp == true)              // #90: stamp echoes too
        {
            var prefix = WindowTimestamp.Prefix();
            text  = prefix + text;
            links = links?.Select(s => s with { Start = s.Start + prefix.Length }).ToList();
        }
        Lines.Add(new TextLine(text, StreamColor.System, links, EchoColor: color, Mono: mono,
                               EchoPreset: EchoKindPresets.ScriptEcho));
        TrimScrollback();
        _lastLineWasPrompt = false;
    }
}

/// <summary>
/// A single line of game text plus the visual category it belongs to.
/// Visual styling lives on the AXAML side via <c>DynamicResource</c>; this
/// record only exposes <see cref="IsEcho"/> for the <c>Classes.echo</c>
/// binding and <see cref="Inlines"/> for the highlighted-text renderer.
/// </summary>
public record TextLine(string Text, StreamColor Color,
                       IReadOnlyList<LinkSpan>? Links = null,
                       IReadOnlyList<BoldSpan>? BoldSpans = null,
                       IReadOnlyList<PresetSpan>? PresetSpans = null,
                       string? EchoColor = null,
                       bool Mono = false,
                       string Window = "main",
                       InlineImage? Image = null,
                       string? EchoPreset = null,
                       IReadOnlyList<string>? Context = null)
{
    public bool IsEcho => Color == StreamColor.System;

    /// <summary>Where the <c>#img</c> placeholder sits in <see cref="Text"/> — it is
    /// always the tail, after any timestamp prefix — or null for a text line. The
    /// renderer draws the picture there as ONE inline object, so cross-line
    /// selection counts it as one character and copies the placeholder text.</summary>
    internal (int Start, int Length)? ImageSpan
    {
        get
        {
            if (Image is null) return null;
            var len = Image.Request.Placeholder.Length;
            return Text.Length >= len && Text.EndsWith(Image.Request.Placeholder, StringComparison.Ordinal)
                ? (Text.Length - len, len)
                : null;
        }
    }

    /// <summary>Monospaced font for <c>&lt;output class="mono"&gt;</c> blocks and
    /// <c>#echo mono</c> lines: <c>DisplaySettings.MonoFontFamily</c> (Genie 4's
    /// Mono Font), resolved to the first installed font (#395). Pushed by
    /// <c>DisplaySettings.Apply</c>; also read by the AvaloniaEdit renderer's
    /// colorizer so both renderers use the identical font (#178).</summary>
    internal static FontFamily MonoFont { get; set; } =
        Controls.FontChain.Resolve(Settings.DisplaySettings.DefaultMonoFontFamily);

    /// <summary>The mono font's own size (<c>DisplaySettings.MonoFontSize</c>), or
    /// null to use the window's size.</summary>
    internal static double? MonoFontSize { get; set; }

    /// <summary>
    /// The line broken into styled <see cref="Inline"/> segments by
    /// <see cref="DefaultHighlights"/>. Echo lines bypass highlighting and
    /// render as a single plain run (the AXAML class selector handles their
    /// italic + colour). A styled <c>#echo</c> (<see cref="EchoColor"/> /
    /// <see cref="Mono"/>) sets the run's foreground/font directly so it
    /// overrides the class styling. Each access produces a fresh list — Avalonia
    /// <see cref="Inline"/>s can only belong to one parent, so we don't cache.
    /// </summary>
    public IReadOnlyList<Inline> Inlines
    {
        get
        {
            // #361: an #img line is its timestamp prefix (if any) plus the picture.
            // No highlighting — the placeholder is a stand-in, not game text.
            if (ImageSpan is { } img)
            {
                var parts = new List<Inline>(2);
                if (img.Start > 0) parts.Add(new Run(Text[..img.Start]));
                parts.Add(new InlineUIContainer
                {
                    Child             = Image!.CreateControl(),
                    BaselineAlignment = BaselineAlignment.TextBottom,
                });
                return parts;
            }

            // Echo lines (#echo / script output) render as one run, optionally
            // styled with a colour and/or the monospace font (EchoColor implies
            // an echo line, so this branch owns both #echo cases).
            if (IsEcho)
            {
                // #362: an echo carrying {display:command} inline links keeps its
                // echo styling between the links; each link is a clickable inline.
                var echoLinks = DefaultHighlights.ValidLinks(Text, Links);
                if (echoLinks.Count > 0)
                    return DefaultHighlights.PlainWithLinks(Text, echoLinks, EchoRun);
                return [EchoRun(Text)];
            }

            // Game text: full highlighting. A <output class="mono"> block —
            // maps, stat tables, appraisals — keeps its highlights but renders
            // in the monospace font, so a proportional game font doesn't break
            // the column alignment (public #178).
            var inlines = DefaultHighlights.Tokenize(Text, Links, BoldSpans, PresetSpans, Window, Context);
            if (Mono)
                foreach (var inl in inlines)
                {
                    inl.FontFamily = MonoFont;
                    if (MonoFontSize is { } size) inl.FontSize = size;
                }
            return inlines;
        }
    }

    /// <summary>A run of this echo line's text, carrying its colour (see
    /// <see cref="EchoForeground"/>) and mono font. The AXAML <c>.echo</c> class
    /// supplies the italic style and the fallback colour.</summary>
    private Run EchoRun(string text)
    {
        var run = new Run(text);
        if (Mono && MonoFontSize is { } size) run.FontSize = size;
        if (Mono) run.FontFamily = MonoFont;
        if (EchoForeground() is { } fg) run.Foreground = fg;
        return run;
    }

    /// <summary>This echo line's foreground: an explicit <c>#echo</c> colour when it
    /// carries one, else its preset's (<see cref="EchoPreset"/>, public #406) — read
    /// at render time so a preset edit repaints existing lines. Null when neither
    /// applies (no preset, or the preset is "Default"): the caller keeps the
    /// <c>.echo</c> class colour, which is the normal game-text colour. Shared with
    /// the AvaloniaEdit colorizer so both renderers resolve it identically.</summary>
    internal IBrush? EchoForeground()
    {
        if (EchoColor is not null && TryParseColor(EchoColor, out var c))
            return new SolidColorBrush(c);
        return EchoPreset is null ? null : DefaultHighlights.PresetForeground(EchoPreset);
    }

    /// <summary>Parse a Genie 4 echo colour — a named colour (Yellow, DodgerBlue)
    /// or <c>#rrggbb</c> hex. Returns false (caller keeps the default colour) on
    /// anything Avalonia can't parse.</summary>
    private static bool TryParseColor(string token, out Avalonia.Media.Color color)
    {
        try { color = Avalonia.Media.Color.Parse(token); return true; }
        catch { color = default; return false; }
    }
}

public enum StreamColor { Main, Logons, Talk, Whisper, Thought, Combat, Familiar, System }
