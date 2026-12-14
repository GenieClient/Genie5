# Live Walk — 5.1.0-beta.6

A live walk is one sitting with a test build, logged in to the game, following the steps in order. Each step says what to do and what to expect. It takes about 30 minutes and is the quickest way to help test a pre-release.

This page always holds the walk for the pre-release that is out for testing. This one is for **5.1.0-beta.6**, the sixth test build of 5.1.0, which is due on **Saturday 19 December**.

**You need:** a character you can log in, and five minutes somewhere safe to stand. Part 6 needs a plugin in your Plugins folder; skip it if you have none.

**If a step does not match its Expect:** note the step number and carry on. One odd step does not spoil the rest. Report what you found on the [issue tracker](https://github.com/GenieClient/Genie5/issues), with the step number.

## 1. Get the build (2 min)

1. **Help ▸ Check for Updates**, set **Channel** to **beta**, and update. **Expect:** Genie restarts. (Installs on the stable channel are not offered a test build.)
2. **Help ▸ About Genie 5**. **Expect:** `5.1.0-beta.6`.
3. Look at your windows. **Expect:** your layout, profiles and settings as you left them. The vitals bars have the colours they had.

## 2. Connect (2 min)

4. Log in the way you normally do. **Expect:** the room, vitals and hands show.
5. Type `look`. **Expect:** a normal room description.

## 3. A rule you switch off stays off (5 min)

A rule switched off in the Configuration window came back switched on once `#save all` had run.

6. **Edit ▸ Configuration…**, **Triggers** tab. Add a trigger with Pattern `savetest` and Action `#echo fired`, untick **Enabled**, **Save**, **Close**.
7. Type `#trigger`. **Expect:** `savetest` is listed as `(disabled)`.
8. Type `#save all`, then close Genie, start it again and connect.
9. Type `#trigger`. **Expect:** `savetest` is still `(disabled)`.
10. Type `#parse savetest`. **Expect:** nothing is printed.

## 4. A typed line fires a trigger once (2 min)

11. In **Edit ▸ Configuration…**, **Triggers** tab, select `savetest` and switch it on. **Save**, **Close**.
12. Type `#parse savetest`. **Expect:** `fired` is printed once, not twice.
13. Type `#echo savetest`. **Expect:** `savetest` is printed and `fired` is not: a typed `#` command does not set off a trigger.
14. Delete the `savetest` trigger in the Configuration window.

## 5. The mapper (4 min)

15. In the Mapper window, pick a map from the list that your character is not in. **Expect:** that map shows.
16. Type `#mapper reset`. **Expect:** the Mapper goes back to the map you are in and marks your room.
17. Turn on ⏺ **Record**, then walk into a neighbouring zone if one is close. **Expect:** a line in the game window says Record was turned off, and the new map is not changed.

## 6. Plugins at start (2 min, only with a plugin installed)

18. Close Genie and start it again. Do not connect and do not type anything.
19. **Plugins ▸ Reload Plugins**. **Expect:** your plugins reload. It does not answer "connect first". (If one of your saved profiles has a Data folder of its own, a line says the plugins load at the first connect instead. That is expected.)

## 7. Copy, layouts and the title (5 min)

20. Connect. Drag over a few words in the game window and let go. **Expect:** a `copied N chars to clipboard` notice in the corner of the window, and the words paste into another program. (`#config copyonselect off` turns this off; Ctrl+C still copies.)
21. **Layout ▸ Save Layout As…**, type `walktest`, **OK**. Then **Layout ▸ Save Layout As…** again. **Expect:** the name box already says `walktest`. Press **OK**. **Expect:** a question asks whether to replace it. Answer **No**. **Expect:** back at the dialog, name unchanged. **Cancel**.
22. Note which layout is your default in **Layout ▸ Manage Layouts…**, then close it and pick **Layout ▸ Save Default Layout**. **Expect:** a line in the game window says `walktest` was saved as this profile's default, with no dialog. (If you connected without a saved profile, it asks first and sets the global default instead.) Afterwards, set your old default back in **Manage Layouts…** and delete `walktest` there.
23. Look at the title bar. **Expect:** `Connected` and your character. (Step 36 looks at it again after the logout.)

## 8. New in beta.2 to beta.6 (12 min)

24. Type `look`, then `l`, then `l` again, each with Enter. Press **Up-arrow** once. **Expect:** `look`. The one-letter commands were sent but are not in the history. Press **Down-arrow** to clear the box.
25. Type `#layout load default.layout`. **Expect:** a line starting `[layout] loaded` that names your default layout, and the windows arranged as that layout. Before this build it answered `not found`.
26. Open **Layout ▸ Load Layout**. **Expect:** the list ends with **Browse for Layout…**. Pick it and **Cancel** the file dialog. **Expect:** nothing changes.
27. Open **Edit ▸ Configuration…**, go to **Layout**, pick the **Room** window and change its font size; **Apply**. **Expect:** the Room window's text changes size at once. Set it back.
28. Only with a second character: **File ▸ Connect…** and connect to the other character while this one is still in the game. **Expect:** the new character logs in with no `disconnected` line and no "You have been disconnected" popup.
29. Only if you have set a global default layout: close Genie and start it again without connecting. **Expect:** it opens in that layout, windowed if you saved it windowed. Then connect for the last part.
30. New in beta.3. Type `#edit hyphentest`, paste these two lines and save:

        var bag multi-strapped carryall
        if (%bag != 0) then echo HAS BAG

    Type `.hyphentest`. **Expect:** `HAS BAG`. Before this build the hyphen was read as a minus sign and nothing was printed.

31. New in beta.4. Type `#edit periodtest`, paste these two lines and save:

        var magicloop .cax
        if (%magicloop != 0) then echo HAS LOOP

    Type `.periodtest`. **Expect:** `HAS LOOP`, and no `bad condition` line. Before this build the word was read as a number.
32. New in beta.4. Type `#edit configtest`, paste these two lines and save:

        put #config editor notepad
        echo AFTER CONFIG

    Type `.configtest`. **Expect:** a `[config] editor was not changed` line that says only you can set it, then `AFTER CONFIG`. A script can no longer change the settings that start a program. (If your editor did change, set it back with `#config editor`.)

33. New in beta.5. **File ▸ Connect…** and open the **Mode** list. **Expect:** **Headless Lich (detachable client)** and **Lich proxy (Genie 4 style)**, and no **Lich proxy (local)** or **Direct login through Lich**. If you have a profile saved for Lich, pick it: **Expect:** it keeps the mode it had. Close the dialog without connecting.

34. New in beta.6, and only if your profile has a default layout of its own (it has the star in **Layout ▸ Manage Layouts…**). Rename that layout there, say from `Hunting` to `Camp`, and close the dialog. Pick **Layout ▸ Save Default Layout**. **Expect:** `[layout] saved 'Camp' as this profile's default.`, and no new layout called `Default` in Manage Layouts. Rename it back if you like.

## 9. A script that logs out (3 min)

This step logs your character out. Do it last.

35. Type `#edit quittest`, paste these four lines and save:

        put quit
        put exit
        pause 2
        put #echo AFTER QUIT

36. Type `.quittest`. **Expect:** your character logs out, and `AFTER QUIT` is printed about two seconds later. Before this build the script stopped at `put exit` and never printed it. The title bar now reads `Disconnected` followed by your character and account.

## Done

Thank you. If every step matched, say so on the pinned **Test v5.1.0-beta.6** issue; it helps to know what was walked and on which system.
