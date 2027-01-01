# Genie 5 — v5.2.0-beta.4

The fourth test build of 5.2.0, on the **beta** channel. 5.2.0 is still due on
Wednesday 13 January. It fixes a Lich connect that failed without a word, and
a Lich-style `#id` in a script condition being read as an error. Thanks
@Tirost for the reports and @mrhoribu for tracking down the Lich causes.

## 🐛 Fixes
- **A `#id` in a script condition is text, not an error.** A variable holding
  a Lich-style id such as `#149975753` made `if ($enemy != 0)` print
  `bad condition … unexpected '#'` and count as false. Genie 4 compares any
  word that isn't an operator as text, and Genie 5 now does the same
  ([#683](https://github.com/GenieClient/Genie5/issues/683)).
- **A Lich connect that fails says why.** Three changes:
  - Genie now waits up to 15 seconds for Lich to start, not 8. The wait ends
    as soon as Lich is ready, so a normal connect is no slower.
  - If Lich exits before it is ready, Genie stops waiting and says so.
  - Genie's own messages stay readable when the `scriptecho` colour in a
    `presets.cfg` matches the window background (black on a dark theme). That
    file is loaded at connect since 5.2, and the colour hid every `[connect]`
    and `[lich]` line, so a failed connect looked like nothing happened
  ([#682](https://github.com/GenieClient/Genie5/issues/682)).

# Genie 5 — v5.2.0-beta.3

The third test build of 5.2.0, on the **beta** channel, and a New Year's gift.
5.2.0 is still due on Wednesday 13 January. It adds the **Session Insights**
window and fixes more of what testers found: Genie 4 slash patterns and every
`math` operator in scripts, `#if` in triggers, macros you removed coming back,
the Experience window after a favor orb hug, and a mistyped character name
being retried eleven times. Thanks @MPLLC and @Tirost for the reports.

## ✨ New
- **Find on the Presets tab.** Configuration ▸ Presets has the same **Find…**
  box as the other tabs. Type part of a preset's id or of a colour name
  (`automapper`, `cyan`) to narrow the list. Colours you have picked but not
  applied stay as they are while the selected preset is still listed.
- **Session Insights.** A new **Insights** window (**Window ▸ Insights**,
  hidden until you open it) watches your session for things worth knowing: a
  command that keeps failing, a skill that stopped learning while others in its
  group still learn, mind lock, a script stuck looping on one label, heavy
  burden, and a script reloaded while it was running. Each finding shows the
  evidence behind it and suggests what you might do. New findings also appear
  in the main window as `[advisor]` lines; `#class advisor off` silences them,
  and a gag hides them like any other line. Insights only reads what the game
  shows you: it never sends a command, and nothing leaves your computer. It is
  off until you turn it on: tick **Enabled** in the Insights window, or type
  `#config insights on`.

## 🐛 Fixes
- **`#if` works in triggers, aliases and macros, as in Genie 4.**
  `#if {condition} {command} {else command}` showed `Unknown command: if`. It
  now runs the command when the condition is true and the else command, if
  there is one, when it is not: `#if {($standing = 0)} {stand}`. With it,
  `\$name` is an escaped variable in a command and in a script line: it is left
  alone for one pass and loses its backslash, so
  `put #trigger {…} {#if {(\\$stand != 1)} {…}}` tests `$stand` when the
  trigger fires, not when it is made
  ([#643](https://github.com/GenieClient/Genie5/issues/643)).
- **Genie 4 slash patterns work in scripts.** `matchre`, `waitforre` and
  `action … when` take a pattern written as `/…/` or `/…/i`, as in Genie 4:
  the slashes are dropped and `/i` means ignore case. Before, the slashes were
  kept, so `matchre done /alpha|beta/` never matched `alpha` and
  `waitforre /Obvious (paths|exits)/` waited forever
  ([#655](https://github.com/GenieClient/Genie5/issues/655)).
- **Script `math` and `counter` take every Genie 4 operator.** `sub`,
  `substract`, `mod`, `+`, `-`, `*`, `/`, `%` and `=` work alongside `add`,
  `subtract`, `multiply`, `divide`, `modulus` and `set`. An operator Genie does
  not know now shows a warning instead of silently leaving the value alone,
  which could make a counted loop run forever
  ([#657](https://github.com/GenieClient/Genie5/issues/657)).
- **Removing every macro sticks.** With all macros deleted, the default number
  pad macros came back the next time Genie started. An empty macro list now
  stays empty, and **Save** on an empty form says deletes are already saved
  instead of "Key is required"
  ([#651](https://github.com/GenieClient/Genie5/issues/651)).
- **A mistyped character name is tried once.** A name that is not on the
  account was retried eleven times, sending the account and password each
  time. Genie now stops after the first try and lists the characters the
  account has ([#663](https://github.com/GenieClient/Genie5/issues/663)).
- **The Experience window clears after a favor orb hug.** HUG on a favor orb
  gives up all the experience you are still learning, but the window kept each
  skill at its old learning state, mind lock for example, until that skill
  learned again. The skills now show clear as soon as the hug takes
  ([#679](https://github.com/GenieClient/Genie5/issues/679)).

# Genie 5 — v5.2.0-beta.2

The second test build of 5.2.0, on the **beta** channel like beta.1. 5.2.0 is
still due on Wednesday 13 January. It fixes what testers found in beta.1:
scripts that match quoted room text or recite with `\;`, bold text from the
game, installing a plugin from Help ▸ Updates, and a batch of connection and
memory fixes. Thanks @SaragosDR, @MPLLC and @digitalnyc1 for the reports.

## 🐛 Fixes
- **Bold text from the game shows in bold.** Bold that the game ends at the
  start of the next line, as the login banner does, was shown plain. It now
  shows in bold, and a bold run that covers several lines stays bold until it
  ends ([#678](https://github.com/GenieClient/Genie5/issues/678)).
- **A variable with quotes in it no longer breaks a script condition.**
  `if matchre("$roomdesc", "Ylono")` failed with `bad condition … missing ')'`
  in a room whose description quotes something (a banner reading "Best Repairs
  in Elanthia!"), and was treated as false. The quotes in a variable's value
  are now part of the text being matched or compared, in `if`, `elseif`,
  `while`, `waiteval` and `action … when eval`
  ([#645](https://github.com/GenieClient/Genie5/issues/645)).
- **`\;` sends a semicolon, as in Genie 4.** The cleric RECITE block,
  `put recite Phelim, give me strength…\;Chadatru, guide my sword…`, was sent as
  separate commands, each ending in a backslash ("Please rephrase that
  command."). A script's `put` now keeps `\;` inside one command, and the game
  gets the line with plain semicolons. Typed at the command line, the
  backslashes no longer reach the game either
  ([#648](https://github.com/GenieClient/Genie5/issues/648)).
- **Installing a plugin from Help ▸ Updates finishes properly.** The first
  Update of a newly added plugin source stayed on "`<name>.dll — writing`" and
  never showed its result, and the plugin it installed sat inactive until
  `#plugin load` or a restart. The row now ends on the result, and a first
  install loads the plugin right away
  ([#650](https://github.com/GenieClient/Genie5/issues/650)).
- **Applying highlights no longer freezes a long scrollback.** The Game window
  repaints its lines a slice at a time, newest first, so the text on screen is
  right at once and the window stays usable. Also in this pass: starting an
  Analyst Capture into a folder that cannot be written shows
  `[analyst] cannot write to …` instead of closing the client, a closed or
  replaced text window is freed instead of staying in memory, and a long-running
  `.js` script no longer leaks its compiled patterns and wait handles
  ([#588](https://github.com/GenieClient/Genie5/issues/588)).
- **A command that could not be sent now says so.** A typed command or a
  script's `put` that failed on a dying link vanished without a word. It now
  shows `[genie] send failed: …`. Also in this pass: a script sending during a
  disconnect no longer faults, a login reply cut short over the secure port is
  tried again instead of being read as a refusal, and stopping a Lich that
  Genie started never touches another program that has since taken its process
  id ([#585](https://github.com/GenieClient/Genie5/issues/585)).

# Genie 5 — v5.2.0-beta.1

The first test build of 5.2.0. It is a pre-release: installs on the **beta** channel
are offered it (**Help ▸ Check for Updates**, **Channel** set to **beta**); installs
on the stable channel are not. 5.2.0 is due on Wednesday 13 January.

What is in it: the mapper gives scripts Genie 4's room variables (`$northid` …
`$downid`, `$roomcolor`, `$destination`, `$mapperpath`), echoes "Mapped exits:",
and says why a map file didn't load. A default layout can be saved for one character
or for all of them, and for a size of Genie's window; side tabs come back with a
layout; windowed mode snaps windows together; and Configuration ▸ Layout ▸ Windows
adds and removes windows of your own. Scripts written for Genie 4 get `} else {`,
`else if`, `#math`, hyphenated names read as text and `$lastcommand` for what they
send, and a line that isn't a script command now says so. The light themes are
readable, highlights have a Sound field and match with timestamps on, and the Vitals
bars no longer cover their labels. Thanks @syntaki, @mrhoribu, @dylb0t, @digitalnyc1,
@rjgnyc, @Azothy, @frsaghna, @hat071af and @vidde7 for the reports and the fixes.

Some things behave differently. A script can no longer write outside the Logs folder
with `#log >`, or add, update or reload a plugin, and `logdir` and `weblinksafety`
are set only from a line you type. The Disconnected popup is off by default.
`$monsterlist` and the Mobs panel leave scenery out of creature names.

## ✨ New
- **A layout for each size of Genie's window** — **Layout ▸ Save Sized Default
  Layout** saves what is on screen as the default for the window's current size,
  For <Character> or For All Characters, under the default's name and the size
  (`Default 1920x1017`). The plain default is left as it is. When the window is
  that size, the sized layout loads by itself at startup, on connect, and when you
  maximise the window, and `#layout load <name>` loads the sized version of
  `<name>` when there is one, as in Genie 4. Save Default Layout with a sized
  layout on screen saves the plain default. Typed: `#layout savesized`,
  `#layout savesized profile` or `#layout savesized global`
  ([#493](https://github.com/GenieClient/Genie5/issues/493)).
- **Save Default Layout chooses who it's for** — **Layout ▸ Save Default Layout**
  now opens **For <Character>** (the connected profile's startup layout, as
  before) and **For All Characters** (the global default every character without
  its own starts with, Genie 4's one default layout), so the shared default no
  longer takes Save Layout As and Manage Layouts. Typed:
  `#layout savedefault global` or `#layout savedefault profile`; `savedefault` on
  its own does what it did ([#506](https://github.com/GenieClient/Genie5/issues/506)).

- **Mapper script variables, as in Genie 4** — beside `$roomid`, the mapper now
  sets `$northid` … `$downid` (the map id each compass exit leads to, `-1` for
  none), `$roomcolor`, and `$destination` when a `#goto` or a map click starts a
  walk; a `#goto` that finds its room answers `DESTINATION FOUND`. `#mapper path
  <room id>` puts the moves to that room in `$mapperpath`, joined with `|`
  ([#498](https://github.com/GenieClient/Genie5/issues/498)).
- **"Mapped exits:" on entering a known room** — the game window lists the room's
  `go` and `climb` exits that lead to a room on the map, as Genie 4 did, and
  `$roomportals` holds the same moves. The line uses the new `automapper.exits`
  preset, and a gag can hide it
  ([#497](https://github.com/GenieClient/Genie5/issues/497)).
- **The mapper says why a map or a room didn't load or match** — a map file that
  can't be read is no longer dropped silently: `[mapper] Skipped <file>: <reason>`
  names it (for broken XML, the line and position). When no map places the room
  but the map has one with the same title, the closest are named with their
  exits. With Record on, a room whose description isn't on the map echoes Genie 4's
  `Room description mismatch #id`
  ([#391](https://github.com/GenieClient/Genie5/issues/391)).
- **A Sound field on the Highlights page** — with a **Browse…** button that opens
  your Sounds folder, and a Sound column, so a highlight's sound can be added,
  changed or cleared there, as in Genie 4
  ([#494](https://github.com/GenieClient/Genie5/issues/494)).

## 🔄 Changes
- **The Disconnected popup is off by default**, as Genie 4 had none; the
  timestamped disconnected line already says the session ended. A setup saved
  with it on keeps it. `#config disconnectpopup on|off` sets it
  ([#555](https://github.com/GenieClient/Genie5/issues/555)).
- **`$monsterlist` and the Mobs panel leave scenery out of creature names.**
  For “You also see a town guard and a city meeting hall.” the name is now
  `a town guard`, so scripts can compare it directly. `$roomobjs` still has
  the full line. If a creature you ignored reappears because its old name
  included scenery, right-click the corrected name in Mobs and choose
  **Ignore** again ([#566](https://github.com/GenieClient/Genie5/issues/566)).

## 🐛 Fixes
- **`$prompt` has the status letters with the game's StatusPrompt flag off.**
  The game then sends a bare `>`, and `$prompt` stayed `>` while the window
  showed `K>`. It now gets the letters from your status and roundtime, as
  Genie 4 did with `promptforce` on, so `contains("$prompt", "K")` works either
  way. The flags check at login no longer names StatusPrompt
  ([#564](https://github.com/GenieClient/Genie5/issues/564)).
- **Highlights match with timestamps on.** A highlight anchored to the start of
  the line (`^You …`, or Begins With) never fired once timestamps were turned on,
  because it was matched against the stamped line; name highlights had the same
  problem, in the game window and in stream windows. Highlights now match the
  text after the timestamp, as triggers, substitutes and gags already did. Thanks
  @frsaghna for the fix and @hat071af for the original report
  ([#593](https://github.com/GenieClient/Genie5/issues/593)).
- **A possible crash when your status changed while something read it** (a
  script, the auto-walk, the prompt): the set of active statuses is now safe to
  read and change at the same time. Thanks @vidde7
  ([#586](https://github.com/GenieClient/Genie5/issues/586)).
- **Less work per line of game text.** The parser no longer copies the text it
  has collected again for every tag inside a line, and the creature ignore list
  is no longer recompiled on every room update, which matters most in busy rooms
  and long lines. Thanks @vidde7
  ([#587](https://github.com/GenieClient/Genie5/issues/587)).
- **`#tts use` names every voice a short name could mean.** On a computer with
  both Microsoft Zira and Microsoft Zira Desktop, `#tts use zira` said the
  voice "isn't installed". It now lists the matching voices and asks for the
  full name; `#tts use Microsoft Zira` picks that one even beside the Desktop
  voice.
- **The Healing window and the Injuries window update when a transfer finishes.**
  An empath's take ends with "You sense that X's internal right arm wounds are
  fully healed." and nothing more, so the patient's chart kept the old wounds
  until the next touch and your own kept your old state until the next `health`.
  Each healed line now clears that wound from the patient's chart and adds it to
  yours at the level the patient had, marked as an estimate until a `health` or
  `perceive` measures it.
- **Item weights in the Inventory View read "2.5" on any PC.** On a Windows set
  to a language that writes decimals with a comma, such as Swedish or German,
  weights showed as "2,5" stones. Thanks @vidde7.
- **Update checks stay well inside GitHub's hourly limit.** GitHub allows 60
  anonymous requests an hour for everything on your connection, and Genie used
  about three each launch and three more each time the Updates dialog closed.
  Genie now remembers each answer and asks only whether it changed, which GitHub
  doesn't count; if the limit is reached anyway, every Genie window waits until
  GitHub's reset time instead of failing over and over; and closing the Updates
  dialog no longer checks again.
- **Name highlights and preset colours saved with `#names save` or `#preset save`,
  or brought over by the Genie 4 import, load at connect.** They were written to
  `names.cfg` and `presets.cfg`, which connect never read, so they were gone after
  a restart ([#534](https://github.com/GenieClient/Genie5/issues/534)).
- **Windowed mode: windows snap to the edges and to each other.** Move or
  resize a window to within 15 pixels of the workspace edge, or of the
  facing edge of the window beside it, and it lands exactly against it, as
  in Genie 4, so tiling Game, Room and Thoughts edge to edge takes a few
  quick drags instead of pixel-careful ones. A resize moves only the edge
  being dragged, and loading a layout never snaps
  ([#492](https://github.com/GenieClient/Genie5/issues/492)).
- **Add and remove your own windows from Configuration ▸ Layout ▸ Windows.**
  The page has **Add** and **Remove** buttons, as Genie 4's did. Add opens a
  blank form: name the window (ExpMods, say), set its font, colours,
  timestamp and redirect, and Apply creates it, just as `#window add` does,
  so a script's `#echo >ExpMods` lands in it. Remove takes away a window of
  your own (one added there, with `#window add`, or by a script); Genie's own
  windows and plugin windows can only be closed. Save the layout to keep the
  change. Also fixed: loading a layout saved in windowed mode now brings back
  your own windows too. Before, they stayed missing until a script next
  wrote to them
  ([#500](https://github.com/GenieClient/Genie5/issues/500)).
- **Plugins hear when a variable changes.** `OnVariableChanged` now fires
  when `#var`, `#tvar`, `#math`, `#unvar` or `#untvar` changes a variable,
  typed or from a script, as Genie 4 told plugins about `#var`, `#tvar` and
  `#math`. Before, it only fired for `$connected`. It fires only on a real
  change, with an empty value when the variable was removed
  ([#581](https://github.com/GenieClient/Genie5/issues/581)).
- **A script line Genie doesn't recognise now says so.** A line whose first
  word isn't a script command still goes to the game, so a script that relies
  on it keeps working, but the first time each such line runs Genie names it
  and suggests `put`. Genie 4 refused to load such a script, so the line is
  usually a typo (`mif`) or a construct Genie doesn't know, which used to go
  to the game without a word. `#config ignorescriptwarnings on` silences it.
  `debuglevel N`, Genie 4's other name for `debug N`, now works instead of
  being sent to the game.
- **Room descriptions, speech and links are readable on the light themes.**
  On **Light** and **Solarized Light**, room descriptions, room names,
  speech, whispers, thoughts, creatures, familiar text and links kept colours
  picked for a dark background (Silver, Lime, Cyan) and were hard to read.
  Both themes now have darker colours for those nine presets. They apply only
  while a preset is still at its stock colour, so a colour you chose is kept,
  and a profile already on a light theme gets them at its next start
  ([#554](https://github.com/GenieClient/Genie5/issues/554)).
- **A script can no longer write outside the Logs folder or install a plugin.**
  `#log >file` now writes only inside your Logs folder: a full path elsewhere,
  a drive or `..` is refused with a line that says so, from a script or typed.
  Genie 4 wrote such a path as given, which let a script add a line to any
  file, `settings.cfg` included. The `#plugin` forms that change what runs
  inside Genie (`add`, `update`, `load`, `reload`, `enable`, `disable`,
  `unload`) now work only when you type them, and `logdir` and `weblinksafety`
  join the settings only you can change
  ([#553](https://github.com/GenieClient/Genie5/issues/553),
  [#558](https://github.com/GenieClient/Genie5/issues/558)).
- **The Vitals window's bars no longer cover their labels.**
  Narrowing the Vitals window made the Health, Mana, Spirit, Stamina and
  Conc bars slide left over their names. The names now always show in full,
  with the bars starting just to their right and getting shorter as the
  window narrows. Thanks @Azothy
  ([#462](https://github.com/GenieClient/Genie5/issues/462)).
- **A profile another Genie window deleted stays deleted.**
  Three cases were left after #443, each needing two Genie windows. Save
  Default Layout and `#layout default` reported success for a profile
  another window had deleted; they now say the profile was deleted and save
  nothing. **Manage Layouts…** left open while another window deleted the
  profile wrote it back on **Set as Default**, **Delete** or **Rename**;
  it now reads the list again first. Ticking **Auto-connect** on a profile
  another window had deleted turned it off on the profile that had it, so
  none auto-connected; that one now keeps it. A damaged deletion list is now
  set aside as `.corrupt`, and the deletions still readable in it are kept,
  where before they were all forgotten.
  ([#533](https://github.com/GenieClient/Genie5/issues/533))
- **A plugin's previous DLL is kept when an update cannot put it back.**
  When an update's new DLL did not load and another program was holding a
  file at that moment, the previous DLL was left under a temporary name that
  the next Reload Plugins, or another Genie window starting, deleted. Genie
  now copies it back when it cannot rename it. If that fails too, it keeps a
  copy named `<plugin>.dll.previous` and says so; rename it to restore the
  plugin.
  ([#559](https://github.com/GenieClient/Genie5/issues/559))
- **A hyphen next to a digit in a name is text in a script condition.**
  `if (%bag != 0)` failed with a warning when `%bag` held `tier-2 pouch`, and
  `3-stone ring` and `3-carat ring` compared as equal, because the hyphen was
  read as subtraction. A word, a hyphen and a number followed by another word
  (`tier-2 pouch`), digits that run into letters (`tier-2nd`), and a number
  joined to a word (`3-stone ring`) are now read as text, as in Genie 4.
  Subtraction is unchanged for `10-3`, `%count-1` and `abc-5`; a name that
  ends in a number on its own, such as `mark-3`, still needs quotes.
  ([#560](https://github.com/GenieClient/Genie5/issues/560))
- **`#math` works.**
  `#math <variable> <operation> <number>` showed "Unknown command: math", so
  `put #math kills add 1` left the variable unchanged. It now adds,
  subtracts, sets, multiplies, divides and takes the modulus, with Genie 4's
  spellings (`add`/`+`, `sub`/`-`, `set`/`=`, `*`, `/`, `mod`/`%`). As in
  Genie 4, a missing variable counts as 0 and a negative number counts as 0.
  Dividing by 0 now shows an error and leaves the variable alone, where
  Genie 4 stored Infinity.
  ([#580](https://github.com/GenieClient/Genie5/issues/580))
- **`} else {` and `else if` work in scripts.**
  A `}` with more on its line, such as `} else {`, was sent to the game as a
  command, and the braces after it were paired wrongly. `else if` chains could
  run the final `else` after an earlier branch had matched. Both now work as
  in Genie 4. So does the line after a bare `else` or a `then` with nothing
  after it: that line is the body even when it isn't indented. Before, it ran
  every time; some community scripts depend on this, such as `mm_train`
  (`if %no.tele = 1 then` followed by `return`).
  ([#579](https://github.com/GenieClient/Genie5/issues/579))
- **`$lastcommand` includes commands a script sends.**
  A script `put` left `$lastcommand` at the last command you typed, so a
  trigger like `#send 5 $lastcommand` after getting webbed repeated the wrong
  command. It now holds the last command sent to the game by anything, as in
  Genie 4. ([#577](https://github.com/GenieClient/Genie5/issues/577))
- **Side tabs come back with a saved layout.**
  A window pinned to the edge of the main window, so it slides out when you
  click its tab, was missing after a restart even though the layout was saved.
  The layout now keeps it on the same edge, with the same slide-out size.
  Layouts saved before this fix have no side tabs to restore; pin the window
  again and save.
  The **Window** menu now shows a side tab as open. Choosing it there closes it
  instead of docking a second copy of the same window.
  ([#578](https://github.com/GenieClient/Genie5/issues/578))

# Genie 5 — v5.1.0

**"Familiar Ground"** — the second feature release of Genie 5, and most of it makes
Genie 5 do what Genie 4 did. Installs on the stable and beta channels are both offered
it: open **Help ▸ Check for Updates** and update.

What is in it: Genie can log in itself and play through Lich, as Genie 4's `#lc` did.
Plugins load when Genie starts. Layouts can be saved as the default in one click,
loaded from any folder, and Genie starts in yours. Scripts written for Genie 4 keep
running across a logout, read `%direction(1)`, hold one action per trigger, and read
hyphenated names and words with a period in them as text. The mapper stops guessing
between rooms that look the same and finds your map again on `#mapper reset`. Rules
you switched off stay off after `#save all`, Configuration edits other profiles
safely, and two Genie windows no longer undo each other's saved logins. Dragging over
game text copies it. Most of it is contributor work — thanks @syntaki, @mrhoribu,
@dylb0t and @Tirost.

It was tested as six pre-releases, `5.1.0-beta.1` to `beta.6`; their notes below give
the full detail of each change.

**Before you update,** a few things behave differently, most of them to match Genie 4.
Each is marked **Behaviour change** below, and the Lich mode names changed; see Notes.
**Close every Genie window when you update** (see Notes).

## ✨ New
- **Log in through Lich, as Genie 4's `#lc` did** — a new connection mode, **Lich
  proxy (Genie 4 style)**: Genie logs in with your account and sends the game key to
  Lich, so Lich needs no saved login. `#lc <profile>` and
  `#lc <account> <password> <character> <game>` connect this way;
  `#config lichautolaunch on` starts Lich for you, and `#config lichserver` /
  `#config lichport` say where it listens. A `lichserver` on another machine is
  confirmed before your login goes there. A step-by-step guide is on the
  [Lich 5 Integration](https://github.com/GenieClient/Genie5/wiki/Lich-5-Integration)
  wiki page. Thanks @mrhoribu ([#447](https://github.com/GenieClient/Genie5/issues/447),
  [#539](https://github.com/GenieClient/Genie5/issues/539),
  [#451](https://github.com/GenieClient/Genie5/issues/451)).
- **Plugins load when Genie starts, as in Genie 4** — no connect or typed command
  needed first, so a plugin's own window or timer works from the start. A profile with
  a **Data folder** of its own still loads them at connect, and one line says why.
  Thanks @syntaki ([#487](https://github.com/GenieClient/Genie5/issues/487)).
- **Layouts** —
  - **Layout ▸ Save Default Layout** (or `#layout savedefault`) saves what is on screen
    as the layout the profile starts with, in one click, as in Genie 4. Thanks @syntaki
    ([#479](https://github.com/GenieClient/Genie5/issues/479)).
  - **Load Layout ▸ Browse for Layout…** loads a layout file from any folder, a Genie 4
    `.layout` included ([#481](https://github.com/GenieClient/Genie5/issues/481)).
  - **Genie starts in your global default layout**, windowed if it was saved windowed,
    before any connection ([#505](https://github.com/GenieClient/Genie5/issues/505)).
  - **`#layout load` takes the names a Genie 4 script uses** — `default.layout`,
    `Hunting.layout`, and an imported layout by its Genie 4 name
    ([#507](https://github.com/GenieClient/Genie5/issues/507)).
  - **Save Layout As** opens with the loaded layout's name and asks before replacing
    one. Thanks @syntaki ([#477](https://github.com/GenieClient/Genie5/issues/477)).
- ⚠ **Behaviour change: dragging over text in the game window copies it, as in
  Genie 4** — with a brief `copied N chars to clipboard` notice. A drag now replaces
  what was on the clipboard; `#config copyonselect off` turns it off. Thanks @syntaki
  ([#485](https://github.com/GenieClient/Genie5/issues/485)).
- ⚠ **Behaviour change: a vitals preset's background colours the bar's label** — the
  foreground is still the fill. Each track has a preset of its own (`health.track`,
  `mana.track`, `stamina.track`, `spirit.track`, `concentration.track`); backgrounds
  you had saved move there once, so no bar changes colour
  ([#461](https://github.com/GenieClient/Genie5/issues/461)).
- **The Room window uses its own font, size and colours**, and the `roomdesc` preset,
  as in Genie 4. Thanks @dylb0t ([#424](https://github.com/GenieClient/Genie5/issues/424)).
- **The title names the character when the window is not connected** — after a drop,
  "Disconnected" says whose window it is; a floating window is titled after what it
  holds. Thanks @syntaki ([#483](https://github.com/GenieClient/Genie5/issues/483)).
- **The flags check at login is a short table** — a row for each flag that differs,
  with what that setting does and how to change it, and it now runs on a direct login
  too. It checks only the flags Genie itself reads; `#config flagscheck off` hides it.
  Thanks @syntaki ([#562](https://github.com/GenieClient/Genie5/issues/562),
  [#526](https://github.com/GenieClient/Genie5/issues/526)).

## 🐛 Fixes
- **Scripts written for Genie 4** —
  - *A script goes on after the connection ends*, and is given Genie 4's
    `[HH:mm] Connection closed.` line to match on, so scripts that log out and back in
    work. Thanks @syntaki ([#453](https://github.com/GenieClient/Genie5/issues/453),
    [#454](https://github.com/GenieClient/Genie5/issues/454)).
  - ⚠ **Behaviour change:** *a script holds one action per trigger* — setting up the
    same `action … when …` again replaces it instead of adding a copy that also runs.
    Two different commands on one trigger: only the last runs, as in Genie 4. Thanks
    @syntaki ([#473](https://github.com/GenieClient/Genie5/issues/473)).
  - *A variable with brackets in its name is read back* — `%direction(1)` and
    `%sq[1]`. Thanks @syntaki ([#503](https://github.com/GenieClient/Genie5/issues/503)).
  - *A hyphenated name in a condition is text, not a subtraction* — with `%bag` holding
    `multi-strapped carryall`, `if (%bag != 0)` is true. `%count-1` and `a - b` still
    subtract, and a hyphen next to a digit (`tier-2 pouch`) still needs quotes
    ([#560](https://github.com/GenieClient/Genie5/issues/560)). Thanks @syntaki ([#556](https://github.com/GenieClient/Genie5/issues/556)).
  - *A word with a period in it is text in a condition* — `.cax` no longer prints
    `bad condition`; `1.5` is still a number. Thanks @Tirost
    ([#561](https://github.com/GenieClient/Genie5/issues/561)).
  - *`$SpellTimer.<Spell>.active` and `.duration` read 0 for a spell seen on that
    character* but not up now, so "is it down? then cast it" works; a spell the
    character has never shown stays undefined
    ([#448](https://github.com/GenieClient/Genie5/issues/448),
    [#531](https://github.com/GenieClient/Genie5/issues/531)).
  - *The game window shows a script's commands and the game's replies in the order they
    happened.* Thanks @syntaki ([#452](https://github.com/GenieClient/Genie5/issues/452)).
- **Rules and Configuration** —
  - *A rule you switched off stays off after `#save all`* — the switch, case
    sensitivity and a highlight's windows are kept for triggers, highlights,
    substitutes, gags, shunts and aliases. Folders already affected are put right at
    the next start. Thanks @syntaki ([#460](https://github.com/GenieClient/Genie5/issues/460)).
  - ⚠ **Behaviour change:** *a typed line fires your triggers once*, on the text sent to
    the game; a typed `#` command no longer sets one off. Thanks @syntaki.
  - *Configuration for a profile that is not connected* edits that profile: the Layout
    tab no longer changes the open windows, and Names and Presets open with what is
    saved for it. If a rule file can't be read, the tab says so instead of showing an
    empty list a save would write over. Thanks @syntaki
    ([#528](https://github.com/GenieClient/Genie5/issues/528),
    [#517](https://github.com/GenieClient/Genie5/issues/517),
    [#575](https://github.com/GenieClient/Genie5/issues/575)).
  - *A second character in the same window starts with its own names and preset
    colours* ([#519](https://github.com/GenieClient/Genie5/issues/519)).
  - *A rule no longer misses its first match on a busy machine.*
- **Mapper** —
  - *Rooms that look the same* — every stored description is compared (day, night,
    seasons), and when several rooms fit equally the mapper says the position is
    ambiguous instead of picking one ([#407](https://github.com/GenieClient/Genie5/issues/407)).
  - *`#mapper reset` finds your map when another one is showing*, as in Genie 4.
    Thanks @Azothy for the report ([#459](https://github.com/GenieClient/Genie5/issues/459)).
  - ⚠ **Behaviour change:** *loading a map turns Record off*, as in Genie 4, and Genie
    says so. Thanks @dylb0t ([#401](https://github.com/GenieClient/Genie5/issues/401)).
  - *A `#goto` to another map arrives in the right room* — it no longer stops in the
    first room that has the destination's number in its own map
    ([#516](https://github.com/GenieClient/Genie5/issues/516)).
  - *Update and Repair Maps say what they did* in the game window. Thanks @dylb0t
    ([#423](https://github.com/GenieClient/Genie5/issues/423)).
- **Layouts** — a rename onto another layout's name is refused, and the layout on
  screen follows a rename, so **Save Default Layout** saves to the new name. Save
  Default Layout leaves a layout of the same name in the other set alone. Loading a
  layout no longer grows memory (about 45 MB a time). Thanks @syntaki
  ([#521](https://github.com/GenieClient/Genie5/issues/521),
  [#571](https://github.com/GenieClient/Genie5/issues/571),
  [#527](https://github.com/GenieClient/Genie5/issues/527),
  [#469](https://github.com/GenieClient/Genie5/issues/469)).
- **Connecting** —
  - *Switching character no longer looks like a disconnect* — no `disconnected` line
    or popup while the new login goes ahead. Thanks @dylb0t
    ([#490](https://github.com/GenieClient/Genie5/issues/490)).
  - *A disconnect no longer fails when the game closes the connection at the same
    moment.* Thanks @mrhoribu ([#540](https://github.com/GenieClient/Genie5/pull/540)).
  - *The first command of a connection has no stray bytes in front*, which reached Lich
    ([#514](https://github.com/GenieClient/Genie5/issues/514)).
  - *A startup shortcut that can't connect says why in the game window*, not only in
    the title bar.
- **Two Genie windows no longer undo each other's saved profiles** — a save adds only
  what that window changed, and a profile made or deleted in one window shows in the
  others ([#443](https://github.com/GenieClient/Genie5/issues/443)).
- **Plugins** — **Update** works on a loaded plugin on Windows and reloads it, putting
  the previous DLL back if the new one does not load; the update check compares each
  plugin with its own installed version. Thanks @syntaki
  ([#523](https://github.com/GenieClient/Genie5/issues/523)).
- **Updates** — a check that fails, most often GitHub's limit of 60 anonymous requests
  an hour, now says it failed instead of "up to date".
- **Also** —
  - Short commands (under 3 characters) stay out of the Up-arrow history, as in
    Genie 4; `#config historyminlength 1` keeps them all
    ([#509](https://github.com/GenieClient/Genie5/issues/509)).
  - Living creatures with "dead" in their names count again in the Mobs panel and
    `$monstercount`. Thanks @syntaki ([#568](https://github.com/GenieClient/Genie5/issues/568)).
  - An Empath's own wound and scar on the same part both show
    ([#458](https://github.com/GenieClient/Genie5/issues/458)).
  - The rested-EXP gauge reads a time under an hour
    ([#496](https://github.com/GenieClient/Genie5/issues/496)).
  - A flashing unread tab no longer keeps the window redrawing. Thanks @syntaki
    ([#471](https://github.com/GenieClient/Genie5/issues/471)).
  - `#config lichargs` takes Lich's `-dir` path flags
    ([#456](https://github.com/GenieClient/Genie5/issues/456)).
  - Docked windows no longer log binding errors at startup
    ([#394](https://github.com/GenieClient/Genie5/issues/394)).

## 💡 Notes
- **The Lich modes use Lich's own names** — the Connect dialog's **Lich proxy (local)**
  is now **Headless Lich (detachable client)**: attaching to a Lich that logged in on
  its own. Saved profiles keep their mode. ⚠ **Startup shortcuts:** `--mode=proxy` now
  means the new **Lich proxy (Genie 4 style)**, as Lich uses the word. A shortcut that
  used it for the headless attach, with a `--port` such as `8000`, now stops with a
  message instead of sending your login there: change it to `--mode=headless`.
- ⚠ **Behaviour change: scripts can't change the settings that start a program** —
  `lichruby`, `lichpath`, `lichargs`, `lichautolaunch`, `lichserver`, `lichport`,
  `editor`, `plugindir` and `configdir` are set only from a line you type. From a
  script, trigger, alias, macro, link or button the change is refused with a line
  saying why, and the script carries on. A Genie 4 script that swaps `lichargs` per
  character gets the refusal; set it once by typing it, with `{character}` in it so one
  value serves every character. Thanks @mrhoribu
  ([#538](https://github.com/GenieClient/Genie5/issues/538)).
- **Close every Genie window when you update** — a window still running 5.0 saves your
  profile list the old way and can undo changes made in the others until it is closed
  ([#443](https://github.com/GenieClient/Genie5/issues/443)).
- **The Spell Timer starts its list fresh** — the spells seen on each character are now
  kept in `spelltimer-seen-<character>.cfg` in the profile folder. The list starts empty
  with this version, so each spell has to show in Active Spells once before
  `$SpellTimer.<Spell>.active` reads `0` at login
  ([#531](https://github.com/GenieClient/Genie5/issues/531)).

# Genie 5 — v5.1.0-beta.6

The sixth test build of 5.1.0. It is v5.1.0-beta.5 plus what testing found this
weekend: Configuration no longer saves over a rule file it could not read, Save
Default Layout follows a rename, living creatures with "dead" in their names count
again, and the flags check at login is a short table. Installs on the **beta**
channel are offered it (**Help ▸ Check for Updates**, **Channel** set to **beta**);
installs on the stable channel are not. 5.1.0 is still due on Saturday 19 December.

Everything in v5.1.0-beta.5 and the builds before it is in this build as well; see
those builds' notes for it.

## ✨ New
- **The flags check at login is a short table now** — it was one long line that named
  each flag with its state and the recorded one. Now each flag that differs has a row
  of its own, with its state and what that state does, followed by how to change a flag
  and how to hide the notice. It is printed in the mono font, so the columns line up
  ([#562](https://github.com/GenieClient/Genie5/issues/562)):

  ```
  [genie] flags check: these flag settings may not be supported

    StatusPrompt     OFF   Scripts that read $prompt see no status letters.
    HidePostStrings   ON   Text after a name is shortened, e.g. "(dead)".
    ShowRoomID       OFF   Room titles in the game window omit the room number.

    To change a flag type: flag StatusPrompt <on|off>
    (To hide this notice type: #config flagscheck off)
  ```

## 🐛 Fixes
- **Configuration drafts check that the JSON list loaded before editing.**
  If a file such as `triggers.json` is locked or damaged when the draft opens,
  the tab shows a message. Reopen Configuration after fixing the file.
  This covers triggers, string highlights, substitutes, gags, shunts, aliases,
  macros, classes and variables. Thanks @syntaki
  ([#575](https://github.com/GenieClient/Genie5/issues/575)).
- **The layout on screen follows a rename in Manage Layouts** — rename the
  profile's default from `Hunting` to `Camp` in the same window and **Save
  Default Layout** now saves to `Camp` instead of creating `Default`. **Save
  Layout As** offers the new name, even for a change of capitalization.
  If a profile layout has a shipped name such as `Shadowveil`, saving it
  as the default updates the profile's own copy and leaves any previous
  default alone ([#571](https://github.com/GenieClient/Genie5/issues/571)).
- **Living creatures with “dead” in their names count again** — an Elpalzi
  deadeye or an undead gerbil now shows up in the Mobs panel, `$monstercount`
  and `$monsterlist`. The default ignore list still leaves out creatures marked
  `(dead)` or described as appearing dead. This also works with saved lists and
  scripts that start with the old two entries
  ([#568](https://github.com/GenieClient/Genie5/issues/568)).

# Genie 5 — v5.1.0-beta.5

The fifth test build of 5.1.0, for the Lich follow-ups. It is v5.1.0-beta.4 plus the
Lich changes below: the Lich modes use Lich's own names, a Lich on another machine is
confirmed before Genie sends it your login, and a step-by-step Lich guide is on the
wiki. Installs on the **beta** channel are offered it (**Help ▸ Check for Updates**,
**Channel** set to **beta**); installs on the stable channel are not. 5.1.0 is still
due on Saturday 19 December.

Everything in v5.1.0-beta.4, v5.1.0-beta.3, v5.1.0-beta.2 and v5.1.0-beta.1 is in this
build as well; see those builds' notes for it.

## ✨ New
- **The Lich modes use Lich's own names** — the Connect dialog's **Lich proxy (local)**
  is now **Headless Lich (detachable client)**, which is what Lich calls
  `--login … --headless PORT`. **Direct login through Lich** is now **Lich proxy
  (Genie 4 style)**: Genie 4's `#lc`, where Lich proxies the game for a login Genie
  makes. Saved profiles keep their mode.
  ⚠️ **Startup shortcuts:** `--mode=proxy` (and `lichproxy`) now means the Lich proxy,
  as Lich uses the word; `--mode=genie4` and the older `relay` still do too. They used
  to mean the headless attach, so a shortcut that gives them a `--port` other than the
  instance's game port (such as `8000`) now stops with a message instead of sending your
  login there: change it to `--mode=headless` (or `detachable`, or the older `lich`).
- **A Lich on another machine is confirmed before Genie sends it your login** — with
  `#config lichserver` set to another machine, the first Lich proxy connect to it asks,
  since the login and the session go there unencrypted. No is the default. A Yes is
  remembered for that machine's name; a No, or nobody there to answer (a script running
  `#lc`), doesn't connect, and an open session stays open. Also: `--host=127.0.0.1` on
  the command line now wins over `#config lichserver`; a Genie 4 `settings.cfg` says why
  it skipped a remote `lichserver`; and the endpoint is read once per connect
  ([#539](https://github.com/GenieClient/Genie5/issues/539)).
- **A startup shortcut that can't connect says why in the game window** — a `--profile`
  that doesn't exist, a Lich proxy profile with no saved password, or an old
  `--mode=proxy` shortcut showed its reason only in the title bar. It now shows in the
  game window too.

# Genie 5 — v5.1.0-beta.4

The fourth and last test build of 5.1.0. It is v5.1.0-beta.3 plus one change and two
fixes: scripts can no longer change the settings that start a program, a word with a
period in it is text in a script condition, and the flags check at login names only
the flags Genie reads. Installs on the **beta** channel are offered it (**Help ▸ Check
for Updates**, **Channel** set to **beta**); installs on the stable channel are not.
5.1.0 is due on Saturday 19 December.

Everything in v5.1.0-beta.3, v5.1.0-beta.2 and v5.1.0-beta.1 is in this build as well;
see those builds' notes for it.

## ✨ New
- **Scripts can't change the settings that start a program** — `lichruby` /
  `rubypath`, `lichpath`, `lichargs`, `lichautolaunch`, `lichserver`, `lichport`,
  `editor`, `plugindir` and `configdir` are set only from a line you type. From a script,
  trigger, alias, macro, link or button the change is refused with a line saying why,
  and the script carries on. A script's `#config load` keeps them as they are, and a
  line a script or trigger puts in the command bar (`\x` / `@`) is refused even when
  you press Enter on it. Genie 4 allowed it; no script in DR-Genie-Scripts sets any of
  them ([#538](https://github.com/GenieClient/Genie5/issues/538)).
  - **Your own aliases and macros are refused too.** An alias or macro that sets one of
    these keys now says it was not changed; type the `#config` line instead.
  - **A Genie 4 script that swaps `lichargs` per character** (or sets any of these keys)
    gets the refusal line and carries on with the setting as it was. Set the value once
    by typing it; with `{character}` in `lichargs`, one value serves every character.
  - **A `$variable` in a typed `#config` line** doesn't count as typed:
    `#config lichargs --login $mychar` is refused. Type the value itself.

## 🐛 Fixes
- **A word with a period in it is text in a script condition** — with
  `%magicloop` holding `.cax`, `if (%magicloop != 0)` printed `bad condition …
  The input string '.' was not in a correct format` and was treated as false: a
  word that starts with a period was read as a number. A word with a period that
  is not a plain number, such as `.cax` or `5.1.0`, is now text, so the condition
  is true and nothing is printed. A plain decimal (`1.5`, `.5`, `5.`) is still a
  number. Thanks @Tirost ([#561](https://github.com/GenieClient/Genie5/issues/561)).
- **The flags check at login no longer names four flags that Genie itself does not read** —
  the check named each of eleven game flags that was in another state than on the
  character it was recorded from, and said that room, combat and prompt parsing may
  misbehave. Four of them change text that nothing built in matches: BattleBrief and
  CombatBrief (the wording of combat lines), ConciseThoughts (the length of thoughts)
  and HidePreStrings (other players' titles in the room). They are off the list, so a
  character that differs only in those gets no line. A trigger or script of your own
  that matches such text still needs the flag the way it was written for. The other
  seven are checked as before (RoomNames, Description, RoomBrief, MonsterBold,
  StatusPrompt, HidePostStrings, ShowRoomID). StatusPrompt stays for now: with it OFF
  `$prompt` is a bare `>`, and a script that looks there for a status letter finds none
  ([#564](https://github.com/GenieClient/Genie5/issues/564))
  ([#562](https://github.com/GenieClient/Genie5/issues/562)).

# Genie 5 — v5.1.0-beta.3

The third test build of 5.1.0. It is v5.1.0-beta.2 plus two fixes: a script condition
reads a hyphenated word as text, and updating a loaded plugin works on Windows.
Installs on the **beta** channel are offered it (**Help ▸ Check for Updates**,
**Channel** set to **beta**); installs on the stable channel are not. 5.1.0 is due on
Saturday 19 December.

Everything in v5.1.0-beta.2 and v5.1.0-beta.1 is in this build as well; see those
builds' notes for it.

## 🐛 Fixes
- **A hyphenated name in a script condition is text, not a subtraction** — an unquoted
  word with a hyphen in it, such as an item's name that a variable puts into a condition
  (`multi-strapped carryall`), was read as one word minus another. Each half counted as
  0, so `if (%bag != 0)` was false, two different hyphenated names compared as equal, and
  nothing warned. A hyphen directly between two words is now part of the text, so the
  name is not `0` and not `wolf-hide pouch`, as in Genie 4. Subtraction is unchanged
  wherever a number, a function call or a space stands next to the minus sign, and
  between `true` and `false`: `10-3`, `%count-1`, `len(x)-1`, `a - b`. Two words with
  only a minus sign between them (`%a-%b` when both hold words) gave `0`, or 1 or -1 when
  one of them was `true` or `false`, and now give the joined text; write `%a - %b` to
  subtract. A hyphen next to a digit (`tier-2 pouch`) is still read as subtraction and
  still needs quotes ([#560](https://github.com/GenieClient/Genie5/issues/560)). Thanks @syntaki
  ([#556](https://github.com/GenieClient/Genie5/issues/556)).
- **Updating a loaded plugin works on Windows** — **Update** wrote the new DLL over the
  installed one, which Windows refuses while the plugin's DLL is still mapped, so the
  update failed and the plugin stayed unloaded until a restart. The new DLL is now put
  in the old one's place and the plugins from it are reloaded, each with its Enabled
  state. A new DLL that does not load is taken out again, the previous one is reloaded,
  and the update says it failed. Until Genie next starts, the Plugins folder can hold
  `.plugin-image` files; Genie deletes them when it loads the folder and no running
  Genie still uses them. Thanks @syntaki
  ([#523](https://github.com/GenieClient/Genie5/issues/523)).

# Genie 5 — v5.1.0-beta.2

The second test build of 5.1.0. Like the first, it is a pre-release: installs on the
**beta** channel are offered it (**Help ▸ Check for Updates**, **Channel** set to
**beta**); installs on the stable channel are not. 5.1.0 is due on Saturday 19
December.

What is new since v5.1.0-beta.1: Genie can log in itself and play through Lich, as
Genie 4's `#lc` did, so Lich needs no saved login. Load Layout can open a layout file
from any folder. Genie starts in your global default layout, `#layout load` takes the
names a Genie 4 script uses, and Configuration ▸ Layout for another profile changes
that profile and not the open windows. The Room window uses its own font and colours.
Switching character no longer looks like a disconnect. Short commands stay out of the
Up-arrow history, and two Genie windows no longer undo each other's saved profiles.

Everything in v5.1.0-beta.1 is in this build as well; see that build's notes for it.

## ✨ New
- **Load Layout ▸ Browse for Layout…, as in Genie 4** — Load Layout listed the saved
  layouts and could not reach a file anywhere else. The list now ends with **Browse
  for Layout…**, which loads a layout file from any folder, a Genie 4 `.layout` file
  included. The file is applied, not added to the list; **Save Layout As…** keeps
  it. A file that is not a layout, or that names no window Genie has, is refused and
  nothing changes ([#481](https://github.com/GenieClient/Genie5/issues/481)).

- **Direct login through Lich, as Genie 4's `#lc` did** — Genie could only attach
  to a Lich that had logged in on its own, which needs a login saved in Lich; most
  Genie 4 setups never had one. A new connection mode, **Direct login through Lich
  (Genie 4 style)**, has Genie log in with your account and password and send the
  game key to Lich, which opens the game connection. Start Lich with `--genie` and
  the instance flag and without `--login`, or let Genie start it with
  `#config lichautolaunch on`. `#lc <profile>` and
  `#lc <account> <password> <character> <game>` connect this way, and
  `#config lichserver` / `#config lichport` say where Lich listens, as in Genie 4
  (port `0`, the default, is the instance's own game port). Genie checks that Lich
  is listening before it logs in. See
  [Lich 5 Integration](https://github.com/GenieClient/Genie5/wiki/Lich-5-Integration).
  Thanks @mrhoribu ([#447](https://github.com/GenieClient/Genie5/issues/447)).

## 🐛 Fixes
- **Short commands stay out of the Up-arrow history, as in Genie 4** — every
  command typed went into the history, so after walking a few rooms by hand
  Up-arrow had to step back through `n`, `ne`, `sw` and `go` to reach the
  command typed before them. A command under 3 characters is now sent but not
  kept. `#config historyminlength 1` keeps every command again; any length can
  be set ([#509](https://github.com/GenieClient/Genie5/issues/509)).
- **`#layout load` takes the names a Genie 4 script uses** —
  `#layout load default.layout` and `#layout load Hunting.layout` answered
  `not found`, so a Genie 4 script's layout step did nothing. A name is still
  tried as typed first. Then a trailing `.layout` is dropped; `default` loads
  the connected character's default layout, or the global default when it has
  none; and a layout brought over by the Genie 4 import, which is stored as
  `G4 <name>`, is found by its Genie 4 name
  ([#507](https://github.com/GenieClient/Genie5/issues/507)).
- **Configuration ▸ Layout for another profile changes that profile, not the
  open windows** — with one character connected and another profile picked in
  the Profile box, the Layout tab showed the connected character's window
  settings, Apply changed the connected character's windows at once, and the
  save wrote those settings over the picked profile's own. The tab now shows
  the picked profile's saved window settings and saves the edit to that
  profile only; it takes effect the next time that profile connects, as the
  notice in the dialog says. The same holds with no character connected and a
  saved profile picked
  ([#528](https://github.com/GenieClient/Genie5/issues/528)).
- **Genie starts in the global default layout, as in Genie 4** — Genie always
  opened in its built-in tabbed layout and applied a default layout only when a
  character connected, so a windowed default came up tabbed until then. With a
  global default layout set, Genie now opens in it before any connection:
  windowed if it was saved windowed, at the saved window size, with its floating
  windows. A character whose profile has a layout of its own still switches to
  it on connect; one without keeps the layout Genie started in. With no global
  default set, Genie opens in the built-in layout as before. **Layout ▸ Save
  Default Layout** and **Manage Layouts… ▸ Set as Default** set the global
  default in a window with no saved profile
  ([#505](https://github.com/GenieClient/Genie5/issues/505)).
- **Connecting while a session is open no longer looks like a disconnect, as in
  Genie 4** — switching character in the Connect dialog, or a `#connect` typed or
  sent by a script, printed a `disconnected` line and opened the "You have been
  disconnected" popup while the new login went ahead, and stopped the Lich Genie
  had started, which could be the one the new connect had just launched. Now the
  old session closes quietly. A session that really ends still shows both, and
  that includes a new connect that fails after the old session was closed: you
  are out of the game, and Genie says so. Connecting from the Connect dialog
  also cancels a pending auto-reconnect now, as `#connect` already did. Thanks
  @dylb0t ([#490](https://github.com/GenieClient/Genie5/issues/490)).
- **The Room window uses its own font, size and colours, and the `roomdesc`
  preset, as in Genie 4** — the Room window drew in the interface font at a fixed
  size, with exits and players in theme colours, whatever was set for it under
  Configuration ▸ Layout ▸ Windows. Only the title followed its setting
  (`roomname`). Now the window's font, size, text and background colours apply,
  and change as soon as you set them. The description takes `roomdesc`, and exits,
  players and objects take the window's text colour. Thanks @dylb0t
  ([#424](https://github.com/GenieClient/Genie5/issues/424)).
- **Configuration opens another profile's Names and Presets with what is saved for
  it** — with a profile picked that is not the connected one, or with nothing
  connected, the Names and Presets tabs opened empty or with the connected
  character's entries, and a save could drop what the picked profile already had.
  They now load the saved names and preset colours for that profile, a character's
  entries over the shared ones, and each entry is saved back where it came from.
  Thanks @syntaki ([#517](https://github.com/GenieClient/Genie5/issues/517)).
- **Manage Layouts refuses a rename onto another layout** — renaming a layout to a
  name already taken, a shipped layout's or another spelling of an existing one
  included, replaced that layout. The rename is now refused and both are kept. A
  rename that changes only the case of a layout's own name (`two` to `Two`) works
  on every system, and a default layout follows its new name. Thanks @syntaki
  ([#521](https://github.com/GenieClient/Genie5/issues/521)).
- **A disconnect no longer fails when the game closes the connection at the same
  moment** — on Windows, a connection the server reset just as Genie was
  disconnecting or closing made the disconnect itself fail with an error. It now
  ends quietly. Thanks @mrhoribu ([#540](https://github.com/GenieClient/Genie5/pull/540)).
- **Two Genie windows no longer undo each other's saved profiles** — each window used
  to write its whole profile list at every save. A profile added in one window, saved
  password included, was dropped by the next save in another, and a startup layout set
  in one was undone by the other. A save now reads the file again and adds only what
  that window changed, and the Connect, Manage Layouts and Configuration windows show
  profiles made in another window. A profile deleted in one window goes from the
  others too. A window that is connected on it keeps it in its own list until the
  connection ends, and does not write it back.
  Deletions are noted in a small file beside the list,
  `Config/profiles.json.deleted`. **Close every Genie window when you update**: a
  window still running an older version saves the old way. It can undo changes made in
  the others until it is closed, and a profile deleted in the older window is written
  back by a newer one, because nothing records that it was deleted
  ([#443](https://github.com/GenieClient/Genie5/issues/443)).
- **Save Default Layout leaves a layout of the same name in the other set alone** —
  a profile's own layouts and the shared set can each hold a `Hunting`. With the
  shared one loaded, **Layout ▸ Save Default Layout** saved over the profile's own and
  asked nothing. It now knows which set the layout on screen came from: with the
  shared `Hunting` loaded and a `Hunting` of the profile's own, it saves the layout
  to the profile under a free name such as `Hunting 2`, and the profile's `Hunting`
  stays as it was. A layout deleted or renamed while it was on screen is saved as a
  new layout, `Default` or the next free name, and no longer over the current
  default ([#527](https://github.com/GenieClient/Genie5/issues/527)).
- **The first command of a connection no longer has three stray bytes in front** —
  Genie sent a UTF-8 byte order mark (`EF BB BF`) before the first line it wrote after
  the login, which is its own `look`. Through Lich that line reached Lich with the
  bytes on it. The line now goes out as the command alone, as in Genie 4
  ([#514](https://github.com/GenieClient/Genie5/issues/514)).
- **`$SpellTimer.<Spell>.active` and `.duration` read 0 only for a spell seen on that
  character, as in Genie 4** — in 5.1.0-beta.1 they read `0` for every spell name, so
  `if ($SpellTimer.X.active = 0)` was also true for a spell the character does not
  have, and a script that leaves such spells alone tried to cast them. A spell now
  reads `0` once it has shown in Active Spells on that character, in this session or
  an earlier one. A spell never seen on it stays undefined, as before the test build.
  The spells seen are kept in a file per character, `spelltimer-seen-<character>.cfg`,
  in the character's profile folder (the shared `Config` folder for a login that has
  none). The list starts empty with this version, so each spell has to show once
  before it reads `0` at login
  ([#531](https://github.com/GenieClient/Genie5/issues/531)).
- **A second character in the same window starts with its own names and preset colours** —
  connecting a different character in one window kept the first character's name
  highlights and preset colours, and the next save wrote them into the second
  character's files. The switch now clears them and loads the second character's own
  over the shared set; a built-in preset with no saved colour goes back to its stock
  colour. A name or colour set by command and not saved is dropped at the switch, as
  other unsaved rules already were
  ([#519](https://github.com/GenieClient/Genie5/issues/519)).
- **Check for Updates compares each plugin with its own installed version** — on the
  Plugins tab, a source whose DLL was in the Plugins folder was compared with the
  version of whichever plugin had loaded first, so an update could be offered for a
  plugin that was already newer, or held back for one that was older. A source is now
  compared with the plugin loaded from its own DLL, or with that DLL's file version
  when it is not loaded. On Linux a DLL whose name differs from the source's only in
  capitals is found too, where it read "(not installed)". **Update** no longer unloads
  whichever plugin had loaded first in place of one loaded from the DLL it replaces
  ([#523](https://github.com/GenieClient/Genie5/issues/523)).
- **A `#goto` to another map no longer reports arrival in the wrong room** — room
  numbers are local to a map, and the walker compared them without asking which map
  was loaded. A walk to a room in another map stopped, with the arrival line, in the
  first room on the way that had the destination's number in its own map. Such a walk
  has now arrived only when the mapper stands on that room in the destination's map.
  Where the last step lands with another map loaded, a script gets
  `AUTOMAPPER MOVEMENT FAILED` instead of an arrival
  ([#516](https://github.com/GenieClient/Genie5/issues/516)).
- **The flags check at connect now runs on a direct login** — the game answers nothing
  that is sent before its login text is out, and Genie sent the check's `flags` at
  that point, so no report came back and the check never warned. It is sent at the
  first prompt now; through Lich nothing changes. A character with a checked flag in
  another state than the tested one, BattleBrief, CombatBrief or StatusPrompt OFF for
  example, now sees the `[genie] flags check` line at each login.
  `#config flagscheck off` turns the check off
  ([#526](https://github.com/GenieClient/Genie5/issues/526)).
- **An update check that fails no longer reads as "up to date"** — when GitHub refused
  a check, most often with its limit of 60 anonymous requests an hour for one internet
  connection, the Updates window showed the raw error in the green of a good result
  and said "Core is up to date." in the footer. A failed check now says it failed, in
  the warning colour, on the Core tab and on each plugin row, and the rate
  limit gets a plain explanation: nothing is wrong with the install, try again within
  the hour. `#plugin update` reports `check failed` where it said "up to date
  (unreachable …)".

# Genie 5 — v5.1.0-beta.1

The first test build of 5.1.0. It is a pre-release: installs on the **beta** channel
are offered it (**Help ▸ Check for Updates**, **Channel** set to **beta**); installs
on the stable channel are not. 5.1.0 is due on Saturday 19 December, and more test
builds will follow as the rest of its changes land.

What is in it: plugins load when Genie starts, as in Genie 4. A vitals preset can
colour a bar's label. Rules you switched off stay off after `#save all`, and a typed
line fires a trigger once. Scripts written for Genie 4 that log out and back in, keep
steps in variables like `%direction(1)`, or set the same `action` up again each pass
now behave as they did there. The mapper stops guessing between rooms that look the
same, finds your map again on `#mapper reset`, and turns Record off when a map loads.
Dragging over game text copies it, the Layout menu gains Save Default Layout, and the
title names the character when the window is not connected.

Some things behave differently, most of them to match Genie 4. Each is marked
**Behaviour change** below.

## ✨ New
- **Plugins load when Genie starts, as in Genie 4** — plugins loaded with the first
  connect or the first typed command, so a Genie started and left alone had none:
  **Plugins ▸ Reload Plugins** answered "connect first", and a plugin with a window
  or a timer of its own did nothing until a line was typed. Now, when the Plugins
  folder holds a plugin, they load at start. The one exception: if a saved profile
  has a **Data folder** of its own, the start is as before and one line says why,
  because the data folder is fixed once plugins are loaded. For the same reason, a
  profile given its own Data folder after the start needs a restart to use it.
  Thanks @syntaki ([#487](https://github.com/GenieClient/Genie5/issues/487)).
- ⚠ **Behaviour change: a vitals preset's background colours the bar's label; the
  track has its own preset** — on `health`, `mana`, `stamina`, `spirit` and
  `concentration` the foreground is still the bar's fill. The background used to
  colour the track and border, which do not show on a full bar; it now colours the
  label text, on the status strip and in the Vitals panel. Each track has a preset
  of its own: `health.track`, `mana.track`, `stamina.track`, `spirit.track`,
  `concentration.track`. Backgrounds you had saved were tracks, so they move to the
  `.track` presets once at startup and no bar changes colour. A Genie 4 import does
  the same ([#461](https://github.com/GenieClient/Genie5/issues/461)).
- ⚠ **Behaviour change: dragging over text in the game window copies it, as in
  Genie 4** — releasing the mouse after a drag over game text copies the selection to the clipboard and shows a
  brief `copied N chars to clipboard` notice. A plain click copies nothing, and an
  empty selection leaves the clipboard alone. **This is on by default, so a drag in
  the game window now replaces what was on the clipboard.** To turn it off, type
  `#config copyonselect off`; Ctrl+C and the window menu's **Copy** work either way.
  It applies to the game window only, not to the stream windows, and has no effect
  while the experimental editor renderer is on (`#config useeditorgamewindow on`).
  Nothing is copied on a drag until the first command or connect of a session. Thanks
  @syntaki ([#485](https://github.com/GenieClient/Genie5/issues/485)).
- **Save Layout As opens with the loaded layout's name and asks before replacing** —
  the name box starts with the name of the layout on screen, with the scope it was
  loaded from. Saving under a name that already exists, a shipped layout's name
  included, asks first; **No** goes back to the dialog with the name as it was. The
  typed `#layout save` does not ask. Thanks @syntaki
  ([#477](https://github.com/GenieClient/Genie5/issues/477)).
- **Layout ▸ Save Default Layout, as in Genie 4** — one click, or
  `#layout savedefault`, saves what is on screen as the layout the connected profile
  starts with. The layout keeps the name it was loaded under; with none loaded the
  current default is saved over, and with neither it is saved as `Default`. A shipped
  layout's name is never used. In a window with no saved profile it sets the global
  default, and the menu item asks before it does. Thanks @syntaki
  ([#479](https://github.com/GenieClient/Genie5/issues/479)).
- **The title names the character when the window is not connected** — after a drop
  or a disconnect the title read "Disconnected" and did not say whose window it was.
  "Disconnected", "Connection failed" and "Reconnecting…" now end with the character
  and account: the last connection made in the window, or the only saved profile
  when nothing has been connected yet. A floating window is titled after the windows
  it holds and the same character, for example `Mapper — Name-account`, and follows
  a connect or disconnect. Thanks @syntaki
  ([#483](https://github.com/GenieClient/Genie5/issues/483)).

## 🐛 Fixes
- **A script goes on after the connection ends** — a script that sent `quit` stopped
  at its next game command for good, and so did every script still running when a
  connection was lost and any script started offline. A script's commands are no
  longer held when there is no connection. Thanks @syntaki
  ([#453](https://github.com/GenieClient/Genie5/issues/453)).
- **Scripts are given Genie 4's "Connection closed." line** — when a connection ends,
  scripts and triggers get `[HH:mm] Connection closed.`, or
  `[HH:mm] Connection lost. (reason)` for a broken link, as Genie 4 printed. Scripts
  that `matchre` on it after `quit`, to wait and connect again, work. The game window
  keeps its own "disconnected" line. Thanks @syntaki
  ([#454](https://github.com/GenieClient/Genie5/issues/454)).
- ⚠ **Behaviour change: a script holds one action per trigger, as in Genie 4** — a
  script that runs the same `action … when …` lines each time it passes its set-up
  code added a new copy every time, and every copy ran its command on a match. Setting
  up a trigger that is already there now replaces that action. If a script puts two
  different commands on the same trigger, only the last one runs, as in Genie 4.
  `action remove eval <expression>` now removes the evaluated action; it never
  matched before. Thanks @syntaki
  ([#473](https://github.com/GenieClient/Genie5/issues/473)).
- **A variable with brackets in its name is read back, as in Genie 4** — after
  `var direction(1) south`, `%direction(1)` was left in the line as written and sent
  to the game. It now reads the stored value; square brackets work the same
  (`%sq[1]`). A list read still comes first: with `list` defined, `%list(1)` is the
  element. One difference for `$global` lists, as in Genie 4: an index past the end
  of the list now reads a variable stored under that name, if there is one. Thanks
  @syntaki ([#503](https://github.com/GenieClient/Genie5/issues/503)).
- **`$SpellTimer.<Spell>.duration` and `.active` read 0 for a spell not yet seen** —
  the Spell Timer set these the first time a spell showed in Active Spells. Before
  that the name was undefined, so `if ($SpellTimer.SwirlingWinds.duration = 0)` was
  never true and "is it down? then cast it" did nothing until the spell had been up
  once ([#448](https://github.com/GenieClient/Genie5/issues/448)).
- **The game window shows lines in the order they happened** — while a script ran,
  the window could show several of its commands together and the game's replies
  after them. The commands were sent in the right order; the window lost it. Thanks
  @syntaki ([#452](https://github.com/GenieClient/Genie5/issues/452)).
- **The mapper stops guessing between rooms that look the same** — a map room can
  store several descriptions (day and night, seasons), and only the first was
  compared, so a room showing another one could be matched to the wrong room on a
  road of same-named rooms. Every stored description is compared now. When several
  rooms fit equally, the mapper says the position is ambiguous in its status line
  and does not pick one; Record does not add a duplicate room
  ([#407](https://github.com/GenieClient/Genie5/issues/407)).
- **`#mapper reset` finds your map when another one is showing** — with a map picked
  by hand that your character is not in, the reset stayed on it, `$roomid` stayed 0
  and `#goto` could not start. It now goes looking for the right map, as in Genie 4.
  Thanks @Azothy ([#459](https://github.com/GenieClient/Genie5/issues/459)).
- ⚠ **Behaviour change: loading a map turns Record off, as in Genie 4** — Record
  turned on by hand carried into the next map, where its rooms could be recorded as
  new ones. Any map load now ends Record: walking into another zone, picking a map
  from the list, `#mapper load`, and a `#mapper reset` that reloads. Genie says so
  in the game window. Saving does not end it. When `#mapper reset` will not reload
  because of unsaved changes, it names the map, counts the changes and gives both
  ways out. Thanks @dylb0t
  ([#401](https://github.com/GenieClient/Genie5/issues/401)).
- **An Empath's own wound and scar on the same part both show** — a fresh wound on a
  scarred part never reached the Injuries panel, and the Healing window's own-body
  figures filled only after `perceive health self`. Both now read the `health`
  summary as well: a part shows its wound and its scar, and the Healing figures fill
  from `health`, marked approximate. A new session starts with no reading carried
  over ([#458](https://github.com/GenieClient/Genie5/issues/458)).
- **The rested-EXP gauge reads a time under an hour** — the game gives rested EXP as
  "59 minutes" in the last hour. That read as zero, so the gauge showed 0:00 in red
  and "Bank is empty" ([#496](https://github.com/GenieClient/Genie5/issues/496)).
- **Lich's `-dir` path flags are accepted** — `#config lichargs` refused
  `--temp-dir=`, `--script-dir=` and `--data-dir=`, which Lich 5.20 made real. The
  debug-log view follows `--temp-dir=` too. The Lich wiki pages are brought up to
  date ([#456](https://github.com/GenieClient/Genie5/issues/456)).
- **Loading a layout no longer grows memory** — each `#layout load`, float or re-dock
  kept the layout it replaced, with all the text its windows showed: about 45 MB a
  time with two full windows. Thanks @syntaki
  ([#469](https://github.com/GenieClient/Genie5/issues/469)).
- **A flashing unread tab no longer keeps the window redrawing** — the title of a tab
  with unread text faded in and out, which redrew the whole window on every frame
  for as long as it stayed unread: about 30% of a processor core on a remote desktop
  or in a virtual machine. It now blinks in two steps, bright and dim, twice a
  second. Thanks @syntaki
  ([#471](https://github.com/GenieClient/Genie5/issues/471)).
- **A rule no longer misses its first match on a busy machine** — the first time a
  trigger, highlight, gag, substitute or script action was tried, a slow moment
  could run it past its time limit and the match was dropped without a word. The
  first match gets one more try.
- **No error lines for every docked window** — each tab and title bar logged a
  "Value is null" binding error at startup and whenever a window opened; on Linux
  they went to the system journal
  ([#394](https://github.com/GenieClient/Genie5/issues/394)).
- **Update and Repair Maps say what they did, as in Genie 4** — **Maps ▸ Update
  from Official Repo…** and **Repair Maps** ran without a word: no sign they had
  started, and no result. Now the game window gets a `[mapper]` line when one
  starts and another when it ends, with the zones new, merged and already current.
  If a zone fails, the line says the update finished with errors and lists them; if
  the map repository can't be reached and nothing was written, it says the maps were
  not updated. Thanks @dylb0t
  ([#423](https://github.com/GenieClient/Genie5/issues/423)).
- **A rule you switched off stays off after `#save all`** — once a rule list had a
  `.cfg` file (written by `#save all`, `#trigger save` and the like, which Genie 4
  scripts often run at startup), every rule in it came back switched on at the next
  start, and switching one off in **Edit ▸ Configuration** lasted only until then. A
  `.cfg` line has no place for the switch, for case sensitivity, or for the windows a
  highlight is limited to, and the `.cfg` was the file that loaded. Those three now
  come from the `.json` beside it, for triggers, highlights, substitutes, gags, shunts
  and aliases. Folders already in this state are put right at the next start; nothing
  needs deleting. The `.cfg` still decides which rules there are, so a rule typed and
  saved is kept, and a rule typed again with a different action or colour counts as a
  new one and loads switched on. `#trigger load` and the other typed loads keep the
  settings too. Thanks @syntaki
  ([#460](https://github.com/GenieClient/Genie5/issues/460)).
- **A typed line fires your triggers once, as in Genie 4** — with `triggeroninput` on
  (the default), a line typed in the command bar ran the trigger list twice: once as
  typed and once as it was sent. A trigger whose action sends a command or plays a
  sound did it twice. A typed `#parse` line fired twice the same way, and a typed `#`
  command such as `#echo` could set off a trigger on its own text. Triggers now run
  once, on the text sent to the game; a typed `#` command does not reach them, and an
  alias fires them on what it expands to. Script actions already ran once and are
  unchanged. Thanks @syntaki for spotting it.

# Genie 5 — v5.0.1

**"Safe Keeping"** — a fixes release, with one addition. Installs on the stable and
beta channels are both offered it: open **Help ▸ Check for Updates** and update.

What is in it: `#config automapper` is the mapper's on/off switch again, as in
Genie 4, so travel scripts stop turning Record on. A script that sends a line holding
a `$variable` inside another variable sends its value. `#save` and `#load` are back,
`#save all` leaves the rules you share between characters where they are, and a saved
rule with quotes and braces in it is no longer cut short by saving and loading it.
On Linux, memory no longer grows when a window is set to a font that is not installed.
On Linux and macOS, the file that holds your saved logins is readable by you only.
Map, script and plugin updates download from GitHub over HTTPS and nowhere else.
One addition came in with the fixes: four **Maps** menu switches that let the Mapper
sit as a small docked minimap, along with a fix to the map's wheel zoom.

It was tested as five pre-releases, `5.0.1-beta.1` to `beta.5`. If you ran `#save all`
on one of the first three, see that fix below for how to undo what it did. One fault
found in testing is not fixed here; see **Known** under Notes.

Two things behave differently for scripts, both to match Genie 4: see the first two
fixes below. One setting changes meaning, `automapper`; nothing else here changes
your settings.

## ✨ New
- **The Mapper can sit as a small docked minimap** — four switches in the **Maps**
  menu, for a map kept small and always in view. **Show Map Toolbar** and **Show Map
  Status Bar** hide the bar above the map (zone, level, zoom, edit) and the strip
  below it (room title, exit buttons), so a small map keeps its room. **Open Details
  on Hover**, when unticked, stops the Details panel sliding out each time the
  pointer crosses its strip; it then opens only when you click the strip. **Right-Click
  Walks to Room**, when ticked, walks you to the room you right-click with no **Go
  Here** menu in between; Shift+right-click, a right-click on empty map, and edit
  mode still open the menu. Nothing changes until you change a switch, and each one
  is remembered ([#450](https://github.com/GenieClient/Genie5/issues/450)).

## 🐛 Fixes
- ⚠ **Behaviour change: `#config automapper` turns the mapper on and off, as in
  Genie 4; Record is now `#config automapperrecord`** — scripts written for Genie 4,
  such as hunting scripts, run `#config automapper true` at startup to make sure the
  mapper is on. In Genie 5 that line was turning on Record, which then edited the
  loaded map as the script walked, could leave the mapper on the wrong zone and made `#goto` answer
  DESTINATION NOT FOUND. Now `automapper` is Genie 4's switch, on by default: off,
  the mapper stops following you (`$roomid` and the other mapper variables keep their
  last values) and `#goto` / `#mapper` say the mapper is disabled. **Maps ▸ AutoMapper
  Settings** has it as **Enable AutoMapper**, with a new **Record new rooms as you
  walk** checkbox below it. Record works as before (the ⏺ Record button, `#mapper
  record on|off`, off every session); only its `#config` name changed, to
  `automapperrecord`. The `automapper False` line older versions saved was Record,
  so it is ignored once and your mapper stays on. A Genie 4 `settings.cfg` is
  different: there `automapper` was already the on/off switch, so importing one with
  `automapper False` turns the mapper off, as you had it. Thanks @dylb0t
  ([#401](https://github.com/GenieClient/Genie5/issues/401)).
- **A script sends a `$variable`'s value, not its name, when the variable arrives
  inside another one** — a script line such as `put %movement` replaced `%movement`
  and sent the result as it stood, so a `$name` inside that value went to the game as
  text. With automapper.cmd installed, `#goto` through the Shard Thieves' Guild door
  (`'$shard.pw` in the community map) made your character say `$shard.pw` aloud and
  walk into the closed door. Every line a script sends to the game now has its
  `$variables` replaced once more just before it is sent, as in Genie 4: `put`,
  `send`, each `;` segment, `move`, a bare command line, sends from an `action`, and
  `genie.put` from JavaScript. A name that is not defined is still sent as written,
  and `$1` to `$9` in such a value are not treated as the script's arguments.
  **If a script of yours sends text that should keep a literal `$name`** and a
  variable of that name exists, it is now replaced, as it is when you type the same
  line. Thanks @syntaki ([#437](https://github.com/GenieClient/Genie5/issues/437)).
- **`#save` and `#load` work, as in Genie 4** — both were unknown commands, so a
  script's `put #save vars` or `put #save all` printed `Unknown command: save` and
  wrote nothing. Each word after the command now saves or reloads that list:
  `vars`, `aliases`, `classes`, `triggers`, `config`, `macros`, `subs`, `gags`,
  `highlights`, `names`, `presets` and `shunts`, with Genie 4's other spellings
  (`var`, `action`, `settings`, `ignores` and so on). Several can be given at once,
  and `all` covers every one of them, so `#save all` is now the one command that
  writes everything. A word that names no list is reported. `#save layout` and
  `#save profile` do not save anything: layouts are named in Genie 5
  (`#layout save <name>`) and a profile is written when you edit it, and each
  answers with that. Thanks @syntaki
  ([#440](https://github.com/GenieClient/Genie5/issues/440)).
- **`#save all` saves the character's own rules and leaves the shared ones alone** —
  on the earlier test builds, a character with its own profile folder had every
  loaded entry written into that folder by `#save all`, the rules shared by all
  characters included. From the next login each shared rule was a private copy that
  hid the shared one: a change or a deletion in the shared file no longer reached
  that character, and a shared highlight limited to one window applied in every
  window. A typed save (`#save`, and each list's own, such as `#highlight save`) now
  writes only that character's entries for variables, aliases, classes, triggers,
  macros, substitutes, gags, highlights and shunts, and makes no file for a list
  that has none. `#load` keeps the shared entries the character's file does not
  replace, so `#save all` followed by `#load all` no longer drops them for the
  session. **If you ran `#save all` on `5.0.1-beta.1`, `beta.2` or `beta.3`,** the
  copies it made are still in the character's folder; this build does not remove
  them. Open **Edit ▸ Configuration…**, set a tab's scope filter to this character's
  rules and delete the ones that are copies: the shared rule comes back at once. Or,
  with Genie closed, delete the `.cfg` files in `Profiles/<Character>-<Account>/`
  that hold nothing of the character's own. A character's own highlight that is
  limited to a window still loses the window when it is saved by a typed save; that
  is not fixed here. Thanks @syntaki
  ([#446](https://github.com/GenieClient/Genie5/issues/446)).
- **A saved rule with quotes and braces in it reads back whole** — a trigger, alias,
  macro or variable whose text held both a brace and a quote, such as the Genie 4
  action `#if {$guild = Paladin} "#send glyph ward $1"`, was written to its `.cfg`
  file in a form that did not read back the same: each save put a backslash before
  every quote. After the first save and load the action came back whole, with `\"`
  where you wrote `"`. After the second it stopped at the first quote, the words
  after it became the trigger's class, sound and speak fields, and the Classes list
  gained those words as classes. A value is now written in braces as it is, which
  reads back unchanged. **This release does not repair a rule that was already
  changed.** Look through your triggers, aliases and macros for an action with `\"`
  where you wrote `"`, or one that ends early; in the `.cfg` file a line that was cut
  short has a quoted action ending in `\\` and a word, as in
  `"#if {$guild = Paladin} \\#send"`. Enter the action again, or copy the line from
  a backup or from your Genie 4 `triggers.cfg`.
- **Linux: memory no longer grows when a font is not installed** — a window set to a
  font the machine does not have (usually `Cascadia Mono`, `Consolas`, `Menlo` or
  `Segoe UI`, in settings brought over from Windows or macOS) made memory grow with
  every line of game text, by hundreds of MB a minute under heavy traffic such as a
  container being re-sent. Genie now works out which font a setting really means
  before anything is drawn: the first font in the list that is installed, or the
  system's default font when none is. The dialogs, the script bar, window titles, the
  map legend and the charts had font lists of their own and now go through the same
  step. Your font settings are not rewritten. If you added fontconfig aliases to work
  around this, you can remove them. Thanks @dylb0t
  ([#393](https://github.com/GenieClient/Genie5/issues/393)).
- **Linux and macOS: the saved-profiles file is private to your user** —
  `profiles.json` holds your saved logins, with the passwords encrypted. It was
  created with the system's default permissions, so on a shared machine other users
  could read it. It is now readable and writable by you only (`600`). A file from an
  earlier version is corrected the first time this version starts, and so is the
  `.corrupt` copy Genie keeps when it cannot read the file. Nothing changes on
  Windows, where the file already sits in your own user folder.
- **The Experience window's bar follows a typed `#config`** — the strip at the top of
  the Experience window (Density, Track gain, G4 layout, Sort, Echo, Rested) read its
  settings once, at startup. `#config experienceconfigbar off` printed `(saved)` and
  left the strip on screen until the next start, and a typed `experiencedensity`,
  `experiencesort` or tickbox setting changed the rows while the controls stayed where
  they were. The strip, its controls and the window menu's **Show Config Bar** tick now
  follow the setting at once, as the Objects window's bar does. Thanks @syntaki
  ([#438](https://github.com/GenieClient/Genie5/issues/438)).
- **A floated window's menu says Re-dock the first time it opens** — a window floated
  by a double-click on its tab, or dragged out, offered **Float** and no **Hide Title
  Bar** the first time its right-click menu opened, and a float dragged back into the
  dock offered **Re-dock**. Opening the menu a second time corrected it. Only the label
  was wrong; the item always did the right thing. Thanks @syntaki
  ([#439](https://github.com/GenieClient/Genie5/issues/439)).
- **The map's wheel zoom moves one step per notch on every mouse and touchpad** —
  the map zoomed one full step for every scroll event it received and looked only at
  the direction. High-resolution wheels and touchpads send many small events for one
  notch, so a light touch jumped several zoom levels at once. The step now follows how
  far the wheel moved: one notch is one step on every device, and a single fast flick
  is limited to three. A sideways scroll no longer zooms the map out
  ([#449](https://github.com/GenieClient/Genie5/issues/449)).
- **A test build can switch back to the stable channel** — on a pre-release, setting
  **Channel** to **stable** in **Help ▸ Check for Updates** answered "Core is up to
  date" and kept you on the test build: the newest stable release is a lower version
  than the one installed, and the updater only moved forward. The check now offers the
  latest stable release and says it is the older one ("5.0.0 is the latest stable
  release. You have 5.0.1-beta.5, a newer pre-release."), and **Update and Restart**
  installs it. Only the Updates dialog does this: the check at startup and auto-apply
  never move you to a lower version, and a stable build is never moved down.
  `5.0.1-beta.1` and `beta.2` do not have the fix, so update to this build first
  ([#455](https://github.com/GenieClient/Genie5/issues/455)).

## 💡 Notes
- **Updates only download from GitHub, over HTTPS** — the map, script and plugin
  updaters now refuse any download address that is not HTTPS on a GitHub host
  (`github.com`, `api.github.com` or `*.githubusercontent.com`), and check every
  redirect on the way the same way. Every official source is on GitHub, so nothing
  should look different. If an update stops with `Refused to fetch '…': update
  downloads must be HTTPS from a GitHub host`, please report it with the address it
  names.
- **Known: a typed save turns disabled rules back on at the next start** — reported
  on the last test builds and not fixed in this release. A trigger, highlight, gag
  or alias switched off in **Edit ▸ Configuration…** is enabled again at the next
  start once `#save all` has run, and a highlight limited to one window loses the
  window. Scripts written for Genie 4 often run `#save all` when they start, so it
  can happen with nothing typed. Until it is fixed, check the rules you keep
  switched off after such a script has run
  ([#460](https://github.com/GenieClient/Genie5/issues/460)).

---

# Genie 5 — v5.0.0

**"True Colours"** — the first stable release of Genie 5. After the alpha and beta series,
Genie 5 is a DragonRealms client for Windows, macOS and Linux that runs your Genie 4
scripts, maps and settings. From here on, finished releases are published as stable
releases and test builds as pre-releases; see **Stable and beta channels** under Notes.

This release itself is the one where the Presets tab does what it did in Genie 4.
Presets that were saved and shown but never used now colour commands, script output,
the vitals bars, the map and the window chrome, and repaint the moment you change one.
Around that: roundtime as a Genie 4 countdown bar, a combined spell timer, two
ready-made windowed layouts, opt-in festival maps, column-aligned output and a Mono
font setting that work on Linux, and a run of script-timing and travel fixes from
Linux testing. Most of it is contributor work — thanks @dylb0t.

**Before you update,** two things look or behave differently: bracketed room titles and
the vitals bars take Genie 4's stock colours, and `waiteval` now waits for a change.
Both are under Notes below, with how to get the old result back.

## ✨ New
- **Festival maps straight from the Maps repo, no root copy needed** — the community
  Maps repository keeps event zones (Hollow Eve, Guild Fest, the faires) in a
  "Festivals" subfolder that Genie 5 did not pull, so a festival map only reached you
  when someone also committed a temporary copy at the repo root. Each row on the
  Updates dialog's **Maps** tab now has a **Festivals** checkbox (and a separate
  **Quests (spoilers)** one for the quest-maps folder): tick it and Check, Update,
  the startup check and **Maps ▸ Update Maps** all pull that folder too, flat into
  your Maps folder beside the regular zones, tracked like any other zone. Both are
  off by default, and a zone that is also at the repo root is taken from the root.
  The same switches are `#config mapfestivals on|off` and `#config mapquests on|off`;
  they live in `update-feeds.json`, not `settings.cfg`.
- **Roundtime as a countdown bar** — **Layout ▸ Roundtime** (was *Roundtime
  Position*) now also picks a style. **Badge** is the timer you have today.
  **Countdown Badge** is the same badge with a fill behind the timer that shrinks as
  the roundtime runs out. **Countdown Bar (Genie 4)** is Genie 4's bar: a fill that
  shrinks from full to empty with the whole seconds drawn on it, coloured by the
  `roundtime` preset. All three work on the command bar and on the hands strip, and
  with **Keep Visible**. Thanks @dylb0t ([#404](https://github.com/GenieClient/Genie5/issues/404), [#418](https://github.com/GenieClient/Genie5/pull/418)).
- **Combined Spell Timer** — **Layout ▸ Combined Spell Timer** (off by default) turns
  the spell box on the hands strip into the cast bar: `(12) Swirling Winds (7)` shows
  the seconds since you started preparing on the left and the seconds until fully
  prepared on the right, and the box empties as the spell prepares. While it is on,
  the separate cast bar is hidden. Thanks @dylb0t ([#420](https://github.com/GenieClient/Genie5/pull/420)).
- **Two ready-made layouts for windowed mode** — **Layout ▸ Load Layout** has two new
  built-ins. **Windowed Genie 4 Retro** is Genie 4's first-run arrangement: the game
  window on the left at 70% of the width, with Thoughts, Room and Log stacked down
  the right. **Windowed Genie 5 Starter** adds Item Log, Familiar, OOC and Assess
  across the top. Both are sized for a maximized 1920×1080 window. Turning windowed
  mode on still stacks the windows until you load one. Thanks @dylb0t
  ([#425](https://github.com/GenieClient/Genie5/issues/425), [#432](https://github.com/GenieClient/Genie5/pull/432)).

## 🐛 Fixes
- **Two crashes that closed Genie mid-session** — both reported by @dylb0t from
  Linux machines.
  - *Fast travel with the automapper on* could close the app with "Collection was
    modified": the map panel was reading a room's exits while the automapper was
    adding to them. A room's exits can now be read and changed at the same time
    ([#398](https://github.com/GenieClient/Genie5/issues/398)).
  - *On a slow or memory-tight machine*, the Healing window's check for an empathic
    link could time out on an ordinary game line and close the app, even for a
    character who never opened the Healing window. A timed-out check now just means
    "no patient on this line", and the limit goes from 50 ms to 1 second
    ([#399](https://github.com/GenieClient/Genie5/issues/399)).
- **One stray error in a window no longer ends the session** — an error that nothing
  else caught on the interface thread used to close Genie. It is now written to
  `genie_crash.log` (marked `UiThread.Survived`) and the session carries on. If such
  errors come in a burst (more than five in ten seconds), Genie still closes, as
  before, because at that point something is really broken.
- **Presets on the Presets tab do what they did in Genie 4** — most of the presets
  listed in Configuration were saved and shown but never used. They now colour what
  they name, and repaint at once when you change one on the tab, with a picker or by
  typing `#preset`. Thanks @dylb0t ([#406](https://github.com/GenieClient/Genie5/issues/406); [#410](https://github.com/GenieClient/Genie5/pull/410), [#412](https://github.com/GenieClient/Genie5/pull/412), [#414](https://github.com/GenieClient/Genie5/pull/414),
  [#415](https://github.com/GenieClient/Genie5/pull/415), [#420](https://github.com/GenieClient/Genie5/pull/420)).
  - *Text:* `inputuser` colours commands you type, `inputother` commands a script
    sends, `scriptecho` script output and Genie's own messages, and `familiar` the
    Familiar window's text.
  - *Vitals:* `health`, `mana`, `stamina`, `spirit` and `concentration` colour the
    bars on the status strip and in the Vitals panel. The colour is the fill and the
    background is the track.
  - *Map:* the seven `automapper.*` presets colour the map's lines, rooms and labels,
    and `automapper.panel` holds the map background and label text. The **Map
    background** and **Map text** pickers and `#mapper color` set that same preset, so
    there is now one place the colour is kept.
  - *Window chrome:* the seven `ui.*` presets colour the menu bar, the command input,
    the status strip and the AutoMapper Settings window. Left at `Default`, each keeps
    the theme's colour.
  - *Cast bar:* `castbar` colours the spell-preparation bar.
- **Regex and "begins with" highlights colour what Genie 4 coloured** — a Regex
  highlight with capture groups now colours only the groups, not the whole match, so
  highlight files brought over from Genie 4 look right. A Regex with no groups still
  colours the whole match; use `(?:…)` for grouping that should not narrow the colour.
  A BeginsWith highlight now colours the whole line instead of only the matched
  start. Thanks @dylb0t ([#397](https://github.com/GenieClient/Genie5/issues/397), [#400](https://github.com/GenieClient/Genie5/issues/400), [#409](https://github.com/GenieClient/Genie5/pull/409)).
- **`#goto` with automapper.cmd stays in step on timed climbs** — when a server line
  satisfied a `waitfor`, `waitforre` or `matchwait`, the script resumed on that very
  line, before Genie had finished the rest of what the server sent with it. Actions
  then saw the following lines too late, and automapper.cmd could count a room twice
  and send moves for the wrong room. The script now resumes after the whole read has
  been processed, as in Genie 4. Lines that do not come from the server (`#parse`,
  typed input, the mapper's arrival signals) still resume a script at once. Thanks
  @dylb0t ([#433](https://github.com/GenieClient/Genie5/issues/433), [#434](https://github.com/GenieClient/Genie5/pull/434)).
- **Crossing into the next map no longer sends a second `#goto` for the old one** —
  when a move ends on a room that links two maps, Genie now switches to the new map
  in the same step, so `$zoneid` and `$roomid` already name the new zone when a script
  reacts to the arrival. Before, travel.cmd and uber.cmd could read the old zone and
  loop, as on the Faldesu River crossing. Genie also follows the link when the room
  you land in is missing from the current map but present, by title, in the linked
  one. Thanks @dylb0t ([#426](https://github.com/GenieClient/Genie5/issues/426), [#429](https://github.com/GenieClient/Genie5/pull/429)).
- **`#goto` to the room you are already in answers `YOU HAVE ARRIVED!`** — with
  automapper.cmd installed it used to say nothing, and scripts that wait for the
  result of every `#goto` took the silence for a failed move: they retried, reset the
  mapper and made random moves. Thanks @dylb0t ([#427](https://github.com/GenieClient/Genie5/issues/427), [#430](https://github.com/GenieClient/Genie5/pull/430)).
- **The room's "You also see" line is no longer indented** — the game sends that line
  with two leading spaces, and Genie 4 removed them before scripts saw it. Genie 5
  kept them, so a script matching `^You also see` never matched and could wait
  forever. Other indented lines keep their spacing. Thanks @dylb0t ([#413](https://github.com/GenieClient/Genie5/pull/413)).
- **A script that sends `quit` or `exit` stays logged out** — auto-reconnect is
  skipped after you quit on purpose, but only a typed `quit` counted. A script's
  `put quit` did not, so Genie logged the character back in when the link dropped.
  Every command sent to the game is now checked, whatever sent it. Thanks @dylb0t
  ([#419](https://github.com/GenieClient/Genie5/issues/419), [#421](https://github.com/GenieClient/Genie5/pull/421)).
- **Right-click inside a window in windowed mode opens the window's menu** — Clear,
  Time Stamp, Name List Only and Close Window were only reachable in docked mode. In
  both modes, right-clicking on text now opens the full menu rather than a lone Copy.
  Thanks @dylb0t ([#403](https://github.com/GenieClient/Genie5/issues/403), [#417](https://github.com/GenieClient/Genie5/pull/417)).
- **Edit ▸ Configuration opens at once** — on a slow machine it could freeze Genie
  for many seconds before the window appeared. The window now shows first and fills
  the tab you are looking at; the other tabs fill in the background or when you pick
  them. Thanks @dylb0t ([#402](https://github.com/GenieClient/Genie5/issues/402), [#416](https://github.com/GenieClient/Genie5/pull/416)).
- **The cast bar and the rested-EXP gauge fit the hands strip** — both were drawn
  wider than their frames and thinner than the boxes beside them. Thanks @dylb0t
  ([#405](https://github.com/GenieClient/Genie5/issues/405), [#420](https://github.com/GenieClient/Genie5/pull/420)).
- **EXP, maps and appraisals line up on Linux, and the Mono font is a setting
  again** — the game's column-aligned output was drawn in a fixed font list that
  names no font a stock Linux has, so it fell back to a proportional font and the
  columns drifted. A fresh Linux install drew all game text that way too. A font
  setting can now be a list, such as `Cascadia Mono,Consolas,Courier New,monospace`:
  Genie uses the first font in it that is installed, and `monospace` asks the system
  for its monospace font. **Edit ▸ Display Settings** has Genie 4's **Mono font**
  back, with a **Mono font size** (0, the default, uses the window's size). The font
  pickers show the font a list really uses, preview each font, and OK keeps the
  whole list unless you pick a different font. The dialog also scrolls and can be
  resized, so OK and Cancel stay on a small screen. Windows and macOS look as
  before. Thanks @dylb0t ([#395](https://github.com/GenieClient/Genie5/issues/395), [#422](https://github.com/GenieClient/Genie5/pull/422)).

## 💡 Notes
- **Stable and beta channels** — until now every build was a pre-release, so Genie
  followed the **beta** channel. From 5.0.0 there are two kinds of release. *Stable*
  releases are numbered like `5.0.1` or `5.1.0`. *Pre-releases* are test builds of the
  next stable release, numbered like `5.1.0-beta.1`. The **Channel** box in **Help ▸
  Check for Updates** picks which you get: **stable** offers stable releases only,
  **beta** offers both. **This update moves every install to the stable channel once.**
  If you want the test builds, set **Channel** back to **beta** after updating; that
  choice is then kept.
- **Room titles, links and URLs now take their colours from presets** — Genie 5 no
  longer paints any game text with built-in colours of its own. Bracketed room titles
  used to be light blue; they now use the `roomname` preset, whose stock colour is
  orange (`#FF8000`), as in Genie 4. **If you want the old look back,** type
  `#preset roomname #90A8F0`, or pick the colour on the **Presets** tab in
  Configuration. Game-command links and web links have their own presets too, `link`
  and `url`, so they can be recoloured the same way. Thanks @dylb0t
  ([#408](https://github.com/GenieClient/Genie5/pull/408)).
- **The vitals bars change colour** — their stock colours are now Genie 4's: maroon
  health, navy mana, green stamina, purple spirit and navy concentration. Saved
  presets that still held Genie 5's old stock values are moved to the new ones once;
  a colour you picked yourself is left alone. To change a bar, edit its preset on the
  **Presets** tab, or type for example `#preset health Red`. Themes carry their own
  bar colours and write them into the presets when you pick the theme ([#412](https://github.com/GenieClient/Genie5/pull/412)).
- **Display Settings has three echo colours instead of one** — **Typed commands**,
  **Script commands** and **Echoes & messages**. They edit the `inputuser`,
  `inputother` and `scriptecho` presets, so the dialog, the theme editor and the
  Presets tab all show the same colour ([#410](https://github.com/GenieClient/Genie5/pull/410)).
- ⚠ **Behaviour change: `waiteval` waits for a change, as in Genie 4** — a `waiteval`
  whose condition is already true when the script reaches it no longer continues at
  once. It waits until a variable in the condition changes and the condition is then
  true. This fixes automapper.cmd stalling for five minutes on the Himineldar Shel ice
  road. **If a script of yours relied on falling straight through,** it now waits, with
  no timeout. Before, this continued at once if the character was already standing:

  ```
  waiteval $standing = 1
  ```

  After, check first and wait only when the condition is false:

  ```
  if ($standing != 1) then waiteval $standing = 1
  ```

  At `#debug 2` or above, a `waiteval` that starts with its condition already true
  echoes that it is waiting for a change.
  ([#428](https://github.com/GenieClient/Genie5/issues/428))

---

# Genie 5 — v5.0.0-beta.9.10.1

**"Second Pass"** — a small fixes release. Right-click in the Healing window now transfers
outside wounds and scars as well as inside ones, the Mobs panel's ignore list scrolls
instead of pushing its controls off the panel, the game's mana pulse no longer shows up
as an unknown tag, and on the experimental editor renderer Find opens the editor's own
search panel.

## ✨ New
- **Find on editor-renderer windows opens the editor's search panel** — on a game or
  stream window drawn by the experimental editor renderer (`#config useeditorgamewindow`
  or `useeditorstreamwindow`), Ctrl+F, Cmd+F on macOS and the window menu's **Find…**
  all open the editor's own search panel, with live match highlighting through the
  scrollback, a match count and regex / match-case / whole-word toggles, instead of the
  plain in-window Find bar. Windows on the standard renderer keep the Find bar, and a
  macro bound to Ctrl+F still takes precedence. **If you use the editor renderer on
  Windows or Linux:** Ctrl+F on those windows now opens the panel rather than the bar.
  Thanks @simtel12 ([#258](https://github.com/GenieClient/Genie5/pull/258)).
- **Right-click transfers outside wounds too** — in the Healing window, right-click on a
  wounded part of a patient sends DragonRealms' `transfer` for that figure's wound type:
  `transfer <patient> <part>` for an outside wound, `transfer <patient> internal <part>`
  (plus `scar`) for an inside one, and `transfer <patient> <part> external scar` for an
  outside scar. In the Overlay, the part's worst wound on any axis is the one transferred,
  and the wound card's **Transfer** button and its tooltip now cover every axis. Where the
  game's own injuries dialog marked the part transferable, its command still wins.
  ([#375](https://github.com/GenieClient/Genie5/issues/375) follow-up)

## 🐛 Fixes
- **Mobs panel: the ignore list scrolls** — once the list grew past a handful of patterns
  it took the whole panel, pushing the Add box and **Restore defaults** below the window.
  The list now scrolls in place (about eight rows) and the editor's controls stay reachable.
- **Mana pulse is no longer an unknown tag** — DragonRealms sends a `<pulse mana="1"/>`
  that no client handled, so **Report XML Gap** (`#audit xmlhunting`) drafted a
  coverage-gap issue on every pulse. It is now read as a typed event and leaks no text
  ([#379](https://github.com/GenieClient/Genie5/issues/379)).

---

# Genie 5 — v5.0.0-beta.9.10

**"Bedside Manner"** — an Empath release. The Healing window now draws the same body as the
Injuries window, as four figures or one overlaid figure, and gains bulk-take options,
partial takes and patient link messages.

## ✨ New
- **Body figures in the Healing window** — choose **Four figures** (fresh outside,
  fresh inside, scar outside, scar inside) or **Overlay** (every wound on one body:
  outside wounds on a part's edge, inside wounds in its centre, scars striped). Colour
  deepens as a wound gets worse on DragonRealms' 13-step scale. In Overlay, clicking a
  part lists its wounds with a **Take** button for each.
- **Bulk-take options** — **Take Minor**, plus **Include internal**, **Include scars**,
  **Half on major** and **Leave bleeders** for Take All and Take Minor.
- **Partial takes** — pick **all**, **most**, **half** or **some** before clicking a part.
- **Patient link messages** — when a game line matches one of your patterns (the
  empathic-link line by default), that patient becomes the target. Nothing is sent.
- **Poison and disease** — gangrene and oozing sores now count as disease, and more
  than one poison shows as "Poisoned ×2".
- **Choose which script files to update** — every row on the **Scripts** tab of
  **Help → Check for Updates** has a **Files…** button that lists each new or changed
  file with an **Update** and an **Ignore** box. **Update Selected** pulls only the
  ticked files; **Ignore** is remembered per source, so a script you have customised is
  skipped by Check, Update and the start-up auto-update from then on, and **Save
  Ignores** keeps the list without pulling anything.
- **"This character only" in Inventory View** — the catalog is shared across your
  characters, so another character's items used to show under the one you are logged in
  as. A toolbar box (off by default) limits the tree to the connected character, with a
  hint when that character has no scan yet.
- **Rested EXP bar** — a green / yellow / red gauge at the right end of the Hands
  Strip showing how much 3x learning time you can still spend. Green: bonus learning is
  on. Yellow: under an hour left. Red: none (an empty bank, or this cycle's allowance is
  used up). The bar follows whichever of *banked* and *usable this cycle* runs out first,
  and hovering it explains all three numbers in plain words. Toggle it under
  **Window → Rested EXP Bar** (off by default). Once on, it appears when the game sends
  a rested-EXP line, so accounts without rested EXP never see it.

### ⚠️ Rested EXP bar — known limits
The bar's full-scale mark is fixed at **6 hours**, the Premium bank size, because Genie
doesn't yet know your account type. Until that is added:
- **Standard accounts** (4-hour bank) will see the bar sit lower than it should; the
  colours and the hover text still read correctly.
- **Platinum instance** (8-hour bank) will fill the bar at 6 hours.
- **Death's Sting** (rested EXP disabled after an unassisted depart) is not detected
  yet, so the bar may stay green while the bonus is off.

What would make the bar fully trustworthy: reading the account tier at login (the game
login already reports whether the account is Premium; `ltb info` also reports it),
detecting the Platinum instance from the session's game code, and a setting to pick the
account type by hand for anyone Genie can't detect.

## 🐛 Fixes
- **AutoLog with two copies of Genie open** — a second copy logging the same character
  now writes to a numbered file (`…_2.log`) instead of stopping logging
  ([#380](https://github.com/GenieClient/Genie5/issues/380)).
- **`#mapper reset` reloads the zone even with Record on** — as long as nothing is
  unsaved. A script that switches Record on at launch (uber.cmd does) used to block
  every reload for the whole session, so a map that went stale after a ferry or a
  portal never recovered and travel scripts looped for hours. The reload is refused
  only when Record has added rooms or links you have not saved; the Save button's
  "unsaved" state now also tracks what Record adds, and a reload clears it.
- **Inventory View scan with TABLEINV on** — with `TOGGLE TABLEINV` on, `inventory
  list` prints the spreadsheet table instead of the "You have:" list, so `/iv scan`
  sat in "Start" until its 45-second timeout and saved nothing. The scan now notices
  the table view, switches to the standard view for the scan, and switches back when it
  finishes or is abandoned. If the game keeps answering with the table, the scan stops
  with a hint instead of flip-flopping.
- **`#config rubypath` works again** — Genie 4's name for the Lich Ruby path is now
  an alias for `lichruby`, on both set and get
  ([#383](https://github.com/GenieClient/Genie5/issues/383)). Thanks @digitalnyc1
  for the fix and @mrhoribu for the report.

---

# Genie 5 — v5.0.0-beta.9.9.1

**"After Hours"** — a small fixes release. The Injuries panel reads nerve damage and
tail wounds from `health`, the DragonRealms injuries dialog now wins over the health
text when they disagree, a session left open past midnight rolls to the next day's
log, and Cross-Zone Connections loads again.

## ✨ New
- **Tail in the Injuries panel** — DragonRealms' injuries dialog never reports the
  tail, so Genie reads it from the `health` summary. The panel has a Tail cell in both
  the grid and figure layouts (the sprite is a placeholder for now).

## 🐛 Fixes
- **Nerve damage shows in the Injuries panel** — the `health` summary words it as "some
  minor twitching", "slight numbness in your arms and legs", "difficulty controlling
  actions" and so on; Genie only recognised six older phrases, so none matched. The ten
  current phrases are now read, and a line with several keeps the worst.
- **The server's injuries dialog wins over the `health` text** — the two used to
  overwrite each other, last one in. The dialog's reading now stays; `health` can only
  clear a region it no longer names (the stale-after-death case), refine wound versus
  scar, or fill a region the dialog never reported. If the injuries dialog sends a
  region the panel has no cell for, **Report XML Gap** offers a redacted issue draft.
- **AutoLog rolls over at midnight** — a session left open past local midnight kept
  writing to the previous day's log file. It now switches to the new day's file on the
  next line. (A report of a log that stayed empty after a reconnect is still being
  looked into — [#380](https://github.com/GenieClient/Genie5/issues/380).)
- **Cross-Zone Connections loads again** — the starter file shipped with a comment that
  is not valid XML, so the editor came up empty. Thanks @digitalnyc1
  ([#381](https://github.com/GenieClient/Genie5/pull/381)).

---

# Genie 5 — v5.0.0-beta.9.9

**"Return Trip"** — a mapper release. Portals that take you back to wherever you
entered finally route correctly, the map editor can add a room and connect two rooms
by hand, the Cross-Zone Connections editor picks zones and rooms from lists, Record
starts off every session, and a batch of fixes stops the mapper losing links and
mixing up identical rooms.

## ✨ New
- **Add Room Here and Link to… in the map editor** — in edit mode, right-click an
  empty spot to drop a room by hand, then right-click a room, choose **Link to…**
  and click the room it leads to. A small dialog asks for the command (`west`,
  `go oak door`, `climb wall`) and can add the way back; a compass command fills in
  its opposite. Together they let you add a room you cannot walk to (a border room,
  a secret exit) and connect it, then **Save**. Until now rooms and links only came
  from walking them with Record on.
- **Pick zones and rooms in Cross-Zone Connections** — the From/To zone fields are
  dropdowns of the maps in your Maps folder (with an **Add zone…** entry for one
  that is not there yet), and the From/To room fields suggest that zone's rooms by
  number or title. Typing a value by hand still works.
- **Return portals** — a Cross-Zone Connection can be marked as a return portal, for a
  portal like Fang Cove's EXIT portal that takes you back to wherever you entered (the
  Crossing, Shard, …). Genie remembers the room you stepped through a portal from when
  you enter a zone, and `#goto` only plans the return portal when that origin is known;
  arriving by boat or on foot forgets it. `#mapper portal` shows what is remembered and
  `#mapper portal clear` forgets it. The origin is not kept across a restart.

## 🔄 Changes
- **Record starts off every session** — the mapper's Record toggle (`#config automapper`,
  "Auto-create new rooms") is no longer saved. Genie always launches with it off, so a
  forgotten Record can't keep editing your maps from one day to the next. A script (such
  as `uber.cmd`) or you can still switch it on for the session; settings.cfg keeps
  `automapper False`.

## 🐛 Fixes
- **Walking through a room no longer rewrites that room's return exit** — with
  auto-create (record mode) on, stepping from A into B also pointed B's opposite
  exit back at A, overwriting a real link whenever the exits are not mirror
  images (common in society halls and town squares). That was the main way map
  links such as the Forging Society's went missing mid-session. The return link
  is now only filled in when that exit has no destination yet.
- **Crossing a map boundary lands on the right one of two identical rooms** — stepping
  from one map into another could place you on the wrong twin (the Crossing's two
  "The Strand, Sandy Path" rooms), after which a script planned its next move from the
  wrong room and failed. The room you just came through now settles which one it is.
- **Record mode no longer stamps a server room id from a weak guess** — a guess between
  twin rooms used to write the game's room id onto the wrong one, which then steered
  every later match (the two Strand rooms ended up with each other's ids). Ids are now
  only stamped from a trustworthy match, and never from a stale one.
- **A shortened move command still follows its arc** — `go portal` now finds the arc
  `go exit portal`, and `go port` finds `go meeting portal` (when only one arc fits),
  instead of falling back to a guess.
- **Map links an earlier build damaged now heal as you walk them** — a link whose
  destination is clearly the wrong room (a different title, or a room the server
  has shown is another one) is corrected when you step through it into a room
  the map recognises uniquely. Reloading the zone (or `#mapper reset` with record
  mode off) always brings back the links as saved on disk.

---

# Genie 5 — v5.0.0-beta.9.8

**"Mapped Out"** — a small, fixes-only release. The mapper stops losing its own
links mid-session, `#mapper reset` can recover them, Update/Repair Maps work
again, and a coloured `#echo >window` keeps its colour.

## 🐛 Fixes
- **Map links no longer vanish mid-session, and `#goto` stops failing for it** —
  with auto-create (record mode) on, a wrong room match in a run of
  similar-looking rooms could overwrite a good map link. The link then
  disappeared from the map and routes through it failed ("destination not
  found", `#goto` going nowhere) until the zone was reloaded from disk. An
  existing link is now only retargeted when the game's own room id confirms
  the room; a refused overwrite is logged under `#config mapperdebug`.
- **`#mapper reset` also reloads the zone from disk** — it used to only
  re-resolve your location, so a link already lost stayed lost. It now
  restores them and clears what the mapper learned about room ids during the
  session. While record mode is on it skips the reload, so rooms you have not
  saved are kept; `#mapper save` then `#mapper load` does it by hand.
- **Update Maps and Repair Maps are clickable again** — both stayed greyed out
  for the whole session because the mapper checked for its map store before it
  was attached. A failed zone-index scan is now reported in the Mapper status
  instead of leaving it on "Waiting for zone index".
- **The Connect dialog's TLS checkbox no longer overlaps the character status
  line** in Direct (SGE) mode.
- **A coloured `#echo >window` keeps its colour** in stream windows and
  custom windows, instead of coming out in the window's default colour.

---

# Genie 5 — v5.0.0-beta.9.7

**"Healing Hands"** — the release where an Empath can finally work from one
window. The Healing panel shows each patient's wounds, takes and transfers on
a click, and folds in the injuries dialog DragonRealms sends. Around it: the
built-in script editor, `#shunt`, per-window logs, system voices for text to
speech, faster startup, and a long run of Genie 4 script-engine parity fixes
that stop community scripts quietly doing the wrong thing.

## ✨ New
- **Healing window for Empaths** — per-patient body diagrams on the full
  13-step scale, click-to-heal, Take All and spell buttons. Genie 4's Crutch
  `GCTextBox*` variables carry over. The patient's HEALTH bar, **Transfer Vit**
  and **Re-Link** now live in the window's header, parts DragonRealms marks as
  transferable carry a small marker, and a right-click sends the transfer
  (a wounded part of another patient transfers the internal wound too). Left
  click still takes; right-click on yourself does nothing, and off the tiles
  the window menu still opens (#263, #375).
- **Another character's injuries fill in without asking** — the empath's
  patient window no longer prompts the first time it is seen; the Healing
  window shows its content, and the dialog stays listed under **Window ▸ Server
  Dialogs**. A reading from your own `touch` fills in any part DragonRealms
  left blank, so a patient with only external wounds no longer reads "No
  injuries" under a touch that listed three.
- **Built-in script editor** — `#edit`, Script Manager ▸ Edit and the Script
  Bar ✏ open an in-app editor with `.cmd` / `.js` colouring, Ctrl+S and
  Ctrl+F, and prompts for unsaved changes and edits made outside Genie.
  `#config externaleditor on` keeps your own editor (#243).
- **`#shunt`** — send matching lines to a named window, moving or copying them.
  Classes, a **Shunts** tab and live reload are included (#248).
- **Per-window logs** — `#windowlog` with filename templates and per-rule
  timestamps. `#windowlog defaults` rebuilds the Genie 4 Window Logger layout
  (#270).
- **`/spellinfo`** — spell lookup by name, abbreviation, guild, mana or a
  stacked query, from a nightly Elanthipedia feed (#267).
- **System voices for text to speech** — SAPI5 (David, Zira, Ivona 2), macOS
  `say` and Linux speech-dispatcher / espeak-ng, alongside Piper, in one voice
  list (#368).
- **`#img` / `#image`** — Genie 4's image output, inline in the game window,
  in a named window or in Portrait (#361).
- **Conversation and Group windows** — hidden by default. Streams Genie does
  not know now show in the main window as `[id] …` instead of vanishing (#260).
- **Faster startup** — builds are precompiled (ReadyToRun). The window opens
  about 40% sooner, and downloads are about 26 MB larger (#288).
- **Hide Title Bar** for a window docked alone in its frame (#299), a **Presets
  tab** of its own in Configuration (#304), and a **scope split** for
  Variables, Classes and Windows — a per-character layer over the shared set,
  with instant restore of the shared twin (#315).
- **Layout ▸ Type-Ahead Counter** hides the pips on the command bar. Type-ahead
  tracking keeps running while they are hidden.
- **Keep Visible for the roundtime badge now rides on saved layouts**, next to
  the badge's position. A layout saved before this leaves your current choice
  alone.

## 🐛 Fixes
- **Script functions take Genie 4's adjacent arguments** — Genie 4 lets the
  commas between a function's arguments be left out, and community scripts
  rely on it: `replacere("%x", "\|+" "|")`, `matchre("%v" "(?i)left")`. Genie 5
  dropped the second literal and returned an empty string, which wiped lists
  (critter lists, wait lists, player lists) and sent the gem seller round in
  circles on an emptied variable.
- **`%name(...)` is array indexing only for an integer index** — a regex group
  straight after a variable, as in `\b%IgnoreAdjectives(%MYWEAPONS)\b`, was
  swallowed, turning the pattern into match-anything and the script's `gosub
  GET $1` into a bare `get`. The parentheses are now consumed only for a number.
- **`$gvar = value` sets the global again** — the load-time rewrite emitted a
  line the script engine treats as a comment, so the assignment vanished
  (a regression in the #247 rewrite).
- **Script math** — `log()` is base-10, as in Genie 4 (use `ln()` for the
  natural log), and `sin` `cos` `tan` `arcsin` `arccos` `arctan` exist
  (radians). `matchre()` now updates `$argcount`, and `#wait` / `#event` read
  `0.5` the same way on comma-decimal locales instead of as `5`.
- **Record mode no longer files a teleport into the zone you just left** — a
  `go moongate` counted as a walk, so the mapper created an orphan room in the
  old zone rather than switching zones.
- **A fresh install now asks where to keep its data** — the crash logger
  created a `Config` folder before anything else ran, which the first-run
  check read as "already set up", so every new install silently took the
  user folder. A portable copy's crash log now stays beside the portable data
  instead of in the installed Genie's folder.
- **A bespoke server dialog no longer draws the generic grid underneath** — the
  empath injuries window printed each body-part label and transfer link across
  its sprites (#374).
- **Healing reads what DragonRealms actually sends** — a patient's `touch`
  arrives on the familiar stream and was never read, a touch block that ended
  on a prompt stayed open and swallowed later lines (so a stray "poison" could
  mark the patient poisoned), and a dead patient's vitality, printed as a
  negative loss with a "215% remaining" line, left the panel at "Vitality —".
  All three are read now.
- **Right-click on a Healing tile transfers** instead of opening the window
  menu with nothing sent.
- **Speech stays in the game window after the Conversation rewrite** — a saved
  `IfClosed='conversation'` on Talk or Whispers becomes Main, not Log, which is
  where that speech showed before. A saved layout from before the upgrade no
  longer loses "You say" from the game window.
- **Windowed mode keeps your layout both ways**, and child windows stay inside
  the frame (#363, #364). New plugin windows no longer land beside
  Atmospherics (#305), and an Auto Log file that cannot open no longer aborts
  the connect.
- **Reset Layout's tooltips** now describe the reset the command really runs.

## 🔧 Under the hood
- **The parser stops re-copying its buffer for every tag** — each fed chunk is
  scanned with a cursor, and the last fixed regexes and locks are converted
  (#285, #286). Behaviour is byte-identical on a 17 MB recording.
- **Every build ships ReadyToRun**, and the CI size guard is restated for it
  (#288).
- ⚠ **Behaviour changes:** a saved `IfClosed='conversation'` becomes Main once
  (what it did before the upgrade, so no visible change); Global-only window
  settings save to the shared file; the display filters run after
  substitutes and gags; Piper labels are shorter and `#tts use` takes the
  whole name; and a script that used `log()` as the natural log needs `ln()`.

---

# Genie 5 — v5.0.0-beta.9.6

**"Well Placed"** — the release where the windows DragonRealms sends you
learn where they belong. Server dialogs get a settings page, honour the
placement the game suggests, can sit beside any window you name, and the
ones that rendered as bare sprite names — Friends & Enemies, another
character's injuries — now read as what they are. Around that: a large
batch of script-engine parity and durability fixes from the community
issue sweep, map spoiler settings, a one-click map repair, and the dock
finally remembering where you left every panel.

## ✨ New
- **Server dialogs: a settings page, placement hints and "Beside another
  window"** — **Configuration ▸ Layout ▸ Server Dialogs** lists every answer
  you have given a dialog for the selected profile: change where it goes,
  toggle auto-open, or Forget it. Edits apply to the live window at once.
  "Where DR suggests" now actually reads the hint DragonRealms sends —
  `right` docks right, `left` docks beside Room, `center` and `detach` float
  centred at the game's declared size, and the bank's `force-center`
  re-centres on every open — and a new "Beside another window" mode opens a
  dialog as a tab right after any window you pick, docked or floating. Once
  you move a dialog, your placement wins. `#config serverdialogs on|off` is
  the master switch, and **Window ▸ Server Dialogs** reopens any dialog seen
  this session (#156).

- **Dialogs that used to show sprite names now show their content** — Friends
  & Enemies opened as the word "crossFace" once per friend with no names;
  the name and demeanor rows were controls the renderer did not know. Another
  character's injuries (the empath view) listed fifteen body-part image names
  with "Injury1" links; it now draws the same sprite grid as the Injuries
  panel, with an injured part's transfer command as a button. `<image>`,
  `<skin>` and `<link>` controls render instead of producing blank rows, and
  spell-choose stream boxes take the game's declared height with their links
  clickable (#341, #342, #345).

- **Map labels are editable, as in Genie 4** — in Edit mode, click a
  landmark label to select it (white on blue, like Genie 4), drag it into
  place with the same 10px snap as rooms, rename it or type an exact
  "x, y, z" in the new **EDIT LABEL** panel, and remove it with Delete, the
  panel's Remove, or the right-click menu. **+ Label** on the toolbar drops a
  new label beside your room; **Add Label Here** on the right-click menu
  drops one where you clicked. A plain click never moves a room or label —
  only a real drag does — so selecting an off-grid room no longer re-snaps it.

- **Room tags can finally be written** — `#goto @bank` has walked to the
  nearest room tagged `bank` since the tags extension shipped, but nothing
  in the app could tag a room. Now: a **Tags** field in EDIT ROOM
  (`bank|moongate`), `#mapper tag add <tag>` / `remove <tag>` / `list` on the
  room you stand in, `#mapper tags` for the whole zone, and tags show in the
  hover badge as `@bank`. A tag added by command is routable at once and is
  saved straight to the zone file. Genie 4's `#automapper note <text>` is
  here too as `#mapper note <text>` (append a `#goto` note to the current
  room) and bare `#mapper note` (list the zone's notes).

- **`{display:command}` inline click links** — Genie 4 turns any output text
  containing `{display:command}` into a clickable link, anywhere on the line
  and as often as it appears, so `echo Go {north:north} or {south:go south}`
  shows two links on one line. Genie 5 had only the whole-line `#link`.
  Both `#echo` and script output now honour the markup (#362).

- **`#scriptcheck <name>`** — parses a script exactly as a start would (same
  path resolution, include folders and inline-if normalisation) and reports
  every problem with file and line, without running a line of it. Vetting a
  large old script no longer means walking every branch in game (#239).

- **Map spoiler settings** — `#config showmapspoilers off` hides secret exits
  from the map canvas and the exit lists, and `#config avoidmapspoilers on`
  keeps `#goto` from routing through them, so a new character can use the
  community maps without being handed every discovery. Display and pathfinder
  only; the map files are untouched (#254).

- **Repair Maps** — a full re-download that undoes the damage earlier builds
  did through the lossy map round-trip. An ordinary Update Maps skips any
  zone whose upstream copy is unchanged, so it could never revisit a damaged
  file that was already current. **Maps ▸ Repair Maps (full re-download)…**
  re-fetches every zone and keeps your own edits — exits, notes, colours,
  server ids (#352).

- **Genie 4 saved `.layout` files import** — the importer handled the rule
  files and settings but walked past Config/Layout, so a long-time user's
  saved arrangements were lost. They come across as windowed-mode layouts,
  the same shape as the Heirloom built-in, with every bar Genie 4 recorded:
  each bar's position and visibility and Magic Panels. Genie 5's vitals strip
  follows Genie 4's health bar rather than its text status strip (#319).

- **Every panel reopens floating if that is where you left it** — a panel
  dragged out to its own window, sized and positioned, came back at the
  dock's default placement on every reopen. Float geometry is now remembered
  per panel, server dialog windows included, and the Script Manager can open
  as a window (#359).

- **Dock Top / Dock Bottom for the Icon, Health and Script bars** — Genie 4's
  Layout menu let all three bars sit at either end of the window; Genie 5
  pinned them. The Script Bar's parent item is also a show/hide toggle
  (#349, #357). **Every bar rides on a saved layout, as in Genie 4** — the
  Icon, Health and Script bars' positions and visibility and Magic Panels are
  saved with the layout and restored when you load it, so a character's
  startup layout brings its bars with it. A layout saved before this release
  leaves your current bars alone.

- **"Always show scrollbars"** — Avalonia's scrollbars shrink to a thin line
  when idle and expand on hover, a small target acquired twice, unreliable
  with a trackball or a tremor. A global toggle keeps them at full width:
  Display Settings ▸ General, or `#config alwaysshowscrollbars on` (#365).

- **The roundtime badge can stay put** — it only existed during roundtime, so
  the command box (or the hands strip's L/R/S row) jumped sideways every time
  roundtime started and ended. **Layout ▸ Roundtime Position ▸ Keep Visible**
  pins it in place: dimmed at `0.0s` between roundtimes, full red during one.
  Off by default, so nothing moves on upgrade.

- **The Window menu lists script windows apart from plugin windows** —
  windows a script made with `#echo >name`, `#link >name` or `#window` were
  indistinguishable from a plugin's in one Plugin Windows list (#367).

- **`#config scriptdebugwindow <name>`** routes `[dbg:N]` script trace lines
  to a window of your choosing instead of interleaving them with game text
  (#366).

- **`$scriptlistactive` / `$scriptlistpaused`, and `#script` over a list** —
  the running scripts split by state, and `#script pause|resume|abort` over a
  space-separated list, so a bulk-control script no longer has to loop
  (#247).

- **Substitutes: per-rule whole-words-only, and `$globals` in the
  replacement** — a substitute for `take` no longer rewrites the inside of
  `mistake` without you writing `\b` into the pattern, and a replacement can
  carry `$charactername` or `$roomid` resolved at match time (#245, #246).

- **The Genie 4 `@` caret and `\x` command-bar directives** — `@` in sent
  text places it in the command input with the caret at the marker, `\x`
  clears the input first, `\@` is a literal. Genie 5 sent all three to the
  game verbatim (#348).

- **`perceive health` is parsed** — the `<patient>'s injuries include` block
  now feeds the Injuries panel, which is a richer source than the injuries
  dialog on every axis: any patient, full severity, every reading (#277).

- **`#config tracesends`** names every outgoing command and where it came
  from — typed, script, alias, trigger, plugin — so a phantom "Please
  rephrase that command" finally has something above it to explain it (part
  of #306).

- **The Objects window can hide its top bar** — the same **Show Config Bar**
  item the Experience window has, now on the Objects window's right-click
  menu. Unticking it hides the `OBJECTS (n)` header row and its Creatures
  checkbox and gives the row to the list, which is the difference between
  seeing three items and four in a short panel. Pure display: the creatures
  setting behind the hidden checkbox keeps applying, and it stays reachable
  as `#config objectscreatures on|off`. The bar's own state persists as
  `#config objectsconfigbar`.

- **The Updates dialog says what changed** — hover a Scripts or Maps row's
  status to see which remote files are new or changed before you pull them.

- **The Text-to-Speech tab has a voice folder picker, an Install button and
  a visible offline banner** — it pointed at commands for both setup steps
  while offering a control for neither (#369).

## 🐛 Fixes
- **The Mapper's DETAILS panel opens on hover and stays open** — hovering the
  collapsed strip flickered the panel open and shut about ten times a second
  instead of sliding it out: opening the panel removed the strip from under
  the pointer, the hover dropped, the panel closed, and the strip's return
  started it over. The strip now stays put beneath the open panel. Also, a
  floated panel draws its own title bar, and on Windows the outer 8 px of
  such a window are the invisible resize grip; floats now keep their content
  clear of it (the same band was eating the outer third of every float's
  vertical scrollbar), and the strip can be tapped to pin the panel open —
  the way in for touch and pen, which never hover.

- **The map draws rooms where their authors put them** — Genie 5 rounded
  every room to a 20px cell before drawing it, but the community maps are
  drawn on Genie 4's 10px grid: 623 of the Crossing's 1,060 rooms sit on an
  odd ten, and rounding stacked them onto their neighbours (the four
  Goldstone Square / Arboretum rooms drew as one square; 4,043 rooms across
  64 zones were affected). Rooms now project straight from their stored
  pixels, as Genie 4's 9px boxes scaled to the zoom, so a 10px street is a
  row of touching squares instead of a pile. Dragging a room in edit mode
  writes the pixel back with Genie 4's 10px snap, so a moved room stays on
  its street rather than jumping to the nearest 20px cell.

- **Map labels sit where they were placed, and never clip** — the landmark
  text ("Bakery", "Northeast Gate") was anchored half a cell up and left of
  its true spot, because rooms were centred in their cell and labels were
  not, and the canvas was sized from rooms alone so any label past the
  outermost room lost its tail. Labels now share the rooms' origin exactly
  and count toward the canvas size, and their font scales with the map like
  Genie 4's instead of a fixed 10px.

- **`%list.length` and bare `%var = value` lines work as they do in
  Genie 4** — `.length` resolved a variable of that literal name instead of
  counting the list, so `cyclic.cmd`'s loop silently skipped its last
  element; and a line starting with a sigil was sent to the game as a
  command instead of being treated as an assignment — ten of them in
  `lumberjacking.cmd`. Both failed quietly, which is why neither had ever
  been reported.

- **A `.cmd` script no longer dies at its first `<% %>` block on a cold
  start** — the JavaScript bridge's own setup ran under the 250 ms
  wall-clock budget meant for user code, so a slow first start threw before
  the script had produced any output.

- **`genie.put("#…")` from JavaScript runs the meta-command** instead of
  sending `#var x 1` to the game server literally. A `.js` script can now set
  a `#var`, start a script, `#goto`, or toggle a class.

- **An action's `put` no longer rewinds the script** — a send from an action
  body while the script's own command was still in flight was silently
  dropped and the script stepped back a line.

- **Container contents get their own window** — DragonRealms sends a
  container's contents as bare `<inv>` elements, and the parser folded every
  one into My Inventory: in a recorded session, 1,091 backpack lines mixed
  into the worn-items list (#336).

- **Charged spells keep their time left in Active Spells** — "Stellar
  Collector 5% charged" showed no duration because the charge rule kept only
  the percentage (#301).

- **A lost `</left>`, `</right>` or `</spell>` no longer swallows all game
  text** — one close tag dropped at a TCP boundary hid everything until the
  next hand change. The loss is now bounded to one message.

- **Curly quotes, dashes and accented names survive a socket read boundary**
  — each 8 KB chunk was decoded on its own, so a multi-byte character split
  across two reads became replacement characters (#280).

- **A news category number too large to parse no longer drops the
  connection.**

- **The built-in walker never routes through a `script <name>` arc** — the
  Astral Plane map moves between pillars with `script apmove` arcs, and a
  planned route through one sent the literal text to the game and stalled
  (#253).

- **The status bar keeps showing where your character is while you browse
  the map** — two subscribers disagreed about the browse-hold (#273).

- **A floor you are not on is drawn as a map, not a grey grid** — standing in
  a room the community map places on another floor (Crossing's Tatting Street
  and Riverlace Lane sit on a one-floor inset) switched the canvas to that
  floor and painted every room on the main floor as an opaque grey box with no
  paths, stubs or labels. Off-floor rooms and their paths now draw in Genie 4's
  white ghost colour, so the main floor stays readable under the one you are
  on; `automapperalpha` still fades it and 0 still hides it.

- **The map legend lists only what is on the floor you are looking at** —
  the fixed seven-row key showed "Climb" on zones with no climb arc and had
  no row at all for coloured rooms, the ghost floor or the edit selection.
  The key is now built from what the canvas actually draws: coloured rooms
  get a filled swatch with their meaning from the community Maps repo's
  colour key (shop, guildleader, water, mining, PC housing, and so on), a
  colour the repo does not define is listed by its hex rather than given a
  made-up meaning, and rings, ghost floor and line types appear only when
  present. A flat zone with plain rooms gets a two-row key.

- **A script's moves now inform the automapper** — the mapper credits each
  new room to the last command sent, but only typed, macro, trigger and alias
  sends reached it; a script's `put` did not. So a move the game refused
  stayed pending until a script moved you, the arrival was credited to the
  refused move, and record mode drew a phantom exit pair between the two
  rooms. Script-driven walks also get proper direction context now.

- **`obs sky` no longer stops at the first cloudy line** — the Time Tracker
  treated any unparsed line as the end of the block, so only about half the
  bodies were ever captured (#355).

- **Structured panels no longer render blank in the Game group** — Mobs,
  Injuries, Inventory View and Experience dropped into the group that holds
  Game drew nothing at all (#346).

- **Starting a script no longer pauses the game window** — the Script Bar
  appearing shrank the window and the auto-follow read that as you scrolling
  up. Only an upward scroll now leaves the tail.

- **A bare `#echo` prints a blank line**, as Genie 4 does; banner scripts
  depend on it for vertical spacing (#360).

- **Settings says when it is editing a draft rather than the live rules** —
  macros and triggers set up before connecting looked as though they did
  nothing (#350).

- **The importer no longer reports Genie 4's implicit default class as a
  drop** — every clean import printed one false loss (#354).

- **`<exposeStream>` is consumed** instead of prompting you to file a parser
  gap for a tag whose meaning is understood (#310).

- **An `/iv` scan that stalls can end** — a stun, full hands or a reworded
  server message parked the scan forever and every later scan echoed "a scan
  is already in progress." `/iv cancel` plus a watchdog, and a cancelled
  scan restores the catalog it started with.

- **Includes that resolve outside the scripts folders are refused** — an
  include name could name an absolute path or `..\` its way out, and the
  file's unrecognised lines went to the game socket.

- **A retry loop that registers `match` without reaching `matchwait` no
  longer grows without bound.**

- **A failed browser launch no longer leaks the URL or the machine name into
  the bug report** (#307).

- **A fresh install no longer seeds the retired EXP Tracker plugin feed**
  (#281).

## 🔧 Under the hood
- **Regexes and JSON are source-generated** — the parser's, the default
  highlights', and 62 more fixed patterns across the trackers are compiled at
  build time instead of on first match, and the persistence layer's 27
  serializer call sites use generated metadata. Less JIT work on the launch
  and connect path (#285, #287).
- **The SDK is pinned** with a `global.json` and shared build properties are
  centralised, ahead of the .NET 11 SDK (#282).
- **Supported OS floors are stated** in the README: Windows 10 1809+ / 11
  x64, macOS 14+, Linux x64 with glibc 2.27+ (#284).
- **Three CI timing flakes are deterministic** — decided by an injected clock
  rather than the scheduler.
- **A Discord post on every pull request** (#32).
- **Timestamps never reach trigger matching** — validated and pinned by a
  test, closing a Genie 4 fault that does not reproduce here (#244).
- **The Injuries panel's Auto-refresh is gone** — with the server's injuries
  dialog feeding the panel, the opt-in silent `health` poll no longer earns
  its keep. The picker and `#config injuriespoll` are removed; a stale value
  in `settings.cfg` is ignored. Typing `health` still refines the
  nervous-system reading and clears any region the report no longer names.

---

# Genie 5 — v5.0.0-beta.9.5

**"Carried Over"** — the release where a Genie 4 config folder finally arrives
intact. Your highlights, macros, aliases, names and colour presets come across
as themselves, the importer tells you the truth about anything it could not
take, your maps stop being damaged by the thing meant to update them, and the
classic Genie 4 workspace is a layout you can pick from a menu.

## ✨ New
- **"Heirloom" — the Genie 4 workspace as a built-in layout** — a third shipped
  arrangement beside Strongbox and Shadowveil, rebuilding the classic Genie 4
  desktop in windowed mode: Game over Talk at the left, the Thoughts /
  Experience / Whispers / Familiar / Active Spells stack beside it, Arrivals
  floating over that stack, and the Mapper filling the right half. The geometry
  is measured off a real Genie 4 session rather than eyeballed, and the chrome
  matches — roundtime on the hands strip and the map canvas set to the
  parchment background so it doesn't come up dark. Three things a layout file
  cannot carry stay unlike the original: window titles, fonts and colours, all
  of which are per-profile window settings rather than layout data.

- **The import dialog now offers names, presets and settings** — it had
  checkboxes for eight config types while the engine supported ten. Names and
  colour presets were being counted during the folder scan and then never
  imported, so a user's whole colour palette was lost by every supported import
  path — and the only workaround, hand-copying the folder, is the one that
  corrupts highlights. Settings are handled key by key rather than loaded
  wholesale: Genie 4's settings.cfg carries scriptdir, configdir and logdir as
  paths relative to *its own* install, so a naive load would have repointed
  Genie 5's directories at another program's folders. Each key is sorted into
  applied, refused or advised, and the dialog says which.

- **The importer reports what it dropped, not just how many** — the summary
  said "N imported, M skipped" and nothing more, which is exactly why a long
  run of import bugs survived to beta.9: nobody could tell whether those M were
  duplicates they expected or rules that had just been destroyed. Every skipped
  line now carries its line number, the offending text, a reason, and whether a
  rule was actually lost — a real drop versus a by-design skip like an
  already-present rule in Add-only mode. Losses print under a NOT IMPORTED
  heading grouped by type, capped at ten per type so one malformed file cannot
  bury the rest.

- **SimuCoins balance and reward claim, first-party** — check your balance and
  claim the monthly reward without leaving the client. Ported with thanks to
  Thires, whose Genie 4 plugin this replaces (#328).

- **The Mobs panel reads structured assess rows** — assess output is parsed
  into rows joined to the creature status stream, so the panel shows what you
  actually assessed rather than a flat list, rebuilds on a re-assess, and
  renumbers survivors after a kill (#313).

- **`#dialogs forget <id>`** — an in-app way back from having told a server
  dialog "Never show it". Previously that was a one-way door.

- **The Experience window honours Word Wrap** — it was hard-wired to no-wrap
  with a horizontal scrollbar, so a narrow panel pushed the right-hand columns
  out of sight instead of folding them. It now reads the same per-window Word
  Wrap setting every other text panel uses, and the right-click menu grows the
  toggle.

## 🐛 Fixes
- **Update Maps no longer rewrites your maps through a lossy exporter** — the
  updater was round-tripping every downloaded zone through an exporter that
  could not represent what it had just read, so `go`/`climb` arcs came back out
  as `exit="none"` and room descriptions were thinned. It ran on every update,
  so the damage accumulated silently. The round-trip is gone, and user metadata
  — edited exits, notes, colours, server ids — survives a full rewrite intact.

  ⚠ **If you have run any earlier release, your Maps folder is already
  damaged, and a normal Update Maps will not repair it** — the updater only
  rewrites zones whose upstream copy changed. To force a full repair, delete
  `.map-shas.json` in your Maps folder and run Update Maps once. Every zone
  re-downloads clean and your own edits are preserved (#352).

- **Genie 4 highlights and names import in the right argument order** — Genie 4
  writes `#highlight {beginswith} {#DFEB9E} {Also here:}`; Genie 5 writes
  `#highlight {pattern} {fg} {bg}`. Nothing noticed the difference, so every
  line landed with the match *type* as its pattern and the real pattern as a
  background colour. Since the type is only ever regexp or beginswith, all 235
  rules in a reference config collided on two patterns and overwrote each other
  — leaving two garbage rules, no error, and a panel that looked as though the
  import had simply failed. Two further defects in the same path are fixed with
  it: Genie 4's `regexp` spelling was not recognised, so 230 regex rules would
  have degraded to literal matches, and the sound file in Genie 4's fifth
  argument was being dropped.

- **Genie 4 evaluated triggers are reported instead of quietly broken** —
  Genie 4's `e/…/` form fires when the value of the enclosed expression
  *changes*, not when a line of game text matches. The importer treated `e/`
  as a delimiter style alongside `/…/` and `/…/i`, stripped it, and kept the
  inside — so `e/$roomobjs/` came across as an ordinary text trigger looking
  for the literal characters `$roomobjs`. That can never match anything, and
  it still counted as successfully imported, so nothing told you the rule had
  been downgraded into something incapable of working. Genie 5 has no
  variable-change trigger, so these are now listed under NOT IMPORTED with the
  reason. The same line hand-copied into your config folder is refused with a
  message rather than banked silently (#353).

  ⚠ **If you imported on beta.9, the dead rules are already in your
  `triggers.cfg`.** They are inert — they cannot fire or match — but they still
  occupy rows in Configuration ▸ Triggers. Look for any rule whose pattern is a
  bare `$something` and delete it; this release stops new ones arriving but does
  not clean up the old.

- **Imported macros fire, and imported alias arguments substitute** — macros
  came across in a form the macro engine could not dispatch, and aliases kept a
  literal `$1` instead of substituting the argument. Keys that were previously
  unrepresentable, including `{Escape}` and `{Decimal}`, now work.

- **Rules whose payload contains a brace are no longer dropped on import** —
  the parser treated an inner brace as the end of the value, so any rule
  carrying one vanished without a word.

- **`include` loads a same-named file again** — the include-once guard keyed on
  each file's extension-stripped stem and seeded the running script into the
  same set, so `foo.cmd` running `include foo.inc` expanded to nothing, and
  `include x.inc` followed by `include x.cmd` only ran the first. Both failed
  silently: the file resolved, so no "not found" line printed, and the first
  symptom was a `gosub` into a label that no longer existed. The guard now keys
  on the resolved full path, which matches Genie 4 more closely and also
  collapses two spellings of one file. Cycles stay bounded (#347).

- **`#var` overwrites a shadowing session global** — setting a persistent
  variable while a session global of the same name existed left the old value
  visible to scripts (#340).

- **The Injuries panel clears after a death** — DragonRealms pushes no injury
  data at all while a character is unconscious or dead, so the wound wipe that
  comes with a resurrection was never announced and the panel kept showing the
  injuries the character died with, even while `health` read "You have no
  significant injuries." The `health` report's summary line is now treated as
  authoritative and clears the regions it does not name.

- **`progressBar id="health2"` maps onto health** — an injured character read
  FULL HEALTH until the minivitals bar started reporting (#333).

- **`#config scrollbacklines` takes effect immediately** — the value was read
  once when a window attached and then cached, so a change did nothing until
  the next reconnect (#339).

- **Unclaimed `/commands` are held back from the game** — the rule that keeps an
  unrecognised slash command from reaching the server was wired to only one of
  the two send paths. A command typed on the other path went straight to
  DragonRealms, which is what logged a character out.

- **Server dialog titles no longer show a doubled ampersand** — Win32 escapes
  `&` as `&&` in dialog titles and Genie was rendering it literally. Profiles
  already poisoned by the earlier behaviour are repaired on read (#344).

- **The dialog chooser no longer promises a settings page that does not
  exist** (#343).

## 🔧 Under the hood
- **`Genie.Core` is a plain class library again** — the console test harness
  lived inside it, which forced `OutputType=Exe` and `SelfContained` onto the
  library every other host embeds. It now lives in `tools/Genie.TestHarness`,
  so "pure class library with no UI dependencies" is literally true (#122).
- **Dead assets removed** — an unused `.icns` embed, two skin bitmaps, a dead
  control and a dead type (#122).
- **CI moved off the Node 20 actions** ahead of their runner deprecation (#338).
- **`win-arm64` publishing decided and documented** — the lane is not shipped,
  and the reasoning is written down rather than left as an unexplained gap
  (#291).

---

# Genie 5 — v5.0.0-beta.9

**"Nothing Lost"** — the dialogs DragonRealms has always sent finally have
somewhere to appear, the room's contents get a window of their own, a bad line
of game text can no longer stop your screen, and a damaged profile can no
longer lock you out.

## ✨ New
- **Server dialogs get real windows** — DragonRealms sends structured dialogs
  for things like paying off bank debt or choosing a spell. Genie has always
  received them and had nowhere to put them, so they were dropped on the floor.
  They now open as ordinary panels you can dock, float, or send to their own
  window.

  None of it is hand-written per dialog. The panel is built from whatever the
  server sends, and the arrangement is worked out from the coordinates in the
  message rather than pinning controls to fixed pixels — so a dialog laid out
  for a small fixed window reflows into whatever space your panel actually has.
  A control Genie doesn't recognise yet appears as a labelled placeholder
  rather than vanishing, so a gap is something you can see and report instead
  of silently missing.

  The first time a new dialog turns up you're asked once where it should live,
  and the answer is remembered for that character's profile. Buttons and edited
  values send the command the server supplied, filled in from the other fields
  as they read at the moment you click — not as they read when the dialog
  arrived.

  This is the first phase. The bespoke ones — the aim timer, injuries for other
  players — come later (#156).
- **Dialog text no longer leaks into your main window** — some dialog contents
  arrive as their own stream, tagged with the dialog they belong to. Genie
  didn't recognise the tag, so that text fell through into the game window as
  stray lines with no obvious source. It now goes to the dialog it belongs to,
  and successive updates build up there until the server clears it (#324).
- **Objects window** — what's on the ground in the room, one item per line,
  the way Genie 3/4 had it. Open it from Window → Objects; it docks beside
  Room alongside Mobs and Players, completing that trio. Creatures are left
  out by default, since the Mobs window already lists them — tick
  **Creatures** in the panel header, or `#config objectscreatures on`, to get
  the Genie 4 behaviour of listing everything after "You also see:" with
  creatures in the `creatures` colour. DragonRealms sends that line as plain
  prose with no per-item markup, so the split into rows reads the commas and
  the trailing "and"; an item whose own name ends in "and" plus an article
  can still land in the wrong place, and a screenshot of the room is enough
  to fix it (#329).
- **Window banners can be hidden** — the accent bar above a dock group,
  showing the active panel's name, repeats what the tab strip right below it
  already says. **Layout ▸ Window Banners** collapses it and gives the height
  to your text. It applies to all docked groups rather than one panel at a
  time, because the banner belongs to the group, not the window — the stream
  dock alone sits ten panels behind one bar, and a per-panel setting would
  make it appear and disappear as you switched tabs. Floating windows keep
  their own Hide Title Bar (#320).

## 🐛 Fixes
- **`waiteval` follows a variable that changes while it waits** — a condition
  on a value that moved after the wait armed never unblocked, and the script
  parked on that line for good. The classic shape is a recovery block:
  `waiteval ($mana > 80)` armed while mana was 50 got frozen as the literal
  `50 > 80`, so mana could climb well past 80 and nothing would notice. The
  expression is now kept as written and re-read on each check, the way Genie 4
  does it — `waitfor` still matches on the substituted line, `waiteval` alone
  keeps its variables live (#332).
- **A single bad line can no longer stop your game text** — everything that
  consumes the game stream ran chained together, so the first consumer to hit
  an error abandoned the rest of the chain for that line. The part that puts
  text on your screen runs last, which meant one unlucky trigger action or
  parser corner could silently stop your output with nothing to explain it —
  and with the game thread turned off, take the whole session down with it.
  Each consumer is now isolated, so a failure costs you that one consumer's
  work on that one line instead of the line, or the session.
- **A damaged `profiles.json` can no longer lock you out** — if the file was
  interrupted mid-write, the client failed to start at all, with no message
  and no way back except finding and deleting the file by hand, which also
  destroyed every saved account and password. Profiles are now written
  through a temp file and swapped into place, so an interrupted write leaves
  the previous good copy intact; an unreadable file is set aside as
  `.corrupt` — keeping your encrypted passwords for recovery — and the client
  starts with an empty list rather than refusing to open.
- **Panels that re-opened into nothing** — Mobs, Players or any panel opened
  from the Window menu could tick its checkmark and never appear, leaving at
  most a sliver at the edge of the window. Drag every panel out of a column
  over enough sessions and the layout renormalizes that column to zero width,
  and a saved layout keeps the zero; anything re-opened into it was placed
  correctly and rendered invisible. This bit people who had never touched the
  panels in question — some layouts had been hiding Mobs and Players for
  weeks. Re-opening a panel now restores the column it lands in. If you were
  affected, save your layout once your panels are back to clear the old value
  for good (#331).
- **Long-running `.js` scripts stop hitting a phantom memory limit** — a
  script could abort with "memory limit (128 MB) exceeded" while holding
  almost nothing. The budget counted every byte a script had ever allocated
  rather than what it was actually using, so it worked out as a fixed
  allowance of total work — and hunt loops, the scripts meant to run for
  hours, reached it first. It now measures the same way the runaway-loop
  guard does, so a script that keeps its memory small can run indefinitely
  while a genuine memory bomb is still stopped (#330).
- **`element()` clamps out-of-range indices like Genie 4** — asking for an
  index past the end returned an empty string instead of the last element,
  and a negative index returned "" instead of counting back from the end.
  Genie 4 never reports out of range, and scripts are written expecting that;
  the difference turned up as comparisons against "" further down. Both are
  now matched. Parentheses are stripped from a list before it is split, the
  way Genie 4 does it, so `element("(a|b|c)", 0)` gives `a` rather than `(a`
  — that applies to `|` lists only, leaving a list you split on your own
  separator untouched (#323).
- **Update feeds can only write inside their own folder** — filenames coming
  from a maps or plugins feed were used as given, and a name containing a
  path could send its bytes somewhere else on disk. For the plugin feed that
  matters more than a stray file, because a downloaded plugin is then loaded.
  All three updaters now share one containment check: maps and plugins refuse
  any name carrying directory structure, scripts keep the nested paths a
  pulled repository legitimately needs, and both separators are treated as
  separators on every platform so Windows and Linux agree.

## 🔧 Under the hood
- **JavaScript engine updated** — Jint 4.3.0 → 4.16.1, thirteen releases of
  fixes for the engine behind `.js` scripts. The three guards that stand
  between a runaway script and the client — the time budget, the recursion
  limit and the memory cap — hook into engine internals that a version bump
  could quietly change without breaking the build, so each now has a test
  that actually runs it. All three behave identically on both versions (#289).

---

# Genie 5 — v5.0.0-beta.8.3

**"Steady Hands"** — a wedged script can no longer take the whole client down
with it, Genie 4's embedded JavaScript blocks run again, and the Master
Toggles menu finally does what its checkmarks say.

## ✨ New
- **Scripts can no longer freeze the client** — the entire game pipeline
  (reading, parsing, script ticks, triggers, plugins, commands) now runs on
  its own thread instead of sharing the interface's. A busy or stuck script
  stalls only the game side: typing, clicking, menus, and **Esc** /
  `#stopall` stay responsive, and a script wedged for more than five seconds
  is reported in a banner instead of hanging the window in silence. On by
  default — `#config gamethread off` restores the old behavior at the next
  launch if you need it (#251).
- **Embedded `<% … %>` JavaScript blocks in `.cmd` scripts** — the Genie 4
  pattern runs again instead of being sent to the game as text. A block can
  set a script variable that the very next line reads, and engine state
  carries across separate blocks in the same script. Matches Genie 4's rules:
  `<%` opens a block only at the start of a line, the block closes on the
  first line ending in `%>`, and an unterminated block at end of file still
  runs (#322).
- **Analyst captures now record what Genie sent** — captures only ever held
  the incoming stream, so a reply could never be tied to the command that
  caused it. Outbound commands are now interleaved as `[SENT]` lines in wire
  order. Anything sensitive is redacted before it reaches the file — account
  and password on `#connect` / `#lichconnect` / `#reconnect`, and your own
  speech — keeping *when* a command went out while dropping what it said.
  Movement, combat, and polling commands are recorded verbatim.

## 🐛 Fixes
- **Master Toggles do something again** — turning off Triggers (or
  Highlights, Substitutes, Gags, Aliases, Images) from the File menu ticked
  the checkmark and changed nothing. The engines and `#config triggers off`
  were always correct; the menu simply never wrote the change back. Twenty-
  three checkbox menu items were affected, including Auto Log, the Game
  Window view options, and the updater's check-on-startup and auto-apply
  settings.
- **Plugin `/commands` work from scripts, aliases and triggers** — a
  plugin's own command, such as `send /timers start BLESS`, went straight to
  DragonRealms, which answered "Please rephrase that command." A Genie 4
  plugin could not serve the legacy scripts and triggers that call its
  commands without rewriting every one of them. Client extensions now get
  first refusal and plugins get the command next — the same order typed
  input already used — everywhere a command can originate: `.cmd` scripts,
  alias expansions, trigger actions, quick-send segments, the `#send` queue,
  `move <cmd>`, JavaScript, and one plugin driving another. Slash commands
  nobody claims still go to the game as before, and ordinary commands are
  untouched (#325, #326).

---

# Genie 5 — v5.0.0-beta.8.2

**"Spyglass"** — every list panel in Configuration gets a live search box,
scrolled-back reading holds still under even heavier spam, and the
automapper learns another hidden-exit idiom.

## ✨ New
- **Find… boxes on every Configuration list panel** — Variables, Macros,
  Names, and Classes join the other rule panels with a live type-to-filter
  box. Variables searches values too, so typing `off` finds every disabled
  toggle. The whole filter family got hardened while we were in there:
  filters reset cleanly on profile switch and import, hiding the selected
  row clears the editor form instead of leaving it stale, a search keystroke
  no longer discards unsaved edits or a multi-row selection, and Variables'
  **Select All** tells you when a filter is hiding rows from the copy.
- **Automapper: named-object hidden exits** — map arcs like
  `objsearch outcropping climb handholds` now work: Genie searches the named
  object first, waits out the reveal, then takes the move (Genie 4
  `MOVE.OBJSEARCH` parity). Covers the Mistwood outcropping and friends.

## 🐛 Fixes
- **Scroll-hold holds under trimming again** — a regression let the view
  crawl one line at a time while you were scrolled back at the scrollback
  cap. The hold re-engages, and trims are now deferred entirely while
  you're reading — the buffer catches up the moment you return to the
  bottom (#293/#298 follow-up).
- **Macros: re-saving a macro keeps its class** — saving over an existing
  macro that belonged to a rule class no longer silently resets it to
  `default`.
- **Linux: floating windows get their title-bar menu features back** — the
  dock never marked floats as floating on Linux, so float-only items like
  Hide Title Bar didn't appear there.

---

# Genie 5 — v5.0.0-beta.8

**"Field Notes"** — Genie starts keeping a journal of the server's dialog
windows (and asks for your reports), shared config finally layers under each
character's own rules, and inactive tabs light up when something happens in
them. Behind the scenes, self-update is now verified end-to-end on all three
platforms — Windows, macOS, and Linux.

## ✨ New
- **Groundwork for server-driven dialog windows — help us map them!** DR can
  send fully-described UI windows (bank, store, feats, profile-edit, and
  more). Genie now captures every dialog the server sends: the first time an
  unknown one appears you'll see a one-time
  `[dialogs] new server dialog '<id>' captured` line, and its raw form lands
  in `Logs/dialog_journal.xml`. Two new commands: **`#dialogs`** lists the
  dialogs seen this session, and **`#dialogs report <id>`** drafts a
  pre-filled GitHub issue for one — nothing posts automatically; the draft
  opens in your browser (already redacted) for you to review and submit.
  **If you see a captured line during play, please report it** — every
  report directly shapes the dialog-window renderer coming in a future
  release (#156).
- **Shared config works for multi-character players: profile rules layer over
  the global set.** A character's rule files (highlights, triggers,
  substitutes, gags, aliases, macros, names, presets, classes, variables,
  window settings) used to *replace* the shared global set the moment they
  existed — and the first Configuration edit silently copied the whole global
  set into the profile, freezing it there. Now your character's rules apply
  first and every global rule you haven't overridden shows through; edits save
  back to the file each rule actually lives in, so the fork can't happen. Every
  rule editor gains a **Scope** field ("This character" / "All characters" —
  new rules default to this character), a Scope column, and shared-rule
  safeguards: deleting a global rule asks whether to disable it just for this
  character (a reversible local opt-out) or remove it for everyone, and the
  Toggle button on a shared rule quietly writes the local opt-out. Profiles
  forked by the old behaviour keep working identically — the global layer
  simply starts showing through for anything the fork doesn't cover, and
  hand-edits to either layer's files still live-reload (#257 — thanks
  @SaragosDR).
- **Inactive tabs blink when something happens in them.** A docked panel that
  receives new text while it's the hidden tab now blinks its tab title until
  you look — whispers landing in a backgrounded Whispers window no longer
  vanish silently. Every data-bearing panel participates (streams, trackers,
  Room, Mobs, Players, and friends), and a per-window **Flash on Activity**
  toggle (right-click title menu, or Configuration ▸ Layout) turns it off
  wherever you'd rather have quiet.

## 🐛 Fixes
- **SGE over TLS now works from Linux and macOS.** eaccess accepts exactly one
  TLS cipher suite, and .NET's non-Windows defaults don't offer it — so every
  Linux/macOS login silently fell back to plaintext port 7900. Genie now
  offers that suite on those platforms, and the 🔒 padlock shows up off
  Windows too (#316).
- **Linux AppImage runs on minimal distros.** ICU is now bundled into the
  linux-x64 build, so systems without `libicu` (fresh WSL2, slim containers,
  minimal installs) no longer crash at startup; the remaining X11 first-run
  packages are documented on the wiki (#314).
- **Built-in layout presets ship in the Windows installer.** The Strongbox and
  Shadowveil presets were missing from the Velopack package, so Layout ▸
  Load Preset had nothing to offer on a fresh install.
- **`#eval` with quoted arguments works in value position again.** The Genie 4
  composition `#var tmp #eval replacere("$1"," ","_")` — in a trigger action
  or typed directly — stored the literal `#eval replacere($1, ,_)` text
  instead of the evaluated result: command values were rebuilt from parsed
  tokens, which strips quotes, so the expression could no longer evaluate.
  A command's value is now taken from the raw command text (quotes intact),
  matching Genie 4; the braced form `#var x {#eval …}` behaves exactly as
  before. Also applies to `#tvar` and standalone `#eval`/`#evalmath` (#300 —
  thanks @alanpatton for the precise almanac-trigger repro).
- **"Float" in a docked window's title-bar menu works.** The menu item was
  visible on docked chromes but did nothing; it now pops the window out, same
  as dragging it free (#181).
- **Panel toolbars survive narrow windows.** The Inventory View, Script
  Manager, Analytics, and Raw XML header controls used to clip off the right
  edge when their panel got narrow; they now wrap onto extra rows so every
  button stays reachable at any width.

---

# Genie 5 — v5.0.0-beta.7

**"Steadfast"** — scrolled-back reading finally holds dead still under combat
spam, copy copies exactly what you highlighted, and the Experience window
learns the classic EXPTracker tricks. Every fix in this build was found or
verified in live play.

## ✨ New
- **Experience window: classic EXPTracker sorting, pulse echo, and rested EXP.**
  A new **Sort** dropdown on the Experience panel brings back Genie 4
  EXPTracker's orders — A to Z, Left to Right (Armor / Weapons / Magic /
  Survival / Lore, with the category order reorderable via `#config
  experiencesortorder`), and Learning Rate in either direction (`#config
  experiencesort`; the default is the order Genie 5 has always used). An
  **Echo** toggle flushes each experience pulse to the game window —
  `Learned: Athletics(+2), Perception(+1)` / `Pulsed: Evasion(-1)`
  (`#config experienceecho`). The echo is display-only by default; to also
  feed those lines to script triggers/actions like the classic plugin's parse
  leg, additionally set `#config experienceechoparse on` — it's a separate
  opt-in because combat scripts with broad match patterns can end up reacting
  to every pulse. A **Rested** toggle shows DR's rested-EXP
  stored / usable / cycle-refresh times under the panel summary, and the
  `$RestedEXP.Stored` / `.Usable` / `.Refresh` globals populate for scripts
  whether or not the line is shown (`#config experiencerested`). Thanks
  @Azothy for pinning down the classic sort modes from memory (#272).

## 🐛 Fixes
- **Per-window fonts finally apply to Experience, Active Spells, Time
  Tracker, and plugin windows.** Configuration ▸ Layout saved a font size or
  family for these four panels and reported it applied — but the panels never
  read the value back, so nothing changed on screen. They now follow the same
  rules as every other window, including applying immediately on **Apply**
  with no reconnect. Plugin windows also now appear in the Layout list once
  their plugin has opened them (their font settings currently last for the
  session). One small default change: these panels previously hard-rendered
  at 12px no matter what; they now share the standard 13px default like the
  rest of the dock. Thanks @SaragosDR for reporting it — twice, which is fair
  (#233, #292).
- **`$connected` no longer looks stuck at 1.** The live flag always flipped
  correctly on disconnect — but a leftover *saved* `connected` row in the
  variables file (imported from Genie 4, where any `#var connected …` quietly
  converts the reserved variable into a saved one, or typed here) sat in the
  Configuration ▸ Variables panel showing 1 forever, and answered a stale "1"
  to any script started before the session's first connect — exactly how a
  reconnect watcher runs. Reserved connection state can no longer enter the
  saved variable store (existing profiles clean themselves up at the next
  load + save), `#var connected …` now updates the live variable the way
  Genie 4's single list did, and `$connected` exists from launch as 0 —
  staying 0 while a connect attempt is still dialing, so a reconnect loop
  polling right after `#connect` can't read a false "connected" before the
  link is actually up. Thanks @Azothy for the precise echo-vs-panel repro
  (#294).

- **Scrolled-back windows hold still — and copy copies what you highlighted.**
  Scrolling up in the Game window (or any stream window) only held until the
  scrollback buffer reached its cap (2,000 lines by default,
  `#config scrollbacklines`): past that point every incoming line trims one
  off the top of the buffer, and the whole window slid up beneath a
  stationary scrollbar — in combat, a steady crawl that made reading back
  impossible even with the ↓ Bottom button showing. The view now anchors to
  the line you're reading whenever it isn't following the newest text (Pause
  Scrolling holds rock-steady too), and ↓ Bottom resumes the auto-follow as
  before. The same buffer slide was pulling text out from under a selection,
  so copying highlighted text pasted lines from further down; a selection now
  follows its text as the buffer trims — both the visible highlight and what
  Ctrl+C copies. Thanks @SaragosDR (#293) and @alanpatton, whose "it scrolls
  even when the bottom link appears" pinned it (#298).

- **`matchwait` no longer misses responses to a script's earlier `put`s.** The
  classic idiom — arm `match` patterns, `put look shard`, `put look`,
  `matchwait` — could fall through to its error label: Genie 5 pipelines
  script commands one-per-prompt (so scripts can't blast past roundtime), and
  the first put's response landed while the second put was still queued,
  before `matchwait` was listening. Genie 4 never had that window, because its
  `put` sends instantly. Lines that arrive during that internal queueing are
  now kept and checked the moment `matchwait` (or `waitfor`) starts listening
  — exactly what Genie 4 would have matched, and nothing more (text arriving
  during a script's own `pause`/`wait` is still ignored, as in Genie 4). Found
  with the astral-travel script `ap.cmd`, which exited "You are not at a known
  Grazhir shard" while standing at one. An action's `goto` firing mid-wait
  discards that held text along with the wait itself, and debug mode now
  reports which match fired and on what line (#309).
- **No more window twitch on `#statusbar` updates.** When a script cleared and
  rewrote its status slots (uber.cmd does this on every status change), the
  bottom slot row measured zero height for a frame and the whole window
  reflowed ~19px before snapping back — a visible full-screen twitch. The row
  now keeps its one-line height while its cells are momentarily empty, the
  same fix the posture chip strip got in beta.6 (#259), and both floors are
  now guarded by tests.
- **Overflowing tab strips are now scrollable — with visible arrows.** Stack
  more tabbed windows than the panel is wide and the extra tabs were simply
  clipped, with no indication they existed and no way to reach them short of
  an undocumented mouse-wheel scroll. Now ◀ ▶ arrows appear at the strip's
  edges exactly while tabs overflow (click or hold to scroll; the mouse wheel
  still works over the tabs), and activating a tab that sits past the edge —
  including at layout restore — scrolls its header into view automatically.
  Applies to docked panels, floated windows, and tabbed documents alike (#312).

## 🔧 Build
- **Delta updates can no longer be silently skipped.** The release pipeline's
  download of prior packages (the base for binary-diff delta updates) ran
  against the anonymous GitHub API and could hit its rate limit — which is how
  the beta.6 Intel-Mac lane quietly shipped without a delta, forcing a full
  download on update. The download is authenticated now, and any residual
  failure is flagged loudly on the run instead of passing unnoticed (#311).

---

# Genie 5 — v5.0.0-beta.6

Clockwork: the mapper tracks like it means it, every timer runs on the
server's clock instead of yours, and the script engine is hardened against
the crash that could take it down mid-hunt. Plus Alteration Buddy comes
in-house as a top-level menu, and the experimental editor renderer reaches
the Raw XML and Stream windows.

## ✨ New
- **Alterations.** Alteration Buddy is now built in, as a top-level
  **Alterations** menu rather than a plugin — design item alterations against
  the four length budgets, keep a shared library of designs, and import an
  existing `alterations.csv`. Finished designs can be marked done: they sort
  below your drafts, group separately in the Saved Designs menu, and nothing is
  auto-removed, so a completed alteration stays as a record. With thanks to
  Djordje, whose GPL-3.0 Alteration Buddy this is a port of, and to Bardolf for
  the completed-designs request.

- **Experimental editor renderer for the Raw XML and Stream windows.** The
  AvaloniaEdit-backed renderer that already sat behind `#config
  useeditorgamewindow` can now also drive the Raw XML window (`#config
  useeditorrawxmlwindow on`) and all twelve Stream windows (`#config
  useeditorstreamwindow on` — one switch for Logons, Talk, Whispers, Combat,
  and the rest). All three settings default off and take effect on restart;
  with them off, the classic renderer is exactly what it always was. Thanks
  @simtel12 (#296).

## 🐛 Fixes
- **Roundtime survives a wrong PC clock.** Roundtime, cast time, and spell-prep
  time arrive as absolute server timestamps, but Genie 5 compared them against
  your PC's clock — so a machine a minute or two off turned `roundtime 3` into
  a minutes-long stall (wedging `#send` and every RT-gated script), or read 0
  and let scripts fire straight into roundtime. Genie 5 now learns the server
  clock's offset from the game's own prompt stream and corrects every timer:
  the RT badge, `#send`, `$roundtime`, `$spelltime`, and `$casttimeremaining`
  are all true regardless of clock skew. Script-facing `$gametime`/`$casttime`/
  `$spellstarttime` stay raw server values, so existing script math is
  unchanged (#261).
- **Multi-command lines pause again: `put health;-0.05 encumbrance`.** The `-N`
  at the start of a `;`-chain segment is Genie 4's quick-send prefix — pause N
  seconds (plus any roundtime), then send the rest. Genie 5 was sending those
  segments to the game literally, which DR answered with "Please rephrase that
  command." All the places a chain can come from now honor it — typed commands,
  aliases, triggers, and script `put`/`send` lines — including Genie 4's glued
  form (`-3knock concealed door`) and the bare `-verb` form (send when
  roundtime clears). Also corrected: `send`'s `-N` previously fired with no
  wait at all; it now pauses like Genie 4. Thanks Azothy for the exact repro
  lines (#278).
- **Starting a script can no longer crash the script engine.** Starting a
  large script (the community automapper was the repro) at the exact moment
  game text was streaming in could throw "Collection was modified" and take
  the engine down — the engine was driven from two threads with almost nothing
  guarding its state. Every entry into the script engine is now serialized, so
  script starts, stops, pauses, and incoming game lines take their turn
  instead of colliding. Verified with the original replay repro (10/10 clean
  runs that crashed ~2 in 3 before) and five new concurrency tests (#242).
- **An action's `goto` now breaks a script out of `pause` and `matchwait`.**
  `action goto stats when ^report` firing while the script sat in a pause,
  matchwait, waitfor, or waiteval moved the program counter and nothing else —
  the script stayed parked forever. Genie 4 parity, verified against its
  source: an action-dispatched goto abandons the block (including match
  patterns armed before the matchwait) and resumes at the target label. A
  normal `goto` still clears nothing — registering matches and jumping to a
  shared `matchwait` label keeps working — and pausing a script from the
  script bar still wins until you resume it. Thanks to the reporters for the
  Genie 4 / Genie 5 side-by-side logs that pinned the behavior (#297).
- **The `automapper` setting now does something.** It was written by the
  toolbar toggle, by `#mapper record on`, and by your saved profile — and read
  by none of them, so record mode always started from the engine's own default,
  the toolbar toggle died with the session, and a saved preference never
  applied. Both it and `automapperalpha` (ghost-floor opacity) now apply live.

  **One behaviour change worth knowing about:** `automapper` was *declared*
  with a default of `true` while the engine actually defaulted to off. Wiring it
  up as declared would have silently switched map auto-recording on for
  everyone, where a single wrong room match can mutate an imported community
  map. **The default is now `false`**, matching how Genie 5 has actually
  behaved to date — so nothing changes for you unless you ask for it. The flip
  side: if your profile explicitly says `automapper = True` — including one
  imported from a Genie 4 `settings.cfg`, where the automapper *did* record as
  you walked — you will now genuinely start in record mode, which is what that
  line always meant. Set it to `false`, or use the toolbar toggle, if you'd
  rather it stayed off (#274, #275).
- **Map recording no longer strands a session's first room in a nameless zone.**
  With map recording on (`automapper`), the very first room of a session
  skipped the cross-map auto-detect and quietly seeded your character into an
  unnamed, unsaveable zone — even when a local map containing that exact room
  was sitting right there. It could also lose a race against the map index
  still building at connect, leaving "Waiting for zone index" up until you
  moved. Both fixed: the first room now gets the same auto-detect shot that
  lookup-only mode gets, and the index re-checks your room the moment it
  finishes building. One behaviour change: recording in a genuinely unmapped
  area now waits for you to pick "New Zone" (or for a map to match) instead of
  recording into an invisible zone you could never save. Thanks @simtel12
  (#295).
- **Identical-looking rooms each keep their own map node.** Corridors of rooms
  sharing one title, description, and exit set — the eleven "Segoltha River,
  Midstream" rooms are the community maps' worst case, and Leth Deriel's twin
  "Liyos Approach" rooms the subtlest — could freeze the map marker (and
  `$roomid`) mid-crossing, or collapse two adjacent twins onto a single node
  while recording. The mapper now uses DR's own room numbers as the "you
  moved" signal, and a room it knows to be a *different* server room can never
  steal a match on looks alone.
- **The Astral Plane no longer pins the map marker to your departure room.**
  Areas that send no room numbers at all (the astral is one) left the mapper
  holding the last number it ever saw, matching every pillar and conduit back
  to the room you entered from. A room change without a fresh room number now
  marks the old one stale — the `mapperdebug` trace shows `STALE` beside it —
  and the mapper falls back to matching by what it can actually see.
- **Map recording follows you through teleports instead of polluting your map.**
  With recording on, arriving somewhere you didn't walk — an astral exit, a
  portal, a ferry docking — used to stitch the destination into whatever map
  was loaded as a foreign room. Recording now only charts rooms you walked
  into (which is also exactly when it can draw the connecting arc); a teleport
  arrival instead asks the cross-map auto-detect first, so landing in a mapped
  area switches to that map and keeps recording there. Genuinely uncharted
  arrivals still get recorded — as a standalone room, with a status line
  saying so. No more toggling record off to travel.
- **Command history skips immediate repeats.** Submitting the same command
  several times in a row (`attack`, `attack`, `attack`) now records one
  recall-history entry instead of three, so Up-arrow reaches your earlier
  commands without paging through the repeats. Non-consecutive repeats are
  still recorded in full, and every submission still goes to the game
  unchanged. Thanks @simtel12 (#308).
- Corrected the settings reference: `automapperalpha` is ghost-floor opacity,
  not window opacity; the missing `automapperscript` row is documented; and
  `updatemapperscripts` is marked as not yet wired.

---

# Genie 5 — v5.0.0-beta.5.1

Bearings: a fix-focused follow-up to the .NET 10 release, built almost
entirely from player reports. The mapper knows where you are again, four
script behaviours match Genie 4 that quietly didn't, and out-of-character
chatter finally has a window of its own.

## ✨ New
- **OOC window.** DR sends out-of-character chatter on its own `ooc` stream,
  but Genie 5 had nowhere to put it, so it fell through into the main game
  window. There is now a dedicated **OOC** window — hidden by default, enable
  it from the Window menu. It follows DR's own declaration for the stream, so
  it doesn't echo to main and doesn't swallow lines meant for other windows.
  The `conversation` and `group` streams are still to come (#260).

## 🐛 Fixes
- **`$roomid` could read 0 for an entire session.** Browsing the map to another
  zone puts a hold on your displayed location so scripts don't get dragged
  along with the view — but on a session's first zone load that hold latched
  and never released, leaving `$roomid` at 0 for every script depending on it.
  The hold no longer latches on that first load, and it now also releases when
  a room match proves the zone you're browsing is the one you're standing in.
  Thanks @Azothy.
- **`$roundtime` was a frozen snapshot, not a countdown.** It reported the
  roundtime as of the moment it was set and never moved, so scripts gating on
  it waited on a number that would never reach zero. Thanks @Azothy.
- **`action` bodies can branch again.** `goto`, `gosub` and `exit` inside an
  `action` body had been dead engine-wide since mid-July, and surfaced as an
  "Index was out of range" script error rather than anything pointing at the
  cause. Thanks @Azothy.
- **`timer` and `%t` match Genie 4.** Four separate divergences, every one of
  which failed silently in scripts carried over from Genie 4: the elapsed time
  was readable only as `%timer` where Genie 4 names it `%t`; `timer start`
  after a stop restarted from zero instead of resuming; `timer stop` discarded
  the elapsed, so the standard `timer stop` / `echo %t` pair read `0`; and
  `timer setstart <datetime>` was rejected outright. One thing to know if you
  script against it: `%timer` now reports fractional seconds to match Genie 4,
  so numeric comparisons behave as before but an exact string match would see
  `12.346` where it saw `12`. Thanks @Azothy.
- **Literal angle brackets survive.** Text such as `<1-20>` was consumed as if
  it opened a tag and vanished from the window. A `<` now only opens a tag
  when what follows it is a legal tag start (#238 — thanks @paragonmac).
- **Outbound OOC whispers printed three times.** DR sends the same line on the
  `whispers`, `ooc` and `main` streams; the `ooc` copy landed between the other
  two and disarmed the duplicate check (#256).
- **MonsterBold no longer loses to your own highlights.** Creature names keep
  MonsterBold's colour even when one of your highlight rules matches the same
  line, while rule backgrounds still show through — and the `creatures` preset
  is now the single colour source for both the main window and the Mobs panel
  (#235, #236 — thanks @SaragosDR).

---

# Genie 5 — v5.0.0-beta.5

The long-haul release: Genie 5 now runs on **.NET 10**, the current
long-term-support runtime. Nothing changes in how you use it — the download
still bundles everything it needs — but the runtime inside is supported to
November 2028 instead of expiring this November.

## 🔧 Under the hood
- **Retargeted to .NET 10 (#234).** Genie 5 ships self-contained: the .NET
  runtime is baked into the download, so the version we build against is the
  version you run. .NET 8 reaches end of support on **10 November 2026**,
  after which it stops getting security patches — and a self-contained app
  would keep shipping that unpatched runtime. .NET 10 is the current LTS,
  supported through **14 November 2028**. There is nothing to install and
  nothing to configure; existing profiles, scripts, maps, plugins and layouts
  all carry over untouched. Thanks @simtel12 for the retarget.
- **Dependencies moved with it.** The logging packages follow the same
  support line (8.0.0 → 10.0.10), and Avalonia moves to 11.3.18. The
  Avalonia DataGrid stays pinned at 11.3.13 — its 11.3 line stops there, and
  unpinning it breaks the restore.
- **Building from source now needs the .NET 10 SDK.** Only relevant if you
  compile Genie yourself; see `docs/NET10_UPGRADE.md` for the details and
  the reasoning behind skipping .NET 9 and 11.
- **Plugin authors are unaffected.** The plugin contract is unchanged, and
  existing plugin DLLs keep loading.

## 🐛 Fixes
- **Injuries figure spacing tightened.** In the assembled-figure layout the
  thighs now meet the hips instead of floating below them, and the back and
  nervous-system views sit closer to the body rather than stranded off to
  the right.

---

# Genie 5 — v5.0.0-beta.4.g

The hand-off release: `#goto` walks the Genie 4 way again — when the community
automapper.cmd is installed, it drives the route and every special-move
directive works — plus spell timers now match Genie 4 to the second, and your
rule files reload live when you edit them on disk.

## ✨ New
- **`#goto` hands the walk to automapper.cmd (#226).** Genie 4's `#goto`
  never walked — it launched the community automapper.cmd, which is where
  special-move directives (`script ggbypass`, `ice nw`, `swim …`, timed
  waits) and the pacing globals (`$caravan`, `$powerwalk`, …) live. Genie 5
  now does the same: when the script is in your Scripts folder (or the
  repo-scripts folder), `#goto` and click-to-walk start it with the planned
  route as its arguments; without it, the built-in walker handles everything
  as before. `#config automapperscript false` forces the built-in walker,
  and a second `#goto` mid-walk restarts the script with the new route,
  matching Genie 4. Thanks @Azothy for the report and the field diagnosis.
- **Rule files reload live (#231).** External edits to the seven rule
  `.json` files — highlights, triggers, substitutes, gags, aliases,
  variables, classes — now apply to the running engines the moment the file
  is saved, no reconnect needed. The file on disk becomes the truth for its
  rule type; a torn or invalid file is rejected whole rather than clearing
  anything.

## 🐛 Fixes
- **Spell timers match Genie 4 (#224 follow-ups).** `$spellpreptime` no
  longer reads one second short (19 for a 20s prep), `$casttimeremaining` is
  a live countdown instead of a frozen snapshot, `$casttime` is the raw
  epoch scripts compose with, and the `<spelltime>` tag is parsed. Thanks
  @SaragosDR for the surgical repros.
- **Experience-window highlights stay in their lane (#232).** Highlight
  scoping no longer bleeds across the Experience window, and retokenizing a
  line no longer drops styled spans.
- **`#statusbar` slots size to their text.** Populated slots pack left and
  take only the width they need; empty slots take none. A single giant
  un-numbered line still spans the window and trims with an ellipsis instead
  of pushing later slots off screen.

## 🔧 Under the hood
- **Line endings normalized (#237).** A `.gitattributes` now pins LF across
  the repo, ending the CRLF churn in diffs. Thanks @simtel12.
- **Replay harness can smoke-run real scripts.** An env-gated hook starts a
  community `.cmd` through the fully-wired script engine during a replay —
  it's how the automapper hand-off was validated against the real
  2,500-line script before shipping.

---

# Genie 5 — v5.0.0-beta.4.f

Script-engine parity weekend: both of Saturday's script bug reports fixed —
nested `if` blocks and mid-name variable composition — plus type-anywhere
grows up: editing and history keys now reach the command bar from anywhere,
straight from a community PR.

## ✨ New
- **Backspace, Delete, Enter, and the arrow keys reach the command bar from
  anywhere.** The #141 type-anywhere redirect was Backspace-only; now the
  full editing/history set forwards to the command bar when no text control
  has focus — Up/Down recall history and Enter submits with the Game window
  focused, exactly like Genie 4. Along the way this fixes two silent
  AvaloniaEdit quirks that were eating Delete and the arrows in the Game
  window. PR #227 by @simtel12. 🙏

## 🐛 Fixes
- **Nested `if … then {` blocks skip correctly (#228).** The brace matcher
  only counted a `{` sitting alone on its line, so a nested `if … then {`
  block's closing brace was paired with the *outer* if — a false outer
  condition jumped straight into its own body and ran the tail lines (the
  reported "get my mallet" firing while already holding the mallet). Headers
  that open a block inline now count as openers, so depth tracking survives
  arbitrary nesting — covered by eight new engine tests including the exact
  reported script. Thanks @digitalnyc1 — the debug trace in the report made
  this a same-day find.
- **Variables mid-name compose again (#225).** A July guard against
  undefined names being eaten mid-word (`$Outdoorsmanship.Ranks` matching
  the compass `$out`) also outlawed Genie 4's numbered-variable idiom:
  `%spell%countermana` must resolve `%counter` mid-name to form
  `%spell1mana`. The rule now mirrors what Genie 4's case-sensitive lookup
  would do — an exact-case match may break mid-word, a case-insensitive-only
  match may not — so both behaviors hold at once. The reporter's
  three-position loop script runs verbatim in the test suite, asserting the
  exact Genie 4 output. Thanks @SaragosDR for the surgical repro.

## 🔧 Under the hood
- **Genie.App gets its own test project (#223).** First App-layer harness,
  covering the full stream-routing matrix (`EchoToMain` × panel visibility ×
  `IfClosed`) that PR #222 fixed — the double-add regression now has a
  permanent net. PR by @simtel12, and it runs in CI on every push. 🙏

---

# Genie 5 — v5.0.0-beta.4.e

The community batch: everything in this release came straight from player
reports, pull requests, and DM'd field findings — most of it filed and fixed
the same day.

## ✨ New
- **Repo scripts get their own directory (#221).** "Update Scripts" now
  pulls the community script repo into a separate directory
  (`#config reposcriptdir`, also on the Scripts panel) instead of writing
  into your script folder. Your locally edited scripts always win — the
  script engine searches your primary directory first and falls back to the
  repo copy, so an update can never clobber a script you've customized.
  Thanks @Azothy for the report and the design conversation.

## 🐛 Fixes
- **Talk and whisper lines no longer double in Main and Log.** DR sends
  every say/whisper twice on the wire — once on its own stream, once as a
  bare main-window copy. The parser now tags the duplicate instead of
  dropping it, so windows show each line exactly once while scripts,
  triggers, and plugins still see the wire exactly as DR sent it — including
  ParseGameOnly trigger parity in both modes. PR #222 by @simtel12, with a
  new Genie.App test harness following in #223. 🙏
- **`action … when eval` conditions evaluate for real (#224).** Variables
  inside a `when eval` expression were never substituted, so the condition
  was silently false forever and the action never fired. The expression now
  runs through full variable substitution at fire time. Thanks @SaragosDR —
  the report exposed it.

## 🙏 Today's community
Five releases into the external-testing round, today was the community's
day: @simtel12 (PR #222, the #223 test harness, and the XML coverage
reports behind this morning's parser fix), @SaragosDR (#224 and more sharp
reports in the queue), @Azothy (#221 and the automapper field reports),
@digitalnyc1 (#219, shipped this morning), and everyone testing the betas,
DMing traces, and talking through designs in Discord. Filed-to-fixed in a
day only happens because the reports are this good.

---

# Genie 5 — v5.0.0-beta.4.d

Window-management polish, headlined by built-in layout presets: **Strongbox**
(the new default) and **Shadowveil** ship with every install, the docking
engine collapses emptied columns so the Game window can reclaim the full
width, and the `#statusbar` slot row matches Genie 4's StatusStrip geometry.
Plus a command-line safety net and an XML-coverage fix.

## ✨ New
- **Built-in layout presets — Strongbox & Shadowveil.** Two curated layouts
  now ship with every install and appear in the Layout menu (marked
  built-in). **Strongbox** is the default for fresh profiles; **Shadowveil**
  is the darker alternative. Built-ins can't be destroyed — saving over one
  creates your own editable copy.
- **Experience window — right-click "Show Config Bar."** Toggle the settings
  strip on the Experience window from its right-click menu (persisted as
  `#config experienceconfigbar`).
- **Warning on unexpanded variables in outgoing commands.** A command about
  to reach the game with a raw `$var`/`%var` still in it (the classic
  "What were you referring to?" cause) now draws a warning first. The
  command still goes out — silence the warning with
  `#config warnrawvars false`.

## 🐛 Fixes
- **Docking: emptied columns collapse.** Closing or moving the last panel
  out of a side column lets the Game window expand all the way into that
  space (#219 — thanks @digitalnyc1 for the report).
- **`#statusbar` slot row uses Genie 4 StatusStrip geometry.** Slot 1
  springs to fill the row and slots 2–10 autosize (hiding when empty), so
  an un-numbered `#statusbar` line is no longer clipped to a tenth of the
  bar.
- **`<clearDynaStream>` is consumed.** The dynamic-stream variant of
  `<clearStream>` now clears its window (e.g. spellInfo) instead of
  registering as an unhandled element (#220 — thanks @simtel12).

---

# Genie 5 — v5.0.0-beta.4.c

A fast-follow fix bundle for the external-testing round: script-set timer
variables compute correctly again (the combat-script escape-timer bug),
typed commands expand `$variables` with full Genie 4 parity, `#window show`
reaches the real built-in panels, and the mapper's zone browsing gets three
follow-up fixes.

## 🐛 Fixes
- **Script `put #tvar` with a braced eval stores the result.** The combat-
  script idiom `put #tvar Combat.Last {#evalmath ($gametime - $Combat.Time)}`
  stored the literal `{#evalmath (…)}` text instead of the number, so a later
  `if ($Combat.Last > $MaxTrain)` hit a parse error and always read false —
  escape/back-training timers built on it never fired. Script-issued `#tvar`
  now runs the same value pipeline as a typed one (Genie 4 parity) and
  registers the name for `#tvar save`.
- **Typed commands expand `$variables` with full Genie 4 parity.** The
  command bar and forwarded `#` commands resolve `$vars` through the same
  rules as script text — including the shrink-search for dotted names and
  the reserved clock variables (`$date`, `$time`, …) — so rank-gain echoes
  and other `$var`-bearing commands display real values.
- **`#window show` on a built-in panel operates on the real tool.**
  `#window show Assess` used to spawn an empty duplicate panel while the
  game text went to the real one — and reserved names (Log, Familiar,
  Death…) could never be reopened by a script at all. add/open/show now
  reveal the built-in panel, close/hide/remove hide it, and clear empties
  the log buffers. Only Main stays script-untouchable.
- **Echo to a window named by an unresolved `$variable` routes to Main** —
  a typo like `#echo >$Log text` no longer manufactures a phantom panel
  named after the raw `$var` text.
- **Mapper zone-browsing follow-ups.** Browsing is now decided by zone
  identity instead of room-match probing, so clicking a neighbouring map
  that carries a boundary stub of your current room no longer bounces the
  view through three maps; the browse hold engages *before* the zone loads
  (no more stale `$zoneid`/`$roomid` snapshot on the first click); and the
  hold releases the moment your character actually moves.
- **Bare-Alt menu arming countered at the menu itself** — a follow-up to
  the beta.4.b fix, covering Alt-combination keybinds that could still arm
  the menu bar and swallow the next keystroke.

# Genie 5 — v5.0.0-beta.4.b

Silent-disconnect detection, config edits that finally stick on Genie 4-import
profiles, a mapper zone-browsing suite, and a wide batch of scripting and
parity fixes — the external-testing bundle.

## ✨ New
- **Silent-disconnect watchdog.** DragonRealms can end a session without
  closing the connection — the client used to sit "Connected" (and
  `$connected` stayed `1`) indefinitely. A server-activity watchdog now
  declares the link dead after 5 minutes of total silence (a healthy link is
  never quiet for more than ~30 seconds), triggering the normal
  disconnect handling. Tune or disable with `#config activitytimeout`
  (seconds, 60–3600, `0` = off).
- **Mapper zone browsing.** Picking a map you're not in pauses tracking with
  a "Return to Current Zone" bar instead of confusing the walker; clicking a
  blue cross-zone room opens the connecting map (Genie 4 parity); the zone
  dropdown gains Name / Recently Changed / Map Number sort orders and a
  SPECIAL badge for event maps.
- **`/track` and `/trackreset`** are claimed client-side, so the Genie 4
  EXPTracker muscle-memory commands work (and never leak to the game).

## 🐛 Fixes
- **Configuration edits survive reconnect on Genie 4-import profiles.** For
  profiles carrying `.cfg` files, panel edits (macros, highlights, triggers,
  aliases, substitutes, gags, variables, classes) were silently reverted at
  the next connect by the stale `.cfg` replay. Panel saves now keep the
  `.cfg` in lockstep, and the offline dialog shows cfg-only rules.
- **`#send`, `#wait`, and `#event` queues actually pump** in the app —
  queued sends no longer sit forever.
- **Connect dialog attributes the session to the right profile** — retyping
  credentials for a different character no longer scopes the session (LIVE
  badge, rules, layout, config dir) to the previously selected profile.
- **Automapper follows Genie 4 hidden-exit arcs** (`search go X` directives
  and quick-send chains) during `#goto`.
- **Undefined `$variables` stay literal** in scripts (Genie 4 parity)
  instead of collapsing to empty text.
- **Every script death raises `ScriptFinished` exactly once** — no more
  missed or doubled notifications for `#action` / plugin listeners.
- **`#action remove` on a pattern that isn't registered** is a silent no-op
  (Genie 4 parity) instead of an error.
- **`#config fe`** resolves as an alias of `frontend`, and four stranded
  config keys are reachable from `#config list` categories again.
- **Phantom "Record Session" toggles fixed** — a bare Alt press no longer
  arms the menu bar so the next keystroke can't trigger a menu item.
- **Status bar slots collapse promptly** — a cleared status row lingered
  5 seconds before giving the space back.
- **macOS menu bar reads "Genie 5"** instead of "Avalonia Application"
  (#215 — thanks @simtel12).

## 💡 Notes
- The watchdog is on by default at 300 seconds. If you play through a
  connection that legitimately goes quiet for longer (an unusual proxy
  setup), raise it with `#config activitytimeout 600` or disable with `0`.

# Genie 5 — v5.0.0-beta.4

A new editor-backed Game window you can opt into, Open Log In Editor, and a
scripting fix for community `-verb` send idioms.

## ✨ New
- **AvaloniaEdit-backed Game window (opt-in).** A new renderer for the main
  Game window via `#config useeditorgamewindow on` (default off): flat memory
  use regardless of scrollback depth and a "Pause Scrolling" that genuinely
  holds. The classic renderer stays the default until parity is proven.
- **File ▸ Open Log In Editor.** Opens the current session log in your
  configured external editor — the last Genie 4 File-menu parity item.

## 🐛 Fixes
- **`send`/`#send` treat a leading `-verb` as "fire eagerly."** Community
  scripts that prefix a command with `-` (e.g. `send -cast;-0.05 gesture`)
  now reach the game instead of bouncing "Please rephrase." `put` is unchanged.

## 💡 Notes
- The editor-backed Game window is experimental and off by default; the stream
  windows will follow on the same renderer in a later build.

# Genie 5 — v5.0.0-beta.3

Window routing that finally works, a Hide Title Bar fix, and a batch of stream,
Lich, and experience fixes — several from @simtel12.

## ✨ New

- **Hide a floated window's title bar** to reclaim space — from either the window
  menu or the title-bar right-click menu; restore by double-clicking the window's
  top edge. (#181)
- **CircleCalc output toggles** — `#var CircleCalc.Echo 0` hides the result and
  `#var CircleCalc.Parse 0` stops it feeding scripts (both default on). (#207)
- **Per-creature combat status** — `<crtrStatus>` (hostile / disengaged / flying)
  is now tracked in game state, cleared on room change. (#202)

## 🐛 Fixes

- **Closed stream panels honour their "If Closed" routing** — a closed panel's
  text can redirect to another window (Talk/Whispers consolidate into Log by
  default), follows the chain if that window is also closed, and is never
  silently dropped; the Layout-tab dropdown now round-trips. (#211)
- **Hide Title Bar no longer blanks the window** — it collapses only the title
  strip, leaving the panel content in place. (#181)
- **No more double-printed stream lines in Main** when a stream panel is closed.
  (#210)
- **Blank lines are preserved** — `INFO`, `LOOK`, `HELP`, and experience spacing
  no longer collapse into a wall of text. (#209)
- **Crafting no longer leaks markup** — the `<forging>` UI element is recognized
  and discarded instead of showing as garbled text. (#208)
- **Live experience under `BRIEFEXP ON`** — the Experience window updates from the
  shorthand pulses. (#204)
- **Lich debug logging** — resolves the temp directory from the arguments Lich
  actually received, and keeps the mirror up until the owned Lich exits. (#205,
  #206)
- **Extension output feeds scripts** — a built-in extension's game-window output
  now drives script actions and triggers, matching Genie 4.

## 💡 Notes

- **DR front-end features:** DR gates `EXPBRIEF` and richer clickable-command
  markup to the Wrayth front end. To enable them, set `#config frontend wrayth`
  and reconnect.

Thanks to @simtel12 (Gregorios Leach) for #204, #205, #206, #209, #210, #212, and
for reporting #211.

---

# Genie 5 — v5.0.0-beta.2

Lich-proxy diagnostics and combat-color polish — the second beta.

## 🔌 New: `#config lichdebug`

When Genie auto-launches (owns) Lich, `#config lichdebug true` live-tails that
session's `temp/debug-*.log` into the game window as `[lich-debug]` lines for
the whole owned session — a direct window into what Lich is doing during a
proxy connect. It's independent of `#config conndebug` (the Genie-side
connection trace); enable both for a full Lich-proxy diagnosis. Auto-launch
status messages now include the Lich PID.

As part of this, Genie now resolves Lich's temp directory the way `lich.rbw`
actually parses its arguments (`--temp=PATH`, else `--home=PATH/temp`) and
honours quotes in `#config lichargs`, so a path with spaces survives. If
`lichargs` carries a directory flag Lich silently ignores (the space form, or
the `--help`-only `--temp-dir=`/`--script-dir=`/`--data-dir=` aliases), the
auto-launch now stops and names the working spelling instead of writing
somewhere you didn't ask for. Thanks @simtel12!

## 🐛 Fixes

- **Combat text bold is aligned** — bold/preset/link coloring landed a few
  characters off when a line contained an HTML entity before it (combat lines
  open with a literal `<`). Span offsets are now rebased into the decoded
  text, so the damage phrase paints correctly in both the Combat and Main
  windows. (#199)
- **Cleaner XML stream** — the server's `<link>` menu element (Game/Help menu
  URLs) is recognized and discarded instead of surfacing as stray output.
  (#198)

Thanks to @simtel12 for all three.

---

# Genie 5 — v5.0.0-beta.1

**Genie 5 graduates to beta** — plus a round of display-polish fixes.

## 🎓 Alpha → Beta

Genie 5 has been in alpha long enough to prove the shape is right: SGE and
Lich login, the Genie 4 `.cmd` script engine, the mapper, plugins, themes,
floating and docked windows, and — since alpha.10 — EV-signed Windows
builds. This release graduates the version line from `alpha` to **beta**.

Nothing about how you install or update changes. Beta builds still ship as
GitHub **pre-releases**, and the Core updater's **beta channel** delivers
them — so **Help → Check for Updates** will offer `beta.1` as a delta from
alpha.10. The stable `5.0.0` channel arrives once the beta soak and the
remaining roadmap items (cross-platform auto-update, server-driven dialog
windows) are done.

## 🐛 Fixes in this release

- **Monospace game text** — `<output class="mono">` blocks (stat tables,
  ASCII maps, some menus) now render in the monospace font while normal
  prose keeps your configured game font; highlights still paint. (#178)
- **Combat text keeps its color** — lines echoed from a side stream
  (combat, thoughts, whispers…) to the main window no longer lose their
  bold, link, and preset colors, so combat hits paint yellow again. (#187)
- **Floating windows restore correctly** — a minimized floating window
  comes back to its previous floated bounds instead of jumping to full
  screen, and a new **right-click title-bar menu** (Restore / Maximize /
  Minimize / Close) gives minimized floats a direct way back. (#196)
- **Script Manager keeps its name** — the panel no longer flips between
  "Script Manager" and "Scripts" depending on connection state. (#197)
- **Cleaner XML handling** — the server's `<switchQuickBar>` UI element is
  now recognized and discarded instead of leaking as stray output. (#188)

Thanks to everyone who filed these on GitHub.

---

# Genie 5 — v5.0.0-alpha.10

**The first code-signed release** — plus a batch of community fixes.

## 🔏 Signed Windows builds

Starting with this release, the Windows binary is **code-signed with an
Extended Validation (EV) certificate** issued by GlobalSign to
**Shadow Realms LLC**, the project's support partner. Every release is
built from this repository's source by GitHub Actions, submitted to
[SignPath.io](https://signpath.io/) automatically, and manually approved
by the maintainer before the HSM-held key applies the signature (with an
RFC 3161 timestamp, so signatures stay valid past certificate expiry).

What you'll notice: the signed `Genie5.exe` verifies as
**Shadow Realms LLC** under Properties → Digital Signatures, and the
"unknown publisher" era is over. SmartScreen reputation accrues per
file, so a reduced warning may still appear on brand-new builds while
download counts build up. macOS and Linux builds remain unsigned for
now. Details in the README's Code signing policy section.

The version jumps from the alpha.8.x series to **alpha.10** to mark the
milestone.

## 🆕 New

- **Lich: dynamic `lichargs` + owned auto-launch lifecycle** — the
  auto-launcher rebuilds Lich arguments per connection and properly owns
  the process it starts. Thanks @simtel12! (#182)

## 🔧 Fixed

- **Script Manager works before the first connect/command** — opening it
  on a fresh launch no longer requires a live session. Thanks @simtel12!
  (#193)
- **No more double `Disconnected` on a normal disconnect.** Thanks
  @simtel12! (#195)
- **Lich: `GENIE5-IDENT` probe is nil-safe** when `XMLData.name` is
  unset. Thanks @simtel12! (#185)
- **Lich: FE-port probe binding + owned PID preserved on reconnect.**
  Thanks @simtel12! (#186)
- **Folder/editor launches handle paths with spaces** via a shared
  FileBrowser helper. Thanks @simtel12! (#192)
- **Configuration → Layout → Windows keeps Apply/Reset reachable** on
  small screens. (#184)

## 📝 Docs

- New wiki exploration: **using an iPhone with Genie 5**. (#189)
- README **Code signing policy** rewritten for the EV certificate.

# Genie 5 — v5.0.0-alpha.8.17

A community bug-fix round — display polish and a Genie 4 command.

## 🆕 New

- **`#comment <window> <text>`** — Genie 4's window-title annotation is back.
  A trigger like `#comment Room $zoneid. $roomid` titles the Room panel
  **Room (69. 120)**; `#comment Room` with no text clears it. The window
  name matches a panel (`Room`, `Mapper`, …) case-insensitively. (#179)

## 🔧 Fixed

- **Intentional blank lines are preserved** — `INFO`, `LOOK <character>`,
  `HELP ADVICE` and similar output use blank lines for spacing; Genie 5 had
  been collapsing them. They now render with the same spacing as Genie 4,
  without adding stray blanks elsewhere. (#176)
- **Obvious-paths links sit on the baseline** — the room-exit direction
  links no longer render raised/superscript; they align with the
  surrounding text. (#177)
- **Script debug trace shows real line numbers** — at debug level 1+, the
  `goto` / `gosub` / `return` trace now reports the actual source line of
  the jump target instead of an internal index.

# Genie 5 — v5.0.0-alpha.8.16

A quick fix for a script-variable regression from 8.14/8.15.

## 🔧 Fixed

- **Nested `%$name_suffix` variables resolve again** — a variable name with
  an underscore suffix, like mm_train's `%$selection_DESC`, stopped
  resolving in alpha.8.14/8.15 and could surface as a `bad condition …
  unexpected '%'` error in menu scripts. The variable-name shrink search
  now breaks correctly at an underscore (as Genie 4 does), so
  `$selection_DESC` resolves as `$selection` + `_DESC` again. The
  alpha.8.14 fix this regressed (undefined skill/spell variables no longer
  erroring) stays fixed. **If you use mm_train or another menu script,
  grab this build.**

# Genie 5 — v5.0.0-alpha.8.15

Floating windows grow up, layouts remember them, and plugins get real
transform power.

## 🆕 New

- **Startup layout per character** — the Connect dialog gains a **Layout**
  dropdown: pick any saved layout (global or that profile's own) and it
  applies automatically every time that character connects. The choice
  saves with the profile — including when you hit Connect without Save.
- **`#tvar save` / `#tvar load`** — the advertised subcommands now work:
  save writes the tvars you've set this session to `tvars.cfg` (never the
  live game state), load replays them — including across restarts.
- **Plugin transform hooks are honored end-to-end** (plugin authors):
  - `OnGameText` now runs **first** in the per-line pipeline (Genie 4's
    order — plugins before triggers) and its return value is respected:
    rewrite a line and that's what scripts, triggers, and every window
    see; return null and the line is gagged everywhere. `#parse`-injected
    lines flow through the same way. Game state, the mapper, and the
    built-in trackers still read the raw server events — a plugin controls
    what's *seen*, not what *happened*.
  - New **`OnEcho(text, window)`** hook — `#echo` output, script `echo`
    lines, and system messages dispatch through plugins before display,
    same rewrite/gag contract. Genie 4 never ran echoes through plugins;
    existing plugin DLLs keep loading unchanged (default pass-through).

## 🔧 Fixed

- **One taskbar button** (#170) — floated panels no longer each claim a
  taskbar entry. They behave as proper tool windows now: a **minimize
  button** on the float's title bar, floats minimize/restore together
  with the main window, and a minimized float comes back via its Window
  menu entry.
- **Saved layouts keep floating windows** — save a layout with floated
  panels and loading it brings each one back at its saved position and
  size. Layouts saved before this release simply restore as they always
  did.
- **`$spellpreptime` is the spell's full prep length** (Genie 4 parity) —
  it had mirrored `$spelltime`'s elapsed count-up; it's now the constant
  casttime − prep-start duration, `0` when nothing is being prepared.

## 📝 Plugin-author note

Plugin dispatch moved from *last* to *first* in the per-line pipeline.
Observe-only plugins are unaffected; a plugin that relied on seeing lines
after scripts/triggers acted will notice the order change.

# Genie 5 — v5.0.0-alpha.8.14

Three community-reported fixes, all in Genie 4 parity territory: **script
variables and your hands now behave exactly like Genie 3/4.**

## 🔧 Fixed

- **`$righthand` / `$lefthand` carry the full display name** (#172) — Genie
  3/4 set these from the item's display name ("whiskey jug") and
  `$righthandnoun`/`$lefthandnoun` from the bare noun ("jug"); Genie 5 had
  both as the noun. The hands display in the status bar shows the full name
  now too. Live-verified in-game.
- **Undefined skill / spell variables no longer error** (#171) — lines like
  `if ($Outdoorsmanship.Ranks >= 1750)` or
  `if ($SpellTimer.Sanctuary.active = 1)` threw
  `bad condition … missing ')'` when the Experience or Active Spells window
  hadn't populated the variable yet. The engine's variable-name matching
  could stop mid-word and splice a shorter variable (`$out`, `$spelltime`)
  into the middle of the name; it now only matches at word boundaries. An
  unpopulated variable simply evaluates false — same as Genie 3/4 — and
  resolves normally once the skill or spell data arrives.
- **`roomname` preset colors the room title** (#174) — a preset rule for
  `roomname` now paints the room-title line, matching Genie 4.

# Genie 5 — v5.0.0-alpha.8.13

A quick follow-up to 8.12, all about highlights: **they now paint in every
window — and you can choose exactly which ones.**

## 🔧 Fixed

- **Highlights work in the Room, Mobs, and Players panels** — user highlight
  rules (and Names colors) previously painted only in the game window and
  the stream tabs; in the Room panel only the objects line was styled, and
  the Mobs / Players panels rendered plain. All three now run the same
  highlight pipeline as the game window, and the Room panel repaints in
  place when you edit rules mid-session. (From a field report: imported
  Genie 4 highlights worked everywhere except on room text.)

## 🆕 New

- **Per-window highlight scoping** — every highlight rule has an optional
  **Windows** list (Highlights tab, new field + column): leave it blank and
  the rule paints everywhere (the default — existing and imported rules are
  unchanged), or list window ids (`main`, `room`, `mobs`, `players`,
  `backpack`, or a stream tab like `thoughts`) to restrict it. Also
  available as the last argument of `#highlight add`, and shown by
  `#highlight list` as `@room,main`. The scope is stored on the Genie 5
  side — `highlights.cfg` stays byte-compatible with Genie 4.

# Genie 5 — v5.0.0-alpha.8.12

The headline: **Inventory View is now a first-class window** — your
characters' belongings as one searchable, sortable catalog.

## 🆕 New

- **Inventory View window** (Window menu, or `/iv open`) — run `/iv scan`
  while connected and Genie catalogs everything you own: items on your
  person, your **vault** (if you're holding a vault book), your **deed
  register**, your **home**, and **Trader storage**, per character, saved
  between sessions in the same `InventoryView.xml` format the Genie 4
  plugin used (existing files carry over — old catalogs damaged by DR's
  newer merged `INV LIST` output are repaired automatically on load).
  - **Search all characters** — live filter; matches highlight, their
    container chain stays visible.
  - **Wt / Size columns** — weight (stones) and dimensions per item,
    resolved from Elanthipedia's item database in the background the
    first time and cached locally after that. Undocumented items stay
    blank.
  - **Sortable columns** — click **Item**, **Wt**, or **Size** to sort
    within each container; click again to flip.
  - **Wiki Lookup** — jumps straight to the item's Elanthipedia page
    when one exists, else the wiki's search.
  - **Find in Shops** (also `/iv shops <text>`) — searches current
    player-shop listings, with data from the community-run
    [DR Service Plaza](https://drservice.info/Plaza/): price, shop,
    room, owner, and town. Fetched at most once per 6 hours.
  - **Export** to CSV, and per-character **Remove** (two-step confirm).
  - Replaces the external `Plugin_InventoryViewV5` DLL — a leftover copy
    in your Plugins folder is skipped automatically. `/iv help` lists
    every command; a scan still ends with the scriptable
    `InventoryView scan complete` line.
- **`#browser <url>`** — opens your OS-default browser (Genie 4 parity;
  previously "Unknown command: browser").
- **`#queue clear`** — flushes every queued-but-unsent command: the
  RT-gated command queue and running scripts' pending `put`/`send`
  segments (Genie 4 parity; travel.cmd's `RETURN_CLEAR` relies on it).

## 🔧 Fixed

- **`$game` / `$charactername` now come from the server** — the login
  stream's identity tag corrects them a few lines into any connection,
  which matters most for Lich sessions where the connect dialog can't
  know the instance (scripts branch on `$game` for Platinum/Fallen). The
  Lich tab also gains an **Instance** picker to seed the value.
- **Script diagnostics** — the `[script] name started` line now shows
  the resolved file path (running the *other* copy of a script is the
  classic "my fix didn't take"), a malformed `waiteval` warns once
  instead of hanging silently, and conditions accept Genie 4's
  trailing-paren leniency (`if (exists("x")) ) then` no longer reads as
  false).

# Genie 5 — v5.0.0-alpha.8.11

A small, focused release: **scripts can now run client /commands.**

## 🔧 Fixed

- **Scripts can drive client /commands** — `put /sort weapon`,
  `send /sort weapon`, and a bare `/sort weapon` script line now run the
  Circle Calculator (and every other tracker command — `/calc`, `/tt`,
  `/spelltimer`, `/exp`) exactly like typed input, instead of leaking the
  literal text to the game server. Claimed commands never touch the wire
  and don't consume the type-ahead budget; anything no tracker claims
  still goes to the game verbatim. The semicolon form
  (`put look;/sort weapon`) and delayed sends (`send 0.5 /sort`) work
  too. (#169)

## 📝 Script-author note

`#put /sort weapon` (leading `#`) is a **comment** in the script
language — Genie 4 parity — and is ignored by design. Use
`put /sort weapon` or a bare `/sort weapon` line.

# Genie 5 — v5.0.0-alpha.8.10

A bug-sweep release with one theme: **rules you import or save now load back
exactly as written.** Every fix came out of a single live smoke-test evening.

## 🔧 Fixed

- **Genie 4 imports survive a restart** — per-character imports were saved
  into a `Config/Profiles/{guid}/` folder the engine never read, so a "This
  character only" import silently vanished on relaunch. Core and the app now
  share one path contract (`Profiles/{Character}-{Account}/`), legacy GUID
  folders migrate automatically on first use, and the Configuration dialog
  saves to the same place the engine loads from. (#163)
- **Rule files are always real cfg files** — the Import dialog had been
  writing JSON into `.cfg`-named files; at connect the loader replayed those
  lines through the command pipeline, whose fallthrough sent them to the game
  server as typed commands. Saves and the import now share one cfg-format
  writer; loaders dispatch only #commands (file content can never reach the
  game) and self-heal legacy JSON saves by converting them in place on the
  next load. (#168)
- **Loads no longer corrupt rules or flood the login** — replaying saved
  rules doesn't variable-expand them any more (a trigger saved with pattern
  `$monstercount` came back as the literal `0`), and the per-rule
  "Trigger added: …" confirmations are silent during loads — one
  "Triggers Loaded" summary per file instead of a thousand-line wall. A class
  literally named `list` also restores correctly again. (#168)
- **Typed `#action {command} when {pattern}`** stored the rule transposed —
  action `when`, your pattern in the class column — creating a trigger that
  fired the literal command "when". Genie 4's action-first form now parses
  correctly from the command bar, as it always did inside scripts. (#162)
- **File → Import from Genie 4 works on a fresh launch** — it no longer
  claims the app is "still initialising" until you type a command. (#164)
- **Phantom walk strip** — the Mapper's walk indicator (Resume/Cancel +
  progress bar) no longer renders on a fresh launch with no walk active. (#165)
- **Analytics axis precision** — a "Rank over time" range spanning less than
  one rank shows decimal y-axis labels (131.66 / 131.68 / …) instead of the
  same integer on every tick; the hover badge matches the axis. (#166)
- `/sort` help text mentions the accepted `all` token (CircleCalc).

# Genie 5 — v5.0.0-alpha.8.9

A script-management milestone: the Scripts window grows into a full **Script
Manager**, the Injuries panel gets a proper body-part display, and a cluster of
script-variable parity gaps closes.

## ✨ New

- **Script Manager** — the Scripts window is now a full management panel
  (Scripts → Script Manager):
  - **Library tree** of your scripts folder (subfolders included) with a filter
    box, live folder watching, and preserved expansion across refreshes.
  - **Running scripts** with pause state, elapsed time, and the current line;
    a detail strip for the selected script; per-row actions (pause/resume,
    abort, reload, vars, trace, debug level, edit).
  - **Run with arguments**, inline new-script creation, two-step delete, and
    right-click menus on both the library tree and running rows.
  - **Script Bar chips** gain the same right-click menu, with live paused-state
    sync.
  - **`#script` command parity with Genie 4** — every panel action routes
    through it: `abort`/`pause`/`resume`/`pauseorresume` accept `all` and
    `except <name>`, `#script reload` hot-swaps a running script's file at its
    next `goto` (state preserved), plus `trace`, `vars`, `debug 0-10`, and
    `explorer` (opens the panel). `#script` alone lists running scripts in the
    Genie 4 status format.
  - **External Editor picker** — Scripts → External Editor shows which editor
    Edit will use and lets you change it or reset to the OS default (same
    setting as Display Settings).
- **Injuries body display** — the Injuries panel renders each body part as a
  sprite with severity colour variants (healthy ghost, wound 1–3, scar, nerve
  damage), in a compact 4×4 grid or an assembled figure — toggle in the panel
  or via `#config injurieslayout figure|grid`. Readings stay listed in words,
  so colour is never the only signal.
- **`$spellpreptime`** reserved script variable — the current spell's prep
  duration, alongside `$spellstarttime`/`$spelltime`.

## 🔧 Fixed

- **Window-menu Copy** — right-click → Copy now copies the full highlighted
  selection. It had silently copied nothing (then only the right-clicked line):
  the menu resolved its target to the individual line under the pointer rather
  than the window that owns the menu. Ctrl+C was never affected.
- **`$` variable scoping matches Genie 4** — `$name` resolves globals only
  (`#tvar`/`#var`/events) and no longer falls back to script-local `%`
  variables, fixing globals set through `#link → #parse` menu-script chains
  being shadowed by same-named locals. `$argcount` — which had only worked via
  that fallback — is restored as a true `$`-frame token: script args at top
  level, gosub args inside a gosub, capture count after a capturing match.
- **Mapper legend placement** — on dense maps (e.g. Throne City) the colour
  legend tests each viewport corner against the actual room boxes instead of
  the zone's bounding box, so it lands in a genuinely clear corner instead of
  covering rooms.
- **Cross-zone wait bar** — the "boarding boat · time left" text updates every
  second again (it could stick at just the separator).
- **Details side-tab** — the collapsed DETAILS caption renders vertically
  instead of clipping.

# Genie 5 — v5.0.0-alpha.8.8

Stability and mapper groundwork fixes.

## 🔧 Fixed

- **Connect / reconnect race** — an auto-reconnect racing a manual connect could
  interleave, with the second attempt clobbering the connection the first just
  made. Connects are now serialized, so overlapping connect/reconnect attempts
  always settle on a single clean session.
- **Cross-zone map connections** — the placeholder `ZoneConnections.xml` that
  Genie seeds on first launch no longer shadows the cross-zone links derived from
  your maps' border-room notes. Hand-authored connections now augment the derived
  graph instead of replacing it wholesale. (Groundwork for multi-zone travel;
  cross-zone routing itself still depends on per-room server ids your maps may not
  yet carry.)

# Genie 5 — v5.0.0-alpha.8.7

Two Genie 4 command-parity fixes: `#send` again queues with an optional delay
instead of firing immediately like `#put`, and `#beep` / `#bell` sound the
system alert instead of reporting an unknown command.

## 🔧 Fixed

- **`#send` delay & queue** — `#send` had behaved like `#put` (send right now).
  It again matches Genie 4: it queues through the roundtime gate with an optional
  leading delay, and `#send clear` empties the queue. `#send 5 stow my gem` waits
  5 seconds (plus roundtime), then sends `stow my gem`; `#put` still sends
  immediately. Scripts that rely on `#send N …` — such as retry-after-web combat
  loops — now behave as intended instead of transmitting the literal delay.
- **`#beep` / `#bell`** — both previously printed `Unknown command: beep`. They
  now sound the system alert, respecting the **Play Sounds** setting: a native
  beep on Windows, the system alert on macOS, and the terminal bell on Linux.
  Handy as a trigger action or a hunting-script alert.

# Genie 5 — v5.0.0-alpha.8.6

A Genie 4 parity and polish pass: a connect-time **flags check** that warns when
DragonRealms' `flags` settings would confuse the parser, the **Show in Main
Window** stream toggle on the right-click menu, `#lc` Lich shortcuts, and a batch
of parser and travel fixes.

## ✨ New

- **`flags` check at connect ([#29](https://github.com/GenieClient/Genie5/issues/29))**
  — Genie silently reads DragonRealms' `flags` settings once when you connect and
  warns if any of them would change what the parser sees (e.g. `RoomBrief`,
  `MonsterBold`, `ShowRoomID`, `StatusPrompt`). If a flag is in an untested state,
  a single advisory line tells you which one and how to restore it — so
  "my room window looks wrong" has an answer instead of silent misparsing. The
  probe never displays; a `flags` you type yourself still shows normally. Turn it
  off with `#config flagscheck off`.
- **"Show in Main Window" on the stream right-click menu** — every stream window
  (Logons, Talk, Combat, …) now has a **Show in Main Window** toggle in its
  right-click menu, matching the Configuration → Layout checkbox. It's **on by
  default**, so streams mirror into the main game window until you opt one out —
  turn it off for a stream you only want in its own panel.
- **`#lc` / `#lconnect` / `#ls` Lich shortcuts** — Genie 4's short aliases for
  `#lichconnect` (`#lc`, `#lconnect`) and a `#ls` / `#lichsettings` command that
  prints the Lich configuration. New **opt-in Lich auto-launch** (off by default):
  set `#config lichpath {…}` and `#config lichautolaunch on` and a Lich-proxy
  connect will start Lich for you if it isn't already running, then connect. With
  it off (the default) these verbs attach to an already-running Lich exactly as
  before.

## 🐛 Fixed

- **Paired `<b>` bold text ([#160](https://github.com/GenieClient/Genie5/issues/160))**
  — help text that uses HTML-style `<b>…</b>` for emphasis (e.g. `PROFILE HELP`)
  now renders bold instead of leaking the raw tags.
- **`#goto` while already walking ([#96](https://github.com/GenieClient/Genie5/issues/96))**
  — a new `#goto` now interrupts the walk in progress and starts the new one,
  instead of being silently rejected. Scripts that `matchwait` on the second
  `#goto` no longer hang forever.
- **Stream menu / Layout-tab desync** — a stream's "Show in Main Window" (and
  Time Stamp / Name List Only / Word Wrap) right-click checkmark now matches its
  saved setting after connect, instead of showing the built-in default.

# Genie 5 — v5.0.0-alpha.8.5

## ✨ New

- **Analytics window** — Window → Analytics opens a skill-history dashboard:

- **Analytics window** — Window → Analytics opens a skill-history dashboard:
  live **XP/hour** and per-skill gain bars for the current session, long-horizon
  **skill-gain curves** (7/30/90 days/All), and a **session list with
  compare-up-to-3** gain-curve overlay. History records locally as you play
  (own character's skill table only, never uploaded — see PRIVACY.md); a
  one-time notice at first connect explains the recording and offers to turn
  it off. Configure via `#config analytics` / `analyticsinterval` /
  `analyticsretentiondays`, or the panel's inline Record/retention controls.
  Raw snapshots older than the retention window (default 90 days) fold into
  permanent per-day rollups, so charts keep their history at ~1 KB/day.
- **Screen-reader support (first pass)** — the command input, hands strips,
  vitals bars, script bar, find bars, and the Connect / Configuration / import
  / updates dialogs now carry accessibility names readable by NVDA and
  Narrator; hand and prepared-spell changes announce politely. Windows has the
  fullest support; macOS is partial and Linux screen readers aren't supported
  by the UI framework yet — the built-in TTS (`#tts`) is the path there. See
  `docs/accessibility.md`.
- **Text-to-Speech settings tab** — Configuration → Text-to-Speech: master
  read-aloud switch, a per-stream grid of **read + priority** controls, voice
  picker with a **Test** button, and rate/volume sliders. All backed by the
  same settings.cfg keys as `#tts`, so commands and UI stay in sync.
- **`#tts priority`** — per-stream read-aloud urgency overrides
  (`#tts priority <stream> <low|normal|high|default>`, new
  `ttsstreampriority` config key). Defaults unchanged: whispers/deaths barge
  in, logons/atmospherics/familiar yield, everything else is normal.
- **Name-list highlight colours + `#names` command
  ([#154](https://github.com/GenieClient/Genie5/issues/154),
  [#148](https://github.com/GenieClient/Genie5/issues/148))** — a name rule's
  colour now actually paints on game and stream text (before, it only drove the
  Name-List-Only filter). New typed `#names` / `#name` family — add / remove /
  list / clear / save / load — so scripts and the command bar can manage the
  names list without the dialog.
- **`#preset` command ([#149](https://github.com/GenieClient/Genie5/issues/149))**
  — set a token's colour from the command line or a script: `#preset {id} {fg}
  [{bg}]` (known tokens only), plus list / save / load / reset. Preset overrides
  now persist across restarts.
- **Trigger `eval` + `matchall`
  ([#150](https://github.com/GenieClient/Genie5/issues/150),
  [#23](https://github.com/GenieClient/Genie5/issues/23))** — opt-in per rule.
  `eval` evaluates `{…}` expression blocks in the action (math / functions /
  variables) before it fires; `matchall` fires the action once per match on the
  line (each with its own `$1..$n`) instead of once for the first match. Both
  are keywords on `#trigger add` and checkboxes in the Triggers panel.
- **Experience window — Genie 4 layout
  ([#144](https://github.com/GenieClient/Genie5/issues/144))** — `#config
  experienceg4layout` drops the "Learning Skills" summary to a footer beneath
  the skill list (the classic EXPTracker look) instead of a header on top.
- **Help ▸ Changelog ([#155](https://github.com/GenieClient/Genie5/issues/155))**
  — read this build's release notes in-app, without opening the Releases page.
- **Genie 4 parity odds & ends
  ([#151](https://github.com/GenieClient/Genie5/issues/151))** — `#ignore` (an
  alias for `#gag`), an `ignorescriptwarnings` toggle to silence non-fatal
  script parse advisories, and the reserved script variables `$year` / `$month`
  / `$spellstarttime`.

## 🐛 Fixed

- **Name highlight colours never rendered
  ([#154](https://github.com/GenieClient/Genie5/issues/154))** — see above; name
  rules also now save and reload across launches (they weren't persisting at all).
- **Thoughts stream colour** — the Thoughts stream now shows its palette colour
  (Cyan by default) instead of the default foreground.

# Genie 5 — v5.0.0-alpha.8.4

Genie can now help improve its own parser: when the game sends an element it
doesn't recognize yet, a one-click prompt drafts a pre-redacted GitHub issue
for you to review and submit.

> **Alpha software.** Windows SmartScreen may warn on first launch
> (More info → Run anyway) while code signing is being rolled out — tracked
> in #33.

## ✨ New

- **Report parser gaps (#152)** — if DragonRealms ever sends an element Genie's
  parser doesn't handle yet, a slim notice appears above the vitals bar offering
  to report it. One click opens a **pre-filled GitHub issue** in your browser,
  with the sample **already redacted** (other players' speech removed) and your
  Genie version attached — nothing is posted until you review it and press
  Submit. A one-click way to help the parser keep pace as the game evolves; each
  unknown element only asks once per session.

# Genie 5 — v5.0.0-alpha.8.3

The Experience window catches up to Genie 3/4 — session rank-gain, numeric
mindstates, and your own highlights now colour it — alongside a Display
Settings Theme manager, three dock-window tools, and a batch of highlight
fixes.

> **Alpha software.** Windows SmartScreen may warn on first launch
> (More info → Run anyway) while code signing is being rolled out — tracked
> in #33.

## ✨ New

- **Experience window Genie 3/4 parity (#144)** — a **Track gain** checkbox
  shows the ranks each skill has gained this session plus a running session
  total; the **Numbers Only** and **Short Names** density stops now carry the
  mindstate as a number (the field you actually watch); your **highlight
  rules colour the panel**; and the header shows how many skills are
  learning, how many are mind-locked, and the elapsed session time.
- **Display Settings → Theme tab (#20)** — manage themes from one place:
  import and export theme JSON, duplicate a preset to tweak it, and delete
  the ones you don't use. The secondary dialogs (About, Connect, Updates, …)
  now follow the active theme too.
- **Dock-window Save As…, Find…, and Word Wrap (#120)** — right-click a text
  window to save its contents to a file, search within it (the same find bar
  the game window uses), or toggle word wrap — plus a fix so the window
  menu's Copy acts on the right window.

## 🐛 Fixes

- **Roundtime highlight (#145)** — the long form `Roundtime: 3 seconds.` now
  highlights the whole word, not just `sec`.
- **Highlight editing (#142)** — editing a saved highlight updates it in
  place instead of leaving the old entry behind and adding a duplicate.
- **Highlight priority (#143)** — your highlight rules now win over the
  built-in default colours (room titles, numbers), so a rule aimed at the
  room name or the EXP numbers takes effect. Genie 3/4 semantics.

## 🙏 Thanks

Saragos, for the #142 / #143 / #144 / #145 reports.

# Genie 5 — v5.0.0-alpha.8.2

Themes arrive: seven built-in looks (including Light, High Contrast, and
Solarized) with a live in-app theme editor — plus three community-requested
input features from Genie 3/4, spoken-alert upgrades, and a batch of
script-engine fixes from the mm_train review.

> **Alpha software.** Windows SmartScreen may warn on first launch
> (More info → Run anyway) while code signing is being rolled out — tracked
> in #33.

## ✨ New

- **UI Themes (#20, first wave)** — Edit → Theme picks from seven built-in
  presets: **Dark** (the classic), **Light**, **Genie 4 Classic**,
  **High Contrast**, **Solarized Dark**, **Solarized Light**, and
  **Wrayth-style**. The whole app repaints live — no restart.
- **Theme editor** — Edit → Theme → **Edit Theme…** opens a color-role
  editor (surfaces, text, accents, vitals bars, game text) with live
  preview while you drag; save your palette as a custom theme. Custom
  themes are shareable JSON files in `Config/Themes`. Your per-window and
  per-stream color overrides always win over the theme.
- **Type anywhere, it lands in the command bar (#141)** — typing while a
  panel, button, or the game text has focus routes straight into the input
  box, Genie 3/4 style. No more clicking back into the command bar.
- **The rest of the 10-key hotkeys (#140)** — numpad `/` `*` `-` `+` now
  fire `assess` / `health` / `fatigue` / `look` by default (rebindable in
  the Macros panel; existing profiles pick them up automatically unless
  you've bound those keys yourself).
- **`#flash` (#139)** — flashes the taskbar entry (Windows) or bounces the
  dock icon (macOS) until you refocus the window; classic trigger fodder
  for "something needs your eyes." No-op on Linux for now.
- **Time Tracker window** — the Elanthian clock/calendar is now a proper
  dockable panel with rebuilt date math.
- **`#statusbar` slots** — Genie 4 parity: ten positional slots rendered
  under the vitals status bar (plus `#statusbar clearall`), no longer
  squatting in the Script Bar.
- **Spoken alerts** — per-rule **Speak** on highlights and triggers, and
  `#tts rate` / `#tts volume` controls.

## 🔧 Fixed

- **mm_train-style menu scripts** — a batch of script-engine fixes:
  `#clear <name>` clears named windows, `#script abort` parity, doubled
  separators no longer produce phantom empty arguments, bare multi-word
  operands compare correctly, inline `{#eval …}` works in `#var`/`#tvar`,
  quoted `#echo ">window text"` routes correctly, and `triggeroninput`
  sees typed commands.
- **Plugin slash-commands** — plugin input dispatch is wired back into the
  command pipeline (`/iv` and friends reach plugins again).
- **Maps updater** — no more phantom "Updates available: Maps" every
  launch; applied zone versions are now tracked, so the banner only
  appears for genuinely new map data. (Existing installs will see one
  last update pass that records versions, then it goes quiet.)

# Genie 5 — v5.0.0-alpha.8.1

A portable-install follow-up driven by community reports: the executable is
now `Genie5.exe` everywhere, and Genie announces which data folder it is
using the moment it starts.

> **Alpha software.** Windows SmartScreen may warn on first launch
> (More info → Run anyway) while code signing is being rolled out — tracked
> in #33.

## ✨ New

- **`[data]` startup line** — the first line in the game window shows the
  data root Genie resolved and the mode it chose, e.g.
  `[data] root: D:\Genie 5 (portable)`. If a connect profile's Data
  Directory override repoints scripts/rules/layouts somewhere else, a second
  `[data] profile override: …` line says so. "Which folder is Genie actually
  reading?" is now answered at a glance (#138).

## 🔧 Changed

- **The executable is `Genie5.exe` on every platform (#137)** — the app exe,
  the process name in Task Manager, and the portable launcher now all say
  `Genie5`. Previously the portable zip's launcher was `Genie5.exe` but the
  app it started was `Genie.exe`, which made pinned icons and shortcuts tell
  a confusing story after auto-updates — and collided with Genie 4's own
  `Genie.exe` for players running both.

> **⚠️ One-time shortcut note (portable installs).** If you made a shortcut
> directly to `current\Genie.exe`, it stops working after this update — the
> file is now `current\Genie5.exe`. Re-point shortcuts at the root
> `Genie5.exe`, which survives every update. Start-menu shortcuts from the
> Setup install update themselves.

# Genie 5 — v5.0.0-alpha.8

The Genie 4 menu-parity milestone: the full menu audit closes with master
toggles, an Icon Bar, Update Settings, and a stack of muscle-memory items —
plus an Injuries panel, a Scripts updater, a Lich-attach fix, and a round of
scripting-language fixes from community reports.

> **Alpha software.** Windows SmartScreen may warn on first launch
> (More info → Run anyway) while code signing is being rolled out — tracked
> in #33.

## ✨ New

- **Master Toggles (File menu)** — turn whole rule engines on or off without
  touching the rules: Highlights, Triggers, Substitutes, Gags, Aliases, and
  Images. Rules stay loaded and editable while off; each toggle is also a
  `#config` key (`#config triggers off`) and the menu stays in sync either
  way. Images clears or re-fetches the room art live.
- **Icon Bar** — Genie 4's status strip returns as colour-coded chips below
  the vitals bar: your posture (dead / standing / kneeling / sitting / prone)
  plus STUNNED, BLEEDING, HIDDEN, INVISIBLE, WEBBED, JOINED — and two Genie 4
  never had: POISONED and DISEASED. Dims while disconnected. Layout ▸ Icon
  Bar to hide.
- **Injuries panel (#18)** — a dockable body silhouette showing per-region
  wounds and scars from the game's injury data, colour-coded by severity with
  a text list alongside. An opt-in auto-refresh (`#config injuriespoll N`)
  can poll `health` to refine the nervous-system reading while the panel is
  open.
- **Scripts updater** — the Updates dialog grows a Scripts tab: subscribe to
  GitHub script repositories and pull new/changed `.cmd`/`.js` files like a
  git pull, subfolders included; your local-only files are never touched.
  The community DR-Genie-Scripts repo ships as a ready-to-enable row.
- **Update Settings (Help menu)** — choose what the silent startup check
  covers (Core / Maps / Plugins / Scripts) and what it may install by itself.
  Auto-applied client updates install when you *close* Genie — never a
  mid-session restart. A quiet notice above the status bar reports "Updates
  available" / "Auto-updated" and opens the dialog on click.
- **Open Directory (File menu)** — jump to any Genie data folder: Data root,
  Config (profile-aware), Logs, Maps, Scripts, Plugins.
- **Menu parity round-up** — Auto Log checkbox (applies live mid-session),
  Edit ▸ Paste Multi Line, Layout ▸ Always on Top, Layout ▸ Align Input to
  Game Window (the command bar tracks the Game window's width), Layout ▸
  Magic Panels (hide the mana bar / cast bar / spell labels on a non-caster),
  and the room-art panel takes its Genie 4 name: **Portrait**.
- **PageUp / PageDown scrolling (#136)** — page the selected game window from
  the keyboard; Ctrl+PageUp/PageDown jump to top/bottom. Focus stays in the
  command bar, Genie 3/4 style.

## 🐛 Fixed

- **Lich attach shows your room and character (#126, #127)** — attaching to a
  running Lich session after Lich did the login left the Room panel and title
  bar empty; Genie now rebuilds both from the first `look` after attach.
- **Script `count()` counts occurrences (#134)** — Genie 4 semantics restored:
  `count("a|b|c","|")` is the separator count, so classic `0..count`
  inclusive loops over pipe lists work again.
- **`if` with an unset variable no longer eats the whole condition (#133)** —
  a missing operand (`(%unset = 1)` arriving as `( = 1)`) reads as the empty
  string, so the defined side of an `||` still decides the outcome.
- **Unbalanced-quote hint (#135)** — when a stray quote makes an `if` line
  unparseable, the "missing 'then'" warning now suggests the actual problem:
  `(unbalanced " quotes?)`.
- **Bad conditions warn instead of failing silently** — a condition that
  can't parse echoes a once-per-line `[script] … bad condition` notice
  (covers hung `waiteval` too) instead of silently evaluating false.
- **Open Scripts Folder** — no longer fails with "Location is not available"
  on some Windows setups; it now opens the folder the same way every other
  folder menu item does.

# Genie 5 — v5.0.0-alpha.7.11

Menu-script windows arrive — the Genie 4 named-window command family (`#log`,
`#link`, `#clear`, `#window`) — plus directed-echo routing fixes from a
community report, MonsterBold in the Room panel, and filter boxes on the
Configuration panels.

> **Alpha software.** Builds are **unsigned** for most platforms — Windows
> SmartScreen will warn on first launch (More info → Run anyway). Signing is
> tracked in #33.

## ✨ New

- **Named-window commands** — the Genie 4 menu-script toolkit now works:
  `#window add|open|show|close|hide|remove|clear "Name"` manages script-created
  dock windows, `#link [>window] {text} {command}` renders a clickable line that
  runs its command when clicked, `#clear [>window]` wipes a window in place, and
  `#log [>file] text` appends to a log file under your Logs directory (the bare
  form targets the per-character daily log, banner and all). Classic Genie 4
  menu scripts like `mm_train` run as-is.
- **MonsterBold in the Room panel** — the room objects line now golds creature
  and NPC names the same way the game and stream windows do, honouring the
  MonsterBold toggle and the `creatures` preset colour.
- **Configuration panel filters** — Aliases, Triggers, Highlight Strings,
  Substitutes and Gags each get a type-to-filter box, so a several-hundred-line
  trigger list is navigable again.
- **Per-stream "Also show in Main"** — each stream window (Combat, Talk,
  Whispers, …) has a Layout-tab toggle to additionally echo its lines into the
  main game window, Genie 4-style.
- **Script Bar debug readout** — each running-script chip shows the script's
  live `#debug` trace level (`dbg:N`).

## 🐛 Fixed

- **`#echo >Main` no longer vanishes** — echoing to `Main`/`Game` or to a
  built-in stream window (`>Combat`, `>Talk`, `>Thoughts`, …) now reaches that
  window; previously only `>Log`/`>ItemLog` worked and everything else was
  silently dropped. Colours are honoured, and non-text panels (`>Mapper`,
  `>Vitals`, …) fall back to Main instead of eating the text.
- **Junk `>Log` window** — an `#echo` target variable whose value already
  carried a chevron (`var w >Log` + `#echo >$w …`) manufactured a window
  literally named `>Log`; extra chevrons are now trimmed so it lands in Log.
- **Raw XML window font** — the Raw XML panel now honours the Layout-tab font
  instead of a hardcoded one.

# Genie 5 — v5.0.0-alpha.7.10

An Experience-window density control, Active Spells promoted to a proper window,
and a tidier `#config list`.

> **Alpha software.** Builds are **unsigned** for most platforms — Windows
> SmartScreen will warn on first launch (More info → Run anyway). Signing is
> tracked in #33.

## ✨ New

- **Experience density slider (#125)** — the Experience panel now has a **Density**
  slider that condenses each skill line to taste: **Full → No count → Numbers
  only → Short names → Brief**. The slider, the `#config experiencedensity`
  command, and `settings.cfg` all drive the one setting, and dragging re-renders
  the panel live without spamming the Game window.
- **Active Spells window (#112)** — Active Spells is now a first-class dock tool:
  it no longer springs back open after you close it, and it carries the standard
  window decorations in windowed / MDI mode.

## 🔧 Improved

- **`#config list` grouped by category** — the settings dump is now organised into
  labelled sections instead of one flat wall of keys, so related options sit
  together.

# Genie 5 — v5.0.0-alpha.7.9

A scripting-parity and readability release — three Genie 4 script-language fixes
from community reports, a `#goto` combat-retreat fix, and **MonsterBold**: DR's
creature and NPC names now stand out in colour.

> **Alpha software.** Builds are **unsigned** for most platforms — Windows
> SmartScreen will warn on first launch (More info → Run anyway). Signing is
> tracked in #33.

## ✨ New

- **MonsterBold (#131)** — the creature and NPC names (and combat messages) that
  DR marks as "monster bold" now render in a distinct colour — default **gold**,
  the traditional Wrayth / Genie 3-4 look — in the main window and every stream
  window, so mobiles pop out of a busy scroll. **On by default.** Toggle it live
  from **Config → Highlights → Presets** (the new *MonsterBold* checkbox) or with
  `#config monsterbold on|off`, and recolour it via the `creatures` preset. Note
  it bolds every mobile DR tags — friendly NPCs (guards, shopkeepers) as well as
  hostile creatures — exactly as Wrayth does.

## 🐛 Fixes

- **`#goto` retreats when engaged (#130)** — auto-walk and travel scripts driving
  movement with `#goto` would stall when a creature had you engaged at melee or
  pole range. The walker now retreats and retries the step, matching Genie 3/4.
- **Nested variables expand inside-out (#128)** — stacked references like
  `$%output` and `%harness%counter` now resolve the inner variable first
  (right-to-left), matching Genie 4, instead of leaving `$var1` / dropping the
  prefix.
- **`def()` sees `#var` variables (#129)** — `def(name)` / `defined(name)` now
  checks the persistent `#var` store and reports **existence** (Genie 4
  semantics), so a variable set with `#var` — even to an empty value — reads as
  defined.
- **`\;` escape in the command separator (#132)** — a backslash-escaped semicolon
  (and a `;` inside `"quotes"` or `{braces}`) no longer splits a command
  mid-value, so `#var t a\;b` stores the whole `a\;b` instead of truncating and
  sending the tail to the game.

# Genie 5 — v5.0.0-alpha.7.8

A travel-and-mapper polish release — smarter auto-walk routing, a movement
pacing fix, and two Mapper window annoyances put to rest.

> **Alpha software.** Builds are **unsigned** for most platforms — Windows
> SmartScreen will warn on first launch (More info → Run anyway). Signing is
> tracked in #33.

## ✨ New

- **Skill-aware travel routing (#122)** — auto-walk now weighs effort-heavy exits
  like swimming and climbing against your **Athletics** rank. A strong swimmer
  takes the water instead of waiting on a ferry; a weak one still routes around
  it. The single-zone and multi-zone pathfinders now score an edge identically,
  so routes stay consistent however far you travel.

## 🐛 Fixes

- **Travel pacing prefixes leaking to the game (#123)** — map movement could send
  a `slow`/`rt` pacing prefix to DR verbatim, which the game rejected with "Please
  rephrase that command." The prefix is now stripped before the move is sent.
- **One Mapper right-click menu** — right-clicking a room opened two overlapping
  menus (the room actions plus the window's Float / Close), and a second click
  could stack another copy. It's now a single menu: room actions grey out when you
  click empty space, Float / Close are folded in, and any previous menu closes
  first.
- **Duplicate Mapper window on layout change** — floating a tool (the default
  layout floats the Mapper) and then **Reset to Default Layout** — or toggling
  windowed mode — left the old floating window orphaned beside its rebuilt copy.
  The outgoing floating windows are now torn down on rebuild.

Under the hood this release also lays the groundwork for **cross-zone travel** (a
whole-Maps room index and automatic zone-link derivation). It isn't active yet —
single-zone travel is unchanged — but it's the foundation the next release builds
on.

# Genie 5 — v5.0.0-alpha.7.7

A community bug-fix and polish release — clickable news listings, clearer
disconnect feedback, an accurate mob count, and a Room window that wraps again in
windowed mode. Most of these came straight from issue reports; thanks to everyone
who filed them.

> **Alpha software.** Builds are **unsigned** for most platforms — Windows
> SmartScreen will warn on first launch (More info → Run anyway). Signing is
> tracked in #33.

## ✨ New

- **Clickable news listings (#30)** — DR's `news` listing arrives as plain text
  with no links, so the numbered items weren't clickable. Genie 5 now synthesizes
  a click target over each numbered line (e.g. `news 1 2`), so you can open an
  article straight from the list.
- **Disconnect feedback (#114)** — leaving the game is now unmissable: a
  timestamped `disconnected` line in the Game window (Genie 4 parity) plus an
  optional "Disconnected" popup. It's suppressed while auto-reconnecting, and the
  popup can be turned off under **Window → Disconnect Popup** (the line always
  shows regardless).

## 🐛 Fixes

- **Mob count for same-type creatures (#118)** — two creatures joined by "and"
  with no comma ("a giant viper and a giant viper") were collapsed into a single
  entry, throwing the count off. Each creature is now split and counted
  individually, so the Mobs panel and `$monstercount` are correct.
- **Room window wrapping in MDI (#124)** — in windowed/MDI mode the Room window
  stopped wrapping and ran off the edge. It wraps again. (Docked/tabbed mode was
  never affected.)

# Genie 5 — v5.0.0-alpha.7.6

The **Genie 4 script-language parity** release — a pass over the script
interpreter to match Genie 4 behaviour where Genie 5 silently diverged. Verified
against the community script corpus (Tirost DR-Genie-Scripts + EtherianDR, ~130
scripts) and locked behind a new unit-test project.

> **Alpha software.** Builds are **unsigned** for most platforms — Windows
> SmartScreen will warn on first launch (More info → Run anyway). Signing is
> tracked in #33.

Some of these are **behaviour changes** — a script written against the older
Genie 5 behaviour may need a tweak.

## ⚠️ Behaviour changes (Genie 4 parity)

- **`match(a, b)` is now exact, case-sensitive equality** — it previously behaved
  like a case-insensitive `contains` (substring).
- **String predicates are now case-sensitive** — `contains`, `instr`/`instring`,
  `startswith`, `endswith`. (Real scripts are unaffected: their needles already
  match the game text's case.)
- **`indexof` / `lastindexof` are now 1-based** — a hit returns its position
  starting at **1**, and **not-found returns 0** (was 0-based, with -1 for
  not-found). This makes the common `if !indexof(haystack, needle)` idiom
  ("needle absent") behave as it does in Genie 4.
- **`if_N` now means "at least N arguments were passed"** (`argcount >= N`), not
  "%N is set". `%argcount` / `$argcount` are now available, and `shift` keeps the
  count and rebuilds `%0`.

## ✨ New operators & functions (Genie 4 parity)

- Operators **`eq`** (≡ `=`) and **`<>`** (≡ `!=`).
- Function aliases **`instr`/`instring`** (boolean `contains`), **`substring`**
  (≡ `substr`), **`defined`** (≡ `def`).

## ⏸️ Deferred

- **The `do` command is not implemented, and is deferred indefinitely.** Genie 4's
  `do` re-sends a command until a response matches — but **no script in the
  community corpus uses it** (~130 scripts, including GenieHunter/hunt.cmd). A
  stray `do` line is now safely **ignored with a warning** instead of being sent
  to the game. It will only be built if a valid use case appears — **if you need
  `do`, please [open an issue](https://github.com/GenieClient/Genie5/issues)** so
  it can be prioritised.

## ⬇️ Downloads

Grab the installer or portable build for your platform from the assets below:

| Platform | Installer | Portable |
|---|---|---|
| Windows | `01-Windows-Genie5-Setup.exe` | `01-Windows-Genie5-Portable.zip` |
| macOS (Apple Silicon) | `02-macOS-Apple-Silicon-Genie5.dmg` | `02-…-Portable.zip` |
| macOS (Intel) | `03-macOS-Intel-Genie5.dmg` | `03-…-Portable.zip` |
| Linux (x64) | `04-Linux-Genie5.AppImage` | — |

**Full changelog:** https://github.com/GenieClient/Genie5/compare/v5.0.0-alpha.7.5...v5.0.0-alpha.7.6

---

# Genie 5 — v5.0.0-alpha.7.5

The **Text-to-Speech** release — Genie can now *read the game aloud* with
offline neural voices: no cloud, no API key. Plus a `send` timing parity fix
and a `#goto` shorthand-matching fix.

> **Alpha software.** Builds are **unsigned** for most platforms — Windows
> SmartScreen will warn on first launch (More info → Run anyway). Signing is
> tracked in #33.

## ✨ New since alpha.7.4

- **Offline neural text-to-speech** — a new **`#speak <text>`** command plus a
  built-in **voice installer** that downloads high-quality neural voices which
  run entirely on your machine (no cloud, no API key). A streaming player +
  queue speaks lines in order without blocking the game.
- **Per-stream read-aloud** — pick which streams Genie reads aloud (e.g. speech,
  whispers, thoughts) so you hear the parts you care about and mute the rest.
- **Per-segment leading delay for `send` (#parity)** — `send` now honours a
  leading delay per segment, matching Genie 4's timing behaviour.

## 🐛 Fixes

- **`#goto` matches note-label and title shorthands (#115)** — `#goto <text>`
  now resolves against map note-labels and room-title shorthands by prefix, so
  a partial name jumps you to the right room.

## ⬇️ Downloads

Grab the installer or portable build for your platform from the assets below:

| Platform | Installer | Portable |
|---|---|---|
| Windows | `01-Windows-Genie5-Setup.exe` | `01-Windows-Genie5-Portable.zip` |
| macOS (Apple Silicon) | `02-macOS-Apple-Silicon-Genie5.dmg` | `02-…-Portable.zip` |
| macOS (Intel) | `03-macOS-Intel-Genie5.dmg` | `03-…-Portable.zip` |
| Linux (x64) | `04-Linux-Genie5.AppImage` | — |

**Full changelog:** https://github.com/GenieClient/Genie5/compare/v5.0.0-alpha.7.4...v5.0.0-alpha.7.5

---

# Genie 5 — v5.0.0-alpha.7.4

The **Circle Calculator & Raw XML** release — a built-in guild circle calculator,
a live raw-XML stream inspector, more right-click window actions, and Genie 4
`#parse` parity.

> **Alpha software.** Builds are **unsigned** for most platforms — Windows
> SmartScreen will warn on first launch (More info → Run anyway). Signing is
> tracked in #33.

## ✨ New since alpha.7.3

- **Circle Calculator (#117)** — the Genie 4 circle calculator, built in.
  `/calc [guild] [circle]` works out how many ranks each skill still needs for
  your next circle (or a circle you name), auto-detecting your guild from `info`;
  `/sort [skillset|group] [rank]` lists your skills highest-rank first. Guild
  requirement tables ship built-in, and `$CircleCalc.Guild` sets a default guild.
- **Raw XML window (#14)** — a dockable, read-only live view of the raw server XML
  stream exactly as it arrives, before any tag stripping. Capped rolling buffer,
  auto-scroll, default hidden; reopen via **Window → Raw XML**. Handy for parser
  work and "where did that line come from?" debugging.
- **More window right-click actions (#13)** — the per-window menu gains **Copy
  All**, **Float / Re-dock**, and **Pause / Resume scrolling**, alongside the
  existing Clear / Time Stamp / Name List Only / Close.
- **`#parse` parity (#113)** — `#parse <text>` now feeds the line through your
  triggers and plugins (not just the script engine) and works typed from the
  command bar, matching Genie 4.
- **`#statusbar` / `#status` (#111)** — these now route to a dedicated Script Bar
  strip.

## 🐛 Fixes

- **Map labels no longer stack on rooms** — landmark labels are free-floating, so
  they keep their exact placement instead of snapping onto the nearest room cell
  on import/export.
- **Skill ranks populate from `exp all`** — running `exp all` now fills the skill
  store from the printed table (the per-skill push is empty for skills you aren't
  actively learning), so the pathfinder gets your ranks and the mapper's "fetch
  your skills" banner clears.

## ⬇️ Downloads

Grab the installer or portable build for your platform from the assets below:

| Platform | Installer | Portable |
|---|---|---|
| Windows | `01-Windows-Genie5-Setup.exe` | `01-Windows-Genie5-Portable.zip` |
| macOS (Apple Silicon) | `02-macOS-Apple-Silicon-Genie5.dmg` | `02-…-Portable.zip` |
| macOS (Intel) | `03-macOS-Intel-Genie5.dmg` | `03-…-Portable.zip` |
| Linux (x64) | `04-Linux-Genie5.AppImage` | — |

**Full changelog:** https://github.com/GenieClient/Genie5/compare/v5.0.0-alpha.7.3...v5.0.0-alpha.7.4

---

# Genie 5 — v5.0.0-alpha.7.3

The **Windows & Maps** release — Genie 4-style per-window controls (a right-click
window menu with timestamps and a Name List Only filter), the window-chrome
settings reorganized under the Layout menu, map landmark labels, and a mapper
routing fix.

> **Alpha software.** Builds are **unsigned** for most platforms — Windows
> SmartScreen will warn on first launch (More info → Run anyway). Signing is
> tracked in #33.

## ✨ New since alpha.7.2

- **Per-window right-click menu (#90)** — right-click any window for the Genie 4
  window menu: **Clear**, **Time Stamp**, **Name List Only**, and **Close**. Each
  window shows only the items it actually supports.
- **Per-window timestamps (#90)** — turn on **Time Stamp** (from that right-click
  menu, or Configuration → Layout → Windows) and every new line in that window is
  prefixed with `[HH:mm:ss]`. Works on the main Game window and every stream/log
  window; existing scrollback isn't re-stamped, and bare prompts are left alone.
- **Name List Only** — filter a window down to just the lines that mention a name
  in your Names list (a clean arrivals / whispers feed). Remembered per window.
- **Window controls moved to the Layout menu** — Hands Strip, Roundtime / Hands
  position, Status Bar, Zone / Room ID, Windowed Mode, and Guild in Title Bar now
  live under **Layout** (alongside save/load arrangement); the **Window** menu is
  now just the panel show/hide list. The per-window settings in Configuration also
  moved under a new **Layout → Windows** sub-tab, matching Genie 4.
- **Map labels** — landmark text the map author placed (gate names, shop names,
  guild houses) is now imported, drawn on the map, and preserved on export.

## 🐛 Fixes

- **Skill / class / circle-gated routing now enforces (#95)** — the pathfinder
  reads your guild and circle from the live game (once you've run `info`), so a
  route is correctly steered around climbs, swims, or guild passages your
  character can't take. Previously that data was read once at startup and never
  refreshed, so the gates never took effect.

## ⬇️ Downloads

Grab the installer or portable build for your platform from the assets below:

| Platform | Installer | Portable |
|---|---|---|
| Windows | `01-Windows-Genie5-Setup.exe` | `01-Windows-Genie5-Portable.zip` |
| macOS (Apple Silicon) | `02-macOS-Apple-Silicon-Genie5.dmg` | `02-…-Portable.zip` |
| macOS (Intel) | `03-macOS-Intel-Genie5.dmg` | `03-…-Portable.zip` |
| Linux (x64) | `04-Linux-Genie5.AppImage` | — |

**Full changelog:** https://github.com/GenieClient/Genie5/compare/v5.0.0-alpha.7.2...v5.0.0-alpha.7.3

---

# Genie 5 — v5.0.0-alpha.7.2

The **JavaScript libraries** release. Keep a library of JavaScript functions in a
`.js` file, `include` it from a `.cmd`, and call those functions with `js` /
`jscall` — the Genie 4 "array script" pattern — with the functions reading and
writing your `.cmd`'s variables.

> **Alpha software.** Builds are **unsigned** for most platforms — Windows
> SmartScreen will warn on first launch (More info → Run anyway). Signing is
> tracked in #33.

## ✨ New since alpha.7.1

- **Call JavaScript functions from a `.cmd` (#104)** — `include foo.js` loads a
  function library for the running script; **`js <expr>`** runs a function and
  **`jscall <var> <expr>`** stores its result in `%var`. The library reads and
  writes your script's variables through bare `getVar`/`setVar` (→ your `%vars`)
  and `getGlobal`/`setGlobal` (→ `$globals`) — ideal for list/array work that's
  awkward in plain `.cmd`.
- **Genie 4 `.js` libraries port cleanly** — `include` **auto-converts** the old
  `array.length()` (method-call) idiom to standard `array.length`, so existing
  Genie 4 array libraries load and run unchanged. (Genie 4 ran an older JavaScript
  engine; Genie 5's is current and spec-compliant.)
- **New docs** — a **JavaScript Scripting** wiki page covering both standalone
  `.js` scripts and the new function-library interop, with a sample for every call.

## ⬇️ Downloads

Grab the installer or portable build for your platform from the assets below:

| Platform | Installer | Portable |
|---|---|---|
| Windows | `01-Windows-Genie5-Setup.exe` | `01-Windows-Genie5-Portable.zip` |
| macOS (Apple Silicon) | `02-macOS-Apple-Silicon-Genie5.dmg` | `02-…-Portable.zip` |
| macOS (Intel) | `03-macOS-Intel-Genie5.dmg` | `03-…-Portable.zip` |
| Linux (x64) | `04-Linux-Genie5.AppImage` | — |

**Full changelog:** https://github.com/GenieClient/Genie5/compare/v5.0.0-alpha.7.1...v5.0.0-alpha.7.2

---

# Genie 5 — v5.0.0-alpha.7.1

A **maps & polish** point release on top of the Persistent Core. The headline is
a maps-updater fix; the rest is quality-of-life plus a security fix.

> **Alpha software.** Builds are **unsigned** for most platforms — Windows
> SmartScreen will warn on first launch (More info → Run anyway). Signing is
> tracked in #33.

## 🗺️ Update Maps now pulls *every* map

The updater was silently dropping **13 of the 90 official maps** — including
**Riverhaven** (`Map30`), **Crossing West Gate**, **Shard West Gate**, the
**Southern Trade Routes**, **M'Riss**, **Hibarnhvidar**, and **Fang Cove**. Those
files are saved with a UTF-8 BOM that the XML importer rejected, so every Update
Maps run reported success but left them missing — which is why the mapper showed
**"No zone loaded"** in those areas. The BOM is now stripped on import. **If your
mapper couldn't place you somewhere, re-run File → Update Maps** and the missing
zones fill in.

## ✨ New & quality-of-life

- **Zone / Room ID on the status bar (#66)** — an optional bottom line showing
  your current zone and `$roomid`; a View-menu toggle switches the zone field
  between **name** and the numeric `$zoneid`.
- **Per-script pause/resume + debug level (#94)** — each running-script chip now
  has a **⏸ / ▶** pause button and a **dbg:N** button that cycles the script's
  trace level 0 → 1 → 5 → 10.
- **Atmospherics window (#85)** — a dockable Atmo stream tab (Window →
  Atmospherics).
- **`#echo` colour + mono (#84)** — `#echo Yellow …` renders coloured and
  `#echo mono …` renders monospaced, from the command bar and scripts.
- **`#var` / `#class` `list` & `set` subcommands (#97)** — `#var list` lists
  (instead of filtering by the text "list"), `#var set x 1` sets `x` (instead of
  creating a variable named "set"); plus full multi-row copy in the Variables grid.

## 🔒 Security

- **SGE game-entry key no longer logged (#45)** — the one-time `KEY=` token is
  masked in connection logs.

---

# Genie 5 — v5.0.0-alpha.7

The **Persistent Core** release. Genie now keeps one live session "brain" for the
whole time the app is open, and that unlocks a lot at once: you can **run scripts
while disconnected**, write a **logon script that connects and keeps running after
you're in the game**, and **switch characters without restarting** — all without
losing your engines, mapper, or trackers. The auto-walker also got a lot smarter
about pacing itself to the game.

> **Alpha software.** Expect rough edges. Builds are **unsigned** — Windows
> SmartScreen will warn on first launch (More info → Run anyway). Signing is
> tracked in #33.

> ⚠️ **Major release — please regression-test.** alpha.7 rebuilds the session
> core (the engine behind your connection, scripts, mapper, rules, and trackers)
> into a single **persistent core**, and significantly changes **auto-walk**
> pacing. That's a large change surface touching things that previously
> "just worked." **Please run your normal workflows — connect, scripts,
> triggers, mapper/travel, multi-character — and report anything that regressed**
> in the regression-testing tracker (#98). Reproduction steps help enormously.
> If something is worse than alpha.6.2, that's a bug we want.

## ✨ New since alpha.6.2

- **Run scripts offline + logon scripts that survive connecting (#88)** — the
  headline. The session core now persists for the whole app run instead of being
  rebuilt on every connect, so:
  - **While disconnected**, you can still run `.cmd`/`.js` scripts, set
    `#var`/`#class`/aliases/triggers, `#edit`, and save your config — handy for
    setting things up before you log in or testing a script offline.
  - A **logon script keeps running across the connect**: a `.cmd` that sets up
    your vars + trigger classes, then `put #connect <profile>`, then does more
    after login, runs straight through — the same script survives the connection.
    (In a `.cmd`, remember a bare `#` line is a comment; run client commands from
    a script with `put #…`, e.g. `put #connect`, just like Genie 4.)
- **Switch characters without restarting** — `#connect <other-profile>` (or the
  connect dialog) cleanly swaps characters in the same session: the previous
  character's rules/variables/classes/skills are cleared and the new character's
  saved config is loaded, while your scripts, mapper, and panels stay alive.
- **Bounded auto-reconnect** — an unexpected drop now retries on a sensible
  ladder (~2 quick tries, then a few longer ones) and **stops after ~1.5–2
  minutes** with a clear *Disconnected* instead of retrying forever. A deliberate
  `quit`/`exit` never auto-reconnects.
- **Smarter auto-walk pacing** — the auto-walker now holds each step until the
  game is ready: it **waits out roundtime** and movement-blocking states
  (stunned/webbed), and **stands you up automatically** when you're sitting,
  kneeling, or prone before it walks. It also no longer reports a false **"No
  path"** before your skills are loaded (gated exits are assumed reachable until
  Genie has read your `info`/`exp`).
- **Built-in trackers + new panels** — **Spell Timer**, **Experience**, and
  **Time Tracker** are now built into Genie (you can delete their old plugin
  DLLs), plus new **Mobs** and **Players** panels that list what's in the room
  (#86).
- **Dock fixes** — a panel you float out (e.g. the Mapper) now reopens **fully
  on-screen** instead of off a monitor edge, and its title bar **double-click
  maximizes / restores** like a normal window.
- Plus a batch of smaller fixes (#80 / #81 / #82) and parser improvements.

## ✅ What works

Connection (Secure SGE / Lich proxy / dev-replay), the StormFront XML parser and
live GameState, the full Genie 4 `.cmd` script engine plus JavaScript `.js`
scripts — now runnable **offline** and **across reconnects** — the rules engines
(`#alias` / `#trigger` / `#highlight` / `#substitute` / `#gag` / `#macro` /
`#class` / `#var`) with `.cfg` persistence and **per-character switching**, the
AutoMapper (click-to-goto, `#goto`, weighted + cross-zone routing, RT/posture-paced
walking), dockable panels with save/load layouts, built-in trackers, the plugin
host, and the in-app updater. See the [README status table](README.md#status) for
the full list.

## 🚧 Not working yet / known gaps

- **Unsigned builds** — SmartScreen warning on Windows (#33).
- **macOS / Linux update channels** — the in-app updater self-updates on Windows
  only; other platforms install fresh builds manually for now (#27).
- **Same-description rooms** — server-uid pacing greatly improves walking through
  identical rooms, but routes through them can still occasionally mis-resolve
  (#76 / #77); `#mapper reset` helps.
- **Skill-gated routing accuracy** — until Genie has read your `info` + `exp`,
  gated exits are *assumed reachable* (so paths aren't blocked); once read, climbs
  and swims you can't take are filtered out.
- **No light theme** yet (single dark palette, #20); no injuries panel (#18); no
  raw-XML inspector window (#14).

## ⬇️ Downloads

Grab the installer or portable build for your platform from the assets below:

| Platform | Installer | Portable |
|---|---|---|
| Windows | `01-Windows-Genie5-Setup.exe` | `01-Windows-Genie5-Portable.zip` |
| macOS (Apple Silicon) | `02-macOS-Apple-Silicon-Genie5.dmg` | `02-…-Portable.zip` |
| macOS (Intel) | `03-macOS-Intel-Genie5.dmg` | `03-…-Portable.zip` |
| Linux (x64) | `04-Linux-Genie5.AppImage` | — |

**Full changelog:** https://github.com/GenieClient/Genie5/compare/v5.0.0-alpha.6.2...v5.0.0-alpha.7
