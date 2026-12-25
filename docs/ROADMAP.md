# Genie 5 Roadmap

This is the public roadmap — what has shipped through `5.1.0`, what comes
next, and what's planned beyond that. The goal is to
keep contributors and testers oriented on where the project is going and where
help is most welcome.

Items are grouped into **horizons**, not hard dates:

- **Horizon 1 — Hardening after 5.0.0**: the short list that comes first in
  the monthly releases. This is where help moves the needle most.
- **Horizon 2 — Near-term wins**: low-risk parity and quality-of-life items
  that can ship in a point release without an architecture debate.
- **Horizon 3 — Differentiators**: the features that make Genie 5 more
  than a faithful Genie 4 port. Scoped, and sequenced after the hardening work.
- **Horizon 4 — Expansion bets**: the longer-arc "platform" ideas.

**Release cadence.** From 5.0.0 on there is **one stable release a month, on
the third Saturday**: 5.1 on 19 December 2026, 5.2 on Wednesday 13 January 2027 (brought forward from the 16th), 5.3 on
20 February, 5.4 on 20 March, 5.5 on 17 April. Each is published as a pre-release a week
earlier and promoted to stable once that week of testing is clean, so the date
is fixed and anything not ready moves to the next month. Crashes, data loss,
security fixes, login failures and regressions that break Genie 4 scripts or
settings do not wait for the month: they ship as a patch release (5.0.1,
5.0.2, …) after 24 to 48 hours as a pre-release. Every open issue carries the
milestone of the release it is aimed at, or **Backlog**.

If you want to pick up an item, **open an issue first** so we don't end up with
two parallel PRs. Roadmap edits land via PR the same as code — when you start an
item, the same PR that adds the first commit should move it to the shipped list.

---

## Where we are — v5.1.0

