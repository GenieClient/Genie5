# The Mapper

The mapper knows where you are, draws the zone you're in, and can walk you to any room you pick. It reads the community zone maps (the same XML format Genie 4 uses) and tracks your position as you move.

## The map panel

![The Mapper showing Throne City — 209 rooms, the zone picker with its sort control, the legend, and the current room highlighted](images/mapper-panel.png)

The Mapper panel (**floating** in its own window by default; dock it by dragging, or toggle it via **Maps ▸ Show Mapper**) shows the current zone with your room highlighted. Rooms are drawn as nodes connected by their exits, color-coded by exit type (compass directions, vertical moves, and special exits like `go gate` or `climb wall`). Scroll to zoom; drag to pan.

As you walk, Genie matches each new room to a node and re-centers on you. When you enter a room it doesn't recognize in the current zone, it can auto-switch to the zone that contains it. When you step onto a zone's border room (one whose note names the next map, like Shard's East Bridge), Genie switches to that map as you arrive, so `$zoneid` and `$roomid` already name the new zone when your script checks them.

### Zones, floors, and the legend

- **Zone picker** — the dropdown at the top lists every zone in your Maps folder; auto-detect normally picks for you as you walk. A sort control beside it orders the list by **Name**, **Recently Changed**, or **Map Number** (special event/quest maps are badged *SPECIAL* and sort to the bottom by number).
- **Return to Current Zone** — while you're browsing a zone your character isn't in, tracking pauses and a **⌖ Return to Current Zone** button appears; click it to jump back and resume following.
- **Floors** — **▲ / ▼** step the map up and down a level (the `L0` readout shows which). The floors directly above and below yours draw as a faint "ghost" map under the current one (white by default), the way Genie 4 grays out other levels; see [Map colours](#map-colours). The **Map overlay opacity** slider in **Maps ▸ AutoMapper Settings…** (`#config automapperalpha`, 0–255) fades them; 0 hides them for a pure single-floor view.
- **Legend** — **Maps ▸ Show Map Legend** (on by default) draws a colour key in a bottom corner of the map view. It lists only what the current floor actually draws — room colours named from the community Maps colour key, cross-zone rooms, ghost floors, and each kind of path — so an entry you see always means something on screen.
- **Labels** — the **Labels** toggle shows or hides the zone's landmark labels (the map's own text, like "East Gate").

![The Mapper on Northern Trade Road with a full legend — twelve room colours, cross-zone and current-room markers, and four path kinds](images/mapper-colour-key.png)

*A fuller legend: the key lists only what the current floor draws.*

### Map colours

The map is coloured by Genie 4's seven `automapper.*` presets, as in Genie 4. Each preset's colour is used on your floor, and its background on the ghost floors above and below:

| Preset | Colour (your floor) | Background (other floors) | Stock |
| --- | --- | --- | --- |
| `automapper.panel` | Label text | **Map background** | Black / PaleGoldenrod |
| `automapper.line` | Compass lines and room borders | Compass lines and room borders | Black / White |
| `automapper.linego` | Go, up, down and out lines | Same | Blue / White |
| `automapper.lineclimb` | Climb lines | Same | Green / White |
| `automapper.linestump` | Exit stubs (the neighbour isn't on the map) | Same | Cyan / White |
| `automapper.node` | Rooms with no colour of their own | Rooms | White / White |
| `automapper.path` | Walk destination | Rooms on the walk path | Green / LightGreen |

Rooms that have their own colour (shops, banks, …) keep it. The ghost floors are faded by the **Map overlay opacity** slider as before. The legend shows the same colours. Genie 5 doesn't highlight a walk path on the map yet, so `automapper.path` has no effect for now.

**The map background and label text** are `automapper.panel`, and there are several ways to set them. All of them change that one preset, and the map repaints straight away:

- **Configuration → Presets**, `automapper.panel`.
- **Map background** and **Map text** in the map's **Details** panel.
- `#mapper color bg <colour>` and `#mapper color text <colour>`.
- **Loading a layout.** A layout saves the map background, so a town layout and a hunting layout can each bring their own. Loading one writes its background into the preset. Layouts saved before they recorded a map background leave the map as it is.

Themes don't change the map's colours.

**Coming from an earlier Genie 5:** the map background and text colours used to be kept in `display.json`, separately from the preset. A colour you picked there is moved into `automapper.panel` the first time you start this version, so your map looks the same. If you never changed them, your `automapper.panel` preset is used as it is, including one imported from Genie 4. The exit stubs now use the `automapper.linestump` colour (stock Cyan, as in Genie 4) instead of the slightly darker cyan Genie 5 drew before.

### Map spoilers

Community maps record secret exits — `search` / `objsearch` arcs and hidden quick-send moves. If you'd rather discover those yourself:

- `#config showmapspoilers off` hides them on the map and from the [Less Obvious Paths](#less-obvious-paths) buttons (default **on**).
- `#config avoidmapspoilers on` keeps `#goto` and click-to-walk from routing through them, so a walk can't lead you through a secret either (default **off**).

Both affect display and routing only — the map files themselves are untouched.

## Finding your room

Genie identifies your current room from what the game sends — the room title, the obvious paths, the description, and (when present) the server's room id. It resolves position with a priority ladder: a known server-room id is definitive; otherwise it follows the exit you just used from your last known room; otherwise it fingerprints the room (title + exits) and disambiguates by neighborhood and description. A room with more than one stored description (day and night text, for example) matches on any of them. When several rooms fit equally, it leaves your position unknown rather than guessing — a wrong lock-in would cascade through every later move. The map's status line then lists the rooms it could be, and the mapper locks on again at the next room that is unlike the others.

### Lookup vs. learning

- **Lookup-only (default)** — Genie matches you against the community map but never changes the map files.
- **Learning (Record on)** — Genie also stamps server-room ids onto matched rooms it is sure of, records exits it sees you use, and adds new rooms it doesn't recognize. The changes live in memory until you **Save** the zone (a dot marks unsaved edits), so you can reload the zone to discard them. Record starts **off** every session and is never saved, so it cannot stay on by accident; the Record button, `#mapper record on` or `#config automapperrecord true` (or a script) turns it on for the session only. **Loading a map turns Record off**, as in Genie 4: walking into another zone, picking a map from the list, `#mapper load` and a `#mapper reset` that reloads all end it, and Genie says so in the game window. Turn it on again once you are standing on the map you mean to record. Saving does not end it. If Record holds unsaved changes, `#mapper reset` does not reload: it names the map and how many changes are unsaved and leaves the map where it is, so `#mapper save` first (or `#mapper load` to drop them).
- **Mapper off** — **Enable AutoMapper** in **Maps ▸ AutoMapper Settings…** (`#config automapper`, on by default) is Genie 4's on/off switch. Off, the mapper stops following you, `$roomid` and the other mapper variables keep their last values, and `#goto` / `#mapper` reply that the mapper is disabled. Turning it back on finds your room again at once.

### When the map can't place you

Genie tells you in the game window when something on the map side is wrong, so a map author can fix the file:

- **A map file it can't read** — `[mapper] Skipped Map999_Test.xml: …` when it reads the Maps folder, with the reason; for broken XML that includes the line and position. Picking that map says the same as `[mapper] Could not load …`.
- **A room the map has but can't match** — when the map you're on has a room with the same title (or the same server room id) but none of them matched, Genie names the closest ones with their exits beside the ones the game shows and whether the description matches, for example `[mapper] Room "Fang Cove, Boardwalk" not matched in 'Fang Cove'. Nearest: #2 (exits on the map: south, west — here: north, east; description differs).` A room the map doesn't have at all shows nothing here; the map panel's status line still says it.
- **A changed description** — with **Record** on, walking into a room whose title matches but whose description isn't one the map has shows `[mapper] Room description mismatch #2 ("Fang Cove, Boardwalk").`, as in Genie 4. The room is still matched. It stays quiet with Record off, since descriptions change with the time of day and the weather.

`#config mapperdebug on` still gives the full trace of how each room was matched.

### Server room ids in your maps

The game sends an id for every room (the number in brackets after the room title, if you have it shown). A map room that carries that id as `server_id` is recognised by it, ahead of the title, description and exits, so twin rooms, day and night descriptions and same-looking corridors stop being a guess. The community maps don't carry these ids yet. Genie can collect them into your own copy of the maps as you play:

- As you walk, Genie notes the id of each room it is **sure** of. Sure means the placement doesn't rest on a guess anywhere along the way: it starts at a room that already has an id on file, or at the only room of its title on the map when its exits and description match too, and it carries from room to room only along the map's own links as you walk them. A room matched by a description tiebreak, or one you set with `#mapper roomid`, is not collected, and nothing after it is until you pass through another sure room.
- `#mapper ids` shows how many rooms of the loaded map have an id on file and how many new ones are waiting, by map.
- `#mapper ids save` writes the waiting ids into the map files in your Maps folder. Each file is read from disk, given its ids and written back, so unsaved edits to the map on screen are neither saved nor lost.
- **Save server room ids to my maps** in **Maps ▸ AutoMapper Settings…** (`#config automappersaveids on`, off by default) writes them without asking: a map's ids when you leave it, and all of them at disconnect.

An id on file outranks everything else the mapper knows, so Genie leaves an id out, and says so, wherever something disagrees: the room already has a different id, another room of the map already has that id, the room has been renamed or removed since, or two rooms were seen for one id in the same session.

Ids waiting when you close Genie without saving them are dropped; nothing is lost but the collecting.

**Updating maps** keeps your ids. If a downloaded map carries an id for a room, that id is used; yours fills in only the rooms the download leaves blank.

**Sharing them.** The ids are ordinary `server_id` attributes in the map XML, so a Maps folder kept as a git clone shows them as a diff you can send as a pull request. Two things to know first: saving a map from **Genie 4** drops the attribute (Genie 4 loads it without trouble but does not write it back), and whether the community maps will carry ids in the map files or beside them is still being decided on [#499](https://github.com/GenieClient/Genie5/issues/499). Until then, treat the ids as yours.

### Setting your room by hand

Some rooms can't be told apart: the same title, description and exits, and no server room id on the map (guild training rooms are the usual case). Genie does not guess between them. It reports the position as unknown, and `$roomid` reads `0`, until you walk somewhere it can place.

`#mapper roomid <room id>` tells it which one you are in, as in Genie 4:

```
#mapper roomid 368
[mapper] Current room set to #368 (The Academy of Agility).
```

From there the walk follows that room's links, and a `look` in the same room keeps the placement. Bare `#mapper roomid` shows the room the mapper has you in.

Unlike Genie 4, a number that can't be right is refused, and you stay where you were:

- the room with that number has a different title from the room the game shows (`[mapper] Room 367 is 'North Hall', and the game shows 'The Academy of Agility'. Not moved.`);
- that room, or the room you are standing in, is already known by its server room id to be a different one;
- the number isn't on the loaded map, or the map on screen isn't the one your character is on.

That matters for triggers brought over from Genie 4, such as `#trigger {The Academy of Agility} {#send .1 #mapper roomid 367}`. Room numbers differ between copies of a map, so check each one against your map (hover a room to see its number) before relying on it. Nothing on the map changes when you set your room, and nothing is remembered: a wrong placement is gone at the next room Genie is sure of.

### Genie 4's `#mapper` commands

Every `#mapper` subcommand Genie 4 had gets an answer in Genie 5, so an imported trigger or alias says what to do rather than printing the usage line.

| Genie 4 | Genie 5 |
|---|---|
| `load`, `save`, `clear`, `reset`, `record`, `allowdupes`, `path`, `note` / `notes` / `label` / `labels` | The same. `reset` keeps the map and finds your room again, where Genie 4 cleared the map. |
| `roomid <id>` | The same, with the checks [above](#setting-your-room-by-hand). |
| `color <colour>` | The same: colours the room you are in. `#mapper save` keeps it. (`color bg` / `color text` are Genie 5's, for the map's own colours.) |
| `goto` / `go` / `g` / `walk` / `walkto <room>` | Walks there, as `#goto <room>` does. |
| `lock` / `locknodes`, `snap` | The same: the map editor's Lock and Snap switches. |
| `debug` | Switches `#config mapperdebug`. |
| `zoneid` / `id`, `zonename` / `name` | Shows the loaded map's name and id. They don't rename a map; `#mapper zone <id\|name>` shows another one. |
| `help` | The usage line. |
| `find` / `locate <title>` | Not in Genie 5. `#goto <title>` finds a room on the loaded map, and the mapper changes maps by itself when you arrive somewhere. Searching every map for a title is not there yet. |
| `select` | Not in Genie 5: select rooms with the mouse. |
| `delete` | Not in Genie 5 as a command, so a trigger can't remove rooms: in Edit mode, select the room and press Delete. |
| `show`, `hide` | Not in Genie 5: the map is a docked panel, not a window of its own. |
| `timeout` | Not in Genie 5: a walk waits for each room to arrive and has no timeout to set. |
| `level`, `zoom` | Did nothing in Genie 4, and do nothing here. |

## Click-to-walk

Right-click a room on the map and choose **Go Here** (or **Ctrl+click** the room — a plain click never starts a walk, so you can't walk by accident) and Genie plans a route and walks you there, one room at a time. Pathfinding is **skill-aware**: exits your character can't take — a climb beyond your skill, a guild-locked door, a level-gated arc — are excluded from the route, so it won't try to send you somewhere you can't go.

![The Mapper's skills banner offering "Fetch skills now", "Skip", and "Don't ask again"](images/mapper-skills-banner.png)

The first time skill-aware routing needs your numbers, the Mapper shows a one-time banner offering to **fetch your skills** (it sends the game's own skill command and reads the reply); **Skip** routes without skill filtering, and **Don't ask again** silences the banner.

Walking goes through the normal command path (the same one your typing uses), so roundtime is handled automatically and your aliases/triggers still apply. If you get knocked off the planned route, the walk **cancels** rather than firing the wrong command.

![A walk in progress — "Walking to North Road, Plains — 87 of 119 rooms · Esc to cancel" with a red Cancel button](images/mapper-walk-strip.png)

### Attended-mode rules (why it's safe)

The walker is deliberately conservative — it assists an attentive player and is responsive to your intent (a click or `#goto`), stepping under roundtime gating rather than firing a burst of commands:

- **Cancels** on **Esc**, on any command you type, on disconnect, or if you walk off the planned path.
- **Never auto-resumes** across a disconnect — a fresh walk needs a fresh click.
- A visible strip shows progress and a Cancel/Resume control.
- **Optional:** an idle pause can suspend a walk after the window has been unfocused for a configurable interval. It's **off by default** (DR policy is about responsiveness, not window focus); turn it on if you want the extra backstop, then click **Resume** to continue.

See [Policy Compliance](Policy-Compliance) for the full reasoning.

### Community automapper.cmd hand-off

If the community **automapper.cmd** script is in your Scripts folder (or the
repo-scripts folder), `#goto` and click-to-walk **hand the planned route to the
script** instead of walking natively — exactly what Genie 4 did. That matters on
maps whose paths carry special-move directives (`script ggbypass`, `ice nw`,
`swim …`, timed waits): the community script knows how to execute those, and it
honors its own pacing globals (`$caravan`, `$powerwalk`, …). Starting a new
`#goto` while one is running restarts the script with the new route (governed by
`#config abortdupescript`). Without the script installed, the built-in walker
handles everything as described above; `#config automapperscript false` forces
the built-in walker even when the script is present. Cross-zone routes always
use the built-in walker. A `#goto` to the room you're already in doesn't start
the script; Genie answers `YOU HAVE ARRIVED!` itself, so a script waiting on
the result carries on.

Arcs whose move is `script <name>` can only be executed by the community
script, so the built-in walker (and the cross-zone pathfinder) never plans a
route through one — it finds another way, or reports no route, rather than
sending the directive to the game as text.

### Walking to a tagged room

Rooms can carry free-form **tags** (`bank`, `forge`, `healer`, …), and
`#goto @bank` walks you to the **nearest** room in the zone tagged `bank`. Tag
the room you're standing in with `#mapper tag add bank` (`#mapper tag remove
bank` to undo); `#mapper tag list` shows the current room's tags, and
`#mapper tags` lists every tag in the zone with its count. Tags can also be
edited in the Details panel (see [Editing maps](#editing-maps)).

### Asking for a path

`#mapper path <room id>` works out the path from your room to a room on the
loaded map without walking it. It echoes `[<zone>] mapperpath: north|go gate|east`
and puts the moves in `$mapperpath`, joined with `|`, for a script to read. See
[Scripting Reference](Scripting-Reference) for the other mapper variables
(`$northid` … `$downid`, `$roomcolor`, `$destination`).

### Mapped exits

When the mapper places you in a room it knows, the game window shows the room's
`go` and `climb` exits from the map, the ones the game's "Obvious paths" line
doesn't list:

```
Mapped exits: go gate, climb stairs
```

Only exits that lead to a room on the map are listed, and nothing is shown when
the room has none. Scripts read the same moves from `$roomportals`, joined with
`|`. In Rising Mists, where the fog hides the room's exits, a
`Mapped directions: north, east` line lists the other exits too. The lines show
whether or not the map is open. They're coloured by the `automapper.exits`
preset (Cyan, as in Genie 4), and a gag that matches them hides them.

## Less Obvious Paths

DragonRealms rooms have "obvious paths," but maps also record the non-obvious connections (a trellis you can climb, an alley with no signposted exit). Genie surfaces these as clickable buttons so you can take them without memorizing the verb.

![The room strip — compass exits plus go-buttons for temple, town hall, portal, and meeting portal](images/mapper-less-obvious-paths.png)

![The Mapper on The Crossing — guild and shop labels, the legend, and two Less Obvious Paths buttons in the strip below the map](images/mapper-crossing.png)

*The Crossing, with two Less Obvious Paths buttons under the map.*

## Room notes

You can add a note to a room (a landmark, a warning, a shop name) in the Mapper's **Details** panel — **Save Notes** writes it into the zone XML. Notes double as `#goto` names and show when you hover the room; they aren't drawn on the canvas. To put text on the map itself, add a **label** instead (below).

## Editing maps

The toolbar under the zone picker carries Genie 4's AutoMapper edit tools:

- **✎ Edit** — edit mode: click a room to select it, drag to move it. Off (the default), a click does nothing and right-click offers **Go Here**.
- **⏺ Record** — add new rooms to the active zone as you walk into them (Genie 4 Record Mode). Off at every launch, and turned off whenever a map loads.
- **New** starts an empty zone; **Save** writes the active zone to its XML file (a dot marks unsaved edits).
- In edit mode, right-click an empty spot for **Add Room Here** (an unlinked room at the click, for a room you cannot walk to; fill in its title and server id in Details). Right-click a room for **Link to…**: click the room it leads to, then give the command (`west`, `go oak door`) and choose whether to add the way back — a compass command fills in its opposite. **Save** keeps the result; links stay within the open zone (use [Cross-Zone Travel](Cross-Zone-Travel) for links between maps).
- In edit mode: **Remove** deletes the selected room or label, **+ Label** adds a landmark label beside your room (or right-click ▸ **Add Label Here**), **Reset IDs** renumbers rooms 1..N, **Snap** snaps dragged rooms to Genie 4's 10px grid, **Lock** stops rooms being dragged, and **Dup** allows duplicate rooms while recording.

The **Details** panel slides out from the map's right edge when you hover the **DETAILS** strip (or click it to keep it open); the **📌** pin holds it open until you release it. It shows the current room's server id and notes, an **Edit Room** form for the selected room (title, notes, colour, server id, tags — **Apply**, then **Save** the zone), an **Edit Label** form for a selected label, the zone's room count and last update, and the map's background and text colours (the `automapper.panel` preset — see [Map colours](#map-colours)).

![The Mapper with the Details panel pinned open — the current room's notes with Save Notes, zone information and the Behavior switches](images/mapper-details-panel.png)

*The **Details** panel pinned open (not in edit mode).*

### A small docked map

Four switches in the **Maps** menu are for keeping the Mapper small and always in view, as a minimap. Until you change one, the map looks and works as described above; each is remembered.

- **Show Map Toolbar** — untick to hide the bar above the map (zone, level, zoom, edit).
- **Show Map Status Bar** — untick to hide the strip below the map (room title, exit buttons, less-obvious paths).
- **Open Details on Hover** — untick to stop the Details panel sliding out when the pointer crosses the **DETAILS** strip. It then opens only when you click the strip, and the 📌 pin closes it.
- **Right-Click Walks to Room** — tick to walk to a room by right-clicking it, with no **Go Here** menu in between. Shift+right-click, a right-click on empty map, and edit mode still open the menu.

**Maps ▸ Show Map Legend** hides the colour key, which helps on a small map too.

![The Maps menu open](images/menu-maps.png)

*The **Maps** menu.*

## Where maps live

Zone files are XML — one per zone — in your **Maps** folder (`Map1_Crossing.xml`, `Map60_Southern_Trade_Road.xml`, …), alongside an optional `ZoneConnections.xml` for extra cross-zone transit links (most links are read straight out of the maps' own border-room notes; the file augments and overrides those). Jump there with **Maps ▸ Open Maps Folder**; change the location with **Maps ▸ Change Maps Directory…**. See [Application Folders](Application-Folders).

Because Genie 5 uses the **same Genie 4 map format**, maps move between the two clients cleanly, and the 24+ community map forks all work.

## Getting and updating maps

- **From the community repo** — **Maps ▸ Update from Official Repo…** pulls the latest zone XML and merges it with your local progress (upstream layout changes come down; your stamped room ids survive).
- **Repairing damaged maps** — **Maps ▸ Repair Maps (full re-download)…** re-downloads every zone, including ones that haven't changed upstream, to undo the damage earlier builds did to exit types, hidden flags and room descriptions. Your own notes, colours and roundtimes are kept.
- **From a Genie 4 install** — on Windows, the first time Genie 5 starts with an empty Maps folder it copies your Genie 4 zone files across; otherwise copy the `*.xml` files in yourself.

Full details: [Updating Maps & Scripts](Updating-Maps-and-Scripts).

## Cross-zone travel

Routing **across** zones — boats, ferries, climb-walls between map files — is built in too. Most zone links are derived automatically from the maps' border-room notes, augmented by an editable transit table (**Maps ▸ Cross-Zone Connections…**). `#goto` a room in another zone, or click a room while browsing a different zone's map, and Genie routes across the boundary and walks you there. See [Cross-Zone Travel](Cross-Zone-Travel).

## Related

- [Cross-Zone Travel](Cross-Zone-Travel) — the multi-zone transit graph and editor.
- [Updating Maps & Scripts](Updating-Maps-and-Scripts) — keep maps current.
- [Policy Compliance](Policy-Compliance) — why the walker behaves the way it does.
