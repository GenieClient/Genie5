# Connecting & Profiles

Genie 5 reaches DragonRealms three ways. The first two are chosen from **File → Connect…**; the third is a developer mode driven from the Console, not the dialog.

| Mode | Use it when |
| --- | --- |
| **Direct (SGE login)** | You want Genie to log you in with your DragonRealms account — the normal case. |
| **Headless Lich (detachable client)** | You run [Lich 5](https://github.com/elanthia-online/lich-5) with a saved login (`--login … --headless PORT`) and want Genie attached to it. See [Lich 5 Integration](Lich-5-Integration). |
| **Lich proxy (Genie 4 style)** | You want Genie to log in, as Genie 4's `#lc` did, and Lich to carry the game: Lich needs no saved login. See [Lich 5 Integration](Lich-5-Integration). |
| **Dev replay** | You're replaying a recorded session through the engine (development/testing — Console only, see below). |

## The Connect dialog

1. **File → Connect…**
2. Leave **Mode** on **Direct (SGE login)** and enter your **account name** and **password**.
3. Choose the **instance** (DragonRealms — Prime, Platinum, Fallen, or the Test instance, depending on your account).
4. Click **Fetch** to pull your **character list** from Simutronics' login service.
5. Select a **character** and click **Connect**.

![The Connect dialog with a saved profile loaded — Profile, Name, Mode, Data folder, Layout, Instance, Account, Password, Character and the Secure connection (TLS) box](images/connect-dialog.png)

*The Connect dialog with a saved profile loaded, so the Character row shows **Change…**; on a first connect it shows **Fetch**.*

Genie authenticates, receives the game host/port for your character, connects, and starts streaming the game. When the server signals it's ready, Genie sends an initial `look` so you land with your room shown.

### How the login works (and what it never does)

Genie performs the Simutronics **SGE** handshake itself: it exchanges an encryption key, sends your encrypted password, retrieves your characters, and selects the game server. Your password is sent **only** to Simutronics' official authentication servers (`play.net`), encrypted in transit by the SGE scheme.

- **Attended-only auto-reconnect.** If an established session drops unexpectedly, Genie reconnects automatically **only if you were actually driving it** (at least one command sent since connecting). An idle session never resurrects itself, a manual disconnect or `quit` / `exit` never triggers it (typed or sent by a script's `put`, and abbreviations such as `qui` count too, as in Genie 4), attempts are bounded (5 tries, then it stops and tells you), and reconnecting restores only the socket — it never launches anything on its own, and an interrupted walk stays canceled (a fresh click is required). Disable entirely with `#config reconnect off`. (See [Policy Compliance](Policy-Compliance).)
- **Typed connects.** `#connect <profile>` logs in from the command bar (or `#connect <account> <password> <character> <game>` without a saved profile), `#reconnect` redials the last session, and `#lichconnect` (aliases `#lc` / `#lconnect`) plays through Lich: as in Genie 4, `#lc <profile>` (a Direct profile with a saved password) and `#lc <account> <password> <character> <game>` log in with Genie and hand the game to Lich, and a **Headless Lich** profile attaches to a Lich that logged in itself — see [Lich 5 Integration](Lich-5-Integration).
- **No headless login.** Connecting always happens in the visible app.
- **Switching characters is quiet.** Connecting while a session is open (the Connect dialog, `#connect`, or a script or inbox login) closes the old session without a `disconnected` line or the Disconnect Popup, as in Genie 4. Both are kept for a session that actually ends, including when the new connect fails after the old session was closed.

The wire-level details are documented for developers in [SGE_PROTOCOL.md](https://github.com/GenieClient/Genie5/blob/main/docs/SGE_PROTOCOL.md).

### Secure (TLS) login — the padlock

Genie logs in over an **encrypted TLS connection** by default (the same secure
login Lich 5 uses). The **Secure connection (TLS)** checkbox in the Connect
dialog is on by default; untick it only if you deliberately want the legacy
plaintext login. You can tell which transport a session used at a glance:

![Title bar showing the 🔒 padlock next to the connected Character-Account name](images/connect-padlock.png)

| Indicator | Meaning |
| --- | --- |
| 🔒 in the title bar + *"Connected over TLS (encrypted)"* | Your login was encrypted end-to-end — the normal, preferred case. |
| 🔓 + *"login was obfuscated, not encrypted"* | Genie couldn't reach the secure endpoint and fell back to the legacy plaintext login. It still works, but the password is only lightly obfuscated in transit. |

The fallback is automatic — if the secure endpoint is blocked (by a firewall or
network filter) Genie won't fail the login, it just drops to the older path and
shows the 🔓 so you know. Seeing 🔓 every time usually means something on your
network is blocking the secure port (or that the **Secure connection (TLS)** box
is unticked); the connection trace below can confirm it. On Linux and macOS,
builds before beta.8 always showed 🔓 because of a TLS cipher-suite gap — update
if you are still on one. Headless-Lich sessions show no padlock, since Lich does the
login.

## Profiles

A **profile** is a saved connection so you don't retype next time. Save one from the Connect dialog; it stores the account, game, character, and (optionally) the password. Two optional per-profile fields sit above the login details: **Data folder** keeps that character's Config, Scripts, Maps, Plugins and Logs in a folder you choose (blank = the default location), and **Layout** applies a saved layout automatically whenever that character connects.

- **Passwords are encrypted.** If you save a password, it's stored with **AES-256-GCM** — never plain text. From 5.3 the key is 32 random bytes that your operating system's keystore holds, so a copy of `profiles.json` (a backup, a synced folder, a file sent for support) does not give up the passwords by itself:

  | System | Where the key is kept |
  |---|---|
  | Windows | Wrapped by Windows data protection (DPAPI) for your Windows account, in `%APPDATA%\Genie5\Keys\saved-logins.key`. Only that account on that PC can open it. |
  | macOS | Your login Keychain, as the item **Genie 5 saved logins**. |
  | Linux | The Secret Service keyring (GNOME Keyring, KWallet, KeePassXC), through `secret-tool`. Install it with your package manager if it is missing (`libsecret-tools` on Debian and Ubuntu, `libsecret` on Fedora and Arch). |

  It isn't a substitute for OS account security: a program running as you can ask the keystore for the key, as Genie does. If you'd rather not store a password, save the profile without one and type it at connect time.
- **Logins saved before 5.3 move over by themselves.** At the first start Genie re-encrypts them under the keystore key and shows `[profiles] N saved logins are now protected by …`. Nothing needs retyping.
- **Linux with no keyring.** On a headless or minimal desktop, where no keyring is running or `secret-tool` isn't installed, saved logins stay in the older format, whose key is made from the computer's name. That stops casual reading of the file and nothing more. They keep working, and Genie says so once (`[profiles] Saved logins are still stored the older way …`). Start a keyring and install `secret-tool`, and they move over at the next start. The same applies on any system whose keystore refuses.
- **What does not come along.** The key stays on the computer and account that made it. Copy `profiles.json` to another computer, restore it after reinstalling the operating system, or open it with a Genie older than 5.3, and the saved passwords read as blank: type them again and save. The profiles themselves are unaffected.
- **Per-character settings.** Each character gets its own profile directory (`Profiles/<Character>-<Account>/`) holding the rules that belong to that character alone — they **layer over** your shared `Config/` rules, which keep applying underneath. Combat triggers saved to one character don't follow you onto a shopping alt, while shared rules work everywhere. See [Application Folders](Application-Folders) for the layout.
- **Character-Account naming.** Characters are identified as `Character-Account` (for example `Mychar-MYACCOUNT`) so two accounts with a same-named character never collide.

## Playing through Lich

If you run Lich 5, start Lich first with `--headless PORT` (for example `--headless 8000`) so it authenticates and waits for a front end on that port, then in Genie's Connect dialog set **Mode** to **Headless Lich (detachable client)** and point it at `127.0.0.1` and the same port. Genie shows the game stream and your Lich scripts keep running underneath.

If Lich has no saved login, use Genie 4's way instead: start Lich with `--genie --dragonrealms` and no `--login`, and pick **Lich proxy (Genie 4 style)**, or type `#lc <profile>`. Genie logs in and hands the game to Lich. Full details for both: [Lich 5 Integration](Lich-5-Integration).

## Dev replay mode

Replay mode feeds a previously **recorded** raw-XML session back through the engine — handy for trying things without a live login, and the backbone of parser testing. It's a **developer mode run from the Console** (`dotnet run --project tools/Genie.TestHarness -- REPLAY <file>`), not an option in the App's Connect dialog. Recording and replay terminology (App vs. Console, what "replay" means) is covered in [Building from Source](Building-from-Source). Replay **only reads** a recording; it never sends anything to a live server.

## Recording a session

**File → Record Session** captures the current live session's raw stream to your `Logs/` folder; the title bar shows a 🔴 REC indicator while it's on. Recording is **off by default** and writes only to your machine — it never leaves your computer. It's useful for filing precise bug reports (attach a snippet to an issue).

## Connection troubleshooting

| Message / symptom | Meaning |
| --- | --- |
| "already logged in" | That character is still in game elsewhere — disconnect the other session first. |
| "billing problem" | The account's subscription/billing needs attention on play.net. |
| "in game" / "unavailable" | The character or game instance is temporarily not selectable; try again shortly. |
| Fetch returns no characters | Wrong account name or password, or the account has no DragonRealms characters. |
| Connect hangs then fails | Network/firewall blocking `play.net`, or the game is down for maintenance. Genie retries the **initial** connect a few times, then stops. |

Genie translates the server's raw `PROBLEM` codes into the friendly reasons above. More in [Troubleshooting & FAQ](Troubleshooting).

**Capturing a connection trace.** If a login hangs or you're stuck on the 🔓
plaintext fallback and want to know why, turn on the step-by-step connect trace:

```
#config conndebug true
```

The next connect prints each protocol step (TLS handshake, key exchange, auth,
character list, game select) with timings straight into the game window, so a
stall can be pinned to an exact step — ideal to paste into a bug report. It's
**off by default**; turn it back off with `#config conndebug false`.

When Genie auto-launches Lich (owns the process), you can also mirror that
session's Lich `temp/debug-*.log` into the game window as `[lich-debug]` lines:

```
#config lichdebug true
```

`conndebug` and `lichdebug` are independent — enable both for a full Lich
connection diagnosis. See [Lich 5 Integration](Lich-5-Integration).

## Related

- [Quick Start](Quick-Start) — the condensed first-login walkthrough.
- [The Interface](The-Interface) — what you see once you're connected.
- [Application Folders](Application-Folders) — where profiles and encrypted passwords live.
