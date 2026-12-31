# Settings Reference (`settings.cfg`)

> Generated from [`src/Genie.Core/Config/GenieConfig.cs`](../src/Genie.Core/Config/GenieConfig.cs)
> (`ToConfigPairs` / `ConfigCategories` / `SetSetting`) on **2026-08-03**. When a
> key is added or its default changes in `GenieConfig`, regenerate this page.

Every key persists in `{ConfigDir}/settings.cfg` as a `#config {key} {value}`
line and can be read (`#config {key}`) or set (`#config {key} {value}`) at
runtime. Grouping below matches the `#config list` categories. Boolean keys
accept `on` / `true` / `1` for true; anything else is false.

**Typed only.** These keys start a program, decide whether
Genie starts it or where your login goes, choose which plugin code and
settings Genie loads, choose where `#log` may write, or decide whether a web
link opens without asking: `lichruby` (and its alias `rubypath`), `lichpath`,
`lichargs`, `lichautolaunch`, `lichserver`, `lichport`, `editor`, `plugindir`,
`configdir`, `logdir` and `weblinksafety`. `#config` sets them only from a line you type on the command
line. From a script (`put #config …`), a trigger, an alias, a macro, a link or
a button, the set is refused with a line that says why, and a `#config load`
from one of those reloads the other keys and keeps these as they are. A line a
script, trigger, alias or macro writes into the command bar (Genie 4's `\x` and
`@`) is not typed either, even when you press Enter on it, until the bar has been
emptied. A `$variable` in the typed line doesn't count as typed: a set that only
appears once it is expanded is refused, and so is a typed
`#config lichargs --login $mychar` (type the value itself, or use the
`{character}` placeholder). Reading them works from anywhere, as do the other keys.

`fe` is an accepted **set-alias** of `frontend` (both names hit the same
setting; only `frontend` appears in `settings.cfg` and `#config list`).

## Connection

| Key | Default | What it does |
| --- | --- | --- |
| `activitytimeout` | `300` | Seconds of total server silence before the connection is declared dead (Connection lost → disconnect handling, `$connected` → 0). Catches sessions the server ends without closing the socket, which TCP keepalive can never detect. The server heartbeats at least every ~30s on a healthy link, so the default 5 min is safely conservative. Clamped 60–3600; `0` disables the watchdog. |
| `classicconnect` | `True` | Use the classic connect dialog flow. |
| `conndebug` | `False` | Emit granular per-step SGE connection trace marks (TCP/TLS timings, `→K sent`, `→auth`, …) into the game window while connecting. |
| `connectscript` | *(empty)* | Script to run automatically after connecting. |
| `frontend` | `GENIE` | Front-end identifier sent in the post-auth FE handshake (e.g. `GENIE`, `WRAYTH`); DR gates some features (EXPBRIEF, richer click markup) on Wrayth. Uppercased on set; alias: `fe`. |
| `reconnect` | `True` | Enable auto-reconnect after a dropped connection. |

## Lich

