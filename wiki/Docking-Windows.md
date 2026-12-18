# Docking Windows

Almost everything in Genie 5 — the Room panel, the stream windows, Inventory, the Mapper, Experience, and the rest — lives in a **dock**: a tiled arrangement of panes you can rearrange by dragging. There are two ways a dragged window can land: **as a tab** (sharing a pane with other windows) or **as a new section** (splitting off its own space). This page walks through both, plus floating, resizing, and getting windows back.

> Panels are shown and hidden from the **Window** menu; your arrangement is remembered automatically, and can be kept as named presets — see [Layouts](The-Interface#layouts).

## Starting a drag

Press and hold a panel's **tab** (or a floating window's title bar) and move the mouse. As you drag, a cross of **dock targets** appears over whichever pane is under your pointer, and a **blue shaded preview** shows exactly where the window will land before you commit:

![Diagram of the five dock targets — the centre square docks as a tab, the four arrows split the pane into a new section on that side](images/docking-targets.png)

- The **▣ centre** target docks the window **as a tab** in that pane.
- The **▲ ▼ ◀ ▶ arrow** targets split the pane, giving the window a **new section** on that side.
- Release the mouse on a target to dock — or release away from any target to leave the window **floating** (see below).

The one exception is the main **Game** window: it anchors the layout and can't be floated out — everything else docks around it.

## Docking as a tab

Drop a window on the **▣ centre** target and it joins that pane's **tab group** — the windows share the same space, with a tab strip along the pane's bottom edge to switch between them. This is how the default layout keeps the stream windows (Logons, Talk, Whispers, Thoughts, Combat) stacked in one pane:

