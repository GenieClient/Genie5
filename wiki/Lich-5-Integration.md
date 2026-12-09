# Lich 5 Integration

[Lich 5](https://github.com/elanthia-online/lich-5) is a Ruby proxy engine for Simutronics games. It runs *on top of* a front-end client like Genie — it is not a competing client. Genie 5 is designed to work cleanly behind Lich, so your Lich scripts and Genie's own features coexist.

> Genie 5 is licensed under **GPL-3.0**; Lich 5 is licensed under the **BSD 3-Clause** license. They are separate programs that talk over a local socket.

## Connection modes with Lich

### 1. Lich proxy mode

Lich authenticates and connects to DragonRealms, then exposes a local game stream that Genie connects to.

1. **Start Lich 5 headless** so it logs in and waits for a front end on a local port, for example
   `ruby lich.rbw --login YourCharacter --dragonrealms --genie --headless 8000`
   (any free port works; `--headless auto` lets the OS pick one and Lich prints it). `--headless` needs Lich 5.17.0 or newer. A normal Lich login without `--headless` starts its own front end on a random port, so Genie has nothing to attach to. Or let Genie start Lich for you (see auto-launch below).
2. In Genie, **File → Connect…** and set **Mode** to **Lich proxy (local)**.
3. Point it at the host and port you gave `--headless` (`127.0.0.1` and the port above; Genie's Connect dialog starts at port 8000, which is Genie's default, not Lich's), pick the **Instance** Lich is logged into, and connect. The instance is what scripts read as `$game`; once connected, the server's own identity tag corrects `$game` automatically if the pick was wrong.

Lich commands use the `,` prefix under Genie (for example `,repository` or `,go2`); `;` also works.

Genie receives the DragonRealms stream through Lich and renders it normally. Your **Lich scripts keep running** underneath, and their output shows up as game text. You get Lich's automation plus Genie's UI, mapper, highlights, and `.cmd` scripts at the same time. Lich makes a few small Genie-specific changes to the stream: the room number is removed from the Room window title, script output sent to `familiar`, `thoughts` or `combat` goes to those windows (`speech` lands in the main window with a `[speech]` prefix), and Lich's exp-gain display is off by default.

### 2. Direct login through Lich (Genie 4 style)

This is how Genie 4's `#lc` works. Genie logs in with your account and password, and Lich carries the game stream, so **Lich needs no saved login of its own**.

1. Start Lich with `--genie` and the instance flag, and **without** `--login`:
   `ruby lich.rbw --genie --dragonrealms` (add `--platinum`, `--test`, or use `--fallen` instead of `--dragonrealms`, for those instances). Lich then listens on the instance's game port on `127.0.0.1` (11024 for Prime, 11124 for Platinum, 11324 for The Fallen, 11624 for Test) and waits up to two minutes for Genie. Genie 4's `#config lichserver` and `#config lichport` say where that Lich is; the defaults (`127.0.0.1`, and `0` for the instance's port) fit a Lich on this machine, and a Genie 4 settings import carries them across.
   Or let Genie start it: with `#config lichautolaunch on` Genie adds `--genie` and the instance flags to `#config lichargs` itself, so an empty `lichargs` works, and so does Genie 4's `--genie --dragonrealms`.
2. In Genie, **File → Connect…**, set **Mode** to **Direct login through Lich (Genie 4 style)**, and fill in the account, password, character and instance as for a direct login. Or type `#lc <profile>` or `#lc <account> <password> <character> <game>`, as in Genie 4 (see below for how `#lc <profile>` picks the mode).
3. Genie checks that Lich is listening before it logs in, then sends the game key to Lich instead of the game. Lich opens the game connection itself.

Lich commands, scripts and the stream changes are the same as in proxy mode. Things to know:

- **Lich on another machine.** Start Lich there with `--bind-address=HOST` as well (lich-5 binds `127.0.0.1` otherwise; `tailscale` is the safest choice, `lan` and `any` also work), and set `#config lichserver` to that machine. Genie then sends the login and the session to it **unencrypted**. So the first connect to each such machine asks you to confirm it, and Genie remembers a Yes for that machine. A No, or a connect nobody is there to answer (a script running `#lc` unattended), doesn't connect. Every connect to another machine also prints a warning naming it. A Genie 4 settings import, or a Genie 4 `settings.cfg` read directly, doesn't carry a `lichserver` that is another machine, and says so with the line to set it yourself. Auto-launch only starts a Lich on this machine. `--host` on the command line wins over `#config lichserver`, including `--host=127.0.0.1`.
- **From the command line.** `Genie5.exe --profile=NAME --mode=relay` (`Genie5` on macOS and Linux) connects a Direct profile this way at startup; `--host` / `--port` then say where Lich listens.
- **One session per Lich.** Lich takes one front end in this mode and exits when the session ends. An auto-launched Lich is started again for the next connect; a Lich you started yourself has to be started again.
- **`lichargs` can't make Lich log in.** `--login`, `--headless`, `--without-frontend`, `--detachable-client`, `-g` / `--game`, `--account=` / `--password=` / `--character=`, another front end such as `--stormfront`, and instance flags for a different instance are refused with a message naming the argument. Path flags such as `--home=` are fine.
- **The hosts file.** In this mode Lich tries to add a line for the game host to the system hosts file and restores it once Genie connects. Without permission to write it, Lich leaves it alone and works anyway, because Genie connects to `127.0.0.1` directly. If Genie stops a Lich it started while that Lich is still waiting (for example after a failed login), Genie puts the hosts file back itself, but only when it is exactly Lich's copy plus Lich's line.
- **`#lc` is Genie 4's `#lc`.** `#lc <profile>` with a Direct profile that has a saved password, and `#lc <account> <password> <character> <game>`, log in this way. A profile saved as **Lich proxy (local)** still attaches to a Lich that logged in itself, and so does `#lc <profile>` with a Direct profile when `#config lichargs` start Lich with `--login` / `--headless` (the Lich proxy setup). If you start a headless Lich yourself and leave `lichargs` empty, save the profile as **Lich proxy (local)** so `#lc` attaches to it.
- **Why a port alone isn't enough.** A Lich started this way waits for a front end to send it the game key. The Lich proxy mode sends none (its Lich has already logged in), so pointing it at 11024 doesn't work: Lich would take Genie's first command as the key, and the game would refuse it. That is why this is a mode of its own, not a port setting.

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

- **Lich launch: manual by default, auto-launch opt-in.** Out of the box, start Lich first, then connect Genie to it. If you'd rather Genie start Lich for you, turn on auto-launch: set `#config lichpath {path-to-lich.rbw}` and `#config lichautolaunch on`, and Genie will launch Lich before a Lich-proxy connect (it's idempotent — if Lich is already up, Genie just connects). Genie 4's `#lc` / `#lconnect` shortcuts work too, and `#ls` dumps the current Lich settings. If `ruby` isn't on your PATH, point Genie at it with `#config lichruby {path-to-ruby}` (Genie 4's `#config rubypath {path}` still works as an alias); `#config lichstartpause N` sets how many seconds (default 8, 1–120) Genie waits for Lich's port to open before giving up.
- **Dynamic `lichargs`.** Auto-launch expands `{character}` and `{port}` in `#config lichargs` from the Lich-proxy profile's Character field and proxy port at connect time. Nested braces are fine (Genie’s `{…}` config grouping allows them):

  ```text
  #config lichpath {/path/to/lich.rbw}
  #config lichargs {--login {character} --dragonrealms --genie --headless {port}}
  #config lichautolaunch on
  ```

  Switch characters by changing the profile Character — Genie stops the Lich it auto-launched before starting the new one. If `{character}` is present but Character is empty, Genie aborts the connect with a clear error.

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
- **`#config lichdebug` + owned Lich.** With auto-launch ownership and `lichdebug` on, Genie tails that session's Lich `temp/debug-*.log` into the game window as `[lich-debug]` lines (ignores older leftover debug files from prior runs). Genie resolves the directory the same way Lich does — `--temp=PATH` (or `--temp-dir=PATH`), else `{--home=PATH}/temp`, else the `temp` folder beside `lich.rbw` — and reports `[lich-debug] no debug-*.log in …` if nothing appears there within 15s, rather than watching an empty path in silence. Independent of `#config conndebug` (Genie-side connection trace) — enable both for a full Lich-proxy connection diagnosis.
- **Policy still applies.** Running behind Lich doesn't change DragonRealms' [Scripting Policy](https://elanthipedia.play.net/Policy:Scripting_policy). The responsiveness expectation in [Policy Compliance](Policy-Compliance) applies to whatever automation you run, in either tool.

## Related

- [Connecting & Profiles](Connecting) — choosing Lich Proxy in the Connect dialog.
- [Scripting](Scripting) — Genie's native `.cmd` scripts.
- [Plugins](Plugins) — the .NET plugin ecosystem.
