# The Interface

Genie 5's window is a set of **dockable panels** around a central game-text view. You can show, hide, drag, float, and re-dock any panel, then save the arrangement as a layout. This page is a tour of what's on screen and how to rearrange it.

![Genie 5 with the default layout — Room and stream tabs on the left, Game text in the center, Inventory on the right, the Mapper floating, and the vitals / hands / command strips along the bottom](images/interface-default-layout.png)

## The default layout

Out of the box you get a three-column arrangement:

- **Left column** — the **Room** panel (title, description, obvious paths) and a cluster of **stream tabs** (Talk, Whispers, Thoughts, Combat, Logons).
- **Center column** — the main **Game** text window.
- **Right column** — your **Inventory / Backpack**.
- **Bottom strips** — **vitals**, the **hands** strip, and the **command bar**.
- The **Mapper** starts **floating** in its own window; drag it onto the dock if you'd rather embed it (below the Game window is the classic Genie 4 spot).

![The default layout with each region numbered ① through ⑦](images/interface-default-layout-annotated.png)

① **Room** panel &nbsp;·&nbsp; ② **stream tabs** &nbsp;·&nbsp; ③ **Game** window &nbsp;·&nbsp; ④ **Mapper** (floating by default) &nbsp;·&nbsp; ⑤ **Inventory** &nbsp;·&nbsp; ⑥ **hands strip & vitals** &nbsp;·&nbsp; ⑦ **command bar** with roundtime

## The panels

