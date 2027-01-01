# Releases & Changelog

Where to get Genie 5 and what changed in each build. Downloads live on the [Releases page](https://github.com/GenieClient/Genie5/releases); the [latest release](https://github.com/GenieClient/Genie5/releases/latest) is always the one to grab. For how to install each download, see [Installation](Installation); for staying current after that, [Keeping Up to Date](Updates).

> Genie 5 is **stable** as of v5.0.0. Stable releases are tagged like `v5.0.1` or `v5.1.0`; test builds of the next stable release are published as pre-releases, tagged like `v5.1.0-beta.1` (builds before 5.0.0 were `v5.0.0-alpha.N` and `v5.0.0-beta.N`). **Windows** release binaries are **EV code-signed** under **Shadow Realms LLC**, the project's support partner; **macOS and Linux** builds are unsigned for now and show a first-launch warning — see [Installation](Installation#platform-first-launch-notes).

## Test build: v5.2.0-beta.4

**The fourth pre-release of 5.2.0, with two fixes for what testers found in beta.3.** Installs on the **beta** channel are offered it (**Help → Check for Updates**). 5.2.0 is still due on Wednesday 13 January.

- **Lich** — a connect that fails now says why. Genie waits up to 15 seconds for Lich to start (it was 8), stops waiting if Lich exits, and keeps its own messages readable when the `scriptecho` colour matches the window background ([#682](https://github.com/GenieClient/Genie5/issues/682)).
- **Scripts** — a Lich-style `#id` in a condition is compared as text, not reported as a bad condition ([#683](https://github.com/GenieClient/Genie5/issues/683)).

Thanks @Tirost for the reports and @mrhoribu for tracking down the Lich causes.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.2.0-beta.4)

## Test build: v5.2.0-beta.3

**The third pre-release of 5.2.0: a New Year's gift with Session Insights and more fixes.** Installs on the **beta** channel are offered it (**Help → Check for Updates**). 5.2.0 is still due on Wednesday 13 January.

- **Session Insights** — a new **Insights** window (**Window → Insights**) points out a command that keeps failing, a skill that stopped learning, mind lock, a script stuck looping, heavy burden and a script reloaded while running. It never sends a command, and nothing leaves your computer. It is off until you turn it on: tick **Enabled** in the window, or type `#config insights on`.
- **Scripts** — Genie 4 `/…/` and `/…/i` patterns work in `matchre`, `waitforre` and actions ([#655](https://github.com/GenieClient/Genie5/issues/655)), `math` and `counter` take every Genie 4 operator ([#657](https://github.com/GenieClient/Genie5/issues/657)), and `#if` works in triggers, aliases and macros ([#643](https://github.com/GenieClient/Genie5/issues/643)).
- **Macros** — removing every macro sticks across a restart ([#651](https://github.com/GenieClient/Genie5/issues/651)).
- **Experience** — the window clears after a favor orb hug ([#679](https://github.com/GenieClient/Genie5/issues/679)).
- **Connection** — a mistyped character name is tried once, not eleven times ([#663](https://github.com/GenieClient/Genie5/issues/663)).

Thanks @MPLLC and @Tirost for the reports.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.2.0-beta.3)

## Test build: v5.2.0-beta.2

**The second pre-release of 5.2.0, with fixes for what testers found in beta.1.** Installs on the **beta** channel are offered it (**Help → Check for Updates**). 5.2.0 is still due on Wednesday 13 January.

- **Scripts** — a variable with quotes in it no longer breaks an `if matchre(...)` condition ([#645](https://github.com/GenieClient/Genie5/issues/645)), and `\;` in a `put` sends a semicolon, as in Genie 4, so the cleric RECITE block works ([#648](https://github.com/GenieClient/Genie5/issues/648)).
- **Display** — bold text from the game shows in bold ([#678](https://github.com/GenieClient/Genie5/issues/678)), and applying highlights no longer freezes a long scrollback ([#588](https://github.com/GenieClient/Genie5/issues/588)).
- **Plugins** — installing a plugin from **Help → Updates** shows its result and loads it right away ([#650](https://github.com/GenieClient/Genie5/issues/650)).
- **Connection** — a command that could not be sent says so, a login reply cut short over the secure port is tried again, and stopping a Lich that Genie started never touches another program ([#585](https://github.com/GenieClient/Genie5/issues/585)).

Thanks @SaragosDR, @MPLLC and @digitalnyc1 for the reports.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.2.0-beta.2)

## Test build: v5.2.0-beta.1

**The first pre-release of 5.2.0, out for testing.** It is offered only to installs on the **beta** channel: open **Help → Check for Updates**, set **Channel** to **beta** and update. 5.2.0 is due on Wednesday 13 January.

> **⚠ Some things behave differently.** A script can no longer write outside the Logs folder with `#log >`, or add, update or reload a plugin; `logdir` and `weblinksafety` are set only from a line you type. The Disconnected popup is off by default (`#config disconnectpopup on` brings it back). `$monsterlist` and the Mobs panel leave scenery out of creature names, so a creature you ignored under its old, longer name may need ignoring again.

- **Mapper variables, as in Genie 4** — `$northid` … `$downid`, `$roomcolor`, `$destination` with `DESTINATION FOUND`, and `#mapper path` into `$mapperpath` ([#498](https://github.com/GenieClient/Genie5/issues/498)); a "Mapped exits:" line and `$roomportals` ([#497](https://github.com/GenieClient/Genie5/issues/497)); and the mapper says why a map file didn't load ([#391](https://github.com/GenieClient/Genie5/issues/391)).
- **Layouts and windows** — Save Default Layout for one character or for all ([#506](https://github.com/GenieClient/Genie5/issues/506)), a layout for each window size ([#493](https://github.com/GenieClient/Genie5/issues/493)), side tabs come back with a layout ([#578](https://github.com/GenieClient/Genie5/issues/578)), windowed mode snaps windows together ([#492](https://github.com/GenieClient/Genie5/issues/492)), and **Configuration ▸ Layout ▸ Windows** adds and removes your own windows ([#500](https://github.com/GenieClient/Genie5/issues/500)).
- **Scripts written for Genie 4** — `} else {` and `else if` ([#579](https://github.com/GenieClient/Genie5/issues/579)), `#math` ([#580](https://github.com/GenieClient/Genie5/issues/580)), `tier-2 pouch` and `3-stone ring` read as text ([#560](https://github.com/GenieClient/Genie5/issues/560)), `$lastcommand` includes what a script sends ([#577](https://github.com/GenieClient/Genie5/issues/577)), `$prompt` has its status letters with StatusPrompt off ([#564](https://github.com/GenieClient/Genie5/issues/564)), and a line that isn't a script command says so once.
- **Scripts stay inside Genie** — `#log >` writes only inside the Logs folder, and plugins are added and reloaded only from a typed line ([#553](https://github.com/GenieClient/Genie5/issues/553), [#558](https://github.com/GenieClient/Genie5/issues/558)).
- **Display** — the light themes are readable ([#554](https://github.com/GenieClient/Genie5/issues/554)), the Vitals bars no longer cover their labels ([#462](https://github.com/GenieClient/Genie5/issues/462)), highlights have a Sound field ([#494](https://github.com/GenieClient/Genie5/issues/494)) and match with timestamps on ([#593](https://github.com/GenieClient/Genie5/issues/593)), and assess rows show their tooltips ([#351](https://github.com/GenieClient/Genie5/issues/351)).
- **Also** — names and presets you saved load at connect ([#534](https://github.com/GenieClient/Genie5/issues/534)), plugins hear variable changes ([#581](https://github.com/GenieClient/Genie5/issues/581)), a failed plugin update keeps the old DLL ([#559](https://github.com/GenieClient/Genie5/issues/559)), the Healing and Injuries windows update when a transfer finishes, `#tts use` names every matching voice, and update checks stay inside GitHub's hourly limit.

Thanks @syntaki, @mrhoribu, @dylb0t, @digitalnyc1, @rjgnyc, @Azothy, @frsaghna, @hat071af and @vidde7 for the reports and the fixes.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.2.0-beta.1)

## Latest: v5.1.0 — Familiar Ground

**The second feature release of Genie 5, and most of it makes Genie 5 do what Genie 4 did.** Installs on the stable and beta channels are both offered it: open **Help → Check for Updates** and update. It was tested as six pre-releases, `5.1.0-beta.1` to `beta.6`. **Close every Genie window when you update**: a window still running 5.0 saves your profile list the old way and can undo changes made in the others until it is closed.

> **⚠ Some things behave differently, most of them to match Genie 4.** A script holds one action per trigger, so two different commands on the same trigger no longer both run. Loading a map turns Record off. A typed `#` command no longer sets off a trigger. Dragging over text in the game window now copies it, replacing what was on the clipboard (`#config copyonselect off` turns that off). A vitals preset's background colours the bar's label, and the track has a preset of its own (`health.track` and the like); saved colours move over by themselves. A script, trigger, alias or macro can no longer change the settings that start a program (`lichargs`, `lichpath`, `editor` and the like); type them instead. The Lich modes use Lich's names: the old **Lich proxy (local)** is now **Headless Lich (detachable client)**, and a startup shortcut's `--mode=proxy` now means the **Lich proxy (Genie 4 style)**; use `--mode=headless` for the headless attach.

- **Log in through Lich, as Genie 4's `#lc` did** — Genie logs in and plays through Lich, so Lich needs no saved login. A Lich on another machine is confirmed before your login goes there, and [Lich 5 Integration](Lich-5-Integration) is now a step-by-step guide ([#447](https://github.com/GenieClient/Genie5/issues/447), [#539](https://github.com/GenieClient/Genie5/issues/539), [#451](https://github.com/GenieClient/Genie5/issues/451)).
- **Plugins load when Genie starts** — as in Genie 4, with no connect or typed command needed first ([#487](https://github.com/GenieClient/Genie5/issues/487)).
- **Layouts** — **Layout ▸ Save Default Layout** in one click ([#479](https://github.com/GenieClient/Genie5/issues/479)); **Load Layout ▸ Browse for Layout…** loads a layout file from any folder, a Genie 4 `.layout` included ([#481](https://github.com/GenieClient/Genie5/issues/481)); Genie starts in your global default layout ([#505](https://github.com/GenieClient/Genie5/issues/505)); `#layout load` takes Genie 4 names ([#507](https://github.com/GenieClient/Genie5/issues/507)); **Save Layout As** opens with the loaded layout's name ([#477](https://github.com/GenieClient/Genie5/issues/477)); renames are safe and followed ([#521](https://github.com/GenieClient/Genie5/issues/521), [#571](https://github.com/GenieClient/Genie5/issues/571), [#527](https://github.com/GenieClient/Genie5/issues/527)).
- **Dragging over game text copies it** — as in Genie 4, with a brief notice ([#485](https://github.com/GenieClient/Genie5/issues/485)).
- **Vitals presets colour the label** — background is the label text; `health.track` and the rest colour the track ([#461](https://github.com/GenieClient/Genie5/issues/461)).
- **Scripts written for Genie 4** — a script goes on after a logout and gets Genie 4's "Connection closed." line ([#453](https://github.com/GenieClient/Genie5/issues/453), [#454](https://github.com/GenieClient/Genie5/issues/454)); one action per trigger ([#473](https://github.com/GenieClient/Genie5/issues/473)); `%direction(1)` reads back ([#503](https://github.com/GenieClient/Genie5/issues/503)); hyphenated names and words with a period are text in a condition ([#556](https://github.com/GenieClient/Genie5/issues/556), [#561](https://github.com/GenieClient/Genie5/issues/561)); `$SpellTimer` variables read 0 for a spell seen on the character ([#531](https://github.com/GenieClient/Genie5/issues/531)); and the game window keeps commands and replies in order ([#452](https://github.com/GenieClient/Genie5/issues/452)).
- **Rules and Configuration** — a rule you switched off stays off after `#save all` ([#460](https://github.com/GenieClient/Genie5/issues/460)); a typed line fires a trigger once; Configuration for a profile that is not connected edits that profile and won't save over a rule file it couldn't read ([#528](https://github.com/GenieClient/Genie5/issues/528), [#517](https://github.com/GenieClient/Genie5/issues/517), [#575](https://github.com/GenieClient/Genie5/issues/575)).
- **Mapper** — no more guessing between rooms that look the same ([#407](https://github.com/GenieClient/Genie5/issues/407)), `#mapper reset` finds your map when another is showing ([#459](https://github.com/GenieClient/Genie5/issues/459)), a map load turns Record off ([#401](https://github.com/GenieClient/Genie5/issues/401)), `#goto` to another map arrives in the right room ([#516](https://github.com/GenieClient/Genie5/issues/516)), and Update and Repair Maps say what they did ([#423](https://github.com/GenieClient/Genie5/issues/423)).
- **Connecting** — switching character no longer looks like a disconnect ([#490](https://github.com/GenieClient/Genie5/issues/490)), the flags check at login is a short table of only the flags Genie reads ([#562](https://github.com/GenieClient/Genie5/issues/562)), and two Genie windows no longer undo each other's saved profiles ([#443](https://github.com/GenieClient/Genie5/issues/443)).
- **The Room window uses its own font, size and colours** — and the `roomdesc` preset ([#424](https://github.com/GenieClient/Genie5/issues/424)).
- **Also** — plugin updates work on Windows ([#523](https://github.com/GenieClient/Genie5/issues/523)), short commands stay out of the Up-arrow history ([#509](https://github.com/GenieClient/Genie5/issues/509)), Empath wounds and scars ([#458](https://github.com/GenieClient/Genie5/issues/458)), the rested-EXP gauge ([#496](https://github.com/GenieClient/Genie5/issues/496)), living creatures with "dead" in their names ([#568](https://github.com/GenieClient/Genie5/issues/568)), layout memory ([#469](https://github.com/GenieClient/Genie5/issues/469)) and tab redraw ([#471](https://github.com/GenieClient/Genie5/issues/471)).

Thanks @syntaki, @mrhoribu, @dylb0t, @Tirost and @Azothy for the reports, the fixes and the testing in this release.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.1.0)

## v5.0.1 — Safe Keeping

**A fixes release, with one addition.** Installs on the stable and beta channels are both offered it: open **Help → Check for Updates** and update. It was tested as five pre-releases, `5.0.1-beta.1` to `beta.5`. One fault found in testing is not fixed in it: a typed save such as `#save all` turns rules you had switched off back on at the next start ([#460](https://github.com/GenieClient/Genie5/issues/460)).

> **⚠ Two things change for scripts, both to match Genie 4.** `#config automapper` is the mapper's on/off switch again and no longer turns Record on; Record is `#config automapperrecord`, the ⏺ button or `#mapper record on|off`. And a line a script sends has its `$variables` replaced just before it goes out, so a `$name` held inside another variable is sent as its value.

- **`#config automapper` is the on/off switch** — travel scripts that run `#config automapper true` no longer start editing the loaded map or get stuck on the wrong zone ([#401](https://github.com/GenieClient/Genie5/issues/401)).
- **Scripts send a `$variable`'s value** — with automapper.cmd, `#goto` through the Shard Thieves' Guild door sends the password, not `$shard.pw` ([#437](https://github.com/GenieClient/Genie5/issues/437)).
- **`#save` and `#load` are back** — `#save vars`, `#save all` and the rest of Genie 4's list words save and reload as they did ([#440](https://github.com/GenieClient/Genie5/issues/440)).
- **`#save all` leaves shared rules alone** — a typed save writes only the character's own entries, so the rules in the shared `Config` folder are no longer copied into the character's folder, where the copies hid the shared ones. Copies made by a test build before `5.0.1-beta.4` stay until you delete them; the release notes say how ([#446](https://github.com/GenieClient/Genie5/issues/446)).
- **A saved rule with quotes and braces reads back whole** — a Genie 4 trigger such as `#if {…} "#send …"` gained a backslash before each quote every time it was saved, and after the second save and load it was cut short, with its remaining words turned into the class. A rule already changed has to be entered again; the release notes say how to find one.
- **Linux memory** — memory no longer grows when a window is set to a font that is not installed ([#393](https://github.com/GenieClient/Genie5/issues/393)).
- **Saved logins are private** — on Linux and macOS, `profiles.json` is readable by you only.
- **Updates come from GitHub over HTTPS only** — map, script and plugin downloads refuse any other address.
- **The Mapper as a small docked minimap** — four **Maps** menu switches: hide the map's toolbar and status bar, open Details by click only, and right-click a room to walk there. Nothing changes until you change one ([#450](https://github.com/GenieClient/Genie5/issues/450)).
- **Map wheel zoom** — one notch is one zoom step on every mouse and touchpad; high-resolution wheels no longer jump several levels ([#449](https://github.com/GenieClient/Genie5/issues/449)).
- **Back to stable from a test build** — with **Channel** set to **stable**, the Updates dialog offers the latest stable release to a test build and says it is the older one; before, it answered "up to date" ([#455](https://github.com/GenieClient/Genie5/issues/455)).
- **Two window fixes** — the Experience window's bar follows a typed `#config` ([#438](https://github.com/GenieClient/Genie5/issues/438)), and a floated window's menu says Re-dock the first time it opens ([#439](https://github.com/GenieClient/Genie5/issues/439)).

Thanks @dylb0t and @syntaki for the reports, the fixes and the testing in this release.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.1)

## v5.0.0 — True Colours

**The first stable release of Genie 5.** It is also the release where the Presets tab does what it did in Genie 4: presets that were saved but never used now colour commands, script output, the vitals bars, the map and the window chrome. Also roundtime as a countdown bar, a combined spell timer, windowed-mode layouts, opt-in festival maps, and a batch of Linux, script-timing and travel fixes.

> **📡 Channels.** 5.0.0 is published as a stable release, and this update moves every install to the **stable** channel once. To keep getting test builds, set **Channel** back to **beta** in **Help → Check for Updates**. See [Keeping Up to Date](Updates#core-the-app).

> **⚠ Two things change when you update.** Bracketed room titles and the vitals bars take Genie 4's stock colours (`#preset roomname #90A8F0` brings the old title colour back), and `waiteval` now waits for a change, as in Genie 4: a `waiteval` whose condition is already true no longer falls straight through. Use `if ($standing != 1) then waiteval $standing = 1` where a script relied on that.

- **Presets work** — `inputuser`, `inputother`, `scriptecho` and `familiar` colour text; `health`, `mana`, `stamina`, `spirit` and `concentration` colour the vitals bars; the `automapper.*` presets colour the map; the `ui.*` presets colour the menu bar, command input and status strip; `castbar` colours the cast bar. A change on the **Presets** tab or with `#preset` repaints at once. Room titles, links and URLs use the `roomname`, `link` and `url` presets ([#406](https://github.com/GenieClient/Genie5/issues/406)).
- **Roundtime styles** — **Layout ▸ Roundtime** picks **Badge**, **Countdown Badge** or **Countdown Bar (Genie 4)**, on the command bar or the hands strip ([#404](https://github.com/GenieClient/Genie5/issues/404)).
- **Combined Spell Timer** — **Layout ▸ Combined Spell Timer** turns the hands strip's spell box into the cast bar, with seconds since preparing on the left and seconds until fully prepared on the right.
- **Windowed-mode layouts** — **Layout ▸ Load Layout** has **Windowed Genie 4 Retro** and **Windowed Genie 5 Starter**, and right-click inside a window in windowed mode opens the window's menu ([#403](https://github.com/GenieClient/Genie5/issues/403), [#425](https://github.com/GenieClient/Genie5/issues/425)).
- **Festival maps** — the Updates dialog's **Maps** tab has **Festivals** and **Quests (spoilers)** checkboxes that pull those folders of the Maps repository. Both are off by default. See [Updating Maps and Scripts](Updating-Maps-and-Scripts).
- **Linux text alignment and the Mono font** — EXP, maps and appraisals line up on Linux; a font setting can be a list, and **Edit ▸ Display Settings** has **Mono font** and **Mono font size** ([#395](https://github.com/GenieClient/Genie5/issues/395)).
- **Highlights** — a Regex highlight with capture groups colours only the groups, and BeginsWith colours the whole line, as in Genie 4 ([#397](https://github.com/GenieClient/Genie5/issues/397), [#400](https://github.com/GenieClient/Genie5/issues/400)).
- **Scripts and travel** — a script resumes after the whole server read, so automapper.cmd stays in step on timed climbs ([#433](https://github.com/GenieClient/Genie5/issues/433)); crossing into the next map switches zones in the same step ([#426](https://github.com/GenieClient/Genie5/issues/426)); `#goto` to the room you are in answers `YOU HAVE ARRIVED!` ([#427](https://github.com/GenieClient/Genie5/issues/427)); the "You also see" line is no longer indented; a script's `quit` stays logged out ([#419](https://github.com/GenieClient/Genie5/issues/419)).
- **Stability** — two crashes fixed (fast travel with the automapper on, [#398](https://github.com/GenieClient/Genie5/issues/398); a timed-out Healing check on a slow machine, [#399](https://github.com/GenieClient/Genie5/issues/399)), a stray interface error is logged instead of closing Genie, and **Edit ▸ Configuration** opens at once ([#402](https://github.com/GenieClient/Genie5/issues/402)).

Thanks @dylb0t for most of the changes in this release.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0)

## v5.0.0-beta.9.10.1 — Second Pass

A small fixes release: right-click in the Healing window transfers outside wounds and scars too, the Mobs panel's ignore list scrolls, the game's mana pulse is no longer reported as an unknown tag, and on the experimental editor renderer Find opens the editor's own search panel.

- **Find on editor-renderer windows opens the editor's search panel** — on a game or stream window drawn by the experimental editor renderer (`#config useeditorgamewindow` / `useeditorstreamwindow`), Ctrl+F, Cmd+F on macOS and the window menu's **Find…** open the editor's own search panel (live match highlighting, match count, regex / match-case / whole-word) instead of the in-window Find bar. Standard-renderer windows keep the bar; a macro bound to Ctrl+F still wins. On Windows and Linux, Ctrl+F on an editor-renderer window now opens the panel rather than the bar. Thanks @simtel12 ([#258](https://github.com/GenieClient/Genie5/pull/258)).
- **Right-click transfers outside wounds too** — right-click on a patient's wounded part sends the game's `transfer` for that figure's wound type (`transfer <patient> <part>`, `… internal <part> [scar]`, or `… <part> external scar`); in the Overlay that is the part's worst wound, and the wound card's **Transfer** button covers every axis. Where the game's own injuries dialog marked the part, its command still wins. See [the Healing window](The-Interface#the-healing-window).
- **Mobs panel: the ignore list scrolls** — a long pattern list no longer pushes the Add box and **Restore defaults** off the panel.
- **Mana pulse is no longer an unknown tag** — `<pulse mana="1"/>` is read as a typed event, so **Report XML Gap** stops drafting an issue for it ([#379](https://github.com/GenieClient/Genie5/issues/379)).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.9.10.1)

## v5.0.0-beta.9.10 — Bedside Manner

An Empath release: the Healing window draws the same body as the Injuries window, as four figures or one overlaid figure, with bulk-take options, partial takes and patient link messages.

- **Body figures in the Healing window** — **Four figures** (fresh outside, fresh inside, scar outside, scar inside) or **Overlay** (every wound on one body: outside wounds on a part's edge, inside wounds in its centre, scars striped). In Overlay, clicking a part lists its wounds with a **Take** button for each. See [the Healing window](The-Interface#the-healing-window).
- **Bulk-take options** — **Take Minor**, plus **Include internal**, **Include scars**, **Half on major** and **Leave bleeders** for Take All and Take Minor.
- **Partial takes** — pick **all**, **most**, **half** or **some** before clicking a part.
- **Patient link messages** — when a game line matches one of your patterns (the empathic-link line by default), that patient becomes the target. Nothing is sent.
- **Poison and disease** — gangrene and oozing sores count as disease, and more than one poison shows as "Poisoned ×2".
- **Choose which script files to update** — every row on the **Scripts** tab of **Help → Check for Updates** has a **Files…** button listing each new or changed file with **Update** and **Ignore** boxes. **Update Selected** pulls only the ticked files; **Ignore** is remembered per source, so a script you have customised is skipped by Check, Update and the start-up auto-update from then on. See [Keeping Up to Date](Updates#scripts).
- **"This character only" in Inventory View** — a toolbar box (off by default) limits the shared catalog's tree to the connected character, with a hint when that character has no scan yet.
- **Rested EXP bar** — a green / yellow / red gauge at the right end of the Hands Strip showing how much 3x learning time you can still spend: green = on, yellow = under an hour, red = none (empty bank, or this cycle's allowance used up). Hover it for a plain-language breakdown; turn it on under **Window → Rested EXP Bar** (off by default). **Known limits:** the bar's full mark is fixed at 6 hours (the Premium bank), so Standard (4 h) and Platinum (8 h) accounts will see it sit low or fill early, and Death's Sting is not detected yet. Account-type detection and a manual account-type setting are planned.
- **AutoLog with two copies of Genie open** — a second copy logging the same character writes to a numbered file (`…_2.log`) instead of stopping logging ([#380](https://github.com/GenieClient/Genie5/issues/380)).
- **`#mapper reset` reloads the zone even with Record on**, as long as nothing is unsaved. A script that switches Record on at launch (uber.cmd does) used to block every reload for the whole session, so a map that went stale after a ferry or a portal never recovered and travel scripts looped for hours. The reload is refused only when Record has added rooms or links you have not saved.
- **Inventory View scan with TABLEINV on** — `inventory list` prints the spreadsheet table in that mode, so `/iv scan` sat in "Start" until its timeout. The scan now switches to the standard view for the scan and back again when it finishes.
- **`#config rubypath` works again** — Genie 4's name for the Lich Ruby path is an alias for `lichruby` ([#383](https://github.com/GenieClient/Genie5/issues/383)). Thanks @digitalnyc1 and @mrhoribu.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.9.10)

## v5.0.0-beta.9.9.1 — After Hours

A small fixes release: the Injuries panel reads nerve damage and the tail, the server's injuries dialog wins over the `health` text, AutoLog rolls over at midnight, and Cross-Zone Connections loads again.

- **Tail in the Injuries panel** — DragonRealms' injuries dialog never reports the tail, so Genie reads it from the `health` summary. The panel has a Tail cell in both the grid and figure layouts (placeholder sprite for now).
- **Nerve damage shows in the Injuries panel** — the ten current `health` phrases ("some minor twitching", "slight numbness in your arms and legs", "difficulty controlling actions", …) are now read; a line with several keeps the worst.
- **The injuries dialog wins over `health`** — the two used to overwrite each other. `health` can now only clear a region the dialog no longer names, refine wound versus scar, or fill a region the dialog never reported.
- **AutoLog rolls over at midnight** — a session left open past local midnight now switches to the new day's log file instead of appending to the old one.
- **Cross-Zone Connections loads again** — the starter file contained an invalid XML comment. Thanks @digitalnyc1.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.9.9.1)

## v5.0.0-beta.9.9 — Return Trip

A mapper release: portals that return you to where you entered route correctly, the map editor can add and connect rooms by hand, and a batch of fixes stops the mapper losing links and mixing up identical rooms.

- **Return portals** — a Cross-Zone Connection can be marked as a return portal, for a portal like Fang Cove's EXIT portal that takes you back to wherever you entered (the Crossing, Shard, …). Genie remembers the room you stepped through a portal from when you enter a zone, and `#goto` only plans the return portal when that origin is known; arriving by boat or on foot forgets it. `#mapper portal` shows what is remembered and `#mapper portal clear` forgets it. The origin is not kept across a restart.
- **Add Room Here and Link to…** — in the map editor's edit mode, right-click empty space to drop a room by hand, then right-click a room, choose **Link to…** and click the room it leads to. A dialog takes the command (`west`, `go oak door`, `climb wall`) and can add the way back. Together they let you add a room you cannot walk to and connect it; **Save** keeps it.
- **Pick zones and rooms in Cross-Zone Connections** — the From/To zone fields are type-to-filter dropdowns of the maps in your Maps folder (with an **Add zone…** entry), and the room fields suggest that zone's rooms by number or title and name the room you picked. The list on the left now updates as you edit.
- **Record starts off every session** — the mapper's Record toggle (`#config automapper`) is no longer saved, so a forgotten Record can't keep editing your maps from one day to the next. A script (such as `uber.cmd`) or you can still switch it on for the session.
- **Mapper fixes** — walking through a room no longer rewrites its return exit (the main way links went missing mid-session); links an earlier build damaged heal as you walk them; crossing a map boundary lands on the right one of two identical rooms; Record no longer stamps a server room id from a weak guess; and `go port` / `go portal` still follow the arc `go meeting portal` / `go exit portal` when only one arc fits.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.9.9)

## v5.0.0-beta.9.8 — Mapped Out

A fixes-only release for the mapper, the Connect dialog and `#echo`.

- **Map links no longer vanish mid-session** — with auto-create (record mode) on, a wrong room match in a run of similar-looking rooms could overwrite a good map link, and routes through it then failed ("destination not found", `#goto` going nowhere) until the zone was reloaded from disk. An existing link is now only retargeted when the game's own room id confirms the room; a refused overwrite is logged under `#config mapperdebug`.
- **`#mapper reset` also reloads the zone from disk**, restoring links already lost and clearing what the mapper learned about room ids during the session. With record mode on it skips the reload so unsaved rooms are kept; `#mapper save` then `#mapper load` does it by hand.
- **Update Maps and Repair Maps are clickable again** — both stayed greyed out all session. A failed zone-index scan now shows in the Mapper status.
- **The Connect dialog's TLS checkbox no longer overlaps the character status line.**
- **A coloured `#echo >window` keeps its colour** in stream windows and custom windows.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.9.8)

## v5.0.0-beta.9.7 — Healing Hands

An Empath can now work from one window, and the built-in script editor, `#shunt`, per-window logs and system voices for text to speech arrive with a run of Genie 4 script-engine parity fixes.

- **Healing window for Empaths** — per-patient body diagrams on the full 13-step scale, click-to-heal, Take All and spell buttons, with the patient's HEALTH bar, **Transfer Vit** and **Re-Link** in the header. A right-click on a part DragonRealms marks sends the transfer. Genie 4's Crutch `GCTextBox*` variables carry over, and a reading from your own `touch` fills in any part DragonRealms left blank (#263, #375).
- **Built-in script editor** — `#edit`, Script Manager ▸ Edit and the Script Bar ✏ open an in-app editor with `.cmd` / `.js` colouring, Ctrl+S and Ctrl+F, and prompts for unsaved and outside-changed files. `#config externaleditor on` keeps your own editor (#243).
- **`#shunt`** sends matching lines to a named window, moving or copying them, with a Shunts tab and live reload (#248). **`#windowlog`** gives per-window logs with filename templates; `#windowlog defaults` rebuilds the Genie 4 Window Logger layout (#270).
- **`/spellinfo`** looks spells up by name, abbreviation, guild or mana from a nightly Elanthipedia feed (#267). **`#img` / `#image`** brings Genie 4's inline images (#361).
- **System voices for text to speech** — SAPI5, macOS `say` and Linux speech-dispatcher / espeak-ng alongside Piper (#368).
- **Faster startup** — builds are precompiled (ReadyToRun); the window opens about 40% sooner and downloads are about 26 MB larger (#288).
- **Script engine parity** — function arguments may omit their commas as in Genie 4, `%name(...)` is array indexing only for an integer, `$gvar = value` sets the global again, `log()` is base-10 with the trig functions added, `matchre()` updates `$argcount`, and `#wait` / `#event` read decimals on any locale. A script that used `log()` as the natural log needs `ln()`.
- Also: **Conversation and Group windows** (#260), **Hide Title Bar** for a window docked alone (#299), a **Presets tab** (#304), a per-character **scope split** for Variables, Classes and Windows (#315), a **Type-Ahead Counter** toggle, **Keep Visible** for the roundtime badge saved with layouts, windowed mode that keeps your layout (#363, #364), the mapper no longer filing a teleport into the zone you just left, a fresh install asking where to keep its data, and the empath injuries window no longer drawing the generic grid underneath (#374).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.9.7)

## v5.0.0-beta.9.6 — Well Placed

The windows DragonRealms sends you learn where they belong, and a large community-issue sweep lands on the script engine, the mapper and the dock.

- **Server dialogs: a settings page, placement hints and "Beside another window"** — **Configuration ▸ Layout ▸ Server Dialogs** lists every answer you have given a dialog: change where it goes, toggle auto-open, or Forget it. "Where DR suggests" now reads the hint the game sends (`right`, `left`, `center`, `force-center`), a new mode opens a dialog as a tab beside any window you pick, and once you move a dialog your placement wins. `#config serverdialogs on|off` is the master switch; **Window ▸ Server Dialogs** reopens any dialog seen this session (#156).
- **Dialogs that showed sprite names now show their content** — Friends & Enemies lists names and demeanors instead of the word "crossFace"; another character's injuries draws the Injuries sprite grid with transfer buttons; `<image>`, `<skin>` and `<link>` controls render instead of blank rows (#341, #342, #345).
- **`{display:command}` inline click links** — Genie 4's markup for several clickable links on one line, in `#echo` and script output alike (#362).
- **`#scriptcheck <name>`** parses a script exactly as a start would and reports every problem with file and line, without running it (#239).
- **Map spoiler settings** — `#config showmapspoilers off` hides secret exits; `#config avoidmapspoilers on` keeps `#goto` from routing through them. Display and pathfinder only; the map files are untouched (#254).
- **Repair Maps** — **Maps ▸ Repair Maps (full re-download)…** re-downloads every zone to undo the damage earlier builds did through the lossy round-trip, keeping your own edits. This replaces the manual `.map-shas.json` procedure from the beta.9.5 notes (#352).
- **Genie 4 saved `.layout` files import** as windowed-mode layouts (#319).
- **Every panel reopens floating if that is where you left it**, server dialog windows included, and the **Icon, Health and Script bars dock top or bottom** (#359, #349, #357).
- **Script engine parity** — `%list.length` counts the list, a bare `%var = value` line is an assignment rather than a game command, `genie.put("#…")` from JavaScript runs the meta-command, an action's `put` no longer rewinds the script, and `$scriptlistactive` / `$scriptlistpaused` with `#script` over a list (#247).
- **Substitutes** get a per-rule whole-words-only toggle and `$globals` in the replacement text (#245, #246); the Genie 4 **`@` caret and `\x`** command-bar directives work (#348).
- **Durability** — container contents get their own window instead of joining My Inventory (#336), a lost `</left>`/`</right>`/`</spell>` no longer swallows all game text, multi-byte characters survive a socket read boundary (#280), a `.cmd` script no longer dies at its first `<% %>` block on a cold start, and a stalled `/iv` scan can be cancelled.
- Also: **charged spells keep their time left** in Active Spells (#301), the walker never routes through a `script <name>` arc (#253), `obs sky` captures every body (#355), structured panels render in the Game group (#346), starting a script no longer pauses the game window, **"Always show scrollbars"** (#365), `#config scriptdebugwindow` (#366), script windows listed apart from plugin windows (#367), `perceive health` is parsed (#277), the TTS tab gets its setup controls (#369), **a map floor you are not on draws as a faint map** instead of a grey line-less grid, **the map legend lists only what is on the current floor** with coloured rooms named from the community Maps colour key, a script's moves inform the automapper so a refused move can no longer be credited to a later script step, **every bar and Magic Panels ride on a saved layout** as in Genie 4, the roundtime badge can **Keep Visible** so the command box stops jumping, and the Injuries panel's **Auto-refresh poll and `#config injuriespoll` are removed** now that the server dialog feeds the panel (typing `health` still refines it).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.9.6)

## v5.0.0-beta.9.5 — Carried Over

A Genie 4 config folder finally arrives intact, and Update Maps stops damaging the maps it was meant to update.

> ### ⚠️ If you have ever run an earlier release, repair your maps once
> Every build before this one rewrote downloaded map zones through an exporter that could not represent what it had just read, so `go` and `climb` exits came back as `none` and room descriptions were thinned — a little more on every update. This release stops the damage, but a normal **Update Maps** only rewrites zones whose upstream copy changed, so it will **not** repair what is already there.
>
> To force a full repair: close Genie, delete **`.map-shas.json`** from your Maps folder, start Genie and run **Update Maps** once. All 122 zones re-download clean. Your own edits — edited exits, notes, colours, server ids — are preserved; a verified repair on a heavily-annotated folder kept 10,833 pieces of user metadata untouched while restoring 7,393 `go` arcs and 2,187 `climb` arcs (#352).

- **Genie 4 highlights and names import in the right order** — Genie 4 writes `#highlight {beginswith} {#DFEB9E} {Also here:}`; Genie 5 writes `#highlight {pattern} {fg} {bg}`. Nothing noticed, so every line landed with the match *type* as its pattern and the real pattern as a background colour. Because the type is only ever `regexp` or `beginswith`, all 235 rules in a reference config collided on two patterns and overwrote each other — leaving two garbage rules, no error, and a panel that looked as though the import had simply failed. Genie 4's `regexp` spelling is recognised now too (without it, 230 regex rules would have degraded to literal matches), and the sound file in Genie 4's fifth argument is no longer dropped.
- **The import dialog offers names, colour presets and settings** — it had checkboxes for eight config types while the engine supported ten. Names and presets were counted during the folder scan and then never imported, so a whole colour palette was lost by every supported path. Settings are handled key by key rather than loaded wholesale, because Genie 4's `settings.cfg` carries `scriptdir`, `configdir` and `logdir` as paths relative to *its own* install — loading those naively would have repointed Genie 5's folders at another program's.
- **Imported macros fire and alias arguments substitute** — macros came across in a form the macro engine could not dispatch, and aliases kept a literal `$1` instead of substituting. Keys that were previously unrepresentable, including `{Escape}` and `{Decimal}`, now work.
- **The importer tells you what it dropped** — the summary said "N imported, M skipped" and nothing more, so you could not tell whether those M were duplicates you expected or rules that had just been destroyed. Every skipped line now carries its line number, the offending text, a reason, and whether a rule was actually lost, printed under a **NOT IMPORTED** heading.
- **Rules whose payload contains a brace no longer vanish** on import, and **Genie 4 evaluated triggers** (`e/…/`, which fire on a variable change) are reported as unsupported rather than silently degraded into patterns that could never match (#353).
- **"Heirloom" — the Genie 4 workspace as a built-in layout** — a third shipped arrangement beside Strongbox and Shadowveil, rebuilding the classic Genie 4 desktop in windowed mode, with the geometry measured off a real Genie 4 session. **Layout ▸ Load Layout ▸ Heirloom**.
- **SimuCoins balance and reward claim, in-house** — check your balance and claim the monthly reward without leaving the client. With thanks to Thires, whose Genie 4 plugin this replaces (#328).
- **Structured assess rows in the Mobs panel** — assess output is parsed into rows joined to the creature status stream, rebuilt on a re-assess and renumbered after a kill (#313).
- **`include` loads a same-named file again** — a `foo.cmd` running `include foo.inc` expanded to nothing, and `include x.inc` followed by `include x.cmd` only ran the first. Both failed silently; the first symptom was a `gosub` into a label that no longer existed (#347).
- **The Injuries panel clears after a death** — DragonRealms sends no injury data at all while you are dead, so the panel kept showing the injuries you died with even while `health` read "no significant injuries."
- Also: **`health2` maps onto health** so an injured character no longer reads full health at session start (#333), **`#config scrollbacklines` takes effect immediately** (#339), **unclaimed `/commands` are held back from the game**, the **Experience window honours Word Wrap**, and server dialog titles no longer show a doubled ampersand (#344).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.9.5)

## v5.0.0-beta.9 — Nothing Lost

The dialogs DragonRealms has always sent finally have somewhere to appear, the room's contents get a window of their own, and a bad line of game text can no longer stop your screen.

- **Server dialogs get real windows** — DragonRealms sends structured dialogs for things like paying off bank debt or choosing a spell. Genie has always received them and had nowhere to put them, so they were dropped. They now open as ordinary panels you can dock, float, or send to their own window, built from whatever controls the server sent rather than from per-dialog code. The arrangement is worked out from the coordinates in the message instead of fixed pixels, so a dialog laid out for a small fixed window reflows into whatever space your panel has; a control Genie doesn't recognise yet appears as a labelled placeholder rather than vanishing. Where each dialog lives is remembered per character profile, asked once the first time it appears. This is the first phase — the bespoke ones, the aim timer and injuries for other players, come later (#156).
- **Dialog text no longer leaks into your main window** — some dialog contents arrive as their own stream, tagged with the dialog they belong to. Genie didn't recognise the tag, so that text fell through into the game window as stray lines with no obvious source. It now goes to the dialog it belongs to (#324).
- **Objects window** — what's on the ground in the room, one item per line, the way Genie 3/4 had it. Open it from Window → Objects; it docks beside Room alongside Mobs and Players. Creatures are left out by default since the Mobs window already lists them — tick **Creatures** in the panel header, or `#config objectscreatures on`, for the Genie 4 behaviour (#329).
- **Window banners can be hidden** — the accent bar above a dock group repeats what the tab strip below it already says. **Layout ▸ Window Banners** collapses it and gives the height to your text (#320).
- **A single bad line can no longer stop your game text** — everything consuming the game stream ran chained together, so the first consumer to hit an error abandoned the rest for that line. Each is now isolated, so a failure costs that one consumer's work on that one line instead of the line, or the session.
- **A damaged `profiles.json` can no longer lock you out** — an interrupted write made the client fail to start with no message. Profiles are now written through a temp file and swapped into place; an unreadable file is set aside as `.corrupt`, keeping your encrypted passwords for recovery, and the client starts with an empty list.
- **Panels that re-opened into nothing** — Mobs, Players or any panel from the Window menu could tick its checkmark and never appear. A saved layout kept a zero-width column, and anything re-opened into it was placed correctly and rendered invisible; some layouts had been hiding Mobs and Players for weeks (#331).
- **Long-running `.js` scripts stop hitting a phantom memory limit** — the budget counted every byte a script had ever allocated rather than what it was using, so hunt loops reached it first. It now measures live usage (#330).
- **`waiteval` follows a variable that changes while it waits** — a condition on a value that moved after the wait armed never unblocked, so a recovery block could park forever. The expression is kept as written and re-read on each check (#332).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.9)

## v5.0.0-beta.8.3 — Steady Hands

A wedged script can no longer take the whole client down with it, Genie 4's embedded JavaScript blocks run again, and a plugin's `/commands` work no matter where the command came from.

- **Plugin `/commands` work from scripts, aliases and triggers** — a plugin's own command, such as `send /timers start BLESS`, was reaching DragonRealms instead of the plugin, which answered "Please rephrase that command." Client extensions now get first refusal and plugins get the command next — the same order typed input already used — everywhere a command can originate: `.cmd` scripts, alias expansions, trigger actions, quick-send segments, the `#send` queue, `move <cmd>`, JavaScript, and one plugin driving another. Slash commands nobody claims still go to the game, and ordinary commands are untouched (#325, #326).
- **Embedded `<% … %>` JavaScript blocks in `.cmd` scripts** — the Genie 4 pattern runs again instead of being sent to the game as text. A block can set a script variable that the very next line reads, and engine state carries across blocks in the same script (#322).
- **Scripts can no longer freeze the client** — the whole game pipeline (reading, parsing, script ticks, triggers, plugins, commands) now runs on its own thread. A busy or stuck script stalls only the game side: typing, clicking, menus, and **Esc** / `#stopall` stay responsive, and a script wedged for more than five seconds is reported in a banner instead of hanging the window. On by default; `#config gamethread off` restores the previous behaviour at the next launch (#251).
- **Analyst captures record what Genie sent** — outbound commands are interleaved as `[SENT]` lines in wire order, so a reply can be matched to the command that caused it. Account and password on `#connect` / `#lichconnect` / `#reconnect`, and your own speech, are redacted before they reach the file.
- **Master Toggles do something again** — turning off Triggers, Highlights, Substitutes, Gags, Aliases or Images from the File menu ticked the checkmark and changed nothing; twenty-three checkbox menu items were affected, including Auto Log and the updater's check-on-startup and auto-apply settings.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.8.3)

## v5.0.0-beta.8.2 — Spyglass

Every list panel in Configuration gets a live search box, scrolled-back reading holds still under even heavier spam, and the automapper learns another hidden-exit idiom.

- **Find… boxes on every Configuration list panel** — Variables, Macros, Names, and Classes join the other rule panels with a live type-to-filter box; Variables searches values too, so typing `off` finds every disabled toggle. The whole filter family got hardened: filters reset cleanly on profile switch and import, hiding the selected row clears the editor form, a search keystroke no longer discards unsaved edits or a multi-row selection, and Variables' Select All says when a filter is hiding rows from the copy.
- **Automapper: named-object hidden exits** — map arcs like `objsearch outcropping climb handholds` now search the named object first, wait out the reveal, then take the move (Genie 4 `MOVE.OBJSEARCH` parity).
- **Scroll-hold holds under trimming again** — a regression let the view crawl while scrolled back at the scrollback cap; the hold re-engages, and trims are deferred entirely while you're reading (#293/#298 follow-up).
- **Macros: re-saving a macro keeps its class**, and **Linux floating windows get their title-bar menu features back**.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.8.2)

## v5.0.0-beta.8 — Field Notes

Genie starts keeping a journal of the server's dialog windows — and asks for your reports. Shared config finally layers under each character's own rules, inactive tabs light up when something happens in them, and self-update is now verified end-to-end on Windows, macOS, and Linux.

> **📡 Beta channel.** Beta builds ship as GitHub **pre-releases**, so the Core updater's **beta** channel delivers them; **Help → Check for Updates** offers **beta.8** as a delta from beta.7.

- **Server-dialog capture groundwork — help us map them!** The first time an unknown server dialog appears you'll see a one-time `[dialogs] new server dialog '<id>' captured` line, and its raw form lands in `Logs/dialog_journal.xml`. **`#dialogs`** lists what you've seen this session; **`#dialogs report <id>`** opens a pre-filled GitHub issue draft in your browser (already redacted — nothing posts automatically). Every report directly shapes the dialog-window renderer coming in a future release (#156).
- **Profile rules layer over the shared global set** — a character's rule files used to *replace* the global set the moment they existed. Now the character's rules apply first and every global rule you haven't overridden shows through; every rule editor gains a **Scope** field ("This character" / "All characters"), and deleting or toggling a shared rule offers a reversible per-character opt-out instead of changing it for everyone (#257 — thanks @SaragosDR).
- **Inactive tabs blink on activity** — a backgrounded panel that receives new text blinks its tab title until you look; a per-window **Flash on Activity** toggle (right-click title menu, or Configuration ▸ Layout) turns it off where you'd rather have quiet.
- **SGE over TLS works from Linux and macOS** — eaccess accepts exactly one TLS cipher suite and .NET's non-Windows defaults don't offer it, so those logins silently fell back to plaintext; the 🔒 padlock now shows up off Windows too (#316).
- **Linux AppImage runs on minimal distros** — ICU is bundled into the linux-x64 build, so systems without `libicu` no longer crash at startup (#314; see [Installation](Installation#platform-first-launch-notes) for the X11 first-run packages).
- **Built-in layout presets ship in the Windows installer** — Strongbox and Shadowveil were missing from the installed package, so Layout ▸ Load Preset had nothing to offer on a fresh install.
- **`#eval` with quoted arguments works in value position again** — `#var tmp #eval replacere("$1"," ","_")` stores the evaluated result instead of the literal expression text, matching Genie 4; also applies to `#tvar` and standalone `#eval`/`#evalmath` (#300 — thanks @alanpatton).
- **"Float" works from a docked window's title-bar menu** (#181), and the **Inventory View / Script Manager / Analytics / Raw XML toolbars wrap** at narrow widths instead of clipping off the edge.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.8)

## v5.0.0-beta.7 — Steadfast

Scrolled-back reading finally holds dead still under combat spam — Pause Scrolling included — and copy copies exactly what you highlighted. The Experience window learns the classic EXPTracker sort, echo, and rested-EXP options, and a batch of live-play fixes lands with it.

> **📡 Beta channel.** Beta builds ship as GitHub **pre-releases**, so the Core updater's **beta** channel delivers them; **Help → Check for Updates** offers **beta.7** as a delta from beta.6.

- **Scrollback holds still — and copy is honest** — past the scrollback cap (`#config scrollbacklines`), every incoming line used to slide the whole window up under a stationary scrollbar, and drag a selection's text out from under it. The view now stays glued to the line you're reading (Pause Scrolling too), and Ctrl+C copies exactly what you highlighted (#293, #298 — thanks @SaragosDR and @alanpatton).
- **Experience window: classic EXPTracker options** — a Sort dropdown (A to Z / Left to Right with reorderable category order / Learning Rate both ways), a pulse Echo (`Learned: Athletics(+2)` lines each prompt — display-only by default; `#config experienceechoparse` feeds them to triggers like the classic parse leg), and a Rested toggle with `$RestedEXP.*` globals (#272 — thanks @Azothy).
- **`matchwait` no longer misses responses to a script's earlier `put`s** — lines arriving while a command is queued behind the one-per-prompt send gate are replayed the moment `matchwait`/`waitfor` starts listening, matching Genie 4 timing (#309).
- **Per-window fonts apply to the tracker panels** — Experience, Active Spells, Time Tracker, and plugin windows now honour Configuration ▸ Layout font settings, live on Apply (#233, #292 — thanks @SaragosDR).
- **`$connected` no longer looks stuck at 1** — leftover saved `connected` rows purge themselves, `#var connected` writes the live flag, and `$connected` is 0 from launch until a connect actually completes (#294 — thanks @Azothy).
- **Tab-strip overflow arrows** — ◀ ▶ appear exactly while tabs overflow, and activating an off-screen tab scrolls its header into view (#312).
- **No window twitch on `#statusbar` updates** — the slot row keeps its height through clear-then-rewrite cycles.
- **Delta updates can't be silently skipped** — the release pipeline authenticates its delta-base download; the rate-limit failure that shipped beta.6's Intel-Mac lane full-only can't recur quietly (#311).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.7)

## v5.0.0-beta.6 — Clockwork

The mapper tracks like it means it, every timer runs on the server's clock instead of yours, and the script engine is hardened against the crash that could take it down mid-hunt. Plus Alteration Buddy comes in-house, and the experimental editor renderer reaches the Raw XML and Stream windows.

> **📡 Beta channel.** Beta builds ship as GitHub **pre-releases**, so the Core updater's **beta** channel delivers them; **Help → Check for Updates** offers **beta.6** as a delta from beta.5.1.

- **Alterations menu** — Alteration Buddy built in: design against the four length budgets, keep a library, import your `alterations.csv`, and mark finished designs done (thanks Djordje for the original GPL tool, and Bardolf for the completed-designs request).
- **Roundtime survives a wrong PC clock** — RT, cast, and spell-prep timers now correct for your clock's skew against the server, so `roundtime 3` is 3 seconds even when Windows drifts; `#send` and RT-gated scripts pace true (#261).
- **Script engine hardened** — starting a big script while game text streamed in could crash the engine ("Collection was modified"); every entry is now serialized (#242).
- **An action's `goto` breaks out of `pause`/`matchwait`** — Genie 4 parity for the stalled-script repro (#297).
- **Quick-send pauses again** — `;-0.05 command` chain segments pause like Genie 4 instead of going out literally (#278 — thanks @Azothy).
- **Mapper tracking batch** — identical-looking rooms each keep their node (Segoltha's eleven midstream rooms), the Astral Plane no longer pins the marker to your departure room, and record mode follows teleports instead of stitching foreign rooms into your map.
- **`automapper` setting works** — and its default is now genuinely `false`; a profile that says `True` really starts in record mode now (#274, #275).
- **Record mode finds your map on a session's first room** — no more phantom "(unsaved)" zone when a community map already covers where you're standing (#295 — thanks @simtel12).
- **Experimental editor renderer for Raw XML + Stream windows** — `#config useeditorrawxmlwindow` / `useeditorstreamwindow`, default off (#296 — thanks @simtel12).
- **Command history skips immediate repeats** — Up-arrow reaches earlier commands without paging through `attack`×3 (#308 — thanks @simtel12).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.6)

## v5.0.0-beta.5.1 — Bearings

A fix-focused follow-up to the .NET 10 release, built almost entirely from player reports. The mapper knows where you are again, four script behaviours match Genie 4 that quietly didn't, and out-of-character chatter finally has a window of its own.

> **📡 Beta channel.** Beta builds ship as GitHub **pre-releases**, so the Core updater's **beta** channel delivers them; **Help → Check for Updates** offers **beta.5.1** as a delta from beta.5.

- **OOC window** — DR's `ooc` stream had nowhere to land, so out-of-character chatter fell into the main game window. There's now a dedicated OOC window, hidden by default; enable it from the Window menu. The `conversation` and `group` streams are still to come (#260).
- **`$roomid` could read 0 for a whole session** — the map-browsing hold latched on a session's first zone load and never released. It no longer latches there, and now also releases when a room match proves you're standing in the zone you're browsing (thanks @Azothy).
- **`$roundtime` counts down** — it was a frozen snapshot, so scripts gating on it waited on a number that never reached zero (thanks @Azothy).
- **`action` bodies can branch again** — `goto`/`gosub`/`exit` inside an `action` had been dead engine-wide since mid-July, surfacing as an "Index was out of range" error (thanks @Azothy).
- **`timer` and `%t` match Genie 4** — `%t` now resolves, `timer start` resumes after a stop, `timer stop` keeps the elapsed, and `timer setstart` works. `%timer` now reports fractional seconds like Genie 4, so an exact string match on it would see `12.346` where it saw `12` (thanks @Azothy).
- **Literal angle brackets survive** — text like `<1-20>` was consumed as a tag and vanished (#238 — thanks @paragonmac).
- **Outbound OOC whispers printed three times** — the `ooc` copy of DR's triple-send disarmed the duplicate check (#256).
- **MonsterBold no longer loses to your own highlights** — creature names keep their colour when a rule matches the same line, and the `creatures` preset is the one colour source for both the main window and the Mobs panel (#235, #236 — thanks @SaragosDR).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.5.1)

## v5.0.0-beta.5 — Long Haul

Genie 5 now runs on **.NET 10**, the current long-term-support runtime. Nothing changes in how you use it — the download still bundles everything it needs — but the runtime inside is supported through November 2028 instead of expiring this November.

> **📡 Beta channel.** Beta builds ship as GitHub **pre-releases**, so the Core updater's **beta** channel delivers them; **Help → Check for Updates** offers **beta.5** as a delta from beta.4.g.

- **Retargeted to .NET 10** — Genie ships self-contained, so the runtime we build against is the one you run. .NET 8 loses security support on 10 November 2026; .NET 10 is supported through 14 November 2028. Nothing to install, nothing to configure — profiles, scripts, maps, plugins and layouts all carry over (#234 — thanks @simtel12).
- **Dependencies moved with it** — logging packages to 10.0.10, Avalonia to 11.3.18 (DataGrid pinned at 11.3.13, where its 11.3 line ends).
- **Building from source now needs the .NET 10 SDK** — only relevant if you compile Genie yourself.
- **Injuries figure spacing tightened** — in the assembled-figure layout the thighs meet the hips, and the back and nerves views sit closer to the body.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.5)

## v5.0.0-beta.4.g — Hand-Off

`#goto` walks the Genie 4 way again: with the community automapper.cmd installed, the script drives the route — special-move directives (`script ggbypass`, `ice nw`) and pacing globals all work. Plus spell timers match Genie 4 to the second, and rule files reload live on external edit.

> **📡 Beta channel.** Beta builds ship as GitHub **pre-releases**, so the Core updater's **beta** channel delivers them; **Help → Check for Updates** offers **beta.4.g** as a delta from beta.4.f.

- **`#goto` hands the walk to automapper.cmd** — Genie 4 parity: the community script drives when present (built-in walker otherwise, `#config automapperscript` to force it), so map special-move directives and `$caravan`/`$powerwalk` pacing work again (#226 — thanks @Azothy).
- **Rule files reload live** — external edits to the seven rule `.json` files apply without a reconnect; invalid files are rejected whole (#231).
- **Spell timers match Genie 4** — `$spellpreptime` exact, `$casttimeremaining` counts down live, `$casttime` is the raw epoch, `<spelltime>` parsed (#224 — thanks @SaragosDR).
- **Experience-window highlight scoping fixed** — no cross-window bleed, no span loss on retokenize (#232).
- **`#statusbar` slots size to content** — populated slots pack left; a giant un-numbered line still spans and ellipsizes.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.4.g)

## v5.0.0-beta.4.f — Nested & Composed

Script-engine parity weekend: nested `if … then {` blocks skip correctly, variables compose mid-name again (`%spell%countermana` → `%spell1mana`), and type-anywhere now forwards Backspace/Delete/Enter/arrows to the command bar — history recall and submit work with the Game window focused, like Genie 4.

> **📡 Beta channel.** Beta builds ship as GitHub **pre-releases**, so the Core updater's **beta** channel delivers them; **Help → Check for Updates** offers **beta.4.f** as a delta from beta.4.e.

- **Nested `if … then {` blocks skip correctly** — a false outer condition no longer executes the lines after a nested block; brace depth now survives arbitrary nesting (#228 — thanks @digitalnyc1).
- **Mid-name variable composition restored** — `%spell%countermana` resolves `%counter` mid-name like Genie 4; the mid-word guard now keys on exact-case matches so the #171 protection stays intact (#225 — thanks @SaragosDR).
- **Editing & history keys reach the command bar from anywhere** — Backspace/Delete/Enter/arrows forward to the bar when no text control has focus; fixes two AvaloniaEdit quirks that ate Delete and the arrows (PR #227 — thanks @simtel12).
- **First Genie.App test project** — the stream-routing matrix behind PR #222 now has permanent CI coverage (PR #223 — thanks @simtel12).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.4.f)

## v5.0.0-beta.4.e — Community Day

The community batch: a separate repo-scripts directory so script updates can't clobber local edits, talk/whisper lines no longer double in Main and Log, and `action … when eval` conditions evaluate for real. Everything in this build came from player reports, PRs, and DM'd findings — most filed and fixed the same day.

> **📡 Beta channel.** Beta builds ship as GitHub **pre-releases**, so the Core updater's **beta** channel delivers them; **Help → Check for Updates** offers **beta.4.e** as a delta from beta.4.d.

- **Repo scripts get their own directory** — "Update Scripts" pulls into `#config reposcriptdir` instead of your script folder; locally edited scripts always win (#221 — thanks @Azothy).
- **Talk/whisper lines no longer double in Main and Log** — the parser tags DR's duplicate wire copy instead of dropping it; windows dedupe, scripts/triggers still see the full wire, ParseGameOnly parity in both modes (PR #222 — thanks @simtel12).
- **`action … when eval` evaluates for real** — variables in the expression now substitute at fire time; the condition was silently false forever (#224 — thanks @SaragosDR).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.4.e)

## v5.0.0-beta.4.d — Strongbox

Window-management polish: built-in layout presets (**Strongbox**, the new default, and **Shadowveil**) ship with every install, emptied dock columns collapse so the Game window can reclaim the full width, and the `#statusbar` slot row matches Genie 4's StatusStrip geometry.

> **📡 Beta channel.** Beta builds ship as GitHub **pre-releases**, so the Core updater's **beta** channel delivers them; **Help → Check for Updates** offers **beta.4.d** as a delta from beta.4.c.

- **Built-in layout presets — Strongbox & Shadowveil** — two curated layouts in the Layout menu on every install (marked built-in); Strongbox is the default for fresh profiles. Built-ins can't be destroyed — saving over one creates your own editable copy.
- **Experience window "Show Config Bar"** — toggle the settings strip from the window's right-click menu (`#config experienceconfigbar`).
- **Warning on unexpanded variables in outgoing commands** — a command about to reach the game with a raw `$var`/`%var` still in it draws a warning first (`#config warnrawvars false` to silence).
- **Docking: emptied columns collapse** — the Game window expands into a side column once its last panel closes or moves away (#219 — thanks @digitalnyc1).
- **`#statusbar` slot row uses Genie 4 StatusStrip geometry** — slot 1 springs, slots 2–10 autosize and hide when empty; un-numbered `#statusbar` lines are no longer clipped.
- **`<clearDynaStream>` is consumed** — dynamic stream windows (e.g. spellInfo) clear properly (#220 — thanks @simtel12).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.4.d)

## v5.0.0-beta.4.c — Clean Escape

A fast-follow fix bundle for the external-testing round: script-set timer variables compute correctly again, typed commands expand `$variables` with full Genie 4 parity, `#window show` reaches the real built-in panels, and three mapper zone-browsing follow-ups.

> **📡 Beta channel.** Beta builds ship as GitHub **pre-releases**, so the Core updater's **beta** channel delivers them; **Help → Check for Updates** offers **beta.4.c** as a delta from beta.4.b.

- **Script `put #tvar` with a braced eval stores the result** — the combat-script idiom `put #tvar X {#evalmath (…)}` stored literal text instead of the number, so escape/back-training timers built on the comparison never fired. Script-issued `#tvar` now runs the same value pipeline as a typed one (Genie 4 parity).
- **Typed commands expand `$variables` with full Genie 4 parity** — shrink-search for dotted names plus the reserved clock variables, matching script-text rules.
- **`#window show` on a built-in panel operates on the real tool** — no more empty duplicate "Assess" panels; scripts can reopen closed built-ins (Log, Familiar, Death…). Only Main stays script-untouchable.
- **Echo to a window named by an unresolved `$variable` routes to Main** instead of manufacturing a phantom panel.
- **Mapper zone-browsing follow-ups** — browsing decided by zone identity (no more three-map bounce off boundary stubs), the browse hold engages before the zone loads, and it releases the moment your character moves.
- **Bare-Alt menu arming countered at the menu itself** — Alt-combination keybinds can no longer arm the menu bar and swallow the next keystroke.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.4.c)

## v5.0.0-beta.4.b — Night Watch

Silent-disconnect detection, config edits that stick on Genie 4-import profiles, a mapper zone-browsing suite, and a wide batch of scripting and parity fixes — the external-testing bundle.

> **📡 Beta channel.** Beta builds ship as GitHub **pre-releases**, so the Core updater's **beta** channel delivers them; **Help → Check for Updates** offers **beta.4.b** as a delta from beta.4.

- **Silent-disconnect watchdog** — the client no longer sits "Connected" forever after DragonRealms drops a session without closing the socket; tune or disable with `#config activitytimeout`.
- **Mapper zone browsing** — picking a map you're not in pauses tracking with a "Return to Current Zone" bar; blue cross-zone rooms open the connecting map (Genie 4 parity); zone dropdown sort orders + SPECIAL badge.
- **Configuration edits survive reconnect on Genie 4-import profiles** — panel saves keep the `.cfg` files in lockstep so the next connect's replay can't revert them.
- **`/track` and `/trackreset`** are claimed client-side for EXPTracker muscle memory.
- **Fixes** — `#send`/`#wait`/`#event` queues pump in the app; connect dialog attributes the session to the right profile; automapper follows Genie 4 hidden-exit arcs during `#goto`; undefined `$variables` stay literal in scripts; `ScriptFinished` fires exactly once per script death; `#action remove` on an unknown pattern is a silent no-op; `#config fe` aliases `frontend`; bare-Alt no longer arms the menu bar; status-bar slots collapse promptly; macOS menu bar reads "Genie 5" (#215 — thanks @simtel12).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.4.b)

## v5.0.0-beta.4 — Fresh Ink

A new editor-backed Game window you can opt into, Open Log In Editor, and a scripting fix for community `-verb` send idioms.

> **📡 Beta channel.** Beta builds ship as GitHub **pre-releases**, so the Core updater's **beta** channel delivers them; **Help → Check for Updates** offers **beta.4** as a delta from beta.3.

- **AvaloniaEdit-backed Game window (opt-in)** (#200) — a new renderer for the main Game window via `#config useeditorgamewindow on` (default off): flat memory use regardless of scrollback depth and a "Pause Scrolling" that genuinely holds. The classic renderer stays the default until parity is proven; the stream windows follow on the same renderer in a later build.
- **File ▸ Open Log In Editor** (#89) — opens the current session log in your configured external editor — the last Genie 4 File-menu parity item.
- **`send` / `#send` treat a leading `-verb` as "fire eagerly"** — community scripts that prefix a command with `-` (e.g. `send -cast;-0.05 gesture`) now reach the game instead of bouncing "Please rephrase." `put` is unchanged.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.4)

## v5.0.0-beta.3 — Crosstalk

Window routing that finally works, a Hide Title Bar fix, and a batch of stream, Lich, and experience fixes — several from @simtel12.

> **📡 Beta channel.** Beta builds ship as GitHub **pre-releases**, so the Core updater's **beta** channel delivers them; **Help → Check for Updates** offers **beta.3** as a delta from beta.2.

- **Closed stream panels honour their "If Closed" routing** (#211) — a closed panel's text can redirect to another window (Talk/Whispers consolidate into Log by default), follows the chain if that window is also closed, and is never silently dropped; the Layout-tab dropdown now round-trips.
- **Hide a floated window's title bar** (#181) — reclaim space from the window menu or the title-bar right-click menu; restore by double-clicking the window's top edge. Hide Title Bar also no longer blanks the window — it collapses only the title strip.
- **Per-creature combat status** (#202) — `<crtrStatus>` (hostile / disengaged / flying) is now tracked in game state, cleared on room change.
- **CircleCalc output toggles** (#207) — `#var CircleCalc.Echo 0` hides the result and `#var CircleCalc.Parse 0` stops it feeding scripts (both default on).
- **Fixes** — no more double-printed stream lines in Main when a stream panel is closed (#210); blank lines preserved in `INFO` / `LOOK` / `HELP` and experience output (#209); the crafting `<forging>` element is discarded instead of leaking markup (#208); the Experience window updates live under `BRIEFEXP ON` (#204); Lich debug logging resolves the temp directory from the arguments Lich actually received and keeps the mirror up until the owned Lich exits (#205, #206).
- **DR front-end note** — DR gates `EXPBRIEF` and richer clickable-command markup to the Wrayth front end: set `#config frontend wrayth` and reconnect.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.3)

## v5.0.0-beta.2 — Proxy & Polish

Lich-proxy diagnostics and combat-color polish — the second beta.

> **📡 Beta channel.** Beta builds ship as GitHub **pre-releases**, so the Core updater's **beta** channel delivers them; **Help → Check for Updates** offers **beta.2** as a delta from beta.1.

- **🔌 New `#config lichdebug`** — when Genie auto-launches (owns) Lich, live-tails that session's `temp/debug-*.log` into the game window as `[lich-debug]` lines. Independent of `conndebug` (the Genie-side connection trace) — enable both for a full Lich-proxy diagnosis. Auto-launch status now shows the Lich PID. Thanks @simtel12!
- **Lich temp-directory resolution** — Genie now resolves Lich's temp dir the way `lich.rbw` actually parses its args (`--temp=PATH`, else `--home=PATH/temp`), honours quotes in `#config lichargs` so paths with spaces survive, and refuses to auto-launch with a directory flag Lich silently ignores (naming the spelling that works). Thanks @simtel12!
- **Combat text bold is aligned** (#199) — bold/preset/link coloring no longer lands a few characters off on lines that contain an HTML entity (combat lines open with a literal `<`); offsets are rebased into the decoded text, correct in both the Combat and Main windows.
- **Cleaner XML stream** (#198) — the server's `<link>` menu element is recognized and discarded instead of leaking as stray output.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.2)

## v5.0.0-beta.1 — Coming of Age

**Genie 5 graduates to beta** — plus a round of display-polish fixes.

> **📡 Still on the beta channel — now literally.** Beta builds ship as GitHub **pre-releases**, so the Core updater's **beta** channel keeps delivering them; **Help → Check for Updates** offers **beta.1** as a delta from alpha.10. A stable `5.0.0` channel follows once the beta soak and the remaining roadmap items (cross-platform auto-update, server-driven dialog windows) land.

- **🎓 Alpha → Beta** — the version line graduates from `alpha` to **beta**. Nothing about install or updates changes; it's a maturity milestone on top of a proven core (SGE/Lich login, the `.cmd` script engine, mapper, plugins, themes, docking, and EV-signed Windows builds).
- **Monospace game text** — `<output class="mono">` blocks (stat tables, ASCII maps, some menus) render in the monospace font while normal prose keeps your game font; highlights still paint. (#178)
- **Combat text keeps its color** — side-stream lines (combat, thoughts, whispers) echoed to the main window no longer lose their bold/link/preset colors; combat hits paint yellow again. (#187)
- **Floating windows restore correctly** — a minimized float returns to its floated bounds instead of full screen, plus a **right-click title-bar menu** (Restore/Maximize/Minimize/Close). (#196)
- **Script Manager keeps its name** (#197) and the server's `<switchQuickBar>` element is discarded cleanly instead of leaking as stray output (#188).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-beta.1)

## v5.0.0-alpha.10 — Signed, Sealed, Delivered

**The first code-signed release** — plus a batch of community fixes.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.10** as a delta.

- **🔏 Signed Windows builds** — the Windows binary is code-signed with an **EV certificate** issued by GlobalSign to **Shadow Realms LLC**. `Genie5.exe` now verifies as Shadow Realms LLC under Properties → Digital Signatures; the "unknown publisher" era is over (SmartScreen reputation still accrues per file on brand-new builds). macOS/Linux remain unsigned for now. The version jumps to **alpha.10** to mark the milestone.
- **Lich improvements** — dynamic `lichargs` + owned auto-launch lifecycle (#182), nil-safe `GENIE5-IDENT` probe (#185), FE-port probe binding + PID preserved on reconnect (#186). Thanks @simtel12!
- **Script Manager opens cleanly before the first connect/command** (#193) and a normal disconnect no longer fires `Disconnected` twice (#195). Thanks @simtel12!
- **Folder/editor launches handle paths with spaces** (#192); **Layout → Windows keeps Apply/Reset reachable** (#184); new wiki exploration of **iPhone options** (#189).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.10)

## v5.0.0-alpha.8.17 — Community Fixes

A community bug-fix round — display polish and a Genie 4 command.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8.17** as a delta.

- **`#comment <window> <text>`** — Genie 4's window-title annotation: `#comment Room $zoneid. $roomid` titles the Room panel **Room (69. 120)**; blank text clears it.
- **Intentional blank lines are preserved** — `INFO`, `LOOK <character>`, `HELP ADVICE` output keeps its blank-line spacing instead of collapsing.
- **Obvious-paths links** sit on the text baseline instead of rendering raised/superscript.
- **Script debug trace** (`goto`/`gosub`/`return` at debug level 1+) reports the real source line of the jump target.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.17)

## v5.0.0-alpha.8.16 — Menu-Script Fix

A quick fix for a script-variable regression from 8.14/8.15.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8.16** as a delta.

- **Nested `%$name_suffix` variables resolve again** — a name with an underscore suffix (like mm_train's `%$selection_DESC`) stopped resolving in 8.14/8.15 and could throw `bad condition … unexpected '%'` in menu scripts. The variable shrink-search breaks at an underscore again, matching Genie 4. If you use mm_train or any menu script, grab this build.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.16)

## v5.0.0-alpha.8.15 — Floating Windows & Plugin Transforms

Floating windows grow up, layouts remember them, and plugins get real transform power.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8.15** as a delta.

- **Floating windows behave like real tool windows** — one taskbar button per Genie instance (no more one-per-float), a minimize button on the float's title bar, floats minimize/restore together with the main window, and **saved layouts now capture and restore floats** at their positions.
- **Startup layout per character** — a Layout dropdown in the Connect dialog auto-applies your chosen saved layout every time that character connects.
- **`#tvar save` / `#tvar load`** persist your session tvars to `tvars.cfg` and back — including across restarts.
- **Plugin transform hooks honored end-to-end** — `OnGameText` runs first in the line pipeline and can rewrite or gag what scripts, triggers, and windows see; the new `OnEcho` hook does the same for echoed lines. See [Plugins](Plugins).
- **`$spellpreptime`** is the spell's full prep length (Genie 4 parity), not the elapsed count-up (that's `$spelltime`).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.15)

## v5.0.0-alpha.8.14 — Script & Hand Parity

Three community-reported fixes: script variables and your hands now behave exactly like Genie 3/4.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8.14** as a delta.

- **`$righthand` / `$lefthand` carry the full display name** ("whiskey jug"), with `$righthandnoun`/`$lefthandnoun` staying the bare noun ("jug") — Genie 3/4 parity; both used to be the noun. The hands display in the status bar shows the full name too.
- **Undefined skill / spell variables no longer error** — `if ($Outdoorsmanship.Ranks >= 1750)` before your Experience window has seen the skill used to throw `bad condition … missing ')'`; it now just evaluates false (like Genie 3/4) and resolves normally once the data arrives.
- **`roomname` preset colors the room title**, matching Genie 4.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.14)

## v5.0.0-alpha.8.13 — Highlights Everywhere

A quick follow-up to 8.12: highlights now paint in every window — and you can choose exactly which ones.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8.13** as a delta.

- **Highlights work in the Room, Mobs, and Players panels** — user rules and Names colors now paint there like they do in the game window and stream tabs (only the Room panel's objects line was styled before; Mobs/Players were plain).
- **Per-window highlight scoping** — a new **Windows** field on each highlight rule: blank = every window (the default, so existing and imported rules are unchanged), or a comma-separated list like `room, main` to restrict where it paints. Also the last argument of `#highlight add`. See [Highlights](Configuration#highlights--coloring-text).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.13)

## v5.0.0-alpha.8.12 — Inventory View

Your characters' belongings as one searchable, sortable catalog — plus two Genie 4 parity commands.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8.12** as a delta.

- **Inventory View window** — `/iv scan` catalogs everything you own (person, vault, deed register, home, Trader storage) per character into a searchable tree with **weight/size columns** (from Elanthipedia, cached locally), **sortable headers**, **Wiki Lookup**, **Find in Shops** (player-shop prices via the community-run DR Service Plaza), and CSV export. Replaces the external InventoryView plugin; Genie 4 `InventoryView.xml` files carry over. See [The Inventory View window](The-Interface#the-inventory-view-window).
- **`#browser <url>`** opens your default browser and **`#queue clear`** flushes queued-but-unsent commands (travel.cmd's `RETURN_CLEAR`) — both Genie 4 parity.
- **`$game`/`$charactername` corrected from the server's identity tag** — matters for Lich sessions; the Lich tab gains an Instance picker.
- **Script diagnostics** — start lines show the resolved script path, malformed `waiteval` warns instead of hanging silently, and Genie 4's trailing-paren leniency is honored.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.12)

## v5.0.0-alpha.8.11 — Scriptable /commands

A small, focused release: scripts can now run client /commands.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8.11** as a delta.

- **Scripts can drive client /commands** — `put /sort weapon`, `send /sort weapon`, and a bare `/sort weapon` script line now run the Circle Calculator (and every other tracker command — `/calc`, `/tt`, `/spelltimer`, `/exp`) exactly like typed input, instead of leaking the literal text to the game server. The semicolon form and delayed sends work too. (#169)
- **Script-author note:** `#put /sort weapon` (leading `#`) is a *comment* in the script language — Genie 4 parity — and is ignored by design. Use `put /sort weapon` or a bare `/sort weapon` line.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.11)

## v5.0.0-alpha.8.10 — Import Integrity

A bug-sweep with one theme: rules you import or save now load back exactly as written — Genie 4 imports finally survive a restart.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8.10** as a delta.

- **Genie 4 imports survive a restart** — per-character imports were saved into a folder the engine never read; Core and the app now share one per-character path (`Profiles/{Character}-{Account}/`), with automatic migration of the old folders. (#163)
- **Rule files are always real cfg files** — the import had been writing JSON into `.cfg` files, which the connect-time loader replayed into the game; one shared cfg writer now, loaders dispatch only #commands, and legacy JSON saves convert themselves in place. (#168)
- **Loads are faithful and quiet** — saved rules no longer get variable-expanded at load (patterns like `$monstercount` stay intact), and connecting prints one "Triggers Loaded" summary per file instead of announcing every rule. (#168)
- **Typed `#action {command} when {pattern}`** parses action-first like Genie 4 instead of storing the rule transposed. (#162)
- **File → Import from Genie 4** works on a fresh launch, before any command is typed. (#164)
- **Mapper walk indicator** no longer shows a phantom Resume/Cancel strip on a fresh launch. (#165)
- **Analytics** sub-rank "Rank over time" ranges get decimal y-axis labels instead of a repeated integer. (#166)

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.10)

## v5.0.0-alpha.8.9 — Script Manager & Injuries

The Scripts window grows into a full **Script Manager** (library tree, running-script controls, Genie 4 `#script` command parity incl. hot reload), the Injuries panel gets a sprite-based body display, and a cluster of script-variable parity gaps closes.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8.9** as a delta.

- **Script Manager** — library tree with filter + live folder watch, running rows with pause/elapsed/current line, run-with-args, right-click actions everywhere (incl. Script Bar chips), an External Editor picker, and full Genie 4 `#script` parity (`abort/pause/resume … all | except <name>`, hot `reload` at the next `goto`, `trace`, `vars`, `debug`, `explorer`).
- **Injuries body display** — per-part sprites with severity colours, in a 4×4 grid or an assembled figure (`#config injurieslayout`).
- **Script variables** — new **`$spellpreptime`**; **`$` scoping matches Genie 4** (`$` = globals only, fixing `#link → #parse` global visibility); **`$argcount`** restored as a true `$`-frame token.
- **Window-menu Copy** copies the full highlighted selection (Ctrl+C was never affected).
- **Mapper legend** finds a genuinely clear viewport corner on dense maps; the cross-zone **wait-bar text** ticks again; the collapsed **DETAILS** tab renders vertically.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.9)

## v5.0.0-alpha.8.8 — Mapper & Connect Fixes

Stability and mapper groundwork: connect/reconnect races are serialized, and the placeholder cross-zone connections file no longer shadows the links derived from your maps.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8.8** as a delta.

- **Connect / reconnect race** — overlapping connect and auto-reconnect attempts now serialize to a single clean session instead of interleaving.
- **Cross-zone map connections** — the placeholder `ZoneConnections.xml` seeded on first launch no longer suppresses the cross-zone links derived from your maps' border-room notes; hand-authored entries augment the derived graph. (Groundwork for multi-zone travel.)

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.8)

## v5.0.0-alpha.8.7 — Command Parity

Two Genie 4 command-parity fixes: **`#send`** again queues with an optional delay (instead of sending immediately like `#put`), and **`#beep` / `#bell`** sound the system alert instead of printing an unknown-command error.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8.7** as a delta.

- **`#send` delay & queue** — `#send` again matches Genie 4: it queues through the roundtime gate with an optional leading delay (`#send 5 stow my gem` waits 5 seconds plus roundtime, then sends), and `#send clear` empties the queue. `#put` still sends immediately. Scripts that rely on `#send N …` — such as retry-after-web loops — now work as intended.
- **`#beep` / `#bell`** — now sound the system alert (respecting the Play Sounds setting) instead of printing `Unknown command: beep`: native beep on Windows, system alert on macOS, terminal bell on Linux.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.7)

## v5.0.0-alpha.8.6 — Genie 4 Parity & Polish

A connect-time **`flags` check** that warns when DragonRealms' settings would confuse the parser, the **Show in Main Window** toggle on every stream's right-click menu, Genie 4's **`#lc`** Lich shortcuts, and parser + travel fixes.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8.6** as a delta.

- **`flags` check at connect ([#29](https://github.com/GenieClient/Genie5/issues/29))** — Genie reads DragonRealms' `flags` once at connect and warns if any would change what the parser sees (`RoomBrief`, `MonsterBold`, `ShowRoomID`, `StatusPrompt`, …), with the fix to apply. Silent otherwise; `#config flagscheck off` to disable.
- **"Show in Main Window" stream toggle** — the right-click menu on every stream window now has a Show in Main Window toggle (matching Configuration → Layout), on by default so streams still mirror into Main until you opt one out.
- **`#lc` / `#lconnect` / `#ls` + opt-in Lich auto-launch** — Genie 4's short Lich-connect aliases, a `#ls` settings dump, and an off-by-default option (`#config lichautolaunch on`) to have Genie start Lich for you before connecting.
- **Fixed** — paired `<b>` bold in help text ([#160](https://github.com/GenieClient/Genie5/issues/160)); `#goto` while already walking now interrupts instead of hanging scripts ([#96](https://github.com/GenieClient/Genie5/issues/96)); stream right-click checkmarks match their saved settings after connect.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.6)

## v5.0.0-alpha.8.5 — Analytics, Accessibility & Parity

A skill-history **Analytics** dashboard, a first pass at **screen-reader** support with a Text-to-Speech settings tab, and a batch of Genie 4 parity: name-highlight colours, `#names` / `#preset` commands, eval + match-all triggers, and more.

- **Analytics window** — Window → Analytics: live XP/hour and per-skill gain bars for the session, 7/30/90-day skill-gain curves, and a session list with compare-up-to-3 overlay. History records locally (your own skills only, never uploaded — see [PRIVACY](https://github.com/GenieClient/Genie5/blob/main/PRIVACY.md)); a one-time first-connect notice explains it and lets you turn it off.
- **Screen-reader support (first pass)** + **Text-to-Speech settings tab** — accessibility names across the main window and dialogs (NVDA / Narrator; Windows fullest, macOS partial), and a Configuration → Text-to-Speech tab with a per-stream read + priority grid, voice test, and rate/volume sliders.
- **Name-highlight colours + `#names` ([#154](https://github.com/GenieClient/Genie5/issues/154), [#148](https://github.com/GenieClient/Genie5/issues/148))**, **`#preset` ([#149](https://github.com/GenieClient/Genie5/issues/149))**, **eval + match-all triggers ([#150](https://github.com/GenieClient/Genie5/issues/150), [#23](https://github.com/GenieClient/Genie5/issues/23))**, **Experience G4 layout ([#144](https://github.com/GenieClient/Genie5/issues/144))**, **Help ▸ Changelog ([#155](https://github.com/GenieClient/Genie5/issues/155))**, and **parity odds & ends ([#151](https://github.com/GenieClient/Genie5/issues/151))**.
- **Fixed** — the Thoughts stream now renders in its palette colour, and name-highlight rules persist across restart.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.5)

## v5.0.0-alpha.8.4 — Parser Gap Reporting

When DragonRealms sends an element Genie's parser doesn't recognize yet, a one-click prompt drafts a pre-redacted GitHub issue for you to review and submit.

- **Report parser gaps ([#152](https://github.com/GenieClient/Genie5/issues/152))** — if the game sends an element the parser doesn't handle yet, a slim notice offers to report it. One click opens a **pre-filled, pre-redacted** GitHub issue in your browser (other players' speech removed, your version attached); nothing is posted until you review and submit. Each unknown element asks once per session.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.4)

## v5.0.0-alpha.8.3 — Experience & Highlights

The Experience window catches up to Genie 3/4, a Display Settings Theme manager arrives, dock windows gain Save As / Find / Word Wrap, and a batch of highlight fixes land.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8.3** as a delta.

- **Experience window parity ([#144](https://github.com/GenieClient/Genie5/issues/144))** — a **Track gain** checkbox shows session rank-gain per skill plus a total; **Numbers Only** / **Short Names** density stops now show the mindstate as a number; **your highlights colour the panel**; and the header shows skills learning, mind-locked count, and elapsed session time.
- **Display Settings → Theme tab ([#20](https://github.com/GenieClient/Genie5/issues/20))** — import / export / duplicate / delete themes from one place; the secondary dialogs follow the active theme too.
- **Dock-window Save As…, Find…, Word Wrap ([#120](https://github.com/GenieClient/Genie5/issues/120))** — save a text window to a file, search within it, or toggle word wrap; plus a window-menu Copy fix.
- **Highlight fixes** — the long `Roundtime: N seconds.` form highlights fully ([#145](https://github.com/GenieClient/Genie5/issues/145)); editing a highlight updates it in place instead of duplicating ([#142](https://github.com/GenieClient/Genie5/issues/142)); your highlight rules now win over the built-in default colours ([#143](https://github.com/GenieClient/Genie5/issues/143)).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.3)

## v5.0.0-alpha.8.2 — Themes & Type-Anywhere

Seven built-in UI themes with a live in-app editor, three Genie 3/4 input features straight from community requests, spoken-alert upgrades, and a batch of script-engine fixes.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8.2** as a delta.

- **UI Themes ([#20](https://github.com/GenieClient/Genie5/issues/20), first wave)** — Edit → Theme: Dark, Light, Genie 4 Classic, High Contrast, Solarized Dark/Light, Wrayth-style; live repaint, no restart. **Edit Theme…** opens a color-role editor with live preview; custom themes are shareable JSON in `Config/Themes`. Per-window / per-stream color overrides still win.
- **Type anywhere ([#141](https://github.com/GenieClient/Genie5/issues/141))** — typing with a panel or the game text focused routes into the command bar, Genie 3/4 style.
- **10-key hotkeys ([#140](https://github.com/GenieClient/Genie5/issues/140))** — numpad `/ * - +` → `assess / health / fatigue / look` by default, rebindable.
- **`#flash` ([#139](https://github.com/GenieClient/Genie5/issues/139))** — taskbar flash (Windows) / dock bounce (macOS) until refocused.
- **Time Tracker panel + `#statusbar` slots** — the Elanthian clock as a dockable window; ten positional status-bar slots under the vitals bar.
- **Spoken alerts** — per-rule Speak on highlights/triggers; `#tts rate` / `#tts volume`.
- **Fixes** — mm_train script-engine batch (`#clear <name>`, `#script abort`, argument parsing, inline `{#eval}`, quoted `#echo ">window"`, `triggeroninput`), plugin slash-commands reach plugins again, and the phantom "Updates available: Maps" banner is gone.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.2)

## v5.0.0-alpha.8.1 — Genie5.exe Everywhere

A portable-install follow-up: the executable is now **`Genie5.exe`** on every platform, and Genie announces which data folder it is using the moment it starts.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8.1** as a delta.

- **One executable name (#137)** — the app exe, the Task Manager process name, and the portable launcher all say `Genie5` now (the app inside `current\` used to be `Genie.exe`). ⚠️ **One-time note:** shortcuts made directly to `current\Genie.exe` stop working — re-point them at the root `Genie5.exe`, which survives every update.
- **`[data]` startup line ([#138](https://github.com/GenieClient/Genie5/issues/138))** — the first game-window line shows the resolved data root and mode, e.g. `[data] root: D:\Genie 5 (portable)`; a second line appears when a profile's Data Directory override repoints scripts/rules/layouts elsewhere.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8.1)

## v5.0.0-alpha.8 — Menu Parity

The Genie 4 menu-parity milestone: master toggles for every rule engine, the Icon Bar status strip, an Injuries panel, a Scripts updater with per-component Update Settings, and a stack of muscle-memory menu items — plus Lich-attach and scripting fixes from community reports.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.8** as a delta.

- **Master Toggles** — File-menu switches for Highlights / Triggers / Substitutes / Gags / Aliases / Images; rules stay loaded, they just stop applying. Mirrored by `#config triggers off` etc.
- **Icon Bar** — posture + condition chips (stunned, bleeding, hidden, invisible, webbed, joined — plus poisoned and diseased, new over Genie 4) below the vitals bar.
- **Injuries panel** — colour-coded body silhouette of wounds and scars, with opt-in `health`-poll refinement ([#18](https://github.com/GenieClient/Genie5/issues/18)).
- **Scripts updater + Update Settings** — pull community script repos like a git pull; choose per component (client / maps / plugins / scripts) what the startup check covers and what may auto-install. Auto client updates apply on exit, never mid-session.
- **Menu parity round-up** — Open Directory submenu, Auto Log toggle, Paste Multi Line, Always on Top, Align Input to Game Window, Magic Panels, and the room-art panel under its Genie 4 name, **Portrait**.
- **Fixes** — Lich attach rebuilds room + character identity ([#126](https://github.com/GenieClient/Genie5/issues/126), [#127](https://github.com/GenieClient/Genie5/issues/127)); script `count()` occurrence semantics ([#134](https://github.com/GenieClient/Genie5/issues/134)); `||` with an unset variable ([#133](https://github.com/GenieClient/Genie5/issues/133)); unbalanced-quote hint ([#135](https://github.com/GenieClient/Genie5/issues/135)); bad conditions warn instead of silently failing; PageUp/PageDown window scrolling ([#136](https://github.com/GenieClient/Genie5/issues/136)); Open Scripts Folder on locked-down Windows setups.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.8)

## v5.0.0-alpha.7.11 — Named Windows & Panel Filters

The Genie 4 named-window command family (`#log`, `#link`, `#clear`, `#window`) so classic menu scripts run as-is, directed-echo routing fixes from a community report, MonsterBold in the Room panel, and type-to-filter boxes on the Configuration panels.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.7.11** as a delta.

- **Named-window commands** — `#window add|open|close|remove "Name"`, clickable `#link` menu lines, `#clear >window`, and `#log` file logging: the Genie 4 menu-script toolkit (mm_train-style) now works.
- **`#echo >Main` fixed** — directed echoes reach Main/Game and every built-in stream window instead of being silently dropped; only `>Log`/`>ItemLog` worked before. Stray chevrons in a target variable no longer manufacture a junk `>Log` window.
- **MonsterBold in the Room panel** — the room objects line golds creatures like the game window does.
- **Configuration panel filters** — type-to-filter boxes on Aliases, Triggers, Highlight Strings, Substitutes and Gags.
- **Per-stream "Also show in Main"** — a Layout-tab toggle echoes a stream's lines into the main window too.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.7.11)

## v5.0.0-alpha.7.10 — Experience Density & Active Spells

An Experience-window **Density** slider, Active Spells promoted to a proper window, and a `#config list` grouped by category.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.7.10** as a delta.

- **Experience density slider** — condense each skill line from **Full** down to **Brief** (Full / No count / Numbers only / Short names / Brief); the slider, `#config experiencedensity`, and `settings.cfg` all drive one setting ([#125](https://github.com/GenieClient/Genie5/issues/125)).
- **Active Spells window** — now a first-class dock tool: it stays closed when you close it and carries the standard window decorations in windowed mode ([#112](https://github.com/GenieClient/Genie5/issues/112)).
- **`#config list` grouped by category** — the settings dump is organised into labelled sections instead of one flat list.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.7.10)

## v5.0.0-alpha.7.9 — Scripting Parity & MonsterBold

Three Genie 4 script-language fixes from community reports, a `#goto` combat-retreat fix, and **MonsterBold** — DR's creature and NPC names now stand out in colour.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.7.9** as a delta.

- **MonsterBold** — creature and NPC names DR marks as monster-bold now render in a distinct colour (default gold) in the main window and every stream window; on by default, toggle it live under **Config → Highlights → Presets** or with `#config monsterbold on|off` ([#131](https://github.com/GenieClient/Genie5/issues/131)).
- **`#goto` retreats when engaged** — travel/auto-walk no longer stalls when a creature has you engaged; it retreats and retries, like Genie 3/4 ([#130](https://github.com/GenieClient/Genie5/issues/130)).
- **Nested variables** — stacked references like `$%output` and `%harness%counter` now resolve inside-out, matching Genie 4 ([#128](https://github.com/GenieClient/Genie5/issues/128)).
- **`def()` sees `#var` variables** — `def(name)` now checks the `#var` store and reports existence, Genie 4-style ([#129](https://github.com/GenieClient/Genie5/issues/129)).
- **`\;` escape in the separator** — an escaped semicolon (or one inside quotes/braces) no longer splits a command mid-value ([#132](https://github.com/GenieClient/Genie5/issues/132)).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.7.9)

## v5.0.0-alpha.7.8 — Travel & Mapper Polish

Smarter auto-walk routing that factors your Athletics skill, a movement pacing fix, and two Mapper window fixes — a single right-click menu and no more duplicate Mapper window on layout changes.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.7.8** as a delta.

- **Skill-aware travel routing** — auto-walk weighs swim/climb exits against your Athletics rank, so a strong swimmer takes the water instead of waiting on a ferry ([#122](https://github.com/GenieClient/Genie5/issues/122)).
- **Travel pacing fix** — map movement no longer sends `slow`/`rt` pacing prefixes to the game verbatim ([#123](https://github.com/GenieClient/Genie5/issues/123)).
- **One Mapper right-click menu** — right-clicking a room now opens a single menu (Float / Close folded in, room actions greyed when you click empty space) instead of two overlapping ones.
- **No duplicate Mapper window** — floating the Mapper then resetting the layout or toggling windowed mode no longer leaves an orphaned second window.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.7.8)

## v5.0.0-alpha.7.7 — Community Fixes & Polish

A bug-fix and polish release built mostly from issue reports — clickable news listings, clearer disconnect feedback, an accurate mob count, and a Room window that wraps again in windowed mode.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.7.7** as a delta.

- **Clickable news listings** — the numbered items in DR's plain-text `news` listing are now click-to-open ([#30](https://github.com/GenieClient/Genie5/issues/30)).
- **Disconnect feedback** — a timestamped `disconnected` line plus an optional "Disconnected" popup when you leave the game; toggle the popup under **Window → Disconnect Popup** ([#114](https://github.com/GenieClient/Genie5/issues/114)).
- **Accurate mob count** — same-type creatures joined by "and" ("a giant viper and a giant viper") are split and counted individually ([#118](https://github.com/GenieClient/Genie5/issues/118)).
- **Room window wraps in MDI** — fixed text running off the edge of the Room window in windowed mode ([#124](https://github.com/GenieClient/Genie5/issues/124)).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.7.7)

## v5.0.0-alpha.7.6 — Genie 4 Script-Language Parity

A faithful-port pass over the scripting language so it behaves like Genie 4 — verified against ~130 community scripts.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.7.6** as a delta.

- **Genie 4 parity behaviour changes** — `match(a, b)` is now exact equality (was substring); `contains` / `startswith` / `endswith` are case-sensitive; `indexof` / `lastindexof` are 1-based; `if_N` means "at least N arguments were passed".
- **New operators & functions** — `eq` (≡ `=`), `<>` (≡ `!=`), and the `instr` / `substring` / `defined` aliases; `%argcount` / `$argcount` plus a faithful `shift`.
- **Heads-up** — scripts written against the older Genie 5 behaviour may need a tweak; see the full notes.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.7.6)

## v5.0.0-alpha.7.5 — Text-to-Speech

Genie can now **read the game aloud** with natural neural voices that run entirely on your machine — offline, free, and private (no game text leaves your computer). A first step toward making DragonRealms playable for blind and low-vision players.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.7.5** as a delta.

- **`#speak <text>`** (alias `#say`) reads a line aloud — typed, from scripts, or as a trigger action.
- **Voices on demand** — `#tts install` grabs a natural neural voice (one-time ~60 MB); `#tts voices` / `#tts use <name>` to browse and switch. Identical on Windows, macOS, and Linux.
- **Read-aloud by stream** — `#tts read on` auto-reads whispers, talk, thoughts, and deaths; `#tts read <stream>` / `#tts mute <stream>` tune the list. Urgent lines jump the queue; `#tts stop` silences everything.
- Everything is **opt-in** — nothing speaks until you turn it on. See [Text-to-Speech](Text-to-Speech).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.7.5)

## v5.0.0-alpha.7.4 — Circle Calculator & Raw XML

A built-in guild **Circle Calculator**, a live **Raw XML** stream inspector, more right-click window actions, and Genie 4 `#parse` parity.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.7.4** as a delta.

- **Circle Calculator** — `/calc [guild] [circle]` shows how many ranks each skill still needs for your next circle (auto-detecting your guild via `info`); `/sort [skillset|group] [rank]` lists your skills highest-rank first. Requirement tables ship built-in ([#117](https://github.com/GenieClient/Genie5/issues/117)).
- **Raw XML window** — a dockable, read-only live view of the raw server XML stream, before any tag stripping; capped buffer, auto-scroll, default hidden, reopen via **Window → Raw XML** ([#14](https://github.com/GenieClient/Genie5/issues/14)).
- **More window right-click actions** — the per-window menu gains **Copy All**, **Float / Re-dock**, and **Pause / Resume scrolling** ([#13](https://github.com/GenieClient/Genie5/issues/13)).
- **`#parse` parity** — `#parse` feeds your triggers and plugins and works typed from the command bar ([#113](https://github.com/GenieClient/Genie5/issues/113)).
- **Fixes** — map labels stay put instead of snapping onto the nearest room; `exp all` now populates your skill ranks, so the pathfinder and the mapper's "fetch your skills" banner work.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.7.4)

## v5.0.0-alpha.7.3 — Windows & Maps

Genie 4-style per-window controls (a right-click menu with timestamps and a Name List Only filter), the window-chrome settings reorganised under the Layout menu, map landmark labels, and a skill/class/circle-gated routing fix ([#90](https://github.com/GenieClient/Genie5/issues/90), [#95](https://github.com/GenieClient/Genie5/issues/95)).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.7.3)

## v5.0.0-alpha.7.2 — JavaScript libraries

Call JavaScript functions from your `.cmd` scripts — the Genie 4 "array script" pattern. Keep a library of functions in a `.js`, `include` it, and call it.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.7.2** as a delta.

- **Call JS functions from a `.cmd`** — `include foo.js` loads a function library for the running script; **`js <expr>`** runs a function and **`jscall <var> <expr>`** stores its result in `%var`. Functions read/write your script's variables via bare `getVar`/`setVar` (→ `%vars`) and `getGlobal`/`setGlobal` (→ `$globals`) — great for list/array work ([#104](https://github.com/GenieClient/Genie5/issues/104)).
- **Genie 4 libraries port cleanly** — `include` auto-converts the old `array.length()` idiom to `array.length`, so existing Genie 4 `.js` array libraries run unchanged.
- **New [JavaScript Scripting](JavaScript-Scripting) page** — covers standalone `.js` scripts and the new function-library interop, with a sample for every call.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.7.2)

## v5.0.0-alpha.7.1 — Maps & polish

A maps-and-polish point release on top of the Persistent Core.

**The big one:** **Update Maps now pulls every map.** The updater was silently dropping **13 of the 90 official maps** — Riverhaven (`Map30`), Crossing West Gate, Shard West Gate, the Southern Trade Routes, M'Riss, Hibarnhvidar, Fang Cove and more — because they're saved with a UTF-8 BOM the XML importer rejected. Every Update Maps run looked successful but left them missing, which is why the mapper showed **"No zone loaded"** in those areas. The BOM is now stripped on import. **If the mapper couldn't place you somewhere, re-run File → Update Maps** and the missing zones fill in.

**New & quality-of-life**

- **Zone / Room ID on the status bar** — an optional bottom line showing your current zone and `$roomid`; a View-menu toggle switches the zone field between the **name** and the numeric `$zoneid` ([#66](https://github.com/GenieClient/Genie5/issues/66)).
- **Per-script pause/resume + debug level** — each running-script chip now has a **⏸ / ▶** pause button and a **dbg:N** button that cycles the script's trace level 0 → 1 → 5 → 10 ([#94](https://github.com/GenieClient/Genie5/issues/94)).
- **Atmospherics window** — a dockable Atmo stream tab (Window → Atmospherics) ([#85](https://github.com/GenieClient/Genie5/issues/85)).
- **`#echo` colour + mono** — `#echo Yellow …` renders coloured and `#echo mono …` monospaced, from the command bar and scripts ([#84](https://github.com/GenieClient/Genie5/issues/84)).
- **`#var` / `#class` `list` & `set` subcommands** — `#var list` lists instead of filtering by "list", `#var set x 1` sets `x` instead of creating a variable named "set"; plus full multi-row copy in the Variables grid ([#97](https://github.com/GenieClient/Genie5/issues/97)).

**Security**

- **SGE game-entry key no longer logged** — the one-time `KEY=` token is masked in connection logs ([#45](https://github.com/GenieClient/Genie5/issues/45)).

## v5.0.0-alpha.7 — Persistent Core

The session core now persists for the whole time Genie is open, instead of being rebuilt on every connect. That one change unlocks a lot: you can **run scripts while disconnected**, write a **logon script that connects and keeps running after login**, and **switch characters without restarting** — all without losing your engines, mapper, or trackers. The auto-walker also got smarter about pacing itself to the game.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.7** as a delta.

> ⚠️ **Big release — please regression-test.** This rebuilds the session core and changes auto-walk significantly. Run your normal workflows — connect, scripts, triggers, mapper/travel, multi-character — and report anything that regressed in the [regression tracker (#98)](https://github.com/GenieClient/Genie5/issues/98).

**Persistent core & scripting**

- **Run scripts offline** — set `#var` / `#class` / aliases / triggers, run `.cmd` / `.js`, `#edit`, and save your config while disconnected — handy for setting up before login or testing a script offline ([#88](https://github.com/GenieClient/Genie5/issues/88)).
- **Logon scripts survive connecting** — a `.cmd` that sets things up, then `put #connect <profile>`, then does more after login runs straight through; the same script keeps running across the connect. (In a `.cmd`, a bare `#` line is a comment — run client commands with `put #…`, as in Genie 4.)
- **Switch characters without restarting** — `#connect <other-profile>` clears the previous character's rules / variables / classes / skills and loads the new one's, while your scripts, mapper, and panels stay alive.

**Connection & travel**

- **Bounded auto-reconnect** — an unexpected drop retries on a short ladder and **stops after ~1.5–2 minutes** with a clear *Disconnected*, instead of retrying forever. A deliberate `quit` / `exit` never auto-reconnects.
- **Smarter auto-walk** — holds each step until the game is ready: it waits out **roundtime** and movement blocks (stunned / webbed), and **stands you up automatically** when you're sitting, kneeling, or prone. It also no longer reports a false **"No path"** before your skills are read.

**Trackers & windows**

- **Built-in Spell Timer, Experience, and Time Tracker** — no external plugin DLLs needed — plus new **Mobs** and **Players** panels listing what's in the room ([#86](https://github.com/GenieClient/Genie5/issues/86)).
- **Dock fixes** — a floated panel (e.g. the Mapper) reopens **fully on-screen** instead of off a monitor edge, and its title bar **double-click maximizes / restores**.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.7)

## v5.0.0-alpha.6.2 — type-ahead & script editing

Genie now shows a live **type-ahead counter** in the command bar, and that limit finally matches your **account tier** (free 1 / premium 2 / +LTB 3) and self-corrects from the server. Script editing also gets friendlier: `#edit` opens your chosen editor — including the Genie 4 `#config editor` setting that used to be ignored — and **creates a new script** when one doesn't exist yet.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.6.2** as a delta.

**Command bar**

- **Type-ahead pip counter** — a counter between the roundtime badge and the input box shows the per-account type-ahead cap as pips (filled = queued ahead of the game, hollow = free slots). Dim when idle, **amber** at the cap, so you can see when the game is lagging your typing ([#67](https://github.com/GenieClient/Genie5/issues/67)).
- **Tier-accurate type-ahead** — the limit is seeded from your account tier (free = 1 line, premium = 2, premium + LTB = 3) and self-calibrates if the server reports a different cap, so the auto-walker stops overrunning the buffer on free/premium accounts ([#66](https://github.com/GenieClient/Genie5/issues/66)).

**Scripting**

- **Editor selection that works** — `#edit` and the ✏ Script Bar icon open your editor in a clear order: Display Settings → Editor Path, then `#config editor`, then your OS default. The Genie 4 `#config editor` setting is now honoured instead of silently ignored. See [Scripting](Scripting#using-an-external-editor-instead).
- **Create-on-edit** — `#edit <name>` on a script that doesn't exist creates it (Genie 4 parity). An explicit extension (`#edit foo.js`) is used directly; otherwise a small dialog asks which supported type to create (`.cmd` / `.inc` / `.js`). See [Scripting](Scripting#creating-a-new-script).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.6.2)

## v5.0.0-alpha.6.1 — secure login & fixes

Genie now signs in over an **encrypted TLS connection** — the same secure path Lich 5 uses — falling back to the legacy plaintext login only if the secure port is blocked. A **padlock** in the title bar (🔒 encrypted / 🔓 obfuscated fallback) tells you which you got. Riding along: a quieter `#var`, human-readable config files, and an updater that no longer freezes at 70%.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.6.1** as a delta.

**Connecting**

- **Secure (TLS) login** — authentication runs over `eaccess.play.net:7910` with certificate pinning, so your password travels inside an encrypted tunnel instead of the old lightly-obfuscated plaintext scheme ([#61](https://github.com/GenieClient/Genie5/issues/61)). If the secure port is blocked, Genie **falls back automatically** to plaintext rather than failing — and shows a 🔓 so you know.
- **Padlock indicator** — 🔒 *"Connected over TLS (encrypted)"* or 🔓 *"login was obfuscated, not encrypted"* in the title bar and game window. See [Connecting](Connecting#secure-tls-login--the-padlock).
- **Clearer connection failures** — a refused or failed login surfaces the actual reason (bad password, already-logged-in, billing, timeout…) in the game window instead of a generic error.
- **`#config conndebug`** — opt-in connect trace: the next login prints each protocol step with timings into the game window, ideal for diagnosing a stalled login. Off by default. See [Troubleshooting](Troubleshooting#connecting).

**Fixes**

- **Updater no longer freezes at 70%** — the Core updater reports real phase-based progress and has a stall watchdog ([#60](https://github.com/GenieClient/Genie5/issues/60)).
- **Quieter `#var` / `#tvar`** — echoes *"Variable set:"* only when you type it, not every time a script, trigger, or alias sets a variable.
- **Readable config files** ([#78](https://github.com/GenieClient/Genie5/issues/78)) — settings write with a relaxed JSON encoder, so regex patterns and UTF-8 text stay legible instead of escaped into `\u00NN` soup. Thanks to VTCifer for the report.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.6.1)

## v5.0.0-alpha.6 — Weighted Travel

The auto-walker now routes by **effort**, not raw hop count — it avoids brutal open-water swims and cliff climbs when a bridge or gate exists, paces reliably through identical-looking rooms, and recovers from a stuck move instead of hanging.

- **Weighted pathfinding** — routes score high-roundtime terrain (swims, climbs) against drier alternatives, so a one-hop flounder-swim no longer beats a slightly longer bridge route.
- **Server-uid pacing** — in stretches of identical rooms (lava fields, marshes) the walker tracks the live server room id and keeps moving instead of stalling.
- **Stuck-move recovery** — a per-step watchdog fails a stuck auto-walk cleanly (and signals `#goto`-driven scripts) instead of hanging.
- **Cross-zone transitions** follow boundary-room map notes, so a route can walk from one zone into the next.
- **`#goto` script compatibility** — the engine emits the Genie 4 automapper signals (`YOU HAVE ARRIVED!` / `MOVEMENT FAILED` / `DESTINATION NOT FOUND`) so power-travel scripts like `travel.cmd` drive the mapper correctly.
- **Edit Exit — Skill / Environment / Guild** — right-click an exit → **Edit Exit** is reorganised into three carded sections with dropdowns (all 53 DR skills, traversal environments, guild routes), so the community can fill in the **Exit Details** the pathfinder routes on.
- **Live Audit** (`#audit on`) and **Ctrl+Click a room to walk there**.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.6)

## v5.0.0-alpha.5 — prompts, scene art, preset colours & scripting parity

A hearty feast of a release: the game **prompt** now shows in the window, notable rooms bloom with **scene artwork**, descriptions and whispers wear their **preset colours**, and the scripting larder is fully stocked with reserved `$variables` — plus a round of Genie 4 parity across the mapper and `#config`.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.5** as a delta.

**Display**

- **Game prompt in the window** — the `>` / `R>` / `H>` prompt renders in the game window using your `prompt` string; `promptbreak` keeps it on its own line and `promptforce` reconstructs the status letters (kneeling, hidden, roundtime, …) from live indicators.
- **Scene panel** — DR room/scene artwork for notable locations, fetched from the play.net art CDN and shown in a dockable panel (Window → Scene; toggle with `#config showimages`).
- **Preset colouring** — room descriptions, whispers, speech and the rest of the preset palette render in their configured colours, with a Configuration → Presets editor.
- **Condensed mode** — collapse blank lines for a tighter scroll.

**Scripting & mapper**

- **Full reserved-variable vocabulary** — `$health`, `$roomid`, `$zoneid`, the status flags, hands, and the clock family are all readable, and **`#var` now lists** the reserved/live-state set beside your own variables ([#45](https://github.com/GenieClient/Genie5/issues/45), [#72](https://github.com/GenieClient/Genie5/issues/72)).
- **`#mapper reset`** — re-resolve a lost location without moving, for the same-description rooms that trip the mapper up ([#75](https://github.com/GenieClient/Genie5/issues/75)).
- **`#config` settings system** — `#config <key> <value>` / `list` backed by `settings.cfg`, with ~20 Genie 4 settings wired and a Configuration → Scripts tab.

**Sound & quality of life**

- **Sound** — optional SFX on triggers/highlights and a `#play` command (cross-platform).
- AutoLog (automatic session log), spell timer (`$spelltime`), monster count (`$monstercount` / `$monsterlist`), preset-coloured presets, and a Help → About dialog.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.5)

## v5.0.0-alpha.4.2 — portable mode for the downloadable builds

The alpha.4.1 fix was only half the story: it got portable-first discovery right, but the **downloadable** Windows/macOS builds are packaged so the app runs from an internal `current/` subfolder (the one with `Update.exe` beside it). Genie looked for your data *inside* that subfolder, found none, and fell back to the per-user OS folder (`%APPDATA%` on Windows) — so a portable unzip with your `Config` / `Scripts` / `Maps` beside `Genie.exe` still leaked into the user profile.

Now Genie resolves its data to the **program folder** — the one holding `Genie.exe` and your data folders — which is both where you put your files and where they survive an update (the `current/` subfolder is replaced wholesale each update).

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.4.2** as a delta.

**Fixes**

- **Portable mode now works on the packaged downloads** — discovery resolves the data root to the program folder (beside `Genie.exe` / `Update.exe`), not the internal `current/` folder the app launches from, so a portable copy is truly self-contained and survives updates. A freshly-extracted portable build is recognized even before its first `Config` folder exists ([#38](https://github.com/GenieClient/Genie5/issues/38)).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.4.2)

## v5.0.0-alpha.4.1 — portable-first storage

A focused point release that fixes where Genie keeps its data. Previously a portable copy could still read and write the per-user OS folder (`%APPDATA%` on Windows) instead of its own; now **data beside the executable always wins**, so a portable unzip is truly self-contained.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.4.1** as a delta.

**Fixes**

- **Portable-first data discovery** — a copy of Genie with its data folder beside the `.exe` now runs fully local; nothing is read from or written to the per-user OS folder. The old build only did this when a `genie5.portable` marker file was present, which the release zip wasn't reliably shipping — so portable installs leaked into `%APPDATA%` ([#38](https://github.com/GenieClient/Genie5/issues/38), [#74](https://github.com/GenieClient/Genie5/issues/74)).
- **First-run location prompt** — a fresh install with no data in either place now asks where to keep it (portable, beside the exe — the default; or your user folder). The choice persists and is never asked again. See [Application Folders](Application-Folders).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.4.1)

## v5.0.0-alpha.4 — JavaScript scripting, typed login & dev tools

The biggest alpha to walk the lands of Elanthia yet: `.js` scripting, connect-by-typing, and two new tools for the tinkering adventurer — plus a satchel of scripting and mapper fixes to ease the road ahead.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **alpha.4** as a delta.

**Scripting**

- **JavaScript (`.js`) array scripts** — run `.js` scripts alongside `.cmd`, on a pure-C# [Jint](https://github.com/sebastienros/jint) engine (no native deps; identical on Windows/macOS/Linux). A `genie.*` API covers `put`/`send`, `waitFor`/`waitForRe`/`matchWait`, `pause`, timers, and session/script vars — straight-line procedural code with real blocking calls. Memory + runaway-loop guards included ([#21](https://github.com/GenieClient/Genie5/issues/21)).
- **`#connect` / `#reconnect` / `#lichconnect`** — log in by typing or from a script (Genie 4 parity): saved-profile, explicit, and reconnect-last forms, plus the Lich variant; passwords masked in history ([#46](https://github.com/GenieClient/Genie5/issues/46)).
- **New reserved variables** — `$gamehost` / `$gameport` (resolved game endpoint), `$roomnote`; `$zoneid` now reads `0` off-map ([#45](https://github.com/GenieClient/Genie5/issues/45)).

**Tools**

- **Analyst Capture** — a redacted, recipe-driven session capture (raw XML + parsed streams + a meta sidecar) for parser/analysis work; other players' speech is stripped by default.
- **Performance overlay** — live per-stage pipeline timing (Parse / Scripts / JavaScript / Triggers / Highlights / …) plus a running-`.js` list, behind the Performance menu.

**Fixes**

- **`#goto` no longer floods the game** — it waits for a confirmed room change between moves instead of overrunning the typeahead buffer ([#69](https://github.com/GenieClient/Genie5/issues/69)).
- **Mapper** — auto-hiding Details flyout; the Mapper floats by default; a new top-level **Maps** menu.
- **Docking** — blank tool panels after a close/reopen are fixed.
- **Connect errors** are now immediate and specific (bad password, character already in game) instead of a ~50-second retry loop.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.4)

## v5.0.0-alpha.3.6 — scripting, docking & UI polish

A quality-of-life batch that closes a run of community-reported issues, plus mapper-aware scripting.

> **📡 Still on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so the Core updater defaults to **beta**; that's what lets **Help → Check for Updates** see new alpha builds. Already on an earlier alpha? Open the Updates dialog and you'll be offered **3.6** as a small delta. See [Keeping Up to Date](Updates).

**Scripting**

- **Mapper variables for scripts** — `$roomid`, `$zoneid`, and `$zonename` now track the mapper's current location (Genie 4 parity), so scripts can branch on where you are. Thanks to **@dylb0t** ([#67](https://github.com/GenieClient/Genie5/pull/67), [#45](https://github.com/GenieClient/Genie5/issues/45)).
- **Room/zone tags + `#goto @tag`** — tag rooms or zones from the mapper, then route to the nearest room carrying a tag.
- **Paused/delayed scripts resume reliably** — fixed a stall where `pause` / `delay` could hang a script ([#61](https://github.com/GenieClient/Genie5/issues/61)).
- **`#edit <script>`** opens the script in your editor instead of running it ([#63](https://github.com/GenieClient/Genie5/issues/63)).

**Interface**

- **Character-Account identity** in the title bar and profile picker, e.g. `Mychar-MYACCOUNT` ([#4](https://github.com/GenieClient/Genie5/issues/4)).
- **Browser-style selection** — click-drag to select across multiple lines in the Game window and copy ([#34](https://github.com/GenieClient/Genie5/issues/34)).
- **Docking** — draggable centre splitters; a panel dragged to a new spot keeps that spot after floating or closing ([#35](https://github.com/GenieClient/Genie5/issues/35)).
- **Windowed (MDI) document mode** with Genie 4-style window decorations ([#52](https://github.com/GenieClient/Genie5/issues/52)).
- **Config** — per-profile settings with a global fallback ([#60](https://github.com/GenieClient/Genie5/issues/60)); Room-panel fields wrap; script output is classified as Script Lines.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.3.6)

## v5.0.0-alpha.3.4 — connection, mapper & update-cycle test

A connection/mapper/quality-of-life batch, and the build we're using to exercise the **in-app update cycle** end-to-end.

> **📡 You're on the beta channel — that's intentional.** Every alpha ships as a GitHub **pre-release**, so Genie now defaults its Core updater to the **beta** channel. That's what lets **Help → Check for Updates** see new alpha builds. On **alpha.3.2**? Open the Updates dialog and you should be offered **3.4** as a small delta — install it and the app restarts on the new version. (Switching to **stable** shows "up to date" until 5.0.0 ships — stay on **beta** to ride the test releases.) See [Keeping Up to Date](Updates).

**Connecting**

- **Connection-mode dropdown** in the Connect dialog — **Direct (SGE login)** or **Lich proxy (local)**; the dialog shows the right fields for each, and the choice saves with the profile.
- **Command-line startup** — launch pre-pointed at a connection, no dialog: `Genie.exe --profile=<name>`, or `Genie.exe --host=127.0.0.1 --port=8000` to attach to a local Lich proxy. Handy for headless-Lich setups and external launchers.
- **Per-profile data folder** — optionally keep a character's data (Config, Scripts, Maps, Plugins, Logs) in a folder you choose, e.g. a synced drive or USB stick. Blank = the default location.

**Mapper & quality of life**

- **`#goto` / `#go2`** — the typed/scripted equivalent of clicking a room: an attended, roundtime-gated walk by room id, note label, or title. Esc / any typed command / a disconnect interrupts it.
- **Numpad movement macros** seeded on a profile's first run (NumLock on): `8/2/4/6` = n/s/w/e, `7/9/1/3` = diagonals, `5` = out, `0` = down. Edit or remove any in the Macros panel.
- **Open Scripts Folder** now opens exactly the folder the script engine loads from.

**Policy posture (clarified)** — the policy docs now centre on DR's [Scripting Policy](https://elanthipedia.play.net/Policy:Scripting_policy): the line is being **responsive to the game**, not keeping the window focused, and it's the player's call. The auto-walk **idle pause** is now **optional and off by default**.

**Secure SGE auth (TLS)** — the Direct login handshake can now connect over TLS (port 7910) with a pinned server certificate, instead of the plaintext port. Plaintext remains available as a fallback.

**Fix** — recovered a class of silently-dropped game text when the server merges a response onto a held-item update.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.3.4)

## v5.0.0-alpha.3.2 — dock layout restore

- **Dock layout close→reopen restore** — closing and reopening a panel now restores it to its prior place in the docked tree instead of dropping it to a default spot.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.3.2)

## v5.0.0-alpha.3.1 — cross-platform companion (Linux + macOS)

The headline: **Genie 5 now has native downloads for all three platforms.** This is the cross-platform companion to alpha.3 — the **same codebase**, plus the Linux and macOS binaries that weren't ready when alpha.3 first shipped. It adds *platforms*, not features.

**First-ever native Genie client on Linux and macOS:**

- 🐧 **Linux x64** — `Genie5.AppImage`, a single-file executable for Ubuntu / Fedora / Debian / Arch / etc.
- 🍎 **macOS Apple Silicon (M1+)** — `Genie5-osx-Setup.pkg` installer, or `Genie5-osx-Portable.zip`.
- 🍎 **macOS Intel (pre-2020)** — `Genie5-osx-x64-Setup.pkg` / `Genie5-osx-x64-Portable.zip`.

On each of these platforms the **in-app updater** handles subsequent releases, just like Windows. Pick your download in the [Installation](Installation#download-a-pre-built-build-recommended) tables.

**Already on Windows alpha.3?** This is offered to you as a tiny delta through the in-app updater — nothing changes behaviourally.

**Read before you run:**

- **macOS** — unsigned, so Gatekeeper blocks the first launch. Right-click → **Open**, or `xattr -d com.apple.quarantine <path>`. ([details](Installation#macos--gatekeeper))
- **Linux** — `chmod +x Genie5.AppImage` first; install FUSE (`sudo apt install libfuse2`) if you see a FUSE error; minimal distros may need `fontconfig`. ([details](Installation#-linux))
- **Windows** — unchanged from alpha.3; SmartScreen still warns until builds are signed (code-signing is planned for an upcoming release).

> ⚠️ Linux and macOS are **brand-new, alpha-tier platforms** here. CI builds them cleanly, but no live-app smoke test has happened on either OS yet. First-tester reports — what works, what's broken, what renders with a weird font — are very welcome: [file an issue](https://github.com/GenieClient/Genie5/issues/new) or post in [Discord](https://discord.gg/MtmzE2w).

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.3.1)

## v5.0.0-alpha.3 — Integrated updater

The release that made Genie 5 **self-updating** — no more downloading a fresh zip every version.

- **Integrated updater** — one **Help → Check for Updates** dialog with three channels: **Core** (the app, via Velopack binary-diff updates that install and restart from inside the app), **Maps** (zone XML from the community repo), and **Plugins** (DLLs from configured feeds, with a new `#plugin` command to inspect / install / remove). The Help menu shows a badge when an update is available. It's an in-process system — distinct from Genie 4's separate `Lamp.exe`. See [Keeping Up to Date](Updates).
- **Windows installer** — `Genie5-win-Setup.exe` registers the app for auto-updates; from an alpha.3 install onward, new releases arrive in-app.
- **Code-signing pipeline (in progress)** — a tag-triggered workflow that submits the Windows build to the [SignPath Foundation](https://signpath.org/) for approval and signing. This build is still unsigned; code-signing is expected to land in an upcoming release.

[Full release notes →](https://github.com/GenieClient/Genie5/releases/tag/v5.0.0-alpha.3)

## Earlier milestones

These predate the current download/updater setup but mark where major subsystems landed:

- **alpha.2** — **Plugin system** shipped: load plugins from `Plugins/` with no rebuild, per-plugin isolation, the `#plugin` command, and the Experience-tracker example. See [Plugins](Plugins).
- **alpha.1** — first public alpha: SGE + Lich + replay connections, the StormFront XML parser, the GameState engine, the full Genie 4 `.cmd` [script engine](Scripting) and all the [rule engines](Configuration), the [mapper](Mapper) with click-to-walk, per-character encrypted [profiles](Connecting), and dockable [panels](The-Interface).

## Roadmap

For what's planned versus shipped, see the [project roadmap](https://github.com/GenieClient/Genie5/blob/main/docs/ROADMAP.md). Wiki pages flag still-unshipped features with 🚧.

## Related

- [Installation](Installation) — pick and install the right download.
- [Keeping Up to Date](Updates) — the in-app updater.
- [Troubleshooting & FAQ](Troubleshooting) — first-launch and platform gotchas.