![Before and after diagram of tab docking — the Thoughts window is dragged onto the stream pane's centre target, then appears as a fourth tab beside Logons, Talk, and Whispers](images/docking-as-tab.png)

Tab docking is the space-saver: use it for windows you check on demand rather than watch constantly. When a pane holds more tabs than fit its width, **◀ ▶ overflow arrows** appear on the tab strip to scroll through them, and activating an off-screen tab (from the Window menu or by keyboard) scrolls it into view automatically. One thing to know: a background tab only blinks its title when new text arrives (turn that off per window with right-click ▸ **Flash on Activity**) — if you'd rather never miss a stream, give it its own section instead, or turn on that stream's *"Also show this stream in the Main window"* toggle (Configuration → **Layout** → **Windows**, or right-click ▸ **Show in Main Window**).

## Docking as a new section

Drop a window on one of the four **arrow** targets and the pane under your pointer **splits**: your window gets its own section on that side, always visible in its own space. The blue preview shows exactly the half it will take:

![Before and after diagram of new-section docking — the floating Mapper is dragged onto the Game window's bottom target, then appears docked in its own section below the game text](images/docking-new-section.png)

The classic example: the Mapper starts out **floating**, and dragging it onto the Game window's **▼ bottom** target docks it below the game text — the spot Genie 4 users know. Any edge of any pane works the same way, so you can build up multi-column, multi-row arrangements one drop at a time.

To **resize** sections, drag the divider between them.

## Floating and re-docking

A window doesn't have to live in the dock at all:

- **Drag it out** — release the drag away from any dock target and the window floats in its own OS window (handy for a second monitor). (Not in [windowed mode](#windowed-mode-mdi), where windows stay inside the main window.)
- **Right-click → Float** — every window's right-click menu has a **Float** entry; on a window that's already floating it reads **Re-dock** and sends it back into the layout.
- **Hide Title Bar** — a floating window's right-click menu also offers **Hide Title Bar** for a chromeless, screen-space-saving float; bring it back with **Show Title Bar**.

To re-dock by hand, drag the floating window back over the main window and use the same dock targets as always.

**Floats remember where they were.** Close a floating window and reopen it from the Window menu, and it comes back floating at the same position and size rather than docked. Re-dock one and float it again later, and it returns to the spot it floated at last. This holds for every panel, server dialog windows included, and survives a restart (it's kept in `float-memory.json` in your Config folder). A saved layout you load still wins over the remembered spot.

## Hiding the title bar of a window docked on its own

When a docked window is the **only** tab in its section, the title bar above it just repeats its name. Right-click inside the window and choose **Hide Title Bar** to give that row back to the content. For the Game window, alone in its group, the same item hides the group's tab strip.

- The choice is remembered **per window**, between sessions.
- It only applies while the window is alone. Drop a second tab into the section and the title bar comes back, since the tabs are how you switch between them. Take the tab out again and the bar hides again.
- To undo it, right-click the window and choose **Show Title Bar**. Float and Close stay in the same right-click menu, so hiding the bar doesn't take them away.
- **Layout ▸ Window Banners** still hides every docked group's name bar at once. This item is the per-window version.

## Side tabs

The pin button on a docked group's title bar tucks that window into a tab along the edge of the main window. Click the tab to slide the window out over the layout when you need it; its pin button puts it back in a group on that edge. The **Window** menu shows a side tab as open; choosing it there closes the window, and choosing it again brings it back docked on the same edge. Side tabs are saved with a layout, and so is the size the window slides out to.

## Closing and getting windows back

The **✕** on a tab or title bar closes that window. To bring it back, open the **Window** menu and toggle it on again — it returns to the spot it occupied before it was closed, even if closing it collapsed the pane it lived in.

## Keeping your arrangement

Everything on this page is remembered automatically between sessions. Beyond that:

- **Layout → Save Layout As… / Load Layout / Manage Layouts…** — keep several named arrangements and switch between them.
- **Layout → Load Layout → Browse for Layout…** — load a layout file from any folder, a Genie 4 `.layout` file included, without adding it to the list; **Save Layout As…** keeps it.
- **Layout → Reset to Default Layout** — back to the out-of-the-box three-column arrangement.
- **Layout → Windowed Mode (MDI)** — prefer free-floating child windows over docked panes entirely, Genie 4-style. See below.

## Windowed mode (MDI)

**Layout → Windowed Mode (MDI)** turns every open panel into a child window inside the main window, the way Genie 4 worked. It is also what gives windows the Genie 4 title bars: the **Genie 4 Classic** theme changes colours only, so pick windowed mode (or the built-in **Heirloom**, **Windowed Genie 4 Retro** or **Windowed Genie 5 Starter** layout, which use it) for the classic look. Turning on windowed mode by itself stacks every open window; loading one of those layouts sizes and places them for you.

![The built-in Windowed Genie 5 Starter layout — child windows with their own title bars inside the main window](images/layouts-windowed-starter.png)

*Windowed mode with the built-in **Windowed Genie 5 Starter** layout (window text blanked for privacy).*

![The built-in Windowed Genie 4 Retro layout — Game on the left, Thoughts, Room and Log stacked down the right](images/layouts-windowed-genie4-retro.png)

*The built-in **Windowed Genie 4 Retro** layout.*

- **Switching keeps what you have open.** Windows that are open stay open and closed ones stay closed, in both directions. Going into windowed mode, the windows are tiled where their docked panes were, so a group of stream tabs becomes a row of stream windows. A window you had already placed in windowed mode earlier in the session goes back to that spot.
- **Switching back restores your docked arrangement** from before you entered windowed mode, with any windows you opened or closed in the meantime added or removed. Loading a layout replaces that memory, so after a load you land on the default docked arrangement instead.
- **Windows snap into place**, as in Genie 4. Move or resize a window to within 15 pixels of the edge of the workspace, or of the facing edge of a window beside it, and it lands exactly against it, so windows tile edge to edge without careful dragging. A resize moves only the edge you drag. Loading a layout never snaps anything: windows go exactly where the layout saved them.
- **Child windows stay inside the main window.** They can't be dragged or floated out of it. A panel you last had floating in docked mode opens as a child window while windowed mode is on.
- **Right-click inside a window for its menu**, as in Genie 4 and in docked mode: **Clear**, **Time Stamp**, **Name List Only**, **Close Window**, and the rest of what that window supports (Copy, Copy All, Save As…, Find…, Pause Scrolling, and so on). Right-clicking the title bar still gives the window-management menu.

## Related

- [The Interface](The-Interface) — a tour of every panel and the bottom strips.
- [The Mapper](Mapper) — the panel you're most likely to be dragging.
- [Configuration & Rules](Configuration) — per-window fonts and the "also show in Main" stream toggles.
