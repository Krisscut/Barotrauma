# Wave 3: replace "which screen?" by "which world?" (read before anything else)

Repository: Barotrauma source (C#, .NET 8), modified "two worlds" fork. Read first `docs/two-worlds/conventions.md`, then `Barotrauma/BarotraumaShared/SharedSource/Map/WorldContext/WorldContext.cs` and `WorldContext.Mode.cs`.

## Why

Soon two worlds will exist at the same time: the round being played and a submarine being edited. The original code decides how entities behave by looking at the **screen** that is displayed: `Screen.Selected == GameMain.SubEditorScreen` means "entities are being edited", `Screen.Selected == GameMain.GameScreen` means "entities are being played". With two worlds, a player can stand in the round while another edits the sub, so "which screen is displayed" no longer tells how a given world must behave. Those checks must ask the **world** instead.

## What to do

Find every check in your files (your scope file lists them):

```bash
grep -nE 'Screen\.Selected\s*(==|!=|is)\s*(GameMain\.)?(SubEditorScreen|GameScreen|NetLobbyScreen|TestScreen)|GameMain\.(SubEditorScreen|GameScreen)\.IsSelected|Screen\.Selected\?*\.IsEditor|IsEditor\b' <file>
```

Classify each one:
- **(a) UI**: the check is about what is drawn or about input/UI on screen (HUD, tooltips, cursor, camera, menus, sounds of the UI, GUI layout, debug drawing, which buttons exist). **Keep it unchanged.**
- **(b) world**: the check is about how the world or its entities behave or are set up (whether items update, whether physics run, whether an entity is created or removed, whether a status effect applies, whether something is synced, how an entity is loaded or saved). **Replace it**:

| original (world meaning) | replacement |
|---|---|
| `Screen.Selected == GameMain.SubEditorScreen`, `Screen.Selected is SubEditorScreen` | `WorldContext.Current.IsBeingEdited` |
| `Screen.Selected != GameMain.SubEditorScreen`, `Screen.Selected is not SubEditorScreen`, `!(Screen.Selected is SubEditorScreen)` | `!WorldContext.Current.IsBeingEdited` |
| `Screen.Selected == GameMain.GameScreen`, `Screen.Selected is GameScreen` | `WorldContext.Current.IsBeingPlayed` |
| `Screen.Selected != GameMain.GameScreen`, `Screen.Selected is not GameScreen` | `!WorldContext.Current.IsBeingPlayed` |

- **(o) orchestrator**: you cannot decide, or the check mixes both meanings, or it uses `NetLobbyScreen`, `TestScreen` or `IsEditor` (any editor screen: character editor, level editor...) with a world meaning. **Do not change it**; explain in the report.

Rules:
- **No behavior change.** The replacements are exactly equivalent while only `WorldContext.Default` exists (its kind is derived from the selected screen). Keep the logic of compound conditions identical (`&&`, `||`, `?:`, early returns, `!`); add parentheses if needed. Only replace the screen comparison itself.
- Some files only exist on one side (client or server): `SubEditorScreen` exists only on the client. In shared files, keep `#if CLIENT` blocks as they are.
- Do not touch anything else: no reformatting, no other refactoring, no renaming. Keep line endings and BOM (check with `file`).
- Mark each replaced line with a short trailing comment: `// MODIFIED (two worlds): world check`.
- Do not touch DLC ownership checks or Steam/DRM code.
- Only touch the files in your scope file. Uses of `GameMain.SubEditorScreen.<member>` (reading editor state such as the selected tool) are not screen checks: do not change them, but list them in your report (useful for wave 4).

## Validation

```bash
scripts/two-worlds/verify.sh --base tw-wave3-base --scope docs/two-worlds/scopes/<task>.txt --no-tests
```
All steps must be `OK` (builds take 10 to 20 minutes, other agents build in parallel: run in the foreground with a 30-minute timeout). Commit on your branch with a message starting `two-worlds <task>:` (do not push, merge, switch branch or change git config).

## Report `docs/two-worlds/reports/<task>.md`

One table with **every** check found, in file order:

`| file:line | original expression | class (a/b/o) | reason (one short sentence) | replacement |`

Then: counts per class, the list of (o) checks with your question, and the `GameMain.SubEditorScreen.<member>` uses you saw. Your final reply: counts, the (o) list, and the verify.sh result.
