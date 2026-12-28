# Plugins

Plugins extend Genie 5 with compiled .NET code — drop a plugin in your `Plugins/` folder and load it, no rebuild required. The five classic trackers — **Experience**, **Spell Timer**, **Time Tracker**, **Circle Calculator**, and **Inventory View** — began life on this contract and have since been absorbed into the engine as **built-in extensions**, so they're always available with nothing to install. (A leftover plugin DLL with one of those ids is skipped at load so it can't shadow the built-in version.) The plugin host itself is fully shipped for your own and third-party plugins.

> 🚧 A one-click **plugin marketplace** with ratings and signed packages is on the roadmap. Today you load plugins from disk and trust them by curation (see [Trust model](#trust-model)).

## Loading a plugin

- Place a plugin DLL in `{AppData}/Genie5/Plugins/` (see [Application Folders](Application-Folders)).
- Plugins load when Genie starts. The one exception: if a saved profile has a data folder of its own, they load at the first connect or the first typed command, and a line in the game window says so.
- The folder Genie works from is fixed once plugins have loaded. If you give a profile a **Data folder** of its own after such a start, restart Genie before connecting with it; a connect before the restart runs from the default folder, and a `[data]` line in the game window says a restart is needed.
- Manage it from the **Plugins menu** — **Open Plugins Folder**, **Reload Plugins**, **Load** (individual DLLs found in the folder), **Enable / Disable** per plugin, and **Unload**. Panels a plugin opens appear under **Window → Plugin Windows**.
- Or from the command bar (these need a live session — while disconnected, `#plugin` answers `[plugin] connect first.`):

```
#plugin list            # show loaded plugins (also bare #plugin); "verified" marks a registry plugin that matched its hash
#plugin enable <id>     # enable a loaded plugin
#plugin disable <id>    # disable it (stays loaded; re-enable is instant)
#plugin unload <id>     # fully unload it and release the DLL
#plugin load <file>     # load an individual DLL from the Plugins folder
#plugin reload          # re-scan the Plugins folder
#plugin folder          # open the Plugins folder
#plugin sources         # list plugin update sources, and whether each is from the registry or unchecked
#plugin add <url>       # add an update source; one that is not in the plugin registry needs "confirm" on the end
#plugin update [<id>]   # update plugins from their sources
```

`add`, `update`, `load`, `reload`, `enable`, `disable` and `unload` change the code running inside Genie, so they work only when you type them on the command line. From a script (`put #plugin …`), a trigger, an alias, a macro, a link or a button they are refused with a `[plugin] … was not carried out` line that says why, and a script carries on. `list`, `sources` and `folder` work from anywhere. The Plugins menu is unchanged.

Each plugin loads in its own isolated assembly context, so it can be enabled, disabled, and unloaded cleanly without restarting Genie.

## The Experience tracker — the contract in action

The **Experience** tracker (a port of Genie 4's `EXPTracker`, now a built-in Core extension) shows what the contract can do. It watches the live experience stream and your `exp` output, tracks each skill's rank and mindstate, and renders a formatted panel — sortable, grouped by category (Armor / Weapon / Magic / Survival / Lore), with a "Learning Skills: N" counter, session gain, and TDPs. It exercises the whole plugin-shaped surface: reading the raw stream, reading parsed text, and emitting to its own window. The other four built-in trackers (Spell Timer, Time Tracker, Circle Calculator, Inventory View) are built the same way.

## How plugins work (for developers)

The plugin contract lives in a small, **UI-free** library (`Genie.Plugins.Abstractions`) so a plugin DLL can reference it without dragging in any Avalonia/UI types. A plugin implements `IGeniePlugin`; the host hands it an `IPluginHost`.

### `IGeniePlugin`

Identity (`Id`, `Name`, `Version`, `Author`, `Description`, `MinHostVersion`), an `Enabled` flag, lifecycle (`Initialize` / `Shutdown`), and hooks:

- **Transform hooks** — `OnGameText(text, stream)`, `OnInput(input)`, and `OnEcho(text, window)` return modified text, or `null` to gag/swallow. Plugins chain in load order, and the transforms are honored end-to-end:
  - `OnGameText` runs **first** in the per-line pipeline (Genie 4's order — plugins before triggers), and what it returns is what scripts, triggers, and every window see; `null` suppresses the line for all of them. `#parse`-injected lines flow through it the same way (a Genie 5 upgrade — Genie 4 fed `#parse` to plugins observe-only). Game state, the mapper, and the built-in trackers read the raw server events, so a plugin controls what's *seen*, not what *happened*; a rewritten line loses its link/bold/preset styling.
  - `OnEcho` is a Genie 5 extension — Genie 4 never ran echoed lines through plugins. It sees `#echo` output, script `echo` lines, and system messages, with the target window name — and has a default pass-through implementation, so plugins built before it exist keep loading unchanged.
- **Observation hooks** — `OnXml(fragment)`, `OnCommandSent(command)`, `OnPrompt()`, `OnVariableChanged(name, value)`. `OnVariableChanged` fires when `#var`, `#tvar`, `#math`, `#unvar` or `#untvar` changes a variable, typed or from a script, and when `$connected` changes. `name` has no `$`; `value` is the new value, empty when the variable was removed. It fires only when the value actually changes. Game-state variables Genie updates itself (`$health`, `$roundtime`, …) don't fire it: they change many times a second, and the game events behind them already reach `OnXml` and `OnGameText`.

### `IPluginHost`

What a plugin is allowed to do:

- **Output** — `Echo(text)` to the main window, `EchoToWindow(window, text)` to append to a **named panel** (the app surfaces unknown window names as dock panels — this is how plugins stay UI-agnostic; a new panel opens beside the Inventory panel, or floats on its own if that part of your layout is gone), `SetWindow(window, content)` to replace a panel's whole contents in one call (for snapshot-style windows like the Experience list), and `SendCommand(command)` to the game (policy-gated).
- **Variables** — `GetVariable` / `SetVariable` on the same variable store scripts use, plus a read-only `Variables` snapshot of the session globals.
- **State** — `IGameStateView`, a **read-only** projection of game state (character, guild and circle, vitals, room, hands, skill ranks) so plugins observe without mutating. This preserves Genie's one-way data flow.
- **Diagnostics** — `Log(message)`.

`MinHostVersion` (declared by the plugin) and the host's interface version let the host refuse a plugin built against an incompatible contract.

### Slash commands (`/command`)

A plugin's own commands (Genie 4 style, e.g. `/timers start BLESS`) reach it through `OnInput`, wherever the line comes from: typed input, `.cmd` scripts, alias expansions, trigger actions, the `#send` queue, JavaScript, or another plugin. Built-in extensions get first refusal, then plugins in load order. A `/…` line nobody claims **stays client-side** (the Genie 4 `mycommandchar` rule) — it is echoed but never sent to DragonRealms, and a script that sends one gets a one-time `[genie] … no extension or plugin claimed it` note, which usually means the plugin that owned the command isn't loaded. Ordinary game commands never enter this path.

## Trust model

### Where a plugin came from decides how it loads

Genie checks every plugin DLL each time it loads it, and what it does depends on where the file came from:

| Where the DLL came from | What happens when it loads |
|---|---|
| Installed from the **plugin registry** | Its SHA-256 must match the one the registry pinned for that release. If it doesn't, Genie does **not** load it and shows `[plugin] refused '<file>': …`. There is no "load anyway". A match shows as **✓ verified** in the Plugins menu and `verified` in `#plugin list`. |
| Installed from a source **you added yourself** | Loads. Nothing checks its bytes. You are asked to agree when you add the source: a tick box in **Help ▸ Check for Updates ▸ Add Source**, or `confirm` on the end of `#plugin add <url>`. |
| **Put in the folder by hand**, or your own build | Loads exactly as it always has. No source names the file, so nothing is checked. |

- **The plugin registry** is a list the Genie project keeps, where each plugin is pinned to one reviewed release and its hash. When you add a source, Genie looks it up: a listed plugin becomes a registry source by itself. A registry source installs the pinned release, not the author's newest one, and offers an update when the registry moves the pin.
- **If a registry plugin is refused**, install it again with **Update** in Help ▸ Check for Updates (or `#plugin update <name>`); that fetches the pinned file. To run a different build of it on your own say-so, remove the source: the file is then yours, as in the third row.
- **What this does and doesn't protect.** It stops a changed or substituted DLL from the place it was downloaded from, and a damaged download. The hash is recorded on your computer, in `update-feeds.json`, so it does not stop someone who can already change files in your Genie folder. And a verified plugin still runs with full access; the check is about which file runs, not what it may do.
- The registry is not published yet. Until it is, every source you add is an unchecked one.

### No sandbox

.NET has no real in-process sandbox — a loaded assembly runs at full trust. Genie is honest about this: trust comes from **curation and hash-pinning** (above), not a hard security boundary. The roadmap adds load-time linting (flagging things like raw process/socket access or attempts to reach into host internals).

Crucially, the **policy gates are not negotiable** and the host API simply doesn't expose the forbidden paths: a plugin cannot enable headless mode, feed text into the command pipeline to drive the game agentively, or trigger reconnection (reconnect is host behavior, attendance-gated, and outside the plugin API). See [Policy Compliance](Policy-Compliance).

## Porting a Genie 4 plugin

Old Genie 4 plugin DLLs won't load directly — they're WinForms/Windows-only. The interface shape was kept deliberately familiar (transform hooks, an interface version, a host with echo/send/variable access) to ease recompiling against the Genie 5 contract. A `dotnet new genie-plugin` template and the published contract assembly are planned.

## Roadmap

- 🚧 Plugin marketplace, signing/trust UX, an SDK + project template, and a Genie 4 → Genie 5 porting guide. (The Plugins menu itself — enable/disable, load/unload, reload, folder — is shipped; see [Loading a plugin](#loading-a-plugin).)

## Related

- [Configuration & Rules](Configuration) — rule engines cover many needs without a plugin.
- [Architecture](Architecture) — where plugins sit in the pipeline and why `Genie.Core` is UI-free.
- [Keeping Up to Date](Updates) — plugin updates.
