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
3. Point it at the host and port you gave `--headless` (`127.0.0.1` and the port above). Leave the Host/Port fields empty to use Genie's defaults (`127.0.0.1:8000` — Genie's default, not Lich's, so it only works if you started Lich with `--headless 8000`), or change the defaults with `#config lichserver` / `#config lichport`. Pick the **Instance** Lich is logged into, and connect. The instance is what scripts read as `$game`; once connected, the server's own identity tag corrects `$game` automatically if the pick was wrong.

Lich commands use the `,` prefix under Genie (for example `,repository` or `,go2`); `;` also works.

Genie receives the DragonRealms stream through Lich and renders it normally. Your **Lich scripts keep running** underneath, and their output shows up as game text. You get Lich's automation plus Genie's UI, mapper, highlights, and `.cmd` scripts at the same time. Lich makes a few small Genie-specific changes to the stream: the room number is removed from the Room window title, script output sent to `familiar`, `thoughts` or `combat` goes to those windows (`speech` lands in the main window with a `[speech]` prefix), and Lich's exp-gain display is off by default.

### 2. Direct login (no Lich in the stream)

If Genie logs in itself with **Direct (SGE login)**, Lich isn't part of that session's stream, so Lich scripts can't act on it. To run Lich scripts and Genie together, use proxy mode above.

## Three script ecosystems, side by side

Genie 5 is built so all three of DragonRealms' scripting worlds coexist:

| Ecosystem | Language | How Genie sees it |
| --- | --- | --- |
| **Native scripts** | Genie `.cmd` (Wizard dialect) | Run directly by Genie's [script engine](Scripting). |
| **Lich scripts** | Ruby (`.lic`, also `.rb`) | Run by Lich behind the proxy; Genie sees their output as game text. |
| **Plugins** | .NET DLLs | Loaded by Genie's [plugin host](Plugins). |

You can mix them: a Lich script can be doing one thing while a Genie `.cmd` script and a highlight rule do others.

## Notes & current limits

- **Lich launch: manual by default, auto-launch opt-in.** Out of the box, start Lich first, then connect Genie to it. If you'd rather Genie start Lich for you, turn on auto-launch: set `#config lichpath {path-to-lich.rbw}` and `#config lichautolaunch on`, and Genie will launch Lich before a Lich-proxy connect (it's idempotent — if Lich is already up, Genie just connects). Genie 4's `#lc` / `#lconnect` shortcuts work too, and `#ls` dumps the current Lich settings. If `ruby` isn't on your PATH, point Genie at it with `#config lichruby {path-to-ruby}` (Genie 4's `#config rubypath {path}` still works as an alias); `#config lichstartpause N` sets how many seconds (default 8, 1–120) Genie waits for Lich's port to open before giving up. If the wait runs out, the message also reminds you to check that Lich and Genie agree on the address.
- **Where Genie looks for Lich: `lichserver` / `lichport`.** `#config lichserver {host}` and `#config lichport {port}` set the proxy address Genie uses when a profile has no saved host/port (defaults `127.0.0.1` and `8000`; `#config lichport 0` goes back to the default port, and `#config lichserver 127.0.0.1` sets the host back to the default — an empty value does not clear a key, it just echoes the current setting). They apply to the Connect dialog (shown as the empty fields' hint), `#connect` / `#lc` (a profile name or the account form — a bare `#connect` / `#lc` repeats the last connection, so it keeps the endpoint that connection used), and launch flags such as `--host` / `--port` when only one is given. `lichport` must be 1–65535 — anything else is rejected with an error that says so — and `lichserver` must be a host name or address, so an all-digits value like `9000` (a port) is rejected too. A `settings.cfg` not written by a current Genie 5 (such as a Genie 4 one, which always says `localhost` / `11024`) has these two lines ignored on load. The Connect dialog doesn't copy these defaults into a profile: leave Host/Port empty and the profile keeps following the settings; type a value and that profile pins it (profiles saved earlier with an explicit host/port keep what they were saved with). When the dialog opens on your last connection, an endpoint that came from the defaults shows as empty (so a changed setting still applies); one you typed or a profile pinned shows as-is. With auto-launch, make sure the port in `#config lichargs` matches (`{port}` expands to the one Genie uses).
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
