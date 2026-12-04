# Wave 4 playtest checklist: in-round submarine editor

For a player who knows Barotrauma. Single player only. Do the steps in order. Each step says what you should see. Write down anything that differs.

Known limits, so you are not surprised:
- Saving writes a .sub file as usual. Nothing is applied to the campaign yet. Use "save as" with a new name.
- Sounds are muted while the editor is open (original editor behavior), so the round is silent while editing.
- The round keeps running while you edit, but it is not drawn. Your character there does nothing, so keep it somewhere safe before opening the editor.

## 1. Preparation

1. Start a single player campaign round (or a sandbox round). Wait until you are in the game and your character is on the submarine.
   - Expected: the normal game screen with the HUD.
2. Press F3 to open the console. If commands are refused, type `enablecheats` and press Enter.
   - Expected: the console opens. Enabling cheats disables achievements for this session.
3. Type `shipyard status` and press Enter.
   - Expected: the first line says "Shipyard session open: no". There is one "Default world" line with kind Game, and a count line with entities, items, characters, hulls, submarines, physics bodies and light sources. Note these numbers.

## 2. Open the editor

1. Type `shipyard` and press Enter.
   - Expected: the submarine editor opens and shows your current submarine (same layout, same name).
2. Type `shipyard status`.
   - Expected: "Shipyard session open: yes". Two world lines appear: "Round world" (kind Game) and "Editor world" (kind Editor). The counts for the round world match the numbers from step 1.
   - The editor world has the submarine's items, hulls and submarines, and its own light sources. Its character count is small (the editor has no crew).

## 3. While editing: the round keeps running

1. Before you open the editor, note your character's position, or an AI crewmate's position, or a timer you can see. Then open the editor with `shipyard` (step 2).
2. While the editor is open, press W, A, S, D.
   - Expected: your character does not move, the round's camera does not move, and the item HUDs of the round (for example a terminal you had open) do not react. If any of these react, report it.
3. Close the editor with `shipyard close` (step 5), then compare the position or timer with your note.
   - Expected: the round went on while the editor was open (the timer advanced, or the crewmate moved). The character is where the round put it, not frozen at the old place.

## 4. Editing does not change the round

1. In the editor, move a wall, add a wall, add an item (for example a lamp), delete an item, and wire two items together.
   - Expected: each action works as in the normal submarine editor.
2. Close the editor (step 5). Look at the round's submarine.
   - Expected: the submarine in the round is unchanged. Your edits are not in the round. (This is expected in wave 4.)
3. Type `shipyard status` after closing.
   - Expected: "Shipyard session open: no" and only the Default world line. The counts match step 1, not the editor's counts.

## 5. Close the editor

1. Open the editor (`shipyard`). Click the "back" button.
   - Expected: you return to the round. The camera follows your character again. The HUD is shown. Sounds are back. Your controls (moving, using items, opening the menu) work.
2. Open the editor again and close it with `shipyard close` in the console.
   - Expected: the same as in 1.

## 6. Open and close several times (no leaks)

1. Note the `shipyard status` output (counts for "Default world" with no session open).
2. Open and close the editor five times, using both the back button and `shipyard close`.
3. Run `shipyard status` again after the last close.
   - Expected: the counts are the same as in step 6.1. They do not grow. The editor world is gone after closing (no "Editor world" line).
4. If the game starts to slow down or crash during these steps, note the step number and report it (section 9).

## 7. Test from the editor

The test runs in a third world: the round keeps running in the background, and the editor's design is left alone.

1. Open the editor, make a visible change (step 4.1), and click "Test".
   - Expected: a test round starts with the edited submarine (with an outpost around it for outpost modules). A crew spawns and the controls work. Your campaign character is not there.
2. Press Esc during the test.
   - Expected: the menu shows "Return to editor", not the campaign's pause menu (no retry or save). Click it.
   - Expected: you are back in the editor. The design is exactly as before the test, unsaved changes included. The camera is re-centered on the submarine and the undo history is cleared (both as in the original editor).
3. Run `shipyard status` during a test, and after the test.
   - Expected: during the test there is a third "Test world" line; after the test it is gone.
4. Test three times in a row.
   - Expected: no error in the console about light managers or sounds, and the counts of `shipyard status` do not grow.
5. Start a test, then type `shipyard close` while it runs.
   - Expected: no crash. The test ends, the editor closes, and you are back in the round.
6. Start a test, then use "Quit to main menu" from the test's pause menu, if it offers one (otherwise from the console: `shipyard close`, then quit normally).
   - Expected: no crash, the main menu appears.
7. After closing the shipyard, check the campaign round carefully.
   - Expected: the HUD works, the camera follows your character, lights and sounds work. Injure a character (or check one that was already hurt): afflictions still have their effects (bleeding, pain, health bar changes).

Known limits of the test:
- Some GUI state is shared with the round: hints, objectives, the tab menu and some message boxes may be cleared when the test ends.
- Sounds of the round can be heard during the test if they are close to the camera.
- A campaign event that changes the screen (end of round, death of your character) while the editor or a test is open is not handled yet. Avoid it, or report what happens.

## 8. Regression checks (no shipyard session)

These must work exactly as in the original game.

1. Main menu submarine editor: open it from the main menu, load a submarine, change something, press "Test", come back, and leave with "Back" to the main menu.
   - Expected: each step works, the design is intact, and the main menu comes back.
2. A normal round: start a round, play for a few minutes (move, fight, use items, open the menu).
   - Expected: nothing is different from before.
3. If you can, a multiplayer round (host or join a short one).
   - Expected: nothing is different. Typing `shipyard` in multiplayer should print an error ("only available in single player for now").

## 9. What to send back when something goes wrong

- The console output of `shipyard status` before and after the problem (copy the text, do not screenshot if you can copy).
- The step numbers you were on, and what you did.
- The game's crash report, if the game crashed (the crash report file or the popup text). Send the file as it is.
- A short sentence about what you expected and what you saw.
