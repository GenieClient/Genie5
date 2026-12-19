# Keeping Up to Date

Genie 5 has a built-in updater so you can keep four things current without hunting for downloads: the **app itself**, your **zone maps**, your **plugins**, and your **scripts**. It's an *in-process* update system — distinct from Genie 4's separate `Lamp.exe` updater.

## The Updates dialog

Open it from the **Help** menu (a badge appears there when something is available). It has four tabs:

| Tab | Updates | Source |
| --- | --- | --- |
| **Core** | The Genie 5 application. | GitHub Releases. |
| **Maps** | Community zone maps. | The community Maps repository. |
| **Plugins** | Installed plugins. | Each plugin's configured release feed. |
| **Scripts** | `.cmd` / `.js` scripts from repositories you subscribe to. | GitHub script repositories. |

The updater uses your system's default network settings, so OS-level proxy configuration is honored automatically.

![The Help menu open, with a dot beside Help marking an available update](images/updates-help-menu.png)

*The **Help** menu, with the update dot.*

![The Updates dialog's Core tab — installed 5.0.0 on the stable channel, reporting that Core is up to date](images/updates-dialog-core.png)

## Core (the app)

Application updates are delivered via [Velopack](https://velopack.io/): the updater fetches the new build from GitHub Releases and applies it in place, so the next launch is the new version. In-app Core updates work on all three platforms — Windows, macOS (Apple Silicon + Intel), and Linux (AppImage).

Every official download is updater-aware — including the portable forms. The Windows **Portable `.zip`** is a Velopack bundle just like Setup.exe (that's why the app runs from a `current\` folder inside it, replaced wholesale on each update), and the macOS **Portable `.zip`**s contain the same updater-aware app bundle the `.pkg` installs. The one thing that can't self-update is a **source build** (`dotnet run` / a raw publish folder) — the Updates dialog says so instead of erroring. New releases arrive as small **delta** downloads (only the bytes that changed). See [Installation](Installation) for which download to pick.

> **Signing:** **Windows** release binaries are EV code-signed (since v5.0.0-alpha.10) under **Shadow Realms LLC**, the project's support partner — see the [README's code-signing section](https://github.com/GenieClient/Genie5/blob/main/README.md#code-signing-policy). **macOS and Linux** builds are unsigned for now, so those platforms show a first-launch warning ([details](Installation#platform-first-launch-notes)).

> **Release channel:** the Core updater has a **stable** / **beta** channel selector in the Updates dialog. **Stable** (the default) offers stable releases only, such as `5.0.1` or `5.1.0`. **Beta** also offers pre-releases, the test builds of the next stable release, such as `5.1.0-beta.1`; a beta-channel install still gets every stable release. Updating to 5.0.0 moved every install to **stable** once, because before 5.0.0 every build was a pre-release and beta was the only channel that offered updates. Pick **beta** again if you want the test builds; that choice is kept. To leave a test build (from 5.0.1), set **Channel** back to **stable** and click **Check**: the dialog offers the latest stable release even though it is a lower version than the test build, and says so before you update. Only the dialog does this; the check at startup never moves you to a lower version.

![The Core tab with the Channel dropdown open on stable and beta](images/updates-channel-selector.png)

*The **Channel** selector.*

## Maps

![The Maps tab — the official maps repository row with Festivals and Quests (spoilers) checkboxes, reporting one changed zone](images/updates-dialog-maps.png)

The Maps tab (equivalently **Maps ▸ Update from Official Repo…**) pulls the latest zone XML from the community repository and **merges** it with your local data — upstream layout fixes come down while your stamped room ids survive. A normal update only rewrites zones whose upstream copy changed; to restore zones damaged by builds before beta.9.5 (`go` / `climb` exits showing as `none`, thinned descriptions), run **Maps ▸ Repair Maps (full re-download)…** once — it re-downloads every zone and keeps your own edits. This has its own page: [Updating Maps & Scripts](Updating-Maps-and-Scripts).

## Plugins

The Plugins tab checks each installed plugin against its configured release feed and offers updates. It uses the version declared by the plugin loaded from that feed’s DLL, or the file version if the DLL is installed and unloaded. **Update** on a loaded plugin replaces its DLL and reloads it. If the new DLL does not load, the previous one is put back and reloaded, and the update says it failed. Until Genie next starts, the reloaded plugin runs from a copy named `<random>.plugin-image` in the Plugins folder, so a plugin that builds a file name from its own DLL's name sees that name until the restart. On Windows the old DLL stays there under such a name too. Genie deletes `.plugin-image` files when it loads the Plugins folder and no running Genie still uses them. If the previous DLL cannot be put back (another program is holding a file at that moment), Genie keeps a copy named `<plugin>.dll.previous` in the Plugins folder and says so; rename it to the plugin's DLL name to restore it. See [Plugins](Plugins) for installing and managing them.

![The Plugins tab with no plugin sources yet — the description, Add Source and the trust tip](images/updates-dialog-plugins.png)

*The **Plugins** tab on a stock install: no sources until you add one.*

## Scripts

The Scripts tab lets you subscribe to GitHub script repositories and pull new and changed `.cmd` / `.js` files into your Scripts folder — like a `git pull`, subfolders included. Files that exist only locally are never touched. **There is no merge, though:** a local edit to a file that also exists in the repo **is overwritten** on Update. To protect your edits, either set a separate **Repo scripts directory** (**Configuration ▸ Scripts**) — updates then land there, and your own copy in the script directory always wins — or click the row's **Files…** button and tick **Ignore** on the files you have customised. Ignored files are remembered per source and skipped by Check, Update and the start-up auto-update; **Update Selected** in the same dialog pulls only the files you tick, and **Save Ignores** keeps the list without pulling anything. The community [DR-Genie-Scripts](https://github.com/Tirost/DR-Genie-Scripts) repository ships as a ready-to-enable row; add more repositories (or a fork) as rows of your own. See [Updating Maps & Scripts](Updating-Maps-and-Scripts) for details.

![The Scripts tab — two script repositories, each with Files, Check, Update and remove buttons, one reporting 14 updates](images/updates-dialog-scripts.png)

*The **Scripts** tab with two subscribed repositories.*

![The Choose script files dialog — the changed files with Update and Ignore checkboxes](images/updates-script-files.png)

***Files…** — choose which changed files to take, and which to ignore.*

## Update Settings — what runs by itself

The **Help → Update Settings** submenu controls the silent check that runs at startup: **Check on Startup** chooses which kinds it covers (**Genie (Core App) / Maps / Plugins / Scripts**), and **Auto-Apply** chooses, per kind, whether Genie may install what it finds by itself or just tell you.

- Auto-applied **client** updates install when you **close** Genie — never a mid-session restart.
- A quiet notice above the status bar reports **"Updates available"** / **"Auto-updated"**; click it to open the Updates dialog.

![Help → Update Settings → Check on Startup, with a box for each kind of update](images/menu-help-check-on-startup.png)

***Help → Update Settings → Check on Startup**.*

![Help → Update Settings → Auto-Apply, with a box for each kind of update](images/menu-help-auto-apply.png)

***Help → Update Settings → Auto-Apply**.*

![The "Updates available: Maps, Scripts" notice above the vitals bar](images/updates-notice-strip.png)

*The notice above the status bar.*

## Under the hood

The updater is built around small, swappable pieces: a file-list source and a release source (with implementations for GitHub Contents and GitHub Releases), plus per-domain updaters for the app, maps, plugins, and scripts. That platform-neutral design is what lets the same dialog drive four very different update flows, and it's what let the macOS and Linux app-update channels slot in without reworking the UI.

## What it never does

- **No mid-session restarts, no touching your game.** Updates never interrupt a running session: client updates that you've allowed to auto-apply install as Genie **closes**, and updates never reconnect or resume play for you (auto-reconnect is a separate, attendance-gated connection feature — see [Connecting](Connecting)). This keeps Genie on the right side of [policy](Policy-Compliance) and avoids surprises mid-session.

## Related

- [Installation](Installation) — first install and platform notes.
- [Releases & Changelog](Releases) — what shipped in each build.
- [Updating Maps & Scripts](Updating-Maps-and-Scripts) — the Maps flow in detail.
- [Plugins](Plugins) — managing plugins.
