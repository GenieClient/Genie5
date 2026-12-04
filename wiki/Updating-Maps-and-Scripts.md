# Updating Maps and Scripts

The DragonRealms community maintains shared zone maps (and a few helper walking scripts) in a public repository. Genie 5 can pull them directly — no separate download. This page covers updating from the official repo and importing maps from an existing Genie 4 install.

## Where maps live

Zone maps are XML files — one per zone — in your **Maps** folder (`Map1_Crossing.xml`, `Map60_Southern_Trade_Road.xml`, …), alongside a single `ZoneConnections.xml` that describes cross-zone transit links (boats, ferries, climb-walls). See [Application Folders](Application-Folders) for the path, and **Maps ▸ Open Maps Folder** to jump there. Change the location with **Maps ▸ Change Maps Directory…** (or `#config mapdir`).

Genie 5 uses the **same Genie 4 XML map format**, so maps move between the two clients cleanly.

## Updating from the official repo

Choose **Maps ▸ Update from Official Repo…**. Genie 5 fetches the latest zone XML from the community Maps repository via [MapsUpdater](https://github.com/GenieClient/Genie5/blob/main/src/Genie.Core/Update/Updaters/MapsUpdater.cs) (built on the shared [GithubContentsSource](https://github.com/GenieClient/Genie5/blob/main/src/Genie.Core/Update/Sources/GithubContentsSource.cs)). The main game window gets a `[mapper]` line when it starts and another when it finishes, with the number of zones new, merged and already current, or what failed (up to three errors, the rest counted). If the repository could not be reached and nothing was written, the line says the maps were not updated. **Repair Maps** reports the same way.

**Festival and quest maps.** The repo keeps event zones (Hollow Eve, Guild Fest, the faires) in a *Festivals* subfolder and quest zones in a *Quests* subfolder, neither of which is pulled by default. On the Updates dialog's **Maps** tab each row has a **Festivals** checkbox and a separate **Quests (spoilers)** checkbox — tick one and every update path (Check, Update, the startup check, **Maps ▸ Update from Official Repo…**) pulls that folder too, flat into your Maps folder beside the regular zones. A zone that is also at the repo root is taken from the root. The same switches are `#config mapfestivals on|off` and `#config mapquests on|off`.

### How the merge works

When an update finds a zone you already have, it doesn't blindly overwrite. It loads the upstream zone and carries your locally-collected data forward — most importantly the **`ServerRoomId`** values stamped on nodes as you played through (from `<nav rm="…"/>`). So:

- **Upstream layout changes win** — new rooms, fixed exits, corrected connections come down.
- **Your stamped room ids survive** — the work the mapper did learning your routes isn't lost.
- **New upstream nodes** start without a server-room id and get stamped the first time you visit them.

A normal update only rewrites zones whose upstream copy has changed, so it can't fix a zone that's already damaged but current upstream. For that, use **Maps ▸ Repair Maps (full re-download)…**: it re-downloads **every** zone regardless of what's installed, restoring the portal/climb exit types, hidden flags and room descriptions that builds before beta.9.5 stripped through a lossy round-trip. The same merge applies, so your own notes, colours and roundtimes are kept. If you've ever run an earlier release, run it once.

If a single zone file gets corrupted by bad edits, delete it from the Maps folder and re-run the update to pull a fresh copy.

### Auto-update on launch

To point Genie at a fork or mirror, edit the subscription rows in the **Updates** dialog (stored in `update-feeds.json` in your Config folder — each row is an owner/repo pair). **Help → Update Settings** (its **Check on Startup** and **Auto-Apply** submenus) decides whether the silent startup check covers Maps and Scripts at all, and whether found updates install by themselves.

## Updating scripts from community repositories

The Updates dialog's **Scripts** tab (see [Keeping Up to Date](Updates#scripts)) subscribes your Scripts folder to one or more GitHub script repositories and pulls new and changed `.cmd` / `.js` files down — like a `git pull`, subfolders included:

- **Your local-only files are never touched.** Only files that exist in a subscribed repo are compared and updated; anything you wrote yourself is invisible to the updater.
- **The community repo is one click away.** [DR-Genie-Scripts](https://github.com/Tirost/DR-Genie-Scripts) — the largest community script collection — ships as a ready-to-enable subscription row.
- **Add your own rows** for any other GitHub script repository (or your fork of the community one).

## Importing maps from a Genie 4 install

Genie 4 zone files need no conversion — the format is the same — so bringing them over is a copy:

- **Automatically (Windows)** — the first time Genie 5 starts with an empty Maps folder (and no custom maps directory set), it copies every `*.xml` from `%APPDATA%\Genie Client 4\Maps` into your [Maps folder](Application-Folders). It copies rather than moves, so Genie 4 keeps working alongside.
- **By hand** — copy the `*.xml` files into your Maps folder yourself, or point **Maps ▸ Change Maps Directory…** at the folder that holds them.

(**File ▸ Import from Genie 4…** covers rules and settings, not maps — see [Importing Genie 4 Config](Importing-Genie4-Config).)

You can still run **Maps ▸ Update from Official Repo…** afterward to pull newer community versions; the merge preserves your stamped data where it can.

## Cross-zone connections

The transit graph the [multi-zone pathfinder](Cross-Zone-Travel) uses lives in `ZoneConnections.xml` at the root of the Maps folder. On first launch Genie 5 seeds a documented starter template there. Edit it via **Maps ▸ Cross-Zone Connections…** (a grid editor), or let the community Maps repo curate richer versions over time. If you delete the file deliberately, Genie 5 won't silently re-create it.

## Troubleshooting

| Symptom | Likely cause |
| --- | --- |
| Every file shows `failed` during an update | No network, a proxy/firewall blocking the repo host, or a badly-skewed system clock (TLS handshakes fail). Local maps are never corrupted by a failed update — failed files are skipped; re-run later. |
| Update seems to do nothing | Everything is already current — unchanged files aren't re-downloaded. |
| A zone won't match your location | Walk through it with AutoMapper enabled so `ServerRoomId`s get stamped, or pull a fresh copy from the repo. |
| `go` / `climb` exits show as plain paths or room descriptions look thin — and **Update** says everything is current | The zone was damaged by an earlier build and is unchanged upstream, so a normal update skips it. Run **Maps ▸ Repair Maps (full re-download)…**. |

The updater uses the system's default network configuration, so OS-level proxy settings are honoured automatically.