| Panel | Shows |
| --- | --- |
| **Game** | The main scrolling game text. Supports clickable links and per-tag visibility (below). |
| **Room** | Current room title, description, and obvious paths — split out from the game text so it's always glanceable. Creature names honor MonsterBold coloring. |
| **Mobs**, **Players** | The creatures and the other players in the room, as two separate glanceable lists. After you run `assess`, the Mobs list switches to the game's own assess view: the creatures in assess order with their numbers, each one's balance, where it is relative to you, and the range — plus whether it's hostile, engaged, or flying as that keeps changing. Click a creature to face it, or right-click for face / look. It returns to the plain list when you leave the room. |
| **Objects** | What's on the ground in the room, one item per line, the way Genie 3/4 had it (**Window → Objects**; it docks beside Room with Mobs and Players). Creatures are left out by default since Mobs already lists them — tick **Creatures** in the panel header, or `#config objectscreatures on`, for the Genie 4 behaviour. Right-click → **Show Config Bar** hides or shows that header strip (`#config objectsconfigbar`, default on). |
| **Inventory** | What you're carrying. |
| **Vitals** | Health / mana / spirit / fatigue / concentration bars as a dockable panel (the same numbers as the bottom vitals strip). The bars are coloured by the `health`, `mana`, `spirit`, `stamina` and `concentration` presets, as in Genie 4; see [Themes](Configuration#the-vitals-bars). |
| **Inventory View** | A searchable catalog of everything your characters own — person, vault, deed register, home, and Trader storage — with item weight/size columns and a player-shop price search. See [the Inventory View window](#the-inventory-view-window) below. |
| **Mapper** | The zone map with your current room highlighted; right-click a room ▸ **Go Here** (or Ctrl+click it) to walk there. Starts **floating** in its own window; dock it by dragging. A top-level **Maps** menu collects the mapper actions — show/float the Mapper, AutoMapper settings, map updates, and the cross-zone connection editor. See [The Mapper](Mapper). |
| **Experience** | Live skill learning states. A **Density** slider on the panel condenses each skill line to taste (**Full → No count → Numbers only → Short names → Brief**); the same setting is scriptable as `#config experiencedensity`. A **Sort** dropdown picks the classic EXPTracker orders — A to Z, Left to Right (Armor / Weapons / Magic / Survival / Lore, reorderable via `#config experiencesortorder`), or by learning rate in either direction (`#config experiencesort`). **Echo** flushes each pulse to the game window as `Learned: Skill(+2)` / `Pulsed: Skill(-1)` lines (`#config experienceecho` — display-only; to also feed those lines to your triggers/actions, opt in with `#config experienceechoparse`), and **Rested** shows stored / usable / cycle-refresh rested EXP under the summary (`#config experiencerested` — the `$RestedEXP.*` globals populate either way). Right-click the panel for **Word Wrap** (on by default) and **Show Config Bar**, which hides the control strip across the top of the panel to give its row back to the skills (`#config experienceconfigbar`, default on — the settings behind it still apply). |
| **Active Spells** | Your running spell effects with time remaining. |
| **Time Tracker** | Elanthian date, moon/sun rise-set countdowns, and the observed sky, tracked by the built-in Time Tracker (`/tt help`). |
| **Analytics** | Charts over your experience history — session gain bars, a long-horizon rank curve per skill, and session-vs-session comparison. See [the Analytics panel](#the-analytics-panel) below. |
| **Insights** | Session Insights: built-in checks that watch your session for things worth knowing — a command that keeps failing, a skill that stopped learning while its siblings still learn, mind lock, a script stuck looping on one label, heavy burden, a script reloaded mid-run. Hidden by default (**Window → Insights**); each finding lists its evidence and suggested actions you can take yourself. New findings also show in the main window as `[advisor]` lines (silence them with `#class advisor off`). It never sends a command, and everything stays on your computer. It is off until you turn it on: tick **Enabled** in the window, or type `#config insights on`. |
| **Script Manager** | Your script library, the running-script list with pause/abort controls, and a separate scrollback for script output (`[script]` lines, `#echo`, debug traces) — so a busy hunt script doesn't clutter the main window. Toggled from the top-level **Scripts** menu (not Window), which also has List / Pause All / Resume All / Abort All and external-editor entries. **Edit** opens the selected script in the built-in [script editor](Scripting#the-script-editor). |
| **Injuries** | A body silhouette showing per-region wounds and scars from the game's injury data, colour-coded by severity, with a text list alongside. Typing `health` refines the nervous-system reading (wound vs scar) and clears any region the report no longer names. |
| **Healing** | An Empath healing console: each patient's `perceive health` or `touch` reading drawn on the Injuries window's body (four figures, or one figure with every wound overlaid) coloured on DragonRealms' full 13-step wound scale, with click-to-heal, right-click to transfer, **Take All** and **Take Minor**, spell buttons, and the game's own injuries-window bar and buttons for the patient. See [the Healing window](#the-healing-window) below. |
| **Portrait** | DragonRealms room/scene artwork for the current area (`#config showimages`) — the panel Genie 4 called Portrait. |
| **Raw XML** | The unparsed server stream, for debugging and parser spelunking. |
| **Server dialogs** | Windows DragonRealms describes itself — bank, store, spell choice, feats, profile, TDP and the like — built from the controls the server sends. The first time one appears Genie asks where it should go; change that later under **Configuration → Layout → Server Dialogs** (see [Server dialogs](Configuration#server-dialogs--windows-the-game-sends)). **Window → Server Dialogs** reopens any dialog seen this session. `#config serverdialogs off` is the master switch. |
| **Container windows** | A container DragonRealms describes as its own window (your backpack, a quiver) gets a window of its own, titled with the game's name for it, instead of running into My Inventory. They fill in the background and start closed; open one from **Window → Server Dialogs**. |
| **Stream tabs** | DragonRealms routes certain text to named streams. Genie surfaces **Talk**, **Whispers**, **Thoughts**, **OOC**, **Conversation**, **Group**, **Combat**, **Logons**, **Familiar**, **Deaths**, **Assess**, **Atmospherics**, **Log**, and **Item Log** as their own windows so they each keep a clean scrollback. (Speech and whispers also appear in the main window — DragonRealms sends them to both by design.) OOC, Conversation, Group and Atmospherics start hidden; turn them on from the Window menu. A stream Genie has no window for yet still shows in the main window, marked with its name in brackets (for example `[newstream] …`), rather than disappearing. |

Toggle panels from the **Window** menu (two exceptions: the Mapper toggle lives on the **Maps** menu, the Script Manager on the **Scripts** menu). Drag a panel's tab to re-dock it; drag it out to **float** it in its own window, and drag it back to re-dock. A floated window's title-bar menu has a **Hide Title Bar** option for a leaner look. When a section holds more tabs than fit, **◀ ▶ overflow arrows** appear on the tab strip, and activating an off-screen tab scrolls it into view. For a picture-by-picture guide to the dock targets — docking **as a tab** vs. splitting off a **new section** — see [Docking Windows](Docking-Windows).

![The Window menu open at full length, with a tick beside each panel and stream window that is showing](images/interface-window-menu.png)

*The **Window** menu — every panel and stream window, ticked when showing.*

![The Experience panel shown five times, once per Density stop from Brief at the top to Full at the bottom](images/interface-experience-density.png)

*The same Experience panel at each of the five **Density** stops — Brief (top) through Full (bottom).*

![The Experience panel at the Short names density with its config bar showing — Density slider, Track gain, G4 layout, Sort, Echo and Rested](images/interface-experience.png)

*The Experience panel with its config bar: **Density**, **Track gain**, **Sort**, **Echo** and **Rested**.*

![The Experience panel's right-click menu — Copy, Copy All, Save As, Word Wrap, Flash on Activity, Show Config Bar, Float, Close Window](images/interface-experience-menu.png)

*Right-click the panel for **Word Wrap** and **Show Config Bar**.*

![The Active Spells panel listing running spells with their remaining durations](images/interface-active-spells.png)

*The Active Spells panel — each effect with its time remaining.*

![The Objects panel listing seven room items one per line, with the Creatures checkbox in its header strip](images/interface-objects.png)

*The Objects panel — one item per line, with the **Creatures** checkbox in the header strip.*

![The Players panel listing seven players, with placeholder names](images/interface-players.png)

*The Players panel (names replaced with placeholders).*

![The Inventory panel listing worn items, tabbed with Experience](images/interface-inventory.png)

*The Inventory panel.*

![The Injuries panel — a body figure with the wounded arm, chest, abdomen and leg coloured, the nerves figure lit, and the five injuries listed underneath](images/interface-injuries.png)

*The **Injuries** panel with the figure layout on.*

![The Log stream window with timestamped, colour-coded lines written by scripts](images/interface-log-window.png)

*The **Log** window — lines scripts and triggers write with `#echo >log`.*

Every stream window also has an **"Also show this stream in the Main window"** toggle (Configuration → **Layout** → **Windows**, per window — or right-click the window ▸ **Show in Main Window**) that additionally echoes its lines into the main game window, Genie 4-style. The Layout → Windows tab is also where each window's font and colours are set, the Room window's included (its title and description also take the `roomname` and `roomdesc` presets). Highlight rules can likewise be **scoped to specific windows** — see [Configuration & Rules](Configuration#highlights--coloring-text).

![Configuration → Layout → Windows — the window list with per-window title, font, colours, redirect-if-closed, timestamp and the "Also show this stream in the Main window" box](images/config-layout-windows.png)

***Configuration → Layout → Windows** — per-window font, colours and the **Also show this stream in the Main window** box.*

**Your own windows.** The **Add** button under the window list makes a window of your own, as Genie 4's did: type its name (for example `ExpMods`), set it up, and press **Apply**. It opens at once, and it is the window a script's `#echo >ExpMods` writes to (the same as `#window add ExpMods`). **Remove** takes away the selected window if it is one of your own: one added here, with `#window add`, or made by a script. Genie's own windows and plugin windows can't be removed, only closed. Save the layout (**Layout ▸ Save Layout**) to keep an added window next time, or to keep a removed one gone. Both buttons appear only while you edit the profile you are connected as, since they act on the windows on screen.

Scripts can create their **own named windows** too — the Genie 4 menu-script commands (`#window`, `#link`, `#echo >window`) build clickable menu panels that dock like any other; **Window → Script Windows** lists them, and **Window → Plugin Windows** lists the ones plugins open. Both submenus stay empty until something opens a window. See the [Scripting Reference](Scripting-Reference#named-windows-links-and-logging).

![The Window menu with the Script Windows submenu open](images/menu-window-script-windows.png)

***Window → Script Windows** lists the windows scripts have opened.*

## The Analytics panel

![The Analytics panel's History tab — one skill's gain curve over 90 days, with the range picker and the character dropdown](images/interface-analytics.png)

*The **History** tab — one skill's gain over 90 days.*

The **Analytics** panel (toggle it from the **Window** menu) turns the experience data Genie sees into charts. It records skill ranks locally as you play — nothing is uploaded anywhere — and reads that history back across three tabs:

- **This Session** — per-skill gain bars for the current session, plus a rank-over-time line for any skill you select.
- **History** — a long-horizon gain curve per skill, with a **7 / 30 / 90 days / All** range picker.
- **Sessions** — one summary row per past session (duration, total gain, ranks/hour), with a checkbox compare that overlays the normalized gain curves of two or three sessions.

A character dropdown switches whose history you're looking at. The store lives in your data folder (see [Application Folders](Application-Folders)) and fills in as you play — a fresh install shows "no history yet" until your first session.

## The Inventory View window

**Inventory View** (toggle it from the **Window** menu, or type `/iv open`) catalogs everything your characters own. Run `/iv scan` while connected and it walks your possessions — items on your person, your **vault** (if you're holding a vault book), your **deed register**, your **home**, and **Trader storage** — into a per-character tree that persists between sessions and across characters, so you can finally answer "which character has the …?" without logging everyone in.

![The Inventory View window — a tree of two characters with nested containers, Wt and Size columns, and the search, scan and export toolbar](images/interface-inventory-view.png)

*Inventory View with two characters scanned (names replaced with placeholders).*

- **Search all characters** — type in the search box to filter the tree live; matching items highlight, their container chain stays visible, and the count shows how many matched.
- **This character only** — tick it to hide the other characters' catalogs and list just the connected character (off by default, so the cross-character view is what you see first). The status line says so if that character has no scan yet.
- **Wt / Size columns** — each item's weight (stones) and dimensions, filled in automatically from [Elanthipedia's](https://elanthipedia.play.net) item database the first time an item is seen, then cached locally. Items the wiki doesn't document stay blank.
- **Sortable columns** — click **Item**, **Wt**, or **Size** in the header to sort within each container (click again to flip). Handy for spotting what's weighing you down.
- **Wiki Lookup** — opens the selected item's Elanthipedia page in your browser (or the wiki's search when there's no exact page).
- **Find in Shops** — searches current player-shop listings (data from the community-run [DR Service Plaza](https://drservice.info/Plaza/)) for the selected item: price, shop, room, owner, and town. Also available as `/iv shops <text>`.
- **Export** — writes the whole catalog to a CSV file.
- **Remove** — drops the selected character's data from the catalog (two-step confirm).

The catalog is saved to `InventoryView.xml` in your data folder in the same format the Genie 4 InventoryView plugin used, so an existing file carries over as-is. Scans finish with a `InventoryView scan complete` line through the parse pipeline, so a login script can `waitforre` it. A scan that stalls can be stopped with `/iv cancel` (or `/iv stop`). Type `/iv help` for the full command list.

## The Healing window

**Healing** (toggle it from the **Window** menu; hidden until you open it) is an Empath's healing console, in the spirit of Genie 4's Crutch plugin. It is fed by the text DragonRealms prints for `perceive health` and for an empath's `touch` — nothing else — and it acts only when you click one of its buttons.

![The Healing window in the Four figures layout — the patient box with Perceive, Touch and Forget, one reading in the list, and four bodies with fresh wounds coloured on the Fresh External and Fresh Internal figures](images/interface-healing-figures.png)

*The **Healing** window in the **Four figures** layout (patient name replaced with a placeholder).*

![The Healing window in the Four figures layout after the fresh wounds are healed — the same parts now coloured steel blue on the Scar External and Scar Internal figures](images/interface-healing-figures-scars.png)

*The same patient once the fresh wounds are healed: the scars that remain show in steel blue on the two scar figures.*

- **Patient.** Type a name (leave it blank for yourself) and click **Touch** to diagnose a patient or **Perceive** to send `perceive health` (`perceive health <name>` for someone else). Every reading lands in the list underneath, one row per patient with its time, and stays there until a newer reading for that patient replaces it or you click **Forget**. Picking a row shows that patient and points the buttons at them.
- **Body figures.** The reading is drawn on the same body as the **Injuries** window. Pick a layout with the switch above it; your choice is saved per character.
  - **Four figures** — one body each for **Fresh External**, **Fresh Internal**, **Scar External** and **Scar Internal**. A wounded part is coloured yellow through orange to deep red for a fresh wound, or steel blue for a scar, deeper the worse it is on the 13-step scale.
  - **Overlay** — one body with every wound on it. Outside (external) wounds colour a part's **edge**, inside (internal) wounds its **centre**; fresh wounds are solid and scars are **striped**, so a part with several wounds shows each of them. The legend under the figure repeats this.

  Faded parts are healthy. The feet and nerves are fainter still, because `perceive health` never reports them; skin, which has no picture, is a small labelled tile in the corner. Hover a part for its wounds in words; the **Wounds** list under the panel spells out every wound. Vitality, **Poisoned** (with a count when more than one poison shows, such as **Poisoned ×2**) and **Diseased** show above the figures.
- **Click a wounded part to heal it.** On the four figures, a click heals that part on that figure's wound type. In the overlay, a click puts a ring on the part and opens a card listing each of its wounds with its own **Take** and **Transfer** buttons. For a patient, a take sends `take <patient> <part>` (with `internal` and/or `scar` as the wound needs). For yourself it prepares **Heal Wounds** (fresh) or **Heal Scars** (scar) and casts at that part.
- **How much to take.** The amount list above the figures sets how much of a wound a click takes from a patient: **all of it** (the default), **most**, **half**, or **some** (`part`). It is added to the take, as in `take <patient> left arm half`, and resets to all of it each session.
- **Right-click a part** to transfer it from a patient. Where DragonRealms itself marked the part transferable in its injuries window for that patient, right-click sends the game's own command (the part's tooltip shows it). Otherwise right-click sends the game's `transfer` for that figure's wound type: `transfer <patient> internal <part>` (plus `scar`) for an inside wound, `transfer <patient> <part>` for an outside wound, or `transfer <patient> <part> external scar` for an outside scar; in the overlay that is the part's worst wound. On yourself right-click does nothing; a left-click casts.
- **DragonRealms' injuries window, folded in.** When you touch a patient, DragonRealms also sends its own "*Name*'s Injuries" window. Genie now shows what that window holds right in the Healing header, for whoever the buttons act on: the game's **HEALTH** bar, and its **Transfer Vit** and **Re-Link** buttons, which send exactly what they send in the game's window. The separate window no longer pops up on its own; it still fills in, and you can open it from **Window → Server Dialogs**. If you'd rather it opened every time, set it under **Configuration → Layout → Server Dialogs**. Setting it to **Never show it**, or turning server dialogs off, also takes the bar, the buttons and the right-click transfers it offers out of this window.
- **Take All** queues one `take` per wound on the patient's latest reading — fresh wounds first, worst first — through the ordinary `#send` queue, so each goes when your roundtime clears. **Take Minor** does the same for minor wounds only (more than minor or lighter), leaving the serious ones. **Stop** sends `#queue clear` and cancels whatever hasn't gone yet. Four options shape both bulk takes, and are saved per character:
  - **Include internal** and **Include scars** (both on) — leave either off to skip those wounds.
  - **Half on major** — ask for `half` of a very damaging or worse wound instead of all of it.
  - **Leave bleeders** — skip fresh wounds worse than harmful, so you take them deliberately.

  **Quick takes** adds `quick` to every take.
- **Patient link messages.** Open **Patient link messages** to list the lines that mean a patient is now linked to you, one per line, with `{name}` where the patient's name appears. It starts with DragonRealms' *You sense a successful empathic link has been forged between you and {name}.* When a game line matches, that patient becomes the one the buttons act on. Nothing is sent. Add your own wordings, or clear the box to turn it off.
- **Vitality / Poison / Disease** take that condition from a patient (`take <patient> vitality`), or for yourself prepare Vitality Healing, Flush Poisons, or Cure Disease.
- **Spells.** One button per Empath spell — **HW** Heal Wounds, **HS** Heal Scars, **HEAL** Heal, **REGE** Regenerate, **VH** Vitality Healing, **BS** Blood Staunching, **FP** Flush Poisons, **CD** Cure Disease, **REFR** Refresh.

**Mana and cast wait.** Open **Mana and cast wait** to set each spell's mana and the seconds between preparing and casting. With a wait of **0** (the default) a spell button only prepares the spell; a **Cast** button then appears and sends the cast when you click it. Set a wait and the cast is queued that many seconds after the prep instead. A blank mana uses your Genie 4 `GCTextBoxMana…` variable if you imported one, otherwise the spell's minimum. The values are saved per character (`healing.json` in your profile folder), and every value you set is also published under Crutch's variable names — `$GCTextBoxManaHW`, `$GCTextBoxDelayHW` and so on — so scripts that read them keep working.

Nothing in this window sends on its own: a reading arriving only redraws it, and there is no timer. Every command goes through the same path as a line you type.

## The Alterations menu

Not every tool belongs in the layout. **Alterations** is its own top-level menu rather than a panel, because designing an item alteration is something you sit down and do — nothing on that screen changes while you play, so it doesn't need a permanent slot competing with the panels that track your session.

**Alterations ▸ Open Designer…** gives you the four alteration fields with live length counters, builds the request line as you type, and keeps a library of designs shared across your characters. It works entirely offline, before you connect. If you used the Alteration Buddy plugin in Genie 4, your `alterations.csv` imports straight in. See [Alterations](Alterations).

![The Alterations menu open — Open Designer, Saved Designs, Import from Genie 4, Export for Genie 4, Reload Library, Open Library Folder and two reference links](images/alterations-menu.png)

## SimuCoins

`/sc` signs in to [store.play.net](https://store.play.net/), reports your SimuCoin balance and how long until your next subscription reward, and claims that reward if one is already waiting.

- `/sc` — the account you're connected as. No arguments: Genie already has these credentials if you saved the password with your profile.
- `/sc <account> <password>` — some other account, one off. Nothing is stored.
- `/sca` — every distinct account across your saved profiles, one after another. An account with a profile per character is only checked once.
- `/sct` and `/sctext` are aliases of `/sc`, and `/scall` of `/sca`, for Genie 4 muscle memory. Type `/sc help` for the list.

**It only ever runs because you typed it.** There's no timer, no check at connect, and no trigger shipped for it. The Genie 4 plugin's README suggested a `^Welcome to DragonRealms` trigger firing `/sca` at every login; that isn't shipped and isn't recommended. You can write one yourself, but that's your call to make rather than a default.

If the store is redesigned, a check will say it couldn't read the page rather than quietly reporting a balance of zero — the page is scraped, so it's expected to need repair from time to time.

This is a rebuild of Thires's Genie 4 **SimuCoins** plugin, with his blessing.

## SpellInfo

`/spellinfo` is a spell reference in the command bar: every DragonRealms spell's guild, mana type, spellbook, difficulty, skill, effect, prep range, and contest, looked up without leaving the game.

- `/spellinfo name <spell>` — the full details for one spell. Case doesn't matter, and part of a name works too (`/spellinfo name lightning`); if several spells match, you get a list to pick from.
- `/spellinfo abbr <abbreviation>` — the same, by abbreviation (`/spellinfo abbr gz`).
- `/spellinfo guild <guild>` and `/spellinfo mana <mana type>` — every spell in a guild, or of a mana type.
- `/spellinfo query …` — stack filters to narrow a list: `/guild`, `/mana`, `/difficulty`, and `/skill`, in any order. For example `/spellinfo query /mana elemental /difficulty intro /skill targeted`. The start of a value is enough as long as only one value fits it (`/guild moon`, `/mana life`, `/skill aug`); if it doesn't, the reply lists the choices. `/spellinfo query help` shows examples.
- `/spellinfo refresh` — download the spell list again.
- `/spellinfo help` — the list of commands.

**Every spell in a list is clickable**: click one to see its details. The details end with a link to the spell's Elanthipedia page.

**Where the data comes from.** The spell list is a feed built nightly from [Elanthipedia](https://elanthipedia.play.net/), so it follows the wiki rather than going out of date the way the Genie 4 plugin's bundled list did. Genie downloads it the first time you use a `/spellinfo` command and saves it as `SpellInfo.spells.json` in your data folder (one copy for all your characters). After that, lookups come from that saved copy, and Genie checks for a new list at most once a day, when you next use a command. If the feed can't be reached, the saved copy is used and `/spellinfo refresh` tells you so. Nothing is downloaded while you play unless you type a `/spellinfo` command.

This is a port of Etherian's Genie 4 **SpellInfo** plugin, from source he provided. The plugin's other feature, adding spell details to other characters' cast messages, isn't in Genie 5 yet.

## The bottom strips

![The bottom strips — vitals bars, hands strip with a prepared spell and cast bar, roundtime counter, and the command bar](images/interface-bottom-strips.png)

- **Vitals** — bars for **health, mana, fatigue, spirit, and concentration** (fatigue is DR's stamina bar — Genie labels it the way the game does), coloured by the matching presets ([details](Configuration#the-vitals-bars)), plus status badges (kneeling, prone, stunned, hidden, bleeding, …).
- **Icon Bar** — Genie 4's status strip: colour-coded chips below the vitals bar for your posture (dead / standing / kneeling / sitting / prone) plus **STUNNED**, **BLEEDING**, **HIDDEN**, **INVISIBLE**, **WEBBED**, **JOINED** — and two Genie 4 never had: **POISONED** and **DISEASED**. It dims while disconnected. Hide it via **Layout → Icon Bar**.
- **Hands strip** — what's in your **left** and **right** hands, your **prepared spell** (with a cast-time bar), and your **stance**. Its position (top or bottom) is set via **Layout → Hands Strip Position**, and **Layout → Enhanced Hands Strip** adds icon widgets (compass rose, posture sprite, status-effect strip).
- **Command bar** — where you type. A **roundtime** indicator shows here (or on the hands strip — pick via **Layout → Roundtime**) so you can see when you can act again.
- **Status slots** — scripts can write a Genie 4-style ten-slot status row just below the vitals bar (between it and the Icon Bar) with `#statusbar [N] text` (`#statusbar clearall` empties it); it stays hidden while every slot is empty.

![The bottom of the window during a hunt — Script Bar, vitals bars, a script-written status row and the Icon Bar](images/interface-status-slots.png)

*A script-written **status row** between the vitals bar and the Icon Bar, with the Script Bar above.*

## Notices

Two slim, dismissible strips appear just above the vitals bar — but only when there's something to tell you. Each has an **✕** to hide it.

- **Updates available** — shows after the startup check finds a newer Core, map, script, or plugin. Click it to open the **Updates** dialog. See [Keeping Up to Date](Updates).
- **Help improve the parser** — if the game ever sends Genie an element it doesn't recognize, this strip asks whether you'd like to report it. Click it and Genie opens a **pre-filled GitHub issue** in your browser, with the sample **already redacted** (other players' speech removed) and your Genie version attached. **Nothing is sent until you review it and press Submit** — no account data, no automatic posting. It's a one-click way to help Genie's parser keep pace as DragonRealms evolves. Each unknown element only asks once per session.

![The "Updates available: Maps, Scripts" notice strip above the vitals bar](images/updates-notice-strip.png)

*The **Updates available** notice.*

## The command bar

Type a game command and press **Enter**. Beyond plain commands:

- **Command history** — **↑ / ↓** recall previous input. Commands under 3 characters (`n`, `ne`, `go`) are sent but not kept, as in Genie 4; `#config historyminlength 1` keeps them all.
- **Meta-commands** start with `#` (for example `#alias`, `#trigger`, `#var`, `#scripts`). These configure Genie rather than going to the game — see [Configuration & Rules](Configuration).
- **Scripts** start with `.` — `.hunt` runs `Scripts/hunt.cmd`. See [Scripting](Scripting).
- **Tab-completion** — start typing a `.scriptname` and press **Tab** to complete it.
- **Multiple commands** — chain with `;` (the separator character).
- **Multi-line paste** — **Edit → Paste Multi Line** pastes clipboard text one line per command.
- **Keyboard scrolling** — **PageUp / PageDown** page the selected game window without leaving the command bar; **Ctrl+PageUp / Ctrl+PageDown** jump to top / bottom, Genie 3/4-style.

## Clickable links

DragonRealms marks many nouns, menu options, and URLs as links:

- **Command links** (`<d>`) — click to send the underlying game command (Genie shows a friendly label where the game provides one).
- **URL links** (`<a href>`) — open in your browser. Genie can confirm before opening external URLs as a safety check.

## Per-tag visibility

The **Window → Game Window** submenu lets you independently show or hide three kinds of lines in the main window:

- **Game text** — what the server sends.
- **Echo** — Genie's own confirmations.
- **Script lines** — output from running scripts.

Turn off script lines, for example, to keep a busy hunt script from cluttering the main window (its output still appears in the **Script Manager**).

![The Window menu with the Game Window submenu open — Game Text, Echo Lines and Script Lines, all ticked](images/interface-per-tag-visibility.png)

## Layouts

Rearrange the panels however you like, then keep the arrangement — the **Layout** menu manages it all:

![The Layout menu with the Load Layout submenu open, listing saved and built-in layouts](images/layouts-menu.png)

***Layout → Load Layout** — your saved layouts and the five built-ins.*

- **Layout → Save Layout As… / Load Layout / Manage Layouts…** — keep several named layouts (a "Combat" layout vs. an "In-Character" layout) and switch between them; **Manage Layouts…** also picks the default.
- **Layout → Save Default Layout** saves what is on screen as a startup layout, in one step. Choose where it goes: **For <Character>** is the layout the connected profile starts with, and **For All Characters** is the global default, the layout every profile without a default of its own starts with (Genie 4's one default layout). For <Character> shows only in a window with a saved profile; a window keeps the profile it was last connected on, so it still goes to that profile after a disconnect. If another Genie window has deleted that profile, saving a default for it (here, with `#layout default`, or in **Manage Layouts…**) says so and saves nothing, rather than bringing the profile back. Saving For All Characters while a character with its own default is connected says that this character keeps its own. Typed: `#layout savedefault profile` or `#layout savedefault global`; `#layout savedefault` alone saves for the connected profile, or the global default in a window with no saved profile. The layout keeps the name it was loaded under; with none loaded, or with a built-in layout loaded, the current default is saved over, and with neither it is saved as `Default` (or `Default 2` and so on, if you already have a layout of that name). If the profile has its own layout named after a built-in, saving that layout as the default updates the profile’s own copy. If you rename the layout on screen in this window's **Manage Layouts…**, **Save Layout As** suggests the new name and **Save Default Layout** uses it too, even when only the capitalization changed. If you delete the file, or another window renames it and the old name is gone, **Save Default Layout** creates a new `Default` and leaves your previous default file untouched. A layout loaded with **Browse for Layout…** keeps its file's name, unless you already have a layout of that name: then it is saved as `Hunting 2`, say, and yours is left alone. The same goes for a shared layout loaded while the profile has a layout of its own by that name.
- **Layout → Save Sized Default Layout** saves what is on screen as the default for the window's current size, **For <Character>** or **For All Characters** as above. It is named after the default and the size, `Default 1920x1017`, and the plain default stays as it is. Whenever Genie's window is that size, the sized layout is used instead of the plain one: at startup, on connect, and when you maximise the window. `#layout load Hunting` likewise loads `Hunting 1920x1017` when the window is 1920x1017 and that layout exists; load the sized layout by its full name to get it at any size. Sized layouts show in **Load Layout** and **Manage Layouts…** like any other, so you can rename or delete them there. Saving the default (**Save Default Layout**) while a sized layout is on screen saves the plain default. Typed: `#layout savesized profile`, `#layout savesized global`, or `#layout savesized` alone (the connected profile, else the global set).
- Five layouts ship with Genie and appear in **Load Layout** marked *built-in*: **Strongbox** (the out-of-the-box three-column dock with a floating Mapper), **Shadowveil** (room and story columns around the game text, chatter and experience at right), and **Heirloom** (the Genie 4 arrangement in windowed mode — Game over Talk at the left, the Thoughts/Experience/Whispers/Familiar/Active Spells stack beside it, Arrivals floating over it, and the Mapper filling the right half). Two more are windowed-mode starting points: **Windowed Genie 4 Retro** (Genie 4's first-run layout — Game on the left at 70% of the width, Thoughts, Room and Log stacked down the right) and **Windowed Genie 5 Starter** (Item Log, Familiar, OOC and Assess across the top, Game below, Thoughts, Room and Log down the right). Saving over a built-in makes your own editable copy; deleting that copy brings the shipped one back.
- **Layout → Reset to Default Layout** restores the three-column arrangement.
- **Layout → Windowed Mode (MDI)** switches from docked panels to child windows inside the main window, Genie 4-style, keeping the panels you have open. It is what gives windows the Genie 4 title bars; the Genie 4 Classic theme changes colours only. See [Docking Windows](Docking-Windows#windowed-mode-mdi).
- **Layout → Always on Top** keeps Genie above other windows.
- **Layout → Align Input to Game Window** makes the command bar track the Game window's width instead of spanning the full frame.
- **Layout → Magic Panels** hides the mana bar, cast bar, and spell labels — tidy on a non-caster.
- **Layout → Combined Spell Timer** works the cast bar into the spell box on the hands strip. The box fills with the `castbar` colour and empties over the prep time, and the label reads `(4) Swirling Winds (3)`: seconds since you started preparing in front, seconds until it's fully prepared on the end (the end number goes once it's ready). Off (the default) keeps Genie 4's separate spell label and cast bar. It's saved with your layout.
- **Layout → Icon Bar** shows or hides the status-chip strip.
- **Layout → Script Bar** shows or hides the running-script strip; even when shown, it only appears while a script is running.
- **Layout → Script Bar Position**, **Icon Bar Position** and **Health Bar Position** each dock that bar at the **Top** or **Bottom** of the window, as Genie 4 allowed. (Icon Bar Position needs the Icon Bar shown, and Health Bar Position needs the Status Bar shown.)
- **Layout → Roundtime** also picks how roundtime is drawn. The command bar and the hands strip show the same indicator, and the choice is saved with layouts:
  - **Badge** (default): the red badge with its timer. Its colours come from the `roundtime.badge` preset: the background is the badge, and the colour is the Countdown Badge fill.
  - **Countdown Badge**: the same red badge and timer, with a brighter fill behind the timer that shrinks from full to empty over the roundtime.
  - **Countdown Bar (Genie 4)**: Genie 4's bar, which shrinks from full to empty with the seconds left drawn on it. Its colours come from the `roundtime` preset (foreground = fill, background = track), so changing the preset changes the bar straight away.
- **Layout → Roundtime ▸ Keep Visible** keeps the roundtime indicator on screen between roundtimes (dimmed: the badge at 0.0s, or an empty bar or badge) instead of collapsing it, so the command bar or hands strip doesn't shift each time RT starts and ends.
- **Layout → Window Banners** shows or hides the name bar above each docked panel group. The tab strip already names every panel, so turning it off gives that height back to the text.
- The Layout menu also holds the rest of the window chrome: **Hands Strip** / **Enhanced Hands Strip** / **Hands Strip Position**, **Roundtime** (Command Bar or Hands Strip; Badge, Countdown Badge or Countdown Bar; Keep Visible), **Status Bar**, **Zone / Room ID** (with **Zone as Number**), **Guild in Title Bar**, **Disconnect Popup** (off by default; the `disconnected` line in the Game window prints either way, and `#config disconnectpopup on|off` sets it from a script), **Type-Ahead Counter** (hides the pips on the command bar; type-ahead tracking keeps running), and **Reset Layout** (currently the same as Reset to Default Layout).
- The **Connect dialog** has a per-profile **startup layout** picker, so a character can load its saved layout automatically on connect.
- Genie opens in the **global default layout** when one is set, before any connection: windowed if it was saved windowed, at its saved window size. A character with a layout of its own switches to it on connect; a character without one keeps the layout Genie opened in. With no global default, Genie opens in the built-in three-column layout.
- Floating the Mapper, hiding panels you don't use, and moving the hands strip are all remembered.
- **A saved layout carries every bar**, as Genie 4's did: the hands strip, the Icon Bar, the Health bar and the Script Bar (each one's position and whether it shows) and **Magic Panels**. Loading a layout, or connecting with a character's startup layout, puts them all back. A layout saved before beta.9.6 leaves your current bars alone.
- **Genie 4 `.layout` files import too.** **File → Import from Genie 4…** converts each saved Genie 4 layout into a windowed-mode layout named `G4 …`, keeping window positions, sizes, which windows are open, and the bars. Fonts and colours aren't part of a layout, and a window Genie 5 has no panel for is skipped and listed in the import summary.

![The Manage Layouts dialog — the list of profile, global and built-in layouts with stars on the defaults, and Copy, Set as Default, Rename and Delete buttons](images/layouts-manage-dialog.png)

***Manage Layouts…** — copy, rename, delete, and pick the default.*

Rename refuses a name that another layout in the same set already has, in upper or lower case, and the name of a layout that ships with Genie; then nothing changes, the default included. Changing only the case of a layout’s own name, `two` to `Two`, renames it.

![The Layout menu with the Roundtime submenu open — Command Bar or Hands Strip, the three indicator styles, and Keep Visible](images/menu-layout-roundtime.png)

***Layout → Roundtime** — where the indicator sits and how it is drawn.*

![The built-in Shadowveil layout in play — room and story columns around the game text, with the hands strip at the top and the Script Bar showing](images/layouts-shadowveil.png)

*The built-in **Shadowveil** layout, with a few extra windows opened on top of it.*

![The built-in Heirloom layout — Game, Talk, Thoughts, Experience, Whispers, Familiar, Active Spells and a large Mapper as child windows](images/layouts-heirloom.png)

*The built-in **Heirloom** layout in windowed mode (window text blanked for privacy).*

![A custom hunting layout — Combat, Assess, Log and Active Spells docked around the game text, with the roundtime badge and two scripts on the Script Bar](images/interface-combat-session.png)

*A layout of your own: a hunting arrangement with Combat, Assess, Log and Active Spells around the game text.*

## Themes

Genie ships **seven built-in themes** under **Edit → Theme** — **Dark** (the default), **Light**, **Genie 4 Classic**, **High Contrast**, **Solarized Dark**, **Solarized Light**, and **Wrayth-style** — plus a theme editor for making your own, saved as JSON in `Config/Themes`. A theme always sets the window chrome. It sets the game text, the three echo colours and the vitals bars only when you pick it; after that they're yours to change until you pick a theme again. See [Configuration & Rules](Configuration#themes) for the full guide: what a theme contains, the echo presets, the theme editor, and the theme file format.

## Display settings

**Edit → Display Settings…** controls fonts, game-text and echo colors, theme selection, and the external editor `#edit` uses when `#config externaleditor` is on. (The roundtime indicator's position and the hands-strip position are set from the **Layout** menu.) Two checkboxes sit alongside the colors: **Italicize local echoes** (on by default — your typed commands, `#echo` and script output in italics) and **Always show scrollbars**, which keeps scrollbars full width instead of shrinking them to a thin line when idle (also `#config alwaysshowscrollbars on|off`, default off). The colors are **Game text** plus three echo colors — **Typed commands**, **Script commands** and **Echoes & messages** — which are Genie 4's `inputuser`, `inputother` and `scriptecho` presets. The theme editor and the Presets tab show the same colors. They're one setting each, not copies; see [Themes](Configuration#themes). Panel and category colors, such as the creature color used by the Mobs panel, are on the **Configuration → Presets** tab.

- **Mono font** (Genie 4's Mono Font) is the font for the game's column-aligned output (`EXP`, maps, appraisals and other `<output class="mono">` blocks) and `#echo mono`, so their columns line up whatever your game font is. **Mono font size** of 0 (the default) uses the window's font size. The default, `Consolas,Courier New,monospace`, gives Consolas on Windows, Courier New on macOS and the system monospace font on Linux. In a list, the first installed font is used, and later installed fonts fill in characters it lacks. Write each font the way your system names it: a localized or aliased name the system doesn't report is treated as not installed.
- **A font setting can be a list**, such as `Cascadia Mono,Consolas,Courier New,monospace`. Genie uses the first font in it that's installed, and `monospace` asks the system for its monospace font. The font pickers show the font the list actually uses; pressing OK keeps the list unless you pick a different font. Per-window fonts (Configuration → Windows) work the same way.

A few more odds and ends:

- **File → Open Log In Editor** opens the current (or most recent) Auto Log text file in your editor — Genie 4 parity.
- An opt-in **AvaloniaEdit-based game window renderer** is available behind `#config useeditorgamewindow on` (default off).
- **Help → Performance → Show Performance Overlay** shows live per-stage pipeline timing (parse, scripts, triggers, highlights, substitutes, gags, plugins).

![The Help menu with Performance and its Performance Overlay submenu open](images/menu-help-performance-overlay.png)

## Related

- [Configuration & Rules](Configuration) — highlight colors, aliases, triggers, and macros.
- [The Mapper](Mapper) — the map panel in depth.
- [Alterations](Alterations) — the built-in alteration designer and design library.
- [Scripting](Scripting) — automate from the command bar.
