# Live Walk — 5.2.0-beta.1

A live walk is one sitting with a test build, logged in to the game, following the steps in order. Each step says what to do and what to expect. It takes about 30 minutes and is the quickest way to help test a pre-release.

This page always holds the walk for the pre-release that is out for testing. This one is for **5.2.0-beta.1**, the first test build of 5.2.0, which is due on **Wednesday 13 January**.

**You need:** a character you can log in, standing in a room the mapper knows, and a few minutes somewhere safe. Part 6 saves layouts; note your default layout in **Layout ▸ Manage Layouts…** first if you want to set it back.

**If a step does not match its Expect:** note the step number and carry on. One odd step does not spoil the rest. Report what you found on the [Test v5.2.0-beta.1](https://github.com/GenieClient/Genie5/issues/642) issue, with the step number.

## 1. Get the build (2 min)

1. **Help ▸ Check for Updates**, set **Channel** to **beta**, then **Check** and **Update and Restart**. **Expect:** Genie restarts. (Installs on the stable channel are not offered a test build.)
2. **Help ▸ About Genie 5**. **Expect:** `5.2.0-beta.1`.
3. Look at your windows. **Expect:** your layout, profiles and settings as you left them.

## 2. Connect (2 min)

4. Log in the way you normally do. **Expect:** the room, vitals and hands show.
5. Type `look`. **Expect:** a normal room description.

## 3. The mapper (6 min)

6. Walk into a room on the map that has a `go` or `climb` exit, such as a gate or stairs. **Expect:** a `Mapped exits: go gate, …` line. Type `#echo $roomportals`. **Expect:** the same moves joined with `|`.
7. Type `#echo $northid $eastid $southid $westid $upid $downid`. **Expect:** the map ids of the rooms those exits lead to, and `-1` where there is no exit.
8. Type `#echo color is $roomcolor`. **Expect:** `color is` followed by the room's map colour.
9. Walk a few rooms away, type `#echo $roomid` and note the number, then walk back. Type `#mapper path` followed by that id, then `#echo $mapperpath`. **Expect:** the moves to that room, joined with `|`.
10. Type `#edit desttest`, paste these lines and save:

        matchre DEST ^DESTINATION FOUND
        put #goto %1
        matchwait 5
        echo DEST FAILED
        exit
        DEST:
        echo DEST OK $destination

    Type `.desttest` followed by the same id. **Expect:** `DEST OK` and the id, then you walk there.

## 4. Genie 4 scripts (6 min)

11. Type `#edit syntaxtest`, paste these lines and save:

        if ("%1" = "TEST") then {
            echo 1 ELSE-BRACE ok
        } else {
            echo 1 ELSE-BRACE FAIL
        }
        if contains("%1", "aug") then {
            echo 2 ELSE-IF FAIL
        } else if contains("%1", "TES") then {
            echo 2 ELSE-IF ok
        } else {
            echo 2 ELSE-IF FAIL
        }
        var bag tier-2 pouch
        if (%bag != 0) then echo 3 HYPHEN ok
        put exp
        pause 1
        echo 4 LASTCOMMAND $lastcommand
        mif this is a typo
        echo 5 done

12. Type `.syntaxtest TEST`. **Expect:** `1 ELSE-BRACE ok`, `2 ELSE-IF ok`, `3 HYPHEN ok`, your skills, `4 LASTCOMMAND exp`, then a `[script] … 'mif' is not a script command …` line, then `5 done`. No `FAIL` and no `bad condition`. Before this build `} else {` was sent to the game.
13. Type `#var mathtest 5`, then `#math mathtest add 1`, then `#echo $mathtest`. **Expect:** `6`. Type `#unvar mathtest`.

## 5. Scripts stay inside their folders (3 min)

14. Type `#edit sandboxtest`, paste these lines and save. A script runs a `#` command with `put`:

        put #plugin reload
        put #config weblinksafety off
        put #log >..\logtest.txt from a script
        echo sandbox done

15. Type `.sandboxtest`. **Expect:** a `[plugin]` line saying `#plugin reload` was not carried out, a `[config] weblinksafety was not changed` line, a `[#log]` line saying the file is outside the Logs folder, then `sandbox done`. A script can no longer do these three; you still can, by typing them.

## 6. Layouts and windows (8 min)

16. Open **Layout ▸ Save Default Layout**. **Expect:** **For <your character>** and **For All Characters**. Pick **For <your character>**. **Expect:** a `[layout] saved …` line.
17. **Edit ▸ Configuration…**, **Layout ▸ Windows**, **Add**, name it `TestWin`, **Apply**. Type `#echo >TestWin hello`. **Expect:** a new window with `hello` in it.
18. Back in **Layout ▸ Windows**, select `TestWin` and **Remove**. **Expect:** it is gone. Select `Room` and **Remove**. **Expect:** a message that Genie's own windows can only be closed.
19. **Layout ▸ Windowed Mode**. Drag a window close to the edge of the workspace, then close to another window. **Expect:** it lands flush each time. Turn Windowed Mode off again if you don't use it.
20. Maximise Genie. **Layout ▸ Save Sized Default Layout ▸ For <your character>**. **Expect:** a line saying it loads by itself when Genie's window is that size. Restore the window, then maximise it again. **Expect:** a `[layout] loaded …, saved for this window size.` line. (The sized layout is named after your default and the size; delete it in **Manage Layouts…** if you don't want it.)

## 7. Display (4 min)

21. **Display ▸ Theme ▸ Light**, and `look`. **Expect:** the room description, room name, speech and links are readable. Switch back to your theme.
22. Narrow the Vitals window as far as it goes. **Expect:** the bar names stay in full, and the bars get shorter beside them.
23. **Edit ▸ Configuration…**, **Highlights**. **Expect:** a **Sound** box with **Browse…** for each rule. Add a highlight that begins with `Obvious paths`, in a bright colour, and save. Right-click the game window, turn **Time Stamp** on, and `look`. **Expect:** the `Obvious paths:` line is coloured, with the timestamp in front. Turn Time Stamp off and delete the rule.

## 8. Creatures and disconnecting (3 min)

This part disconnects you. Do it last.

24. In a room with a creature and scenery listed after it ("You also see a town guard and a city meeting hall."), type `#echo $monsterlist`. **Expect:** only the creature, without the scenery.
25. **File ▸ Disconnect**. **Expect:** the disconnected line, and no "You have been disconnected" popup: it is now off by default. (`#config disconnectpopup on` brings it back.)

## Done

Thank you. If every step matched, say so on the [Test v5.2.0-beta.1](https://github.com/GenieClient/Genie5/issues/642) issue; it helps to know what was walked and on which system.
