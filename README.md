# Genie 5

[![Discord](https://img.shields.io/badge/Discord-Join%20the%20community-5865F2?logo=discord&logoColor=white)](https://discord.gg/MtmzE2w)
[![Releases](https://img.shields.io/github/v/release/GenieClient/Genie5?label=latest%20release)](https://github.com/GenieClient/Genie5/releases)
[![License: GPL-3.0](https://img.shields.io/badge/License-GPL%20v3-blue.svg)](LICENSE)

**A cross-platform, modern successor to [Genie 4](https://github.com/GenieClient) — the long-running Windows client for [DragonRealms](https://www.play.net/dr), Simutronics' text-based MMO.**

> **Stable since 5.0.0** — Genie 5 is feature-complete for daily play and in active development. It targets feature parity with the most-used 80% of Genie 4 while running natively on Windows, macOS, and Linux. Test builds of the next release are published as pre-releases. File issues; PRs welcome.

## Screenshots

A live DragonRealms session — game stream, Room panel, inventory, and stream tabs:

![Genie 5 in a live DragonRealms session](docs/screenshots/game-session.png)

| Mapper | Connect dialog |
|---|---|
| ![Mapper panel](docs/screenshots/mapper.png) | ![Connect to DragonRealms dialog](docs/screenshots/connect-dialog.png) |

## Why Genie 5

The Genie 4 codebase is WinForms + Windows-only and hasn't kept pace with modern .NET, cross-platform tooling, or the broader scripting ecosystem. Genie 5 is a clean rewrite that:

- **Runs everywhere** — Windows, macOS, and Linux native, courtesy of [Avalonia UI](https://avaloniaui.net/) and .NET 10
- **Stays compatible** — runs your existing Genie 4 `.cmd` scripts, profile files, and `.xml` zone maps
- **Plays well with the ecosystem** — supports direct SGE auth, [Lich 5](https://github.com/elanthia-online/lich-5) proxy, and dev-replay from recorded sessions
- **Is built for inspection** — clean `Genie.Core` library with no UI dependencies; embed it in other clients, plugins, or test harnesses

## Status

| Layer | State |
|---|---|
| SGE authentication (StormFront mode, TLS login by default; Wizard plain-text mode via the Console harness) | ✅ Working |
| DragonRealms XML parser (`<component>`, `<d>`, `<a href>`, `<container>`, `<roundTime>`, etc.) | ✅ Working |
| Live game session — connect (Direct SGE / headless Lich / Lich proxy picker), play, type commands | ✅ Working |
| Genie 4 `.cmd` script engine (labels, `MATCH`, `GOSUB`, `$variables`, `WAITFOR`, embedded `<% %>` JavaScript blocks, etc.) + `#scriptcheck <name>` to find problems without running a script | ✅ Working |
| Game pipeline on its own thread — a busy or stuck script can't freeze the window (`#config gamethread`) | ✅ Working |
| Rules engines (`#alias`, `#trigger`, `#highlight`, `#substitute`, `#gag`, `#macro`, `#class`, `#var`) + per-engine master toggles (File menu / `#config`) | ✅ Working — JSON persistence with Genie 4 `.cfg` twins; hand-edits to rule files hot-reload live |
| Per-character profile storage with AES-GCM password encryption; per-character rules layer over the shared set (each rule editor has a Scope field) | ✅ Working |
| Dockable UI panels (vitals, icon bar, room, mobs/players, objects, inventory, Inventory View, mapper, experience, analytics, active spells, injuries, time tracker, portrait, raw XML, stream tabs incl. OOC) — named save/load layouts, built-in Strongbox / Shadowveil / Heirloom / Windowed Genie 4 Retro / Windowed Genie 5 Starter layouts, Genie 4 `.layout` import, MDI windowed mode | ✅ Working |
| Server dialog windows — DragonRealms' structured dialogs open as dockable panels, placed by the game's hint or your choice (**Configuration ▸ Layout ▸ Server Dialogs**, **Window ▸ Server Dialogs**, `#config serverdialogs`, `#dialogs`) | ✅ Working |
| Named script windows (`#window`, `#link`, `#log`, `#clear`, directed `#echo >window`) — Genie 4 menu scripts (`mm_train` et al.) run as-is | ✅ Working |
| Mapper — click-to-walk, `#goto`/`#go2`, room/zone tags + `#goto @tag`, `$roomid`/`$zoneid`/`$zonename` script vars, zone fingerprinting, Less Obvious Paths, weighted cross-zone travel, map spoiler settings (`#config showmapspoilers` / `avoidmapspoilers`), **Maps ▸ Repair Maps (full re-download)…** | ✅ Working |
| Session Recorder for raw-XML capture | ✅ Working |
| Lich 5 headless attach (`ConnectionMode.LichHeadless`) and Lich proxy, Genie 4 style (`ConnectionMode.LichProxy`) | ✅ Working |
| Dev-replay mode (replay recorded sessions through the engine) | ✅ Working (via Console) |
| ~~LAMP 2.0 cross-platform updater~~ | ❌ Canceled — superseded by the in-app updater below |
| In-app updater (Velopack) — Core / Maps / Plugins / Scripts update tabs, per-kind auto-update policies (Update Settings), apply-on-close client updates, Help-menu badge, startup background check | ✅ Working on all three platforms |
| Plugin host — `IGeniePlugin`/`IPluginHost` contract, per-plugin assembly-load-context (load/unload/reload), Plugins menu + `#plugin` command, first external plugin (`Plugin_EXPTrackerV5`) | ✅ Working (marketplace + plugin signing/trust on the roadmap) |
| JavaScript (`.js`) array scripts via Jint — `genie.*` API (put/waitFor/matchWait/pause/timers/vars), coexists with `.cmd`, memory + runaway-loop guards | ✅ Working |
| `#connect` / `#reconnect` / `#lichconnect` — typed/scripted login (Genie 4 parity; saved-profile, explicit, and reconnect forms; password-masked) | ✅ Working |
| Analyst Capture — redacted, recipe-driven session capture for parser/analysis (other-player speech stripped by default) | ✅ Working |
| Report parser gap — when the game sends an element Genie doesn't recognize, a one-click prompt opens a **pre-filled, pre-redacted** GitHub issue in your browser (nothing sent until you submit) | ✅ Working |
| Performance overlay — live per-stage pipeline timing + running-`.js` list, under **Help ▸ Performance** | ✅ Working |
| SimuCoins — check your balance and claim the monthly reward in-client (`/sc`) | ✅ Working |
| Game prompt in the window — `prompt` string + `promptbreak` (own-line) / `promptforce` (reconstructed status letters) | ✅ Working |
| Portrait panel — DR room/scene artwork (`#config showimages`), fetched from the play.net art CDN | ✅ Working |
| Preset colouring — room descriptions / whispers / speech render in their palette colours (Configuration → Presets), plus MonsterBold creature highlighting | ✅ Working |
| Sound — SFX on triggers/highlights + `#play` command (cross-platform: winmm / afplay / paplay) | ✅ Working |
| Text-to-speech — `#speak` / `#tts`, per-stream auto-read with priorities, downloadable voices, TTS Configuration tab | ✅ Working |
| Alterations designer — plan and track item alteration designs (the ported Alteration Buddy), top-level Alterations menu, CSV import/export | ✅ Working |
| Themes — seven built-ins (Dark, Light, Genie 4 Classic, High Contrast, Solarized Dark/Light, Wrayth-style) + a theme editor; custom themes as shareable JSON | ✅ Working |
| `#config` settings system (`settings.cfg`, 100+ settings across 13 categories + Scripts tab); reserved/live `$variables` exposed and listed by `#var` | ✅ Working |
| Visual trigger / flow designer | 🚧 Roadmap |
| AI-assisted automation (advisor-only mode) | 🚧 Roadmap |

See [backlog](docs/ROADMAP.md) for the full feature roadmap.

## Installation

### Supported platforms

These are the floors .NET 10 imposes, not aspirations — below them the runtime
itself will not start.

| Platform | Minimum | Notes |
|---|---|---|
| **Windows** | Windows 10 version 1809 (or an LTSC of that vintage) and Windows 11, x64 | Consumer Windows 10 is past its own end of life. Genie still runs there; treat it as best-effort. |
| **macOS** | macOS 14, Apple Silicon or Intel | We keep shipping an Intel build for pre-2020 Macs even though many of them cannot reach macOS 14 — that build is best-effort on anything older. |
| **Linux** | x64, glibc 2.27+ (Ubuntu 18.04-era or newer) | The AppImage additionally needs FUSE (`libfuse2`). |

### Download a pre-built build (recommended)

Grab the [latest release](https://github.com/GenieClient/Genie5/releases/latest) and pick your platform:

| Platform | Installer | Portable |
|---|---|---|
| **Windows** | `01-Windows-Genie5-Setup.exe` | `01-Windows-Genie5-Portable.zip` |
| **macOS (Apple Silicon)** | `02-macOS-Apple-Silicon-Genie5-Setup.pkg` (or `02-macOS-Apple-Silicon-Genie5.dmg`) | `02-macOS-Apple-Silicon-Genie5-Portable.zip` |
| **macOS (Intel)** | `03-macOS-Intel-Genie5-Setup.pkg` (or `03-macOS-Intel-Genie5.dmg`) | `03-macOS-Intel-Genie5-Portable.zip` |
| **Linux (x64)** | `04-Linux-Genie5.AppImage` | — |

All of these register for **in-app updates** — including the Windows **Portable** `.zip`, which is a Velopack bundle just like Setup.exe. Windows release binaries are EV code-signed (see [Code signing policy](#code-signing-policy)); macOS and Linux builds are unsigned for now, so those platforms show a first-launch warning — the [Installation guide](https://github.com/GenieClient/Genie5/wiki/Installation) has the per-platform "unknown publisher" / Gatekeeper steps.

### Build from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```sh
git clone https://github.com/GenieClient/Genie5.git
cd Genie5
dotnet build -c Release
dotnet run --project src/Genie.App
```

On first launch Genie 5 asks where to keep your data — **Portable** (next to the app) or your **user folder** (`%APPDATA%\Genie5` on Windows, `~/Library/Application Support/Genie5` on macOS, `~/.local/share/Genie5` on Linux). Coming from Genie 4:

1. **File ▸ Import from Genie 4…** auto-detects your Genie Client 4 config and imports highlights, triggers, aliases, substitutes, gags, macros, variables, and more
2. Copy existing `.cmd` scripts into the `Scripts/` folder, and import maps via the mapper (or pull fresh ones with **Maps ▸ Update from Official Repo…**)

## Quick start

1. **Launch Genie 5** and use **File → Connect…**
2. **Enter your DragonRealms account name + password**, then click **Fetch** to retrieve your character list
3. **Pick a character** and click **Connect**
4. **Type commands** in the input bar at the bottom; click `<d>` links in game text to send the underlying command
5. **Save the connection** as a profile so you don't have to retype next time — passwords are encrypted on disk (AES-256-GCM)

### Running your first script

Genie 4 `.cmd` scripts go in your `Scripts/` folder — next to the app if you chose **Portable** at first launch (the default), otherwise in your user folder (`{AppData}/Genie5/Scripts/`). **File ▸ Open Directory ▸ Scripts** jumps straight to it. From the game window:

```
.myscript           # runs Scripts/myscript.cmd
.myscript arg1 arg2 # passes %1 = arg1, %2 = arg2
#scripts            # lists running scripts
#stop myscript      # aborts a running script
```

The script engine is a faithful port of Genie 4's Wizard-derived dialect — labels, `GOSUB`/`RETURN`, `MATCH`/`MATCHRE`, `$variables`, `%variables`, `PAUSE`, `WAIT`, `WAITFOR`, `PUT`, `def()`, the whole vocabulary. If a script worked in Genie 4 and doesn't work here, [file an issue](https://github.com/GenieClient/Genie5/issues/new) — we treat script-compat regressions as bugs.

## Lich 5 interoperability

Genie 5 plays nicely with [Lich 5](https://github.com/elanthia-online/lich-5). Three integration paths:

- **Headless Lich (detachable client)** — Lich logs in itself (`--login … --headless 8000`) and Genie attaches to its detachable port, `127.0.0.1:8000` by default. Pick **Headless Lich (detachable client)** in the Connect dialog. Your Lich Ruby scripts continue to work; Genie sees them as ordinary game output.
- **Lich proxy (Genie 4 style)** — Genie logs in with your account and password and hands the game to a Lich started with `--genie --dragonrealms` (no saved Lich login needed), which proxies it as in Genie 4. Pick **Lich proxy (Genie 4 style)** in the Connect dialog, or type `#lc <profile>` / `#lc <account> <password> <character> <game>` as in Genie 4. `#config lichserver` / `lichport` say where that Lich listens (default `127.0.0.1` on the instance's game port, 11024 for Prime).
- **Direct SGE + Lich passive** — Genie handles auth itself (no Lich required), and you can run any Lich-managed automation in parallel using Lich's own command channel.

Step by step, with every Lich setting and what to do when it doesn't connect: [Lich 5 Integration](https://github.com/GenieClient/Genie5/wiki/Lich-5-Integration) on the wiki.

## DragonRealms policy compliance

Genie 5 aims to be a good DragonRealms frontend. DR's [Scripting Policy](https://elanthipedia.play.net/Policy:Scripting_policy) asks that you stay **responsive to the game** while you play — it does **not** require the client window to stay focused, and Genie doesn't try to police how you play. Staying within policy is the player's call. That said, a few design choices keep Genie firmly on the responsive side, and the client itself avoids unattended automation:

- **Auto-reconnect is attendance-gated.** After a drop, Genie retries the connection a bounded number of times — but only if you were actively playing (it's skipped, with a message, when no commands were sent that session), and reconnecting restores only the socket: it never launches anything on its own. `#config reconnect off` disables it entirely.
- **No agentive AI mode.** AI features (when they ship) are **advisor-only** — they surface suggestions in a panel you read, never drive game commands directly.
- **No headless mode.** Genie is a UI client, not a background service.
- **No shipping other players' speech to external services.** No game text goes to any AI service today — the AI pipeline is off in release builds. Before it ships, other players' speech (whisper / talk / thoughts / familiar) will be stripped before anything leaves your machine.

There's also an **optional** idle backstop for click-to-walk / `#goto` travel that can pause a walk after the window has been unfocused for a while. It's **off by default** and fully configurable — purely for users who want it.

See [docs/POLICY.md](docs/POLICY.md) for the details.

## Architecture

```
TCP bytes
  └─► GameConnection          (SgeAuthClient, LichHeadless or LichProxy)
        └─► RawXmlStream      (hot IObservable<string>, always on)
              ├─► DrXmlParser.Feed()
              │     └─► GameEvents  (typed records: TextEvent, NavEvent, …)
              │               └─► GameStateEngine → GameState (live snapshot)
              └─► AiRawStream (toggleable, never blocks parser)
                    └─► AiContextBuffer → AI vendor API → AnalysisReady event
```

- **Genie.Core** — pure class library, zero UI dependencies. Connection, parser, game state, script engine, AI pipeline, rules engines.
- **Genie.App** — the Avalonia GUI host; binds to Core observables, owns no game-logic state.

## Reference

| Resource | Why it's relevant |
|---|---|
| [Genie 4 source](https://github.com/GenieClient) | Original Windows client; canonical reference for `.cmd` parity |
| [Lich 5](https://github.com/elanthia-online/lich-5) | Ruby proxy that runs *on top of* Genie, not a competitor |
| [DR-Genie-Scripts](https://github.com/Tirost/DR-Genie-Scripts) | Largest community script collection; our compatibility test set |
| [Elanthipedia](https://elanthipedia.play.net/Main_Page) | DR's community wiki |
| [Mudlet](https://www.mudlet.org/) | Cross-platform MUD client; possible expansion target for SGE/DR support |

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Bug reports, feature requests, and PRs all welcome. Security issues go through the process in [SECURITY.md](SECURITY.md).

## Community

- **Discord** — [discord.gg/MtmzE2w](https://discord.gg/MtmzE2w) — the long-running Genie community server, shared with Genie 4. Drop in for beta-tester chat, scripting help, mapper questions, or general DR conversation.
- **Issues** — [GitHub Issues](https://github.com/GenieClient/Genie5/issues) for bug reports + feature requests
- **Discussions** — [GitHub Discussions](https://github.com/GenieClient/Genie5/discussions) for Q&A, ideas, and show-and-tell
- **Vote on priorities** — [issues ranked by 👍](https://github.com/GenieClient/Genie5/issues?q=is%3Aissue+is%3Aopen+sort%3Areactions-%2B1-desc) — react with 👍 on any open issue to push it up the [priority board](https://github.com/GenieClient/Genie5/issues?q=is%3Aissue+is%3Aopen+label%3Apriority-board). It's the fastest way to influence what gets built next.

## Code signing policy

Windows release binaries are code-signed through [SignPath.io](https://signpath.io/), using an Extended Validation (EV) code signing certificate issued by GlobalSign to **Shadow Realms LLC**, the project's support partner (certificates can only be issued to a registered legal entity, which the community project itself is not). The private key is generated and held in SignPath's hardware security module and never leaves it.

Each release is built from this repository's source by GitHub Actions and submitted to SignPath automatically; the maintainer reviews and manually approves every signing request before the signature is applied. Releases published before EV signing went live are unsigned, as are macOS and Linux builds for now — those show a first-launch "unknown publisher" / Gatekeeper warning ([Installation guide](https://github.com/GenieClient/Genie5/wiki/Installation) has the per-platform steps). SmartScreen reputation accrues per file over time, so early signed builds may still show a reduced warning while download counts build up.

### Roles

- **Authors / Committers:** [@monil2233](https://github.com/monil2233) (project maintainer; commits to this repository).
- **Reviewers:** [@monil2233](https://github.com/monil2233) (reviews each signing request in the SignPath UI before approval).
- **Approvers:** [@monil2233](https://github.com/monil2233) (final approval that triggers the signing operation).

At the project's current size, all three roles are held by the maintainer. As the contributor base grows and a co-maintainer takes ownership, this section will be updated to reflect a separation between Reviewer and Approver per [SignPath's two-person-rule guidance](https://about.signpath.io/documentation/projects).

## Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. Genie 5 connects only to: Simutronics' official DragonRealms authentication and game servers (`play.net` / `simutronics.net`); a [Lich 5](https://github.com/elanthia-online/lich-5) on this machine (or one the user names and confirms) when the user picks a Lich connection mode; and GitHub (`github.com` / `api.github.com` / `raw.githubusercontent.com`) for update checks, map/plugin/script downloads, and text-to-speech voice downloads — retrieval only, nothing about you or your session is sent, and update checks can be disabled in **Help ▸ Update Settings**. Account credentials are stored locally, encrypted with AES-256-GCM, and are transmitted only to the official authentication servers. No data is collected by the Genie 5 maintainers. Full details: [PRIVACY.md](PRIVACY.md).

## Credits

See [CREDITS.md](CREDITS.md) for art and non-code attributions. The app icon, status-indicator glyphs, and compass-direction icons are by [@dylb0t](https://github.com/dylb0t), donated under GPL-3.0.

## License

[GPL-3.0](LICENSE). Same license as Lich 5, aligning Genie 5 with the broader DR-tooling ecosystem.
