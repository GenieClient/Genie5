# DR `flags` verb — parser-relevant reference

The DragonRealms `flags` verb (`FLAG {flag_name} {on|off}` to change one) toggles
per-character server settings the game consults when emitting output. A subset of
them reshape the XML/text stream `DrXmlParser` reads, so if a player has one of
those in an unexpected state the parser can misbehave (missing room titles,
creatures that are not bold, no room number, and so on).

This file documents (1) the full flag set, (2) which flags actually affect the
parser, and (3) the states the parser is **verified against** — the baseline the
connect-time probe compares to.

> Verified against a live StormFront session on **2026-07-09** (character
> Renucci). The real verb reports **35 flags** — the Elanthipedia
> [Flags_command](https://elanthipedia.play.net/Flags_command) page was stale
> (listed 32; missing `StatusPrompt`/`HideLogin`, and its `Dialogs`/`Inventory`/
> `BriefExp` don't exist). Re-capture with `#audit xmlhunting` → `flags` if DR
> changes the set.

## Output format

Plain-text mono table on the **main** stream — there is **no** dedicated `<flag>`
XML element, so state must be read from the display text:

```
Usage
  FLAG {flag_name} {on|off}
Flag names may be abbreviated.
Example
  FLAG LOGON ON
  FLAG LOGON OFF
  Flag            Status  Behavior for this setting
  LogOn              ON   Show logon messages.
  RoomBrief          OFF  Display the full text of the room description.
  …
For other setting options, see AVOID, SET, and TOGGLE.
```

Note the **Status** column describes the *current effect*, so negative-sense
flags read "inverted": `RoomBrief OFF` = full descriptions, `AvoidX OFF` = allow,
`HideX OFF` = visible. For parsing we only take `name → ON/OFF` and interpret
meaning ourselves.

## Stream-affecting flags (the parser cares)

Six of these 7 change the room text the parser reads; `StatusPrompt` changes
the prompt text that scripts read from `$prompt`. The connect-time probe warns
when any differs from the **Verified** column.

| Flag | Verified | If flipped, the parser input changes… |
|---|---|---|
| `RoomNames`       | ON  | room-title component disappears |
| `Description`     | ON  | room-desc `<preset id='roomDesc'>` disappears |
| `RoomBrief`       | OFF | brief (truncated) room text instead of full |
| `MonsterBold`     | ON  | creatures wrapped in `<pushBold>` — see #160 / `BoldElementTests` |
| `StatusPrompt`    | ON  | status letters in the prompt text, which goes to `$prompt` as it comes: with it OFF `$prompt` is a bare `>` and a script that tests it for a status letter finds none. Nothing built in reads the text; the flag stays on this list until the fix for #564 is in |
| `HidePostStrings` | OFF | elaborate LOOK / room-window output |
| `ShowRoomID`      | ON  | room IDs shown on LOOK |

## Flags that change text Genie itself does not read (enumerated, not warned)

These four change what the player sees, and the probe named them until #562.
Nothing built in matches the text they change, so the parser works with either
state. A player's own triggers and scripts may match it; which state those
need is the player's to set. The state is the one recorded on 2026-07-09.

| Flag | State | What changes, and why it is not warned |
|---|---|---|
| `BattleBrief`     | ON  | wording of combat lines; nothing built in matches the text of an attack |
| `CombatBrief`     | ON  | the same, own lines against those of others |
| `ConciseThoughts` | OFF | thought/gweth message length; thoughts are shown as they come |
| `HidePreStrings`  | OFF | other players' titles in "Also here". The Players panel and `$roomplayers` take a name with or without its title |

## Cosmetic / social flags (enumerated, not warned)

No stream-shape impact — they add/remove message lines or gate social actions,
but don't change the structure the parser depends on:

`LogOn`, `LogOff`, `Disconnect`, `ShowDeaths`, `Inactivity`, `Portrait`,
`AvoidJoiners`, `AvoidHolders`, `AvoidDancers`, `AvoidWhispers`, `AvoidDraggers`,
`AvoidTeachers`, `AvoidSinging`, `NoHarnessShare`, `HarnessWarning`,
`HarnessVerbose`, `AutoSneak`, `HideLogin`, `DeathLocation`, `HideMyCusLogin`,
`HideOtCusLogin`, `HideTrivia`, `SkinKills`, `LootKills`.

## How Genie 5 uses this

- **Probe:** on connect (StormFront/Lich, not Wizard) `GenieCore` arms
  `DrXmlParser.BeginFlagsCaptureWindow()` then silently sends `flags`. The
  response is parsed into a `FlagsReportEvent` and **suppressed from display**,
  so the login stays quiet. Only recognised report lines (a known flag name +
  ON/OFF, or the fixed header/boilerplate/footer) are swallowed — interleaved
  game text is never eaten.
- **Warning:** `GenieCore.HandleFlagsReport` compares the report against
  `VerifiedFlagBaseline` (the **Verified** column above) and echoes a short
  notice in the mono font: one row for each flag of the first table that
  deviates (name, state, what that state does), then how to change a flag and
  how to hide the notice. Silent when all match.

  ```
  [genie] flags check: these flag settings may not be supported

    StatusPrompt     OFF   Scripts that read $prompt see no status letters.
    HidePostStrings   ON   Text after a name is shortened, e.g. "(dead)".
    ShowRoomID       OFF   Room titles in the game window omit the room number.

    To change a flag type: flag StatusPrompt <on|off>
    (To hide this notice type: #config flagscheck off)
  ```
- **Toggle:** `#config flagscheck off` disables the probe (default on). A
  user-typed `flags` is never armed, so it always displays normally.

Source: `DrXmlParser` (`KnownFlagNames`, `BeginFlagsCaptureWindow`,
`TryCaptureFlagsLine`), `GenieCore` (`VerifiedFlagBaseline`,
`HandleFlagsReport`, `FlagNoticeText`), tests in `tests/Genie.Core.Tests/FlagsProbeTests.cs`
and `FlagsCheckAtLoginTests.cs`.