| Key | Default | What it does |
| --- | --- | --- |
| `lichautolaunch` | `False` | Opt-in: a `#lc` / `#lconnect` / `#lichconnect` connect launches Lich itself if nothing is listening on its port yet. |
| `lichruby` | *(empty)* | Path to the Ruby executable used to run Lich; empty = rely on `ruby` on PATH. |
| `lichpath` | *(empty)* | Path to the Lich script to launch (e.g. `lich.rbw`); required for auto-launch. |
| `lichargs` | *(empty)* | Extra arguments passed to Lich; supports `{character}` and `{port}` placeholders. Put braces round the whole value (`#config lichargs {--login {character} --headless {port}}`): `#config` grouping takes the braces off a lone `{port}`. |
| `lichstartpause` | `15` | Max seconds to wait for an auto-launched Lich's port to open, in either Lich mode (clamped 1–120, and never less than 15; returns early once the port is up, and a few seconds after Lich exits). |
| `lichserver` | `127.0.0.1` | Genie 4's `lichserver`: where a Lich started the Genie 4 way (`--genie`, no `--login`) waits for the game key, for the **Lich proxy (Genie 4 style)** mode and `#lc`. `localhost` works. Not a headless Lich's endpoint (that is the profile's host and port). Another machine works (start Lich there with `--bind-address`). The first connect to each such machine asks you to confirm it, since the login goes there unencrypted, and a Yes is remembered, per host name, in `Config/lichserver-approved.txt` (sealed, so a line a script appends approves nothing). If that file can't be written, the Yes still holds until Genie restarts. Every connect then warns about it, and a Genie 4 import or a Genie 4 `settings.cfg` doesn't carry such a host. `#config lichserver ""` resets it. |
| `lichport` | `0` | Genie 4's `lichport`, for the same mode. `0` is the instance's game port, where Lich listens: 11024 Prime, 11124 Platinum, 11324 The Fallen, 11624 Test. A Genie 4 `lichport 11024` (its default, written for everyone) is read as `0`. |
| `lichdebug` | `False` | Mirror an owned (auto-launched) Lich session's `temp/debug-*.log` lines into the game window with a `[lich-debug]` prefix. |

## Window / Input

| Key | Default | What it does |
| --- | --- | --- |
| `alwaysontop` | `False` | Keep the main window above all other applications. |
| `alwaysshowscrollbars` | `False` | Keep scrollbars at full width instead of shrinking them to a thin line when idle. Also in Display Settings. |
| `disconnectpopup` | `False` | Open a "Disconnected" popup when a session ends. The timestamped `disconnected` line in the Game window prints either way. Same setting as **Layout → Disconnect Popup**. |
| `ignoreclosealert` | `False` | Skip the confirmation alert when closing the app. |
| `keepinputtext` | `False` | Keep the typed command in the input box after sending instead of clearing it. |
| `sizeinputtogame` | `False` | Size the input box to match the game window width. |
| `historyminlength` | `3` | The shortest command kept in the command bar's Up-arrow history. Shorter ones are sent but not kept, as in Genie 4 (where 3 was fixed). `1` keeps every command. |
| `copyonselect` | `True` | Copy on select, as in Genie 4: releasing the mouse after dragging over text in the game window copies the selection to the clipboard and shows a brief "copied N chars to clipboard" notice. Main game window only: the stream windows are unchanged, and it has no effect while `useeditorgamewindow` is on. Until a window has read its settings, at its first command or connect at the latest, a drag copies nothing. Off, copy with Ctrl+C or the window menu. |
| `scrollbacklines` | `2000` | Game-window scrollback cap — rendered lines kept before trimming the oldest (clamped 100–100000). |
| `useeditorgamewindow` | `False` | Experimental: render the main Game window with AvaloniaEdit instead of the per-line ItemsControl. Read once at layout build — needs a restart. |
| `useeditorrawxmlwindow` | `False` | Experimental: render the Raw XML window with AvaloniaEdit instead of the per-line ItemsControl. Read once at layout build — needs a restart. |
| `useeditorstreamwindow` | `False` | Experimental: render every Stream window (Logons, Talk, Whispers, …) with AvaloniaEdit instead of the per-line ItemsControl — one flag governs all 12. Read once at layout build — needs a restart. |

## Display / Parser

| Key | Default | What it does |
| --- | --- | --- |
| `spelltimer` | `True` | Show the spell prep timer. |
| `showexperience` | `True` | Enable the built-in Experience tracker (`$Skill.*` / `$TDPs` globals + the Experience dock panel). |
| `experiencedensity` | `0` | Experience-window line density, 0–4 (0 = Full … 4 = Brief; higher = shorter line). |
| `experiencetrackgain` | `False` | Experience window shows ranks gained this session per skill plus a session total. |
| `experienceg4layout` | `False` | Move the Experience summary to a footer beneath the skill list (classic Genie 4 EXPTracker look). |
| `experienceconfigbar` | `True` | Show the config bar (Density slider / Track gain / G4 layout) across the top of the Experience window. Also toggled from the window's right-click menu ("Show Config Bar"). |
| `showtimetracker` | `True` | Enable the built-in Time Tracker (Elanthian time / sky dock panel). |
| `prompt` | `> ` | Prompt text shown in the game window; `on`/`off` toggle between `> ` and empty. |
| `promptbreak` | `True` | Break the line at a prompt. |
| `promptforce` | `True` | When the game sends a bare `>` (its StatusPrompt flag off), put the status letters (K s P S H I W ! J, R in roundtime, or DEAD) in front of the prompt, both in the window and in `$prompt`. |
| `condensed` | `False` | Condensed output mode. |
| `monstercountignorelist` | `appears dead\|\(dead\)` | Pipe-joined regex of creature text excluded from the Mobs panel, `$monstercount` and `$monsterlist`. The default matches the literal marker `(dead)`, so a living deadeye still counts. Older lists that start with the two entries `appears dead\|(dead)` get the same treatment. |
| `parsegameonly` | `False` | Only parse game output (skip processing of non-game text). |
| `roundtimeoffset` | `0` | Seconds added to server roundtime to compensate for latency. |
| `showlinks` | `True` | Render clickable links in game text. |
| `showimages` | `True` | Show DR room/scene art (the Scene panel). |
| `weblinksafety` | `True` | Confirm before opening web links from game text. |

## Master Toggles

| Key | Default | What it does |
| --- | --- | --- |
| `highlights` | `True` | Master enable for the highlights rule engine (rules stay loaded while off). |
| `triggers` | `True` | Master enable for the triggers rule engine. |
| `substitutes` | `True` | Master enable for the substitutes rule engine. |
| `gags` | `True` | Master enable for the gags rule engine. |
| `aliases` | `True` | Master enable for the aliases rule engine. |
| `serverdialogs` | `True` | Master enable for server-driven dialog windows (bank, store, spells, …). Off: no dialog window opens and no first-seen chooser appears; contents keep buffering, so turning it back on shows each mapped dialog up to date. Per-dialog answers live in `dialogmappings.json` (Configuration → Layout → Server Dialogs). |

## Scripting

| Key | Default | What it does |
| --- | --- | --- |
| `scriptchar` | `.` | Prefix character that launches a script. |
| `separatorchar` | `;` | Character that separates chained commands on one line. |
| `commandchar` | `#` | Prefix character for client `#commands`. |
| `mycommandchar` | `/` | Input starting with this char is echoed and run through the trigger pipeline but never sent to the game (Genie 4 parity). |
| `triggeroninput` | `True` | Run typed input through the trigger/action pipeline. |
| `scripttimeout` | `5000` | Script match/wait timeout in milliseconds. |
| `maxgosubdepth` | `50` | Maximum `GOSUB` nesting depth in `.cmd` scripts. |
| `abortdupescript` | `True` | Starting a script aborts an already-running copy of the same script. |
| `ignorescriptwarnings` | `False` | Suppress non-fatal script-engine warnings (hard errors are always shown). |
| `scriptextension` | `cmd` | Default file extension for scripts. |
| `editor` | `notepad.exe` | External editor used to open scripts/logs. |
| `externaleditor` | `False` | Open scripts (`#edit`, Script Manager Edit, Script Bar ✏) in the external editor (Editor Path → `editor` → OS default) instead of the built-in script editor. |
| `scriptdebugwindow` | *(empty)* | Named window for script `[dbg:N]` trace lines instead of the Game window (created on first use, like `#echo >name`). `none` / `main` clears it. |
| `gamethread` | `True` | Run the game pipeline (parser, scripts, triggers, plugins) on a dedicated background thread so a busy script can never freeze the app. Takes effect at the next launch. `off` restores the previous single-threaded behavior — an escape hatch if anything misbehaves. |

## Mapper

| Key | Default | What it does |
| --- | --- | --- |
| `automapper` | `True` | The mapper's on/off switch (Genie 4's File ▸ AutoMapper Enabled; **Enable AutoMapper** in Maps ▸ AutoMapper Settings). Off: the mapper stops following you (`$roomid` and the other mapper variables keep their last values) and `#goto` / `#mapper` reply that the mapper is disabled. It never changes Record mode. A settings file saved before `automapperrecord` existed held Record here, so its `automapper` line is ignored. |
| `automapperrecord` | `False` | Record mode ("auto-map as you walk"): the mapper creates new rooms as you explore. Off = lookup-only, where the loaded map is read-only. Same toggle as the ⏺ Record button, `#mapper record on\|off` and **Record new rooms as you walk** in Maps ▸ AutoMapper Settings. Session-only: always saved as `False`, so every launch starts with Record off. |
| `automapperalpha` | `255` | Opacity (0–255) of the ghost rooms and paths drawn for the floors directly above and below the current level, in Genie 4's white off-floor colour. 0 = off-level rooms hidden (single-level view). |
| `automapperscript` | `True` | Let `#goto` hand the walk to a community `automapper.cmd` when one is present, so the map's special-move directives and the script's pacing are honored. Off forces the built-in walker. Cross-zone gotos always use the built-in walker. |
| `showmapspoilers` | `True` | Draw hidden exits (search / objsearch arcs) and quick-send secret sequences on the map canvas and in Less Obvious Paths. Off lets a new player use the mapper without secrets pre-revealed. |
| `avoidmapspoilers` | `False` | Keep `#goto` from routing through those arcs, so a walk can't lead through a secret either. |
| `updatemapperscripts` | `False` | Let mapper updates also update mapper support scripts. (Not yet wired — the in-app updater doesn't read this key.) |

## Auto-Walk

| Key | Default | What it does |
| --- | --- | --- |
| `autowalkpauseonunfocus` | `False` | Opt-in safeguard: pause an in-progress auto-walk after the window has been unfocused for `autowalkunfocusseconds` (user clicks Resume to continue). |
| `autowalkunfocusseconds` | `60` | Seconds of window-unfocus before the pause fires (minimum 60; only used when the toggle is on). |

## Sound / TTS

| Key | Default | What it does |
| --- | --- | --- |
| `muted` | `False` | Mute all sound playback (the inverse of the internal PlaySounds flag). |
| `ttsvoice` | *(empty)* | Selected TTS voice — a Piper folder name under `ttsvoicedir`, or `system:<name>` for a voice installed on the computer (SAPI5 on Windows, `say` on macOS, `spd-say`/`espeak-ng` on Linux); empty = first installed Piper voice. A missing system voice falls back to Piper. Set by `#tts use` or the Text-to-Speech tab. |
| `ttsvoicedir` | `Voices` | Local dir holding sherpa-onnx Piper voice models (backs `#speak` and per-stream read-aloud). Also set from Configuration ▸ Text-to-Speech (Browse… / Default). |
| `ttsread` | `False` | Master switch for per-stream read-aloud (auto-speak game text); `#speak` works regardless. |
| `ttsreadstreams` | `whispers,talk,thoughts,death` | Comma-separated streams read aloud when `ttsread` is on. |
| `ttsstreampriority` | *(empty)* | Per-stream read-aloud urgency overrides — CSV of `stream:low\|normal\|high` pairs; empty = built-in defaults. |
| `ttsrate` | `1` | TTS speaking rate multiplier (1.0 = natural; clamped 0.5–3.0). |
| `ttsvolume` | `100` | TTS output volume, 0–100 percent (attenuation only). |

## Logging

| Key | Default | What it does |
| --- | --- | --- |
| `autolog` | `True` | Automatically log the session to the log directory. |

## Analytics

| Key | Default | What it does |
| --- | --- | --- |
| `insights` | `False` | Master switch for Session Insights — the in-session detectors (repeated command failures, stalled skills, mind lock, script label loops, sustained heavy burden, mid-run script reloads). Advisory only and local-only; findings mirror into the main window as gaggable `[advisor]` lines (silence them with `#class advisor off`). |
| `analytics` | `True` | Master switch for local skill-history recording (Analytics window data; local-only JSONL, never uploaded). |
| `analyticsinterval` | `60` | Seconds between skill-history snapshot flushes (clamped 10–600). |
| `analyticsretentiondays` | `90` | Days of raw snapshot history kept before folding into daily rollups (0 = keep raw forever). |
| `analyticsreplay` | `False` | Also record DevReplay sessions (rows marked replay, hidden from charts by default). |
| `analyticsnoticeshown` | `False` | Internal flag: the one-time "skill history is being recorded" advisory has been acknowledged. |
| `analyticsdir` | `Analytics` | Root folder for skill-history data (one subfolder per character slug). |

## Updates

| Key | Default | What it does |
| --- | --- | --- |
| `autoupdate` | `False` | Automatically apply found updates. |
| `checkforupdates` | `True` | Check for updates at startup. |
| `mapfestivals` | `False` | Also pull the Maps repo's "Festivals" subfolder (Hollow Eve, Guild Fest, faires…) into your Maps folder, flat beside the regular zones. A zone that is also at the repo root is taken from the root. Flips the **Festivals** checkbox on every Maps row of the Updates dialog; stored in `update-feeds.json`, not `settings.cfg`. |
| `mapquests` | `False` | Also pull the Maps repo's "Quests" subfolder. These maps give away quest solutions, so this is a separate switch from `mapfestivals`. Flips the **Quests (spoilers)** checkbox on every Maps row; stored in `update-feeds.json`, not `settings.cfg`. |

## Directories

All directory keys are relative to the data root unless an absolute path is
given; `mapdir` and `plugindir` resolve against the **shared** root (one copy
across all profiles).

| Key | Default | What it does |
| --- | --- | --- |
| `scriptdir` | `Scripts` | Scripts folder. |
| `reposcriptdir` | *(blank)* | Optional separate folder the Scripts updater pulls repo scripts into. Scripts resolve from `scriptdir` first, then fall back here, so a locally-edited copy in `scriptdir` survives updates. Blank = pull into `scriptdir`. |
| `sounddir` | `Sounds` | Sound files folder. |
| `artdir` | `Art` | Local cache dir for DR room/scene art. |
| `mapdir` | `Maps` | Map data folder (shared across profiles). |
| `plugindir` | `Plugins` | Plugin DLLs folder (shared across profiles). |
| `configdir` | `Config` | Config folder (settings.cfg + shared `.cfg` files). |
| `logdir` | `Logs` | Session log folder. |

## Other

Keys not (yet) named in a `#config list` category — they print under the
trailing "Other" bucket.

| Key | Default | What it does |
| --- | --- | --- |
| `flagscheck` | `True` | Silently probe the DR `flags` verb once at connect and warn if a stream-affecting flag differs from the parser's verified baseline. |
| `injurieslayout` | `grid` | Injuries panel layout: `figure` (assembled body) or `grid` (4×4 part grid). |
| `monsterbold` | `True` | Render DR's `<pushBold>` creature names / combat hits in bold + the `creatures` preset colour. |
| `objectscreatures` | `False` | Also list the room's creatures in the Objects panel (Genie 4 behaviour). Off by default — the Mobs panel already covers them. Also toggled from the panel's **Creatures** checkbox. |
| `objectsconfigbar` | `True` | Show the config bar (the `OBJECTS (n)` header row with the Creatures checkbox) across the top of the Objects window. Also toggled from the window's right-click menu ("Show Config Bar"). |