Genie 5 is a working, cross-platform DragonRealms client. **5.0.0 "True
Colours"** (22 November 2026) was its first stable release, and the monthly
releases since then are hardening and Genie 4 parity — most of their changes
come from player reports and from Genie 4 scripts that behave differently here.
The open work for each month is on the
[milestones](https://github.com/GenieClient/Genie5/milestones), which are more
current than this page.

**5.1.0** (19 December, tested as six pre-releases) is the first monthly
release. Plugins load when Genie starts, as in Genie 4. Genie can log in
through Lich the way Genie 4's `#lc` did (**Lich proxy (Genie 4 style)**, #447),
the Lich modes now use Lich's own names, and a Lich on another machine is
confirmed before Genie sends it your login (#539). Scripts, triggers and aliases
can no longer change the settings that start a program or redirect the login
(#538). The Layout menu gains **Save Default Layout** and **Browse for
Layout…**, and Genie starts in the global default layout, as in Genie 4. Around
that, a long run of Genie 4 behaviour fixes: scripts get Genie 4's "Connection
closed." line and carry on after a disconnect, bracketed variable names read
back, hyphenated and dotted words in a condition are text rather than
arithmetic, a typed line fires a trigger once, disabled rules stay off after
`#save all`, and the mapper stops guessing between rooms that look the same.
Plugin updates work on Windows, and a failed update check no longer reads as
"up to date".

**5.0.1 "Safe Keeping"** (3 December) was a fixes release: `#config automapper`
is the mapper's on/off switch again, `#save` / `#load` are back and `#save all`
leaves shared rules alone, Linux memory no longer grows when a font is missing
(#393), the saved-logins file is private to your user on Linux and macOS, and
map, script and plugin updates download from GitHub over HTTPS and nowhere
else. It also lets the Mapper sit as a small docked minimap.

**5.0.0** made the Presets tab work as it did in Genie 4: presets colour typed
and script commands, script output, the vitals bars, the map and the window
chrome, and repaint at once. It added roundtime as a countdown bar, a combined
spell timer, two windowed-mode layouts and opt-in festival maps, drew
column-aligned output in a monospace font on Linux with the Mono font setting
restored, and fixed two crashes and a run of script-timing and map-boundary
travel bugs found in Linux testing (largely contributor changes). The updater
gained a real stable channel: stable releases and pre-releases are published
separately from then on.

<details>
<summary>How we got to 5.0.0 — the beta releases</summary>

**beta.5** moved the whole solution to
.NET 10; beta.5.1 was built almost entirely from player reports; **beta.6**
put every timer on the server's clock (#261), hardened the script engine
(#242), landed the mapper-tracking batch, and brought Alteration Buddy
in-house; **beta.7** makes scrolled-back reading hold still with honest copy
(#293, #298) and teaches the Experience window the classic EXPTracker options
(#272); and **beta.8** lands the server-dialog capture groundwork with the
`#dialogs` reporting flow (#156), layers per-character rules over the shared
global set (#257), fixes `#eval` composition in value position (#300), brings
SGE-over-TLS to Linux and macOS (#316), and blinks inactive tabs on activity;
**beta.8.2** gives every Configuration list panel a live search box and
teaches the automapper named-object hidden exits; **beta.8.3** moves the
whole game pipeline onto its own thread so a wedged script can no longer
freeze the client (#251), runs Genie 4's embedded `<% %>` JavaScript blocks
again (#322), and makes a plugin's `/commands` work from scripts, aliases and
triggers alike (#325, #326); and **beta.9** gives the dialogs DragonRealms has
always sent somewhere to appear — they render as real dockable panels built
from whatever controls the server sent (#156 Phase 1), and their stream text
stops leaking into the main window (#324). It also gives the room's contents
an Objects window (#329), lets dock groups hide their banner (#320), and
carries a batch of durability fixes: one bad line of game text can no longer
stop your output, an interrupted `profiles.json` write can no longer lock you
out, panels re-opened into a squeezed-out column appear again (#331),
long-running `.js` scripts stop hitting a phantom memory cap (#330), and
`waiteval` follows a variable that changes while it waits (#332); and
**beta.9.5** makes a Genie 4 config folder arrive intact — highlights and
names import in Genie 4's argument order rather than colliding into two
garbage rules, macros fire, alias arguments substitute, braced payloads
survive, and the importer now reports every rule it dropped instead of a
bare skip count. It also stops Update Maps damaging the user's maps through
a lossy exporter (#352), ships the Genie 4 workspace as the "Heirloom"
layout, and brings SimuCoins in-house (#328); and **beta.9.6** teaches the
windows DragonRealms sends where they belong — server dialogs get a settings
page, honour the game's placement hints and can open beside any window you
name, while Friends & Enemies and another character's injuries render as
content rather than sprite names (#156, #341, #342, #345). The mapper draws
rooms and labels at their Genie 4 pixels, edits labels, tags and notes, keeps
a floor you are not on as a faint map, builds its legend from what the floor
actually shows, and offers map spoiler settings (#254) and a one-click
**Repair Maps** (#352). Around that: Genie 4's `{display:command}` inline
links (#362) and `@` / `\x` directives (#348), `#scriptcheck` (#239), Genie 4
`.layout` import (#319), panels that reopen floating where you left them
(#359), bars that dock top or bottom and ride on saved layouts (#349, #357),
and a script-engine parity and durability batch — `%list.length`, bare sigil
assignment, `genie.put("#…")`, container contents in their own window (#336)
and charged spells keeping their time left (#301); and **beta.9.7** gives
Empaths a Healing window — per-patient body diagrams, click-to-heal, and
DragonRealms' injuries dialog folded in with right-click transfer (#263, #375)
— and ships the built-in script editor (#243), `#shunt` (#248), per-window logs
(#270), `/spellinfo` (#267), system voices for text to speech (#368), `#img`
(#361) and precompiled, faster-starting builds (#288), with a further run of
Genie 4 script-engine parity fixes (adjacent function arguments, `%name(...)`
indexing, base-10 `log()`).
**beta.9.8** is a fixes-only follow-up: the mapper no longer overwrites a good
map link on a wrong room match, `#mapper reset` reloads the zone from disk,
and a coloured `#echo >window` keeps its colour.

**beta.9.9** is a mapper release: return portals (Fang Cove's EXIT portal) route
back to where you entered, the map editor gains **Add Room Here** and **Link
to…**, the Cross-Zone Connections editor picks zones and rooms from lists,
Record starts off every session, and the mapper stops overwriting links or
confusing identical rooms. **beta.9.9.1** is a small fixes release: the Injuries
panel reads nerve damage and the tail from `health` with the server dialog
winning on conflicts, AutoLog rolls to the new day's file at midnight, and
Cross-Zone Connections loads again. **beta.9.10** is an Empath release: the
Healing window draws the Injuries window's body as four figures or one overlay,
with bulk-take options, partial takes and patient link messages, and AutoLog
falls back to a numbered file when another copy holds the day's log.
**beta.9.10.1** is a small fixes release: Healing-window right-click transfers
outside wounds and scars too, the Mobs ignore list scrolls, the mana pulse is a
typed event instead of an unknown tag, and Find on the experimental editor
renderer opens the editor's own search panel (a contributor change).
Self-update was **verified end-to-end on all three platforms** along the way
(#27 — thanks @dylb0t for the macOS validation).

</details>

Highlights of what works today:

- **Connection** — SGE direct auth (TLS on 7910 by default, plaintext 7900
  fallback), Lich 5 (Headless Lich and Lich proxy (Genie 4 style) modes,
  `#lc`, owned-Lich auto-launch and `#config lichdebug` diagnostics), and dev-replay from recorded XML sessions.
- **Parser** — stateful StormFront XML + bare-text parser with a large typed
  event vocabulary; handles the merge-seam, preset, hand-body, and stream-
  routing edge cases documented in [SGE_PROTOCOL.md](SGE_PROTOCOL.md) and
  [dr-xml-protocol.md](dr-xml-protocol.md).
- **Game state** — live snapshot of room, exits, vitals, hands, status, stance,
  spell timer, injuries, monster count, and creature status.
- **Script engine** — faithful Genie 4 `.cmd` compatibility (`#class`,
  `#alias`, `#var`, `#tvar`, `#highlight`, `#trigger`, `#action`, `#substitute`,
  `#gag`, `#macro`, `#preset`, `#names`, eval-triggers) with save/load and
  per-character `.cfg` persistence, plus a Script Manager panel.
- **JavaScript `.js` array scripts** — a Jint-based engine running beside the
  `.cmd` interpreter, with the `genie.*` bridge, `include foo.js` function
  libraries, and memory + runaway-loop guards.
- **AutoMapper** — click-to-walk with compliance gating, skill-weighted Dijkstra
  pathfinding, cross-zone routing, `#mapper` CLI parity, multi-level ghost
  rooms, and an AutoMapper Settings dialog.
- **UI** — Avalonia + Dock.Avalonia dockable/floating panels, named layout
  presets, per-window highlight scoping, right-click title-bar menus on floats,
  themes (light/dark base + per-stream colours), sound on triggers/highlights,
  scene artwork, monospace `<output>` rendering, and a first-class Inventory
  View window.
- **Plugins** — `Genie.Plugins.Abstractions` + `PluginManager` with per-plugin
  load-context isolation, `#plugin` load/unload, transform hooks
  (`OnGameText`/`OnEcho`/`OnInput`), and built-in extensions (EXP tracker,
  Inventory View, Spell Timer, Time Tracker, Circle Calc).
- **Runtime** — .NET 10, the current LTS (supported to November 2028). Shipped
  in beta.5; every download still bundles the runtime it needs.
- **Updater** — in-process update system (Core via Velopack, Maps + Plugins via
  GitHub feeds) with stable and beta channels. Self-update is **live and verified
  end-to-end on Windows, macOS, and Linux** (#27), including the AppImage
  self-replace leg and delta feeds on all four platform channels.
- **Code signing** — every tagged release is EV-signed under Shadow Realms LLC
  (the project's support partner) via SignPath, after per-release maintainer
  approval. First signed release: `v5.0.0-alpha.10`.
- **Release artifacts** — every tag attaches Windows / macOS (Apple Silicon +
  Intel) / Linux builds plus the Velopack update feeds.

For the full per-release history see [RELEASE_NOTES.md](../RELEASE_NOTES.md).

---

## Horizon 1 — Hardening after 5.0.0 🎯

This is the short list that comes first in the monthly releases after 5.0.0.
The tracks are independent.

**Rough order of attack.** If you're looking for where the next commit does the
most good:

1. **Track A (security)** — the first priority, and the one with the longest
   tail. Two items aimed at 5.1 slipped and are now aimed at 5.3; see the track.
2. **Track D (player reports)** — the Genie 4 regressions players have reported
   against the current release. This is most of the
   [5.2 milestone](https://github.com/GenieClient/Genie5/milestone/7).
3. **Track F (stability)** — four grouped fixes from the stability review,
   aimed at 5.3. Several are good first contributions.
4. **Tracks B, C and E are done** — server dialogs render as real panels (#156),
   self-update is verified end-to-end on all three platforms (#27), and the
   in-app script editor shipped in beta.9.7 after the script validator landed
   as `#scriptcheck`
   ([#239](https://github.com/GenieClient/Genie5/issues/239)). Breakpoints and a
   live debugger are a later item.

### Track A — Security-hardening backlog 🔒

The security review run during the beta produced a hardening backlog. Login
over TLS, the session-key logging fix, the path-traversal fixes in the
updaters and in script includes, and a match timeout on script and rule
regexes shipped before 5.0.0. Since then:

- **Shipped in 5.0.1:** map, script and plugin updates download only from a
  GitHub host over HTTPS, checked at every redirect; the profile file that
  holds saved logins is readable by your user only on Linux and macOS.
- **Shipped in 5.1.0:** scripts, triggers, aliases and macros can no longer
  change the settings that start a program or redirect the login — `lichpath`,
  `lichargs`, `lichserver`, `editor`, `plugindir` and the rest are set only
  from a line you type ([#538](https://github.com/GenieClient/Genie5/issues/538)).

Still open:

- Plugin DLLs are loaded without signature/hash verification. A plugin runs
  with your user's rights, so install only plugins you trust. The fix checks a
  plugin from the curated registry against a pinned hash every time it loads
  ([#582](https://github.com/GenieClient/Genie5/issues/582), aimed at 5.3).
- Stored-password key derivation uses a non-secret machine name — move the key
  to the OS keystore (DPAPI, Keychain, Secret Service), migrating saved logins
  transparently ([#583](https://github.com/GenieClient/Genie5/issues/583), aimed
  at 5.3).
- No dependency vulnerability scanning yet, and GitHub Actions are pinned by
  tag rather than commit
  ([#546](https://github.com/GenieClient/Genie5/issues/546), aimed at 5.2).
- The rest of the script lockdown that #538 started: `#log >` writing outside
  the Logs folder and `#plugin add` / `update` from a script
  ([#553](https://github.com/GenieClient/Genie5/issues/553),
  [#558](https://github.com/GenieClient/Genie5/issues/558), fixed for 5.2).
- No adversarial testing of the parser against a hostile stream yet — a fuzz
  harness and hard caps on the parser's buffers
  ([#584](https://github.com/GenieClient/Genie5/issues/584), aimed at 5.4, help
  wanted).
- AI-pipeline redaction is documented but not yet enforced on the send path
  (must land before any AI surface ships — see Horizon 3). The pipeline moves
  out of `Genie.Core` into an optional assembly, with redaction on its send
  path ([#609](https://github.com/GenieClient/Genie5/issues/609), aimed at 5.3).

These items now have public issues, labelled
[`security-hardening`](https://github.com/GenieClient/Genie5/issues?q=is%3Aissue+is%3Aopen+label%3Asecurity-hardening).
A live vulnerability still goes through [SECURITY.md](../SECURITY.md), not an
issue. **This track is the first priority for the monthly releases.** Plugin
hash verification and the password key were aimed at 5.1 and did not make it;
both are now aimed at 5.3.

### Track B — Server-driven dialog windows ✅ *done*

A generic renderer for the `<dialogData>` panels DR sends — bank, store, spell
prep, feats, character profile, TDP, and friends. The parser already captures
`dialogData`; the Injuries panel proves the pattern but was built bespoke. The
work is a generic `ServerDialogService` + a data-driven Avalonia view so any of
these panels renders without per-panel code. This was the **biggest remaining
Genie 4 parity gap.** Tracked as
[#156](https://github.com/GenieClient/Genie5/issues/156).

**Beta.8 shipped the capture half**: typed dialog events, a first-sighting
journal (`Logs/dialog_journal.xml`), and the `#dialogs list` / `#dialogs
report` flow that turns a sighting into a pre-filled GitHub issue. These
dialogs are situational (profile `/edit`, feat removal, spell choices), so
**player reports are how the renderer's fixture library gets built** — if you
see a `[dialogs] … captured` line in play, reporting it is direct roadmap
help.

**The renderer half shipped in beta.9.** A server
dialog opens as an ordinary panel you can dock, float, or send to its own
window, built from whatever controls DR sent rather than from per-panel code —
which was the whole point of the track. Its arrangement is derived from the
coordinates in the message instead of fixed pixels, so a dialog laid out for a
small fixed window reflows into the space your panel actually has; a control
type Genie doesn't know yet renders as a labelled placeholder rather than
vanishing, so gaps stay visible and reportable. Where each dialog lives is
remembered per character profile, asked once the first time it appears.

#156 closed with 5.0.0. Another character's injuries shipped as a bespoke view
in beta.9.6; the one piece left, the aim timer, is tracked as
[#436](https://github.com/GenieClient/Genie5/issues/436).

### Track C — macOS / Linux self-update ✅ *done*

**Verified end-to-end on all three platforms** and closed
([#27](https://github.com/GenieClient/Genie5/issues/27)). The Linux leg ran
the full loop on a deliberately minimal environment — AppImage launch, live
game session, delta update, self-replace in place, relaunch on the new
version with the data root intact — and the macOS legs were validated by
@dylb0t. Fallout fixed along the way: app-local ICU bundling for minimal
distros (#314, shipped in beta.8) and the one-cipher-suite TLS handshake on
Linux/macOS (#316, shipped in beta.8); per-distro first-run notes live on the
wiki.

### Track D — Player reports

Burn down what players report against the current release. 5.0.1 and 5.1.0
were built mostly from these reports. The set aimed at 5.2, most of them
places where Genie 5 behaves differently from Genie 4:

- **Script variables:** `$lastcommand` ignores commands a script sent
  ([#577](https://github.com/GenieClient/Genie5/issues/577)), `$prompt` lacks
  its status letters unless the game's StatusPrompt flag is on
  ([#564](https://github.com/GenieClient/Genie5/issues/564)), `$monsterlist`
  runs a creature's name into the next object
  ([#566](https://github.com/GenieClient/Genie5/issues/566)), and a hyphen next
  to a digit is still read as subtraction
  ([#560](https://github.com/GenieClient/Genie5/issues/560)).
- **Mapper script variables:** `$northid`…`$downid`, `$roomcolor`,
  `$destination`, `$mapperpath`, the "Mapped exits:" echo and `$roomportals`
  ([#498](https://github.com/GenieClient/Genie5/issues/498),
  [#497](https://github.com/GenieClient/Genie5/issues/497)), and map parse
  errors surfaced in the game window
  ([#391](https://github.com/GenieClient/Genie5/issues/391)).
- **Layouts and windowed mode:** sized layouts, snapping, per-character or
  global Save Default Layout, and adding your own windows in Configuration
  ([#493](https://github.com/GenieClient/Genie5/issues/493),
  [#492](https://github.com/GenieClient/Genie5/issues/492),
  [#506](https://github.com/GenieClient/Genie5/issues/506),
  [#500](https://github.com/GenieClient/Genie5/issues/500),
  [#501](https://github.com/GenieClient/Genie5/issues/501)).
- **Settings:** names and presets from a Genie 4 import not loaded at connect
  ([#534](https://github.com/GenieClient/Genie5/issues/534)), faint text on the
  light themes ([#554](https://github.com/GenieClient/Genie5/issues/554)), and
  the disconnect popup off by default
  ([#555](https://github.com/GenieClient/Genie5/issues/555)).

The full list is the
[5.2 milestone](https://github.com/GenieClient/Genie5/milestone/7).

### Track F — Stability and performance

A stability and performance review of the connection, parser, game-state and
UI layers found a set of races, leaks and hot-path allocations. None is a
known field crash, but each can turn into one under the right timing. They are
grouped into four issues, all aimed at 5.3, and each issue's numbered items
can land as separate small PRs:

- Connection lifecycle: the send/teardown race during a reconnect, a BOM on
  the first command, swallowed send failures, a TLS read-idle misreport, and
  stopping Genie's own Lich by a reused PID
  ([#585](https://github.com/GenieClient/Genie5/issues/585)).
- The character-status set read from other threads while the game thread
  writes it, which can let AutoWalk keep walking while stunned
  ([#586](https://github.com/GenieClient/Genie5/issues/586), a good first issue).
- Parser hot-path allocations
  ([#587](https://github.com/GenieClient/Genie5/issues/587), help wanted).
- UI and `.js` resource leaks, and a UI freeze when rules are applied to a long
  scrollback ([#588](https://github.com/GenieClient/Genie5/issues/588)).

### Track E — In-app script editor ✅ *shipped in beta.9.7*

`#edit`, Script Manager ▸ Edit and the Script Bar open an in-app editor with
`.cmd` / `.js` syntax colouring, Ctrl+S / Ctrl+F, and prompts for unsaved and
outside-changed files ([#243](https://github.com/GenieClient/Genie5/issues/243)).
`#config externaleditor on` keeps a user's own editor. Breakpoints and the live
`$variable` / script-state **debugger** stay a later differentiator
(Horizon 3).

---

## Parallel track — GemStone IV 🎲

*Runs alongside the horizons, not after them.* GemStone IV is the biggest growth
lever available and reuses almost the entire stack — the same **SGE** login and
the [Wrayth protocol](https://gswiki.play.net/Wrayth_protocol) the parser already
speaks — so it earns its own near-term track rather than a spot at the far
horizon.

**DragonRealms shipped first**, as planned: stable 5.0 did not wait on it.
The first step is in 5.5: a game-module seam in `Genie.Core` that makes
DragonRealms module #1 with no behaviour change ([#607](https://github.com/GenieClient/Genie5/issues/607)), and a time-boxed
GemStone spike on top of it: log in, render text, show vitals ([#608](https://github.com/GenieClient/Genie5/issues/608)). The
full five-phase build below is committed only if GemStone players turn up to
test the spike. If that's you, say so on [#608](https://github.com/GenieClient/Genie5/issues/608).

Why near-term and not "someday": the connection layer already speaks SGE with a
game code, and GemStone mirrors DR's instance shape — **Prime / Platinum /
Shattered / Test**, where Shattered is the Fallen analogue, so the
attendance-gated auto-reconnect carries straight over unchanged. What's genuinely new is
game-specific, and it phases cleanly:

1. **Connect** — game selection in the connect flow + GemStone's SGE game code;
   reach a live GemStone session over the existing transport.
2. **Parse** — a GemStone slice of the Wrayth parser: its own tags, streams, and
   the spell / experience / wounds systems that differ from DR. Decide
   share-vs-fork per subsystem.
3. **State** — a GemStone game-state model beside the DR one.
4. **Surface** — the panels that differ (GemStone vitals, spells, wounds).
5. **Instances** — Prime / Platinum / Shattered / Test parity.

Design questions: how much parser / state to share vs. fork, and script-community
fit (GemStone's scripting culture differs from DR's). Reference:
[play.net/gs4](https://www.play.net/gs4/play/).

---

## Horizon 2 — Near-term wins 🔧

Low-risk items that can ship in any monthly release. Scoped well enough to pick up
without a deep architecture discussion.

> The **.NET 10 runtime retarget** that sat here shipped in beta.5 — see
> "Where we are" above, and [NET10_UPGRADE.md](NET10_UPGRADE.md) for the
> reasoning and contributor impact.

### Genie 4 plugin catalogue — parity audit and ports

An audit of all 21 Genie 4 plugins, tracking for each one whether it's already
built into Genie 5, worth porting, or safe to retire. The umbrella and its
disposition table live in
[#271](https://github.com/GenieClient/Genie5/issues/271); the individual ports
are filed beneath it. Three have shipped in beta.9.7 — Crutch
([#263](https://github.com/GenieClient/Genie5/issues/263), as the Healing
window, and the largest of them), SpellInfo
([#267](https://github.com/GenieClient/Genie5/issues/267), as `/spellinfo`) and
per-window logging
([#270](https://github.com/GenieClient/Genie5/issues/270), as `#windowlog`).
Bank Tracker and BestiaryQuery are still to come, each with its own issue.
Bank Tracker ([#595](https://github.com/GenieClient/Genie5/issues/595)) is waiting for a captured bank dialog: if you see a
`[dialogs] … captured` line at a bank, `#dialogs report` unblocks it.
BestiaryQuery ([#596](https://github.com/GenieClient/Genie5/issues/596)) needs a live data source, because its original wiki
query is dead.

Two are retired rather than pending. ExpEcho's behaviour shipped built-in with
the beta.7 Experience window. Combat Tracker
([#265](https://github.com/GenieClient/Genie5/issues/265)) was closed
`not planned` in September 2026 — the issue asked whether anyone still used it
and nobody did. Say so if you want it back.

Several carry a `design-question` label rather than a spec: the Genie 5 plugin
contract is deliberately UI-free, so a plugin whose whole value is a clickable
window needs a decision on built-in panel vs. plugin before code. **If you used
one of these in Genie 4, saying so on its issue is the most useful input we can
get** — a few are open questions about whether anyone still wants them at all.

Related: the classic ExpTracker sort/echo/rested options shipped built-in on
the Experience window in beta.7.

### Multi-line regex matching (per-rule opt-in)

All four pattern engines (trigger / highlight / substitute / gag) match one line
at a time. Add a per-rule `MultiLine` flag that matches against a rolling buffer
of the last *N* lines. Genie 4 is also per-line, so this is a superset, not a
compat break. Tracked as
[#22](https://github.com/GenieClient/Genie5/issues/22), aimed at 5.4.

### Scripting platform — aimed at 5.4

Lich scripts query typed game objects and lean on a shared library of
battle-tested helpers. Genie scripts mostly match flat strings and hand-roll
their own retry logic. Four issues close most of that gap without leaving
`.cmd` / `.js`:

- Structured game state for `.js` scripts: `genie.room`, `genie.injuries`,
  `genie.effects()`, `genie.skills()`, plus an enumeration primitive for `.cmd`
  ([#589](https://github.com/GenieClient/Genie5/issues/589)). It exposes state Genie already has, so no parser work is needed.
- Interval timers, connect/disconnect scripts and a script autostart list
  ([#590](https://github.com/GenieClient/Genie5/issues/590)). Nothing runs without a connected, attended session.
- Script updates that never overwrite a script you edited locally ([#591](https://github.com/GenieClient/Genie5/issues/591)).
- A shared retry/recovery library, `commons.cmd` / `commons.js` ([#592](https://github.com/GenieClient/Genie5/issues/592), a
  design question: help wanted from experienced scripters).
### Trigger / substitute quality (Genie 4 parity)

Small, well-shaped items sourced from the Genie 4 tracker — credit the original
reporters when implemented. One is left:

- **Ignore a leading timestamp when matching** — user-timestamped log lines
  still fire their triggers. Genie 4
  [#168](https://github.com/GenieClient/Genie4/issues/168); tracked as
  [#593](https://github.com/GenieClient/Genie5/issues/593), aimed at 5.5 (a good first issue).

Shipped from this list: whole-word-only substitutes (`wholeword`, Genie 4
[#123](https://github.com/GenieClient/Genie4/issues/123)), global variables in
substitute replacement text (Genie 4
[#91](https://github.com/GenieClient/Genie4/issues/91)), and
`$scriptlistpaused` / `$scriptlistactive` with `#script` over a list (Genie 4
[#47](https://github.com/GenieClient/Genie4/issues/47)). Routing output to a
named window, `#shunt` (Genie 4
[#81](https://github.com/GenieClient/Genie4/issues/81)), shipped in beta.9.7.

### Compatibility regression tests ✅ *both cases closed*

Port-fidelity guards, not features — an assert-based suite around the documented
parser / script-engine edge cases. Both listed cases are now closed, but they
closed in opposite ways, which is worth recording:

- `unixtime` with `waiteval` — Genie 4
  [#179](https://github.com/GenieClient/Genie4/issues/179). **Reproduced.** It
  was a real defect in Genie 5, and `$unixtime` turned out to be only the
  visible edge of it: `waiteval` stored its expression already
  variable-substituted, so *any* variable was frozen at the moment the wait
  armed. Fixed and tracked as
  [#332](https://github.com/GenieClient/Genie5/issues/332); the guard now stops
  it regressing.
- `contains()` inside multi-variant evaluation — Genie 4
  [#145](https://github.com/GenieClient/Genie4/issues/145). **Does not
  reproduce**, and structurally cannot. Genie 5's evaluator is recursive
  descent: `ParseIdentOrCall` consumes a call's argument list through a nested
  `ParseOr` and then requires its own `)`, so a call's closing parenthesis can
  never close the group around it. Genie 4 hit this because its flat-queue
  evaluator returned on `SectionEndType`. Covered by a guard so a future rewrite
  that abandons recursive descent doesn't quietly reintroduce it.

Both guards shipped in beta.9. The pattern is worth repeating: each one pins a
behaviour Genie 4 documented, so a future refactor that diverges fails a test
instead of arriving as a field report — and a case that *can't* happen is worth
pinning for the same reason. New port-fidelity cases belong here as they turn up.

### Map format decision

Genie 4 map files are UTF-16 BOM LE; UTF-8 was requested (Genie 4
[#166](https://github.com/GenieClient/Genie4/issues/166)). Tension with the
"map format cannot change — many forks depend on it" constraint; the likely
resolution is **read both, write UTF-8**. Needs a deliberate decision before any
change, and first a Genie 4 tester to check whether Genie 4 loads a UTF-8 map.
Tracked as [#594](https://github.com/GenieClient/Genie5/issues/594).

### Server room ids in the community maps

The game names the room you are in (`<nav rm="…"/>`), but the community maps
don't carry that id, so the mapper works the room out from its title,
description and exits — which is where twin rooms and day/night descriptions
send it wrong. Stamping a `server_id` on each map node would let it place you
with certainty. Genie 5 already reads and writes the attribute; what's open is
how players contribute ids back and whether Genie 4 saving a map (which drops
the attribute) is acceptable. **A Genie 4 tester on Windows is needed** before
any ids go into the maps repo. Tracked as
[#499](https://github.com/GenieClient/Genie5/issues/499), aimed at 5.3.

### Genie 4 `#mapper` subcommands

Genie 4's `#mapper roomid <N>` (used by some imported Genie 4 triggers) and a
handful of other `#mapper` subcommands aren't in Genie 5. An audit will decide,
command by command, whether each is supported, replaced or intentionally
dropped ([#610](https://github.com/GenieClient/Genie5/issues/610), aimed at 5.3, help wanted).

---

## Horizon 3 — Differentiators 🚀

The features that make Genie 5 more than a faithful port. All scoped; all
sequenced after the Horizon 1 hardening. Ranked roughly by value-to-risk — items nearer the
top are cleaner wins.

Every AI-driven item is constrained by [POLICY.md](POLICY.md): the AI may
**suggest**, the user must **apply**; it must **never** drive
`Commands.ProcessInput`; and other players' speech is stripped before any
external send. The advisory/agentive line is a hard architectural wall.

### Accessibility — screen-reader support

Text MUDs have a real blind / low-vision audience. The text-to-speech half of
this already **shipped in alpha.7.5** — offline neural voices, `#speak` /
`#tts`, selective per-stream read-aloud (speak whispers + combat, mute
atmospherics), and per-rule Speak. What remains is the screen-reader half:
Avalonia automation-peer support and labelling of the game window, vitals, and
hands strips so assistive tech (NVDA, Narrator, VoiceOver) can navigate the
client itself. Inclusive, compliance-free, and a clear differentiator. A
strong first pick for Horizon 3. Tracked as [#598](https://github.com/GenieClient/Genie5/issues/598), aimed at 5.5, starting
with Windows and macOS. Testing by a screen-reader user is the most valuable
help here.

### Avalonia 12 migration

The UI-framework major upgrade, decoupled from the .NET 10 runtime retarget
(Horizon 2) that lands first. Avalonia 12 targets .NET 10 and its headline
wins map directly onto this roadmap: a native Linux screen-reader backend
(AT-SPI2 — feeds the accessibility item above), Wayland groundwork, and
rendering performance. It's bigger than a version bump: the
`Avalonia.ReactiveUI` integration package is discontinued in 12, so the move
carries a swap to `ReactiveUI.Avalonia` plus a major ReactiveUI upgrade (and
retiring the Fody weaver for source generators). No deadline pressure — the
Avalonia 11.3 line still receives patch releases in parallel with 12.x. A
time-boxed spike is approved
([#290](https://github.com/GenieClient/Genie5/issues/290)) and aimed at 5.3;
if the spike does not pass, the migration moves to a later release rather
than holding that one. Before the migration itself, the main window's
8,600-line view-model is split into feature view-models with no behaviour
change ([#606](https://github.com/GenieClient/Genie5/issues/606), aimed at 5.3, one slice per PR), so the migration lands as
reviewable pieces instead of one large diff.

### Plugin marketplace + signing / trust

Browse, install, and update plugins in-app, with a signed-package trust model as
the security substrate ([#602](https://github.com/GenieClient/Genie5/issues/602)). Reference implementation is parked until the
plugin hash verification in Horizon 1 Track A ([#582](https://github.com/GenieClient/Genie5/issues/582)) lands; that is aimed at
5.3.

### Hunting / combat analytics with history

The EXP tracker captures a point-in-time view; persisting history and charting
trends (XP/hour, kills/hour, skill-gain curves, deaths-by-creature) is the new
part. Sticky for the hunting-optimization users who drive script usage. Solo
analytics ship freely; any party/group analytics need explicit per-player
opt-in (other players' data). Tracked as [#601](https://github.com/GenieClient/Genie5/issues/601).

### Community content packaging

Extend the signing/trust model beyond DLLs to a signed "Genie package" bundling
scripts + triggers + highlights + map edits, with one-click import/export. The
plugin-trust model is the substrate; this is the distribution layer that grows
the ecosystem. Tracked as [#603](https://github.com/GenieClient/Genie5/issues/603).

### Script debugger — breakpoints + live state inspector

The in-app **editor** shipped in beta.9.7 (Horizon 1, Track E). The step
beyond Genie 4 that comes later is the **debugger** layered on top of it:
breakpoints and a live `$variable` / script-state inspector for both `.cmd` and
`.js`. Much of the runtime introspection already exists. Tracked as [#599](https://github.com/GenieClient/Genie5/issues/599).

### Full-text search across archived sessions

In-session Find already exists. Making the on-disk session history (Session
Recorder + AutoLog) searchable in-app — "find every time X whispered me" — is
mostly index + UI over data that's already on disk. Tracked as [#600](https://github.com/GenieClient/Genie5/issues/600).

### Desktop notifications for unfocused events

OS toast notifications when the window isn't focused (someone whispers you,
you're attacked, roundtime cleared). Policy-safe by construction — it *notifies*,
it never *acts*. Reuses the existing sound-on-trigger stream classification.
Tracked as [#597](https://github.com/GenieClient/Genie5/issues/597), aimed at 5.5 (help wanted).

### AI-assisted advisor mode ⚠ compliance-gated

An advisory panel that surfaces suggestions (trigger/alias ideas from
highlighted text; "your buff expires in 90 seconds") the user reads and chooses
to apply. The AI foundation (`AiConfig`, `AiContextBuffer`) exists, and the
first step — moving it out of `Genie.Core` into the optional `Genie.Ai`
assembly with redaction enforced on its send path
([#609](https://github.com/GenieClient/Genie5/issues/609)) — is **done**: no
shipped build references the assembly, and the G2 redaction tests pin the send
path. Advisory-only still ships only behind a ToS read plus the opt-in UI and
privacy disclosure (gates G1/G5); the agentive path is a hard never.

### Cloud sync / cross-device profiles ⚠ compliance-gated

Sync triggers / aliases / profiles / layouts / settings across machines. Local
passwords are already AES-256-GCM encrypted; the gap for sync is the
machine-bound key. The additive design is a user-passphrase KDF layer
(Argon2id / PBKDF2) on top, zero-knowledge — the passphrase never leaves the
device. The passphrase UX and sync server are the real lift, not the crypto.
Tracked as [#605](https://github.com/GenieClient/Genie5/issues/605); it builds on the keystore work in [#583](https://github.com/GenieClient/Genie5/issues/583).

---

## Horizon 4 — Expansion bets 🌍

Longer-arc ideas that treat `Genie.Core` as a platform, not just this app.
Design-first — open a `design-question` issue before code lands.

- **Multi-character support** — DragonRealms permits multiplaying as long as you
  stay responsive from each character's perspective (verified against the
  [Scripting Policy](https://elanthipedia.play.net/Policy:Scripting_policy)), so
  this is a *build*, not a never. The shape is **attended** multi-character
  sessions — e.g. per-character tabs in one window — that keep every character
  under the player's eye. Design questions: the session/tab model, per-character
  state isolation, and a UX that can never slide into unattended orchestration.
  The firm line stays: no *unattended* cross-character automation (see Deferred).
- **Mudlet companion plugin / library** — `Genie.Core` is deliberately UI-free
  so it can be embedded in another client. Mudlet has a large cross-platform
  user base with no DR-XML support; a Genie.Core-backed plugin would bring DR
  compatibility to Mudlet. Design questions: API surface, packaging, ownership.
- **Lua scripting dialect** — serves the Mudlet thesis directly (Mudlet muscle
  memory is Lua). Offer Lua alongside `.cmd` / `.js`. Large lift; design
  questions: runtime choice, host-API parity with the `genie.*` bridge, sandbox
  guards.
- **Cross-client config migration (Wrayth / Mudlet)** — the Genie 4 importer
  widens the funnel; importing Wrayth/StormFront and Mudlet profiles widens it
  further and reinforces "the client you switch *to*."
- **Mobile companion app** — notifications, market/chat alerts, remote
  *monitoring only*. Notifications-only is policy-safe; anything that lets an
  unattended device drive game actions is out.
- **iOS distribution** — TestFlight / AltStore / GPL-exception paths already
  scoped in [IPHONE_OPTIONS.md](IPHONE_OPTIONS.md).
- **Visual trigger / flow designer** — a node-graph editor for `#trigger` rules
  that doesn't require hand-writing regexes. A real onboarding helper.
- **Streamer mode** — overlay windows, transparent chat, OBS-friendly layouts.
- **Adaptive new-player mode** — guided setup, recommended plugins, tutorial
  overlays. Pure UX; critical for growth once the client is public-stable.

### Status / posture icon set (revisit at theming polish)

Graphical status/posture icons (standing / kneeling / sitting / prone, plus
stunned / webbed / bleeding / diseased / hidden / invisible / dead and a compass
set) were requested in Genie 4
[#76](https://github.com/GenieClient/Genie4/issues/76), where the community
donated a pixel-art set. Two gates before adopting: (1) confirm the original
authors are OK shipping the assets under the repo licence and credit them;
(2) cut theme-aware (transparent, light/dark) variants — several bake in a dark
background that won't theme cleanly. Mapping is easy — posture ties to the
existing stance/status state, effect icons to status flags the parser already
tracks. Tracked as [#604](https://github.com/GenieClient/Genie5/issues/604) (a good first issue once the licence gate clears).

---

## Deferred — 🛑 not planned

Guardrails, not backlog. These stay off the roadmap by policy — see
[POLICY.md](POLICY.md).

- **Unattended multi-character automation** — one input (or the client itself)
  driving several characters while you're not responsive to each. This is the
  bot / multi-box-automation line in DR's scripting policy. Note the split:
  *attended* multi-character support is a planned build (Horizon 4); it's the
  *unattended, unresponsive* orchestration that stays a never.
- **Headless / daemon mode.**
- **AI agentive mode** — an AI pressing verbs autonomously. The hard-never line
  behind the advisor wall.

> **Attendance-gated exception — auto-reconnect.** Auto-reconnect after a
> disconnect is *not* a blanket never: it ships **attendance-gated** — it only
> re-establishes a session the user was actively driving (≥1 command sent),
> never fires on manual disconnect or `quit`, retries a bounded 5 times, and
> never resumes scripts or walks across the reconnect. See
> [POLICY.md](POLICY.md) §1.

---

## How this roadmap gets updated

Roadmap edits land via PRs the same as code. If you're starting a Horizon 1–2
item, the same PR that adds the first commit should also note it here. When it
ships, move it up into the "Where we are" list.
