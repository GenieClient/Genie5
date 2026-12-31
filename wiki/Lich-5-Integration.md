# Lich 5 Integration

[Lich 5](https://github.com/elanthia-online/lich-5) is a Ruby proxy engine for Simutronics games. It runs *on top of* a front-end client like Genie — it is not a competing client. Genie 5 is designed to work cleanly behind Lich, so your Lich scripts and Genie's own features coexist.

> Genie 5 is licensed under **GPL-3.0**; Lich 5 is licensed under the **BSD 3-Clause** license. They are separate programs that talk over a local socket.

## Before you start

- **Install Lich 5 and Ruby.** The [Ruby4Lich5](https://github.com/elanthia-online/Ruby4Lich5) installer sets up Ruby and Lich 5 together: `Ruby4Lich5.exe` on Windows 11, or a one-line install script on macOS and Linux. Lich's own [installing and upgrading guide](https://github.com/elanthia-online/lich-5/wiki/Documentation-for-Installing-and-Upgrading-Lich) covers other setups. Either way you end up with a `lich.rbw` and a `ruby` that can run it.
- **Pick a mode.** Both are described below:
  - **Headless Lich (detachable client):** Lich logs in itself, using a character saved in Lich, and Genie attaches to it. Start Lich with `ruby lich.rbw --login YourCharacter --dragonrealms --genie --headless 8000`. `--headless` needs Lich 5.17.0 or newer.
  - **Lich proxy (Genie 4 style):** Genie logs in with your account and password, and Lich needs no saved login. Start Lich with `ruby lich.rbw --genie --dragonrealms`. This is what Genie 4's `#lc` did.
- **Or let Genie start Lich.** Set `#config lichpath {path-to-lich.rbw}` and `#config lichautolaunch on`, plus `#config lichruby {path-to-ruby}` if `ruby` isn't on your PATH. Genie then starts Lich before each connect through it. See [Lich settings](#lich-settings).

## Connection modes with Lich

The two Lich modes use Lich 5's own names (`lich --help login` and `lich --help advanced`). `--headless PORT` runs Lich "without a frontend" and exposes a *detachable client*, which Genie attaches to. Without `--login`, a Lich started with `--genie` is the classic Lich *proxy* (Lich's "`--game` proxy" listener): it "pretends to be" the game host, and the front end connects to it as if it were the game. Genie 4 never named its mode; its `#lc` started Lich exactly that way (`licharguments` defaulted to `--genie --dragonrealms`), which is why this page calls it the Genie 4 style. Genie 4's settings keep their names (`lichserver`, `lichport`, `lichpath`, `lichstartpause`, and `rubypath` / `licharguments` as `lichruby` / `lichargs`), and so do `#lc`, `#lconnect` and `#lichconnect`. Earlier Genie 5 builds called these **Lich proxy (local)** and **Direct login through Lich**. Profiles saved under the old names keep working. Startup shortcuts: `--mode=headless` is the headless attach, and `--mode=proxy` (or `genie4`) is the Lich proxy, as Lich uses the word. `--mode=proxy` and `--mode=lichproxy` used to mean the headless attach, so a shortcut that still gives them a `--port` other than the instance's game port (such as `8000`) stops with a message saying to use `--mode=headless`, rather than sending your login there. `--mode=genie4` takes any port.

### 1. Headless Lich (detachable client)

Lich authenticates and connects to DragonRealms, then exposes a local game stream that Genie connects to.

1. **Start Lich 5 headless** so it logs in and waits for a front end on a local port, for example
   `ruby lich.rbw --login YourCharacter --dragonrealms --genie --headless 8000`
   (any free port works; `--headless auto` lets the OS pick one and Lich prints it). `--headless` needs Lich 5.17.0 or newer. A normal Lich login without `--headless` starts its own front end on a random port, so Genie has nothing to attach to. Or let Genie start Lich for you (see auto-launch below).
2. In Genie, **File → Connect…** and set **Mode** to **Headless Lich (detachable client)**.
3. Point it at the host and port you gave `--headless` (`127.0.0.1` and the port above; Genie's Connect dialog starts at port 8000, which is Genie's default, not Lich's), pick the **Instance** Lich is logged into, and connect. The instance is what scripts read as `$game`; once connected, the server's own identity tag corrects `$game` automatically if the pick was wrong.

Lich commands use the `,` prefix under Genie (for example `,repository` or `,go2`); `;` also works.

Genie receives the DragonRealms stream through Lich and renders it normally. Your **Lich scripts keep running** underneath, and their output shows up as game text. You get Lich's automation plus Genie's UI, mapper, highlights, and `.cmd` scripts at the same time. Lich makes a few small Genie-specific changes to the stream: the room number is removed from the Room window title, script output sent to `familiar`, `thoughts` or `combat` goes to those windows (`speech` lands in the main window with a `[speech]` prefix), and Lich's exp-gain display is off by default.

### 2. Lich proxy (Genie 4 style)

This is how Genie 4's `#lc` works. Genie logs in with your account and password, and Lich carries the game stream, so **Lich needs no saved login of its own**.

1. Start Lich with `--genie` and the instance flag, and **without** `--login`:
   `ruby lich.rbw --genie --dragonrealms` (add `--platinum`, `--test`, or use `--fallen` instead of `--dragonrealms`, for those instances). Lich then listens on the instance's game port on `127.0.0.1` (11024 for Prime, 11124 for Platinum, 11324 for The Fallen, 11624 for Test) and waits up to two minutes for Genie. Genie 4's `#config lichserver` and `#config lichport` say where that Lich is; the defaults (`127.0.0.1`, and `0` for the instance's port) fit a Lich on this machine, and a Genie 4 settings import carries them across.
   Or let Genie start it: with `#config lichautolaunch on` Genie adds `--genie` and the instance flags to `#config lichargs` itself, so an empty `lichargs` works, and so does Genie 4's `--genie --dragonrealms`.
2. In Genie, **File → Connect…**, set **Mode** to **Lich proxy (Genie 4 style)**, and fill in the account, password, character and instance as for a direct login. Or type `#lc <profile>` or `#lc <account> <password> <character> <game>`, as in Genie 4 (see below for how `#lc <profile>` picks the mode).
3. Genie checks that Lich is listening before it logs in, then sends the game key to Lich instead of the game. Lich opens the game connection itself.

Lich commands, scripts and the stream changes are the same as with a headless Lich. Things to know:

- **Lich on another machine.** Start Lich there with `--bind-address=HOST` as well (lich-5 binds `127.0.0.1` otherwise; `tailscale` is the safest choice, `lan` and `any` also work), and set `#config lichserver` to that machine. Genie then sends the login and the session to it **unencrypted**. So the first connect to each such machine asks you to confirm it (No is the default button), and Genie remembers a Yes for that machine's name: not its address or port, so a name that later points elsewhere isn't asked about again. A Yes is stored sealed in `Config/lichserver-approved.txt`, so a script can't add one by writing to the file. If that file can't be written, the Yes still holds until Genie restarts. The question comes before an open session is closed, so a No leaves you where you were. A No, or a connect nobody is there to answer (a script running `#lc` unattended), doesn't connect. Every connect to another machine also prints a warning naming it. A Genie 4 settings import, or a Genie 4 `settings.cfg` read directly, doesn't carry a `lichserver` that is another machine, and says so with the line to set it yourself. Auto-launch only starts a Lich on this machine. `--host` on the command line wins over `#config lichserver`, including `--host=127.0.0.1`.
- **From the command line.** `Genie5.exe --profile=NAME --mode=proxy` (`Genie5` on macOS and Linux) connects a Direct profile with a saved password this way at startup (`--mode=headless` attaches to a headless Lich instead); `--host` / `--port` then say where Lich listens. With `--mode=proxy`, a `--port` must be the instance's game port (see above); use `--mode=genie4` for a Lich proxy on another port. If a shortcut can't connect, the reason shows in the game window and the title bar.
- **One session per Lich.** Lich takes one front end in this mode and exits when the session ends. An auto-launched Lich is started again for the next connect; a Lich you started yourself has to be started again.
- **`lichargs` can't make Lich log in.** `--login`, `--headless`, `--without-frontend`, `--detachable-client`, `-g` / `--game`, `--account=` / `--password=` / `--character=`, another front end such as `--stormfront`, and instance flags for a different instance are refused with a message naming the argument. Path flags such as `--home=` are fine.
- **The hosts file.** In this mode Lich tries to add a line for the game host to the system hosts file and restores it once Genie connects. Without permission to write it, Lich leaves it alone and works anyway, because Genie connects to `127.0.0.1` directly. If Genie stops a Lich it started while that Lich is still waiting (for example after a failed login), Genie puts the hosts file back itself, but only when it is exactly Lich's copy plus Lich's line.
- **`#lc` is Genie 4's `#lc`.** `#lc <profile>` with a Direct profile that has a saved password, and `#lc <account> <password> <character> <game>`, log in this way. A profile saved as **Headless Lich** still attaches to a Lich that logged in itself, and so does `#lc <profile>` with a Direct profile when `#config lichargs` start Lich with `--login` / `--headless` (the headless setup). If you start a headless Lich yourself and leave `lichargs` empty, save the profile as **Headless Lich** so `#lc` attaches to it.
- **Why a port alone isn't enough.** A Lich started this way waits for a front end to send it the game key. The headless mode sends none (its Lich has already logged in), so pointing it at 11024 doesn't work: Lich would take Genie's first command as the key, and the game would refuse it. That is why this is a mode of its own, not a port setting.

### 3. Direct login (no Lich in the stream)

If Genie logs in itself with **Direct (SGE login)**, Lich isn't part of that session's stream, so Lich scripts can't act on it. To run Lich scripts and Genie together, use one of the two modes above.

## Three script ecosystems, side by side

Genie 5 is built so all three of DragonRealms' scripting worlds coexist:

| Ecosystem | Language | How Genie sees it |
| --- | --- | --- |
| **Native scripts** | Genie `.cmd` (Wizard dialect) | Run directly by Genie's [script engine](Scripting). |
| **Lich scripts** | Ruby (`.lic`, also `.rb`) | Run by Lich behind the proxy; Genie sees their output as game text. |
| **Plugins** | .NET DLLs | Loaded by Genie's [plugin host](Plugins). |

You can mix them: a Lich script can be doing one thing while a Genie `.cmd` script and a highlight rule do others.

## Notes & current limits

- **Lich launch: manual by default, auto-launch opt-in.** Out of the box, start Lich first, then connect Genie to it. If you'd rather Genie start Lich for you, turn on auto-launch: set `#config lichpath {path-to-lich.rbw}` and `#config lichautolaunch on`, and Genie will launch Lich before a connect through Lich, in either mode (it's idempotent — if Lich is already up, Genie just connects). Genie 4's `#lc` / `#lconnect` shortcuts work too, and `#ls` dumps the current Lich settings. If `ruby` isn't on your PATH, point Genie at it with `#config lichruby {path-to-ruby}` (Genie 4's `#config rubypath {path}` still works as an alias); `#config lichstartpause N` sets how many seconds (default 15, 1–120) Genie waits for Lich's port to open before giving up. Genie never waits less than 15 seconds, because the wait ends as soon as the port opens; if Lich exits first, Genie stops waiting and says so.
- **Dynamic `lichargs`.** `#config lichargs` is one setting for every profile; you don't put it in a profile. At connect, auto-launch fills in two placeholders from the profile you connect with:

  | Placeholder | Filled from | Example |
  | --- | --- | --- |
  | `{character}` | the profile's **Character** field | `Raiyen` |
  | `{port}` | the port Lich will listen on: the profile's **Port** for a headless Lich, the instance's game port for the Lich proxy | `8000` (headless), `11024` (Prime) |

  **Put one pair of braces round the whole value.** Genie's `{…}` grouping, as in Genie 4, takes the braces off a group of one word. So without the outer pair, `#config lichargs --login {character} --headless {port}` stores `--login character --headless port`, and Lich would log in a character called "character". With it, the inner braces are kept:

  ```text
  #config lichpath {/path/to/lich.rbw}
  #config lichargs {--login {character} --dragonrealms --genie --headless {port}}
  #config lichautolaunch on
  ```

  If `lichargs` end up with `--login character` or `--headless port` as plain words, `#config lichargs` and `#ls` both say so, with the command that keeps the braces. `#ls` shows a **Placeholders:** line only while `lichargs` use one, so it isn't there for, say, `--genie --dragonrealms`. The placeholders aren't case-sensitive (`{Character}` works).

  With those `lichargs`, a **Headless Lich** profile with Character `Raiyen` and port `8000` starts `ruby lich.rbw --login Raiyen --dragonrealms --genie --headless 8000`. A second headless profile for another character on port `8001` uses the same `lichargs`. The `--login` name must be a character Lich has a saved login for, because Lich logs in by itself in this mode; without one, use the Lich proxy, where Genie logs in with the profile's saved password.

  **One `lichargs` can't serve both modes.** A headless Lich needs `--login` and `--headless`. The Lich proxy refuses both, since Genie gives it the login. So a Lich proxy profile with the arguments above stops with a message naming `--login`, and a headless profile with Genie 4's `--genie --dragonrealms` stops with one saying those don't open its port. Those checks are only about a Lich Genie would start: a Lich already listening on the profile's port is attached to whatever `lichargs` say. So to use both kinds, set `lichargs` for the one Genie starts, and start the other kind of Lich yourself before you connect.

  Switch characters by changing the profile Character — Genie stops the Lich it auto-launched before starting the new one, with the full arguments for the new connect (for the Lich proxy, `--genie` and the instance flags). A Lich Genie stops on another port doesn't change this connect: a Lich you started yourself on this connect's port is still attached to. If `{character}` is present but Character is empty, Genie aborts the connect with a clear error.

  Arguments split on whitespace, so **quote any value containing a space** — single or double quotes both work, and the quotes are stripped before Lich sees the argument:

  ```text
  #config lichargs {--temp="/Users/me/Library/Application Support/lich/temp" --genie}
  ```

  Backslashes are literal (so Windows paths like `--temp=C:\lich\temp` work as-is); there is no escape character. A quote you never close aborts the connect with `[lich] unterminated " quote in the Lich arguments…` rather than starting Lich with a mangled argument list.

  **Lich's path flags require the `=` form.** `lich.rbw` reads `--home=PATH`, `--temp=PATH` (or `--temp-dir=`), `--scripts=` (`--script-dir=`), `--data=` (`--data-dir=`), `--maps=` (`--map-dir=`), `--logs=` (`--log-dir=`), `--backup=` (`--backup-dir=`), `--lib=` (`--lib-dir=`) and `--active-session-dir=`. It does *not* read a space-separated value, and it silently ignores anything it doesn't match. The `-dir` spellings need Lich 5.20.0 or newer; an older Lich ignores them, so use the short forms there. Rather than start Lich with an argument it would throw away, Genie aborts the connect and says so:

  ```text
  [lich] Lich ignores '--temp' — use --temp=PATH instead (the '=' is required:
  Lich does not read a space-separated path).
  ```
- **Auto-launched Lich lifecycle.** When Genie starts Lich (outcome `Launched`), it owns that process and stops it on manual disconnect, final session end (no auto-reconnect), or character/port change. If Lich was already running and Genie only attached, Genie never kills it. Transient drops that arm auto-reconnect leave the owned Lich up so Genie can reattach.
- **`#config lichdebug` + owned Lich.** With auto-launch ownership and `lichdebug` on, Genie tails that session's Lich `temp/debug-*.log` into the game window as `[lich-debug]` lines (ignores older leftover debug files from prior runs). Genie resolves the directory the same way Lich does — `--temp=PATH` (or `--temp-dir=PATH`), else `{--home=PATH}/temp`, else the `temp` folder beside `lich.rbw` — and reports `[lich-debug] no debug-*.log in …` if nothing appears there within 15s, rather than watching an empty path in silence. Independent of `#config conndebug` (Genie-side connection trace) — enable both for a full diagnosis of a connection through Lich.
- **Policy still applies.** Running behind Lich doesn't change DragonRealms' [Scripting Policy](https://elanthipedia.play.net/Policy:Scripting_policy). The responsiveness expectation in [Policy Compliance](Policy-Compliance) applies to whatever automation you run, in either tool.

## Lich settings

All of these are `#config` keys, saved in `settings.cfg`. A headless Lich's host and port aren't among them: they belong to the profile, set in the Connect dialog (default `127.0.0.1:8000`).

| Key | Default | Mode | What it does |
| --- | --- | --- | --- |
| `lichautolaunch` | `off` | both | Genie starts Lich before a connect through Lich, if nothing is listening yet. |
| `lichpath` | *(empty)* | both | The `lich.rbw` to start. Needed for auto-launch. |
| `lichruby` | *(empty)* | both | The Ruby to run it with; empty uses `ruby` from PATH. Genie 4's `rubypath` is the same setting. |
| `lichargs` | *(empty)* | both | Extra arguments for Lich, with `{character}` and `{port}` filled in at connect (put braces round the whole value; see [Dynamic `lichargs`](#notes--current-limits)). A headless Lich needs `--login {character} --dragonrealms --genie --headless {port}`. For the Lich proxy Genie adds `--genie` and the instance flags itself, and refuses anything that would make Lich log in. |
| `lichstartpause` | `15` | both | Seconds to wait for an auto-launched Lich to open its port (1–120, never less than 15). Genie stops waiting as soon as the port opens, or a few seconds after Lich exits. |
| `lichserver` | `127.0.0.1` | Lich proxy | Where that Lich is waiting. `localhost` works. |
| `lichport` | `0` | Lich proxy | Its port. `0` means the instance's game port: 11024 Prime, 11124 Platinum, 11324 The Fallen, 11624 Test. |
| `lichdebug` | `off` | both | Mirror the debug log of a Lich that Genie started into the game window (see [Lich's logs](#lichs-logs)). |

`lichruby`, `lichpath`, `lichargs`, `lichautolaunch`, `lichserver` and `lichport` start a program or decide where your login goes, so only you can set them, by typing `#config` on the command line. From a script, trigger, alias, macro, link or button the change is refused with `[config] KEY was not changed: …`, and the script carries on. Reading them works from anywhere. See the [settings reference](https://github.com/GenieClient/Genie5/blob/main/docs/SETTINGS_REFERENCE.md).

`#ls` prints them all. With the defaults:

```text
Lich Settings
----------------------------------------------------
Auto-launch:    off
Ruby Path:      (from PATH)
Lich Path:      (not set)
Lich Args:      (none)
Start Pause:    8s
Lich Server:    127.0.0.1 (Genie login through Lich)
Lich Port:      the instance's game port (11024 Prime, 11124 Platinum, 11324 Fallen, 11624 Test)
Lich Debug:     off (mirror owned temp/debug-*.log)
Auto-launch is off — #lc / #lichconnect attach to an already-running Lich. Set #config lichpath {path} and #config lichautolaunch on to have Genie start it.
Genie login:    #lc account password character game, a 'Lich proxy (Genie 4 style)' profile, or #lc with a direct profile (unless lichargs have --login / --headless), logs in with Genie and sends the key to a Lich started with --genie and no --login (Genie 4's #lc).
```

## `#lc` at a glance

`#lc`, `#lconnect` and `#lichconnect` are the same command. Every Genie 4 form works:

| You type | What happens |
| --- | --- |
| `#lc` | Reconnects the last session, the same way it connected. |
| `#lc <profile>`, a **Direct** profile with a saved password | Lich proxy: Genie logs in and hands the game to Lich. |
| `#lc <profile>`, a **Direct** profile, with `--login` / `--headless` in `#config lichargs` | Headless Lich: attaches to the Lich those arguments start. |
| `#lc <profile>`, a **Direct** profile with no saved password | Headless Lich: Genie has nothing to log in with, so it attaches. |
| `#lc <profile>`, a profile saved as **Headless Lich** | Headless Lich, at the profile's host and port. |
| `#lc <profile>`, a profile saved as **Lich proxy** | Lich proxy. |
| `#lc <account> <password> <character> <game>` | Lich proxy. |

`<profile>` is a saved profile's name. `#connect` takes the same forms, but it never switches a Direct profile or a set of credentials to Lich: those log in directly. A profile saved in one of the Lich modes connects in that mode either way.

## Lich's logs

Lich writes a debug log for each session to `temp/debug-*.log`. That's the `temp` folder beside `lich.rbw`, or `--temp=PATH`, or `{--home=PATH}/temp` if you start Lich with those. Errors that stop Lich from starting or listening show up there first. With `#config lichdebug on`, Genie mirrors the log of a Lich it started into the game window as `[lich-debug]` lines.

## When it doesn't connect

| Genie says | What it means |
| --- | --- |
| `[lich] Ruby not found at '…'` | `#config lichruby` points at nothing. Fix it, or clear it to use `ruby` from PATH. |
| `[lich] auto-launch is on but no Lich script was found at '…'` | `#config lichpath` doesn't point at `lich.rbw`. |
| `[lich] This connect attaches to a headless Lich on HOST:PORT, but #config lichargs … don't make Lich log in and listen there.` | Nothing was listening there yet, so Genie would have started Lich, and these `lichargs` wouldn't make it listen there. (A headless Lich you started yourself is attached to whatever `lichargs` say.) The profile is **Headless Lich** (the old **Lich proxy (local)**), but `lichargs` start a Lich proxy, such as Genie 4's `--genie --dragonrealms`, which listens on the instance's game port instead. Either set the profile to **Lich proxy (Genie 4 style)** and save its password, or give `lichargs` `--login {character} --dragonrealms --genie --headless {port}`. The check is only made when `lichpath` is Lich's own `lich.rbw`: a script of your own there may add `--login` and `--headless` itself. |
| `[lich] lichargs read '…': if you meant the {character} … placeholder, the braces were taken off …` | The value was set without braces round it, so `{character}` / `{port}` lost theirs. Run the `#config lichargs {…}` the line gives. |
| `[lich] Lich ignores '--temp' — use --temp=PATH instead …` | Lich's path flags need `=`. |
| `Startup: not connecting. --mode=proxy is the Lich proxy (Genie 4 style), which listens on the instance's game port (11024), but --port is 8000. …` | A startup shortcut from before the modes took Lich's names, when `--mode=proxy` meant attaching to a headless Lich. Change it to `--mode=headless`. For a Lich proxy on another port, use `--mode=genie4`. |
| `Startup: --mode=proxy is the Lich proxy, which logs in with Genie, so it needs --profile=NAME for a direct profile with a saved password. …` | The Lich proxy needs a login: add `--profile=` naming a Direct profile with a saved password, or use `--mode=headless` to attach to a headless Lich. |
| `Startup: profile 'NAME' logs in with Genie and plays through Lich, so it needs a saved password` | The profile is saved as **Lich proxy** with no password. Save its password in the Connect dialog. |
| `[lich] not connecting: lichserver is another machine (HOST) and sending the login there wasn't confirmed.` | You answered No, or nothing was there to answer (a script running `#lc`). To play through a Lich on this machine, run `#config lichserver 127.0.0.1`. If this came during an auto-reconnect, reconnecting stops here: Genie doesn't try again until you connect yourself. |
| `[config] lichargs was not changed: it starts a program, … so only you can set it, by typing #config lichargs on the command line.` (or another Lich key) | A script, trigger, alias, macro, link or button tried to set a Lich setting. Type the `#config` line yourself. |
| `[lich] #config lichserver is HOST, which is not this machine, so Genie can't start Lich there.` | Auto-launch only starts a Lich on this machine. Start that Lich yourself, or set `#config lichserver 127.0.0.1`. |
| `[lich] … Fix #config lichargs.` | An argument Genie can't use: an unclosed quote, or for the Lich proxy an argument that makes Lich log in. The message names it. |
| `[lich] Lich exited (exit code N) before opening HOST:PORT.` | Lich stopped before it was ready: a Ruby or gem error, a bad `lichargs` flag, or a failed login. Check [Lich's logs](#lichs-logs), or run the same command by hand to see the error. |
| `[lich] waiting for Lich… (n/N s)`, then `[lich] Lich did not open HOST:PORT within Ns.` | Either Lich is slow to start, or it's listening on another port. Check [Lich's logs](#lichs-logs). If Lich is still loading, raise `#config lichstartpause`. If it's listening on a port other than HOST:PORT, fix the port. For a headless Lich the profile's port must match `--headless N` (use `{port}` in `lichargs`). For the Lich proxy leave `lichport` at `0` and use the right instance flags. |
| `Lich isn't listening on HOST:PORT. Start Lich with '--genie …' and no --login …` (Lich proxy) | No Lich is waiting there. For a Lich on this machine Genie checks before it logs in, so no login is spent. Either Lich isn't started, it's started for another instance (each instance has its own port), or it already took a session: Lich takes one front end in this mode and exits when the session ends, so start it again. |
| A refused or timed-out connect to `127.0.0.1:8000` (headless Lich) | Lich isn't running with `--headless` on the profile's port, or it hasn't finished logging in. |
| Connected, but `,` Lich commands do nothing | The profile is **Direct (SGE login)**, so Lich isn't in the stream. Pick one of the Lich modes. |

## Related

- [Connecting & Profiles](Connecting) — choosing a Lich mode in the Connect dialog.
- [Scripting](Scripting) — Genie's native `.cmd` scripts.
- [Plugins](Plugins) — the .NET plugin ecosystem.
