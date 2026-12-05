# Notes for coding agents: "two worlds" fork

> MODIFIED: this repository is a modified version of Barotrauma (© Undertow Games / FakeFish), for non-commercial use under the Barotrauma EULA. This file is not part of the original source.

Branch `two-worlds/main` of Krisscut/Barotrauma: edit the campaign submarine with the real submarine editor during a live round. Start by reading:
- `docs/two-worlds/HANDOFF.md`: goal, status, next steps and **rules** (no behaviour change without a shipyard session, `// MODIFIED (two worlds): ...` markers, static inventory, no DLC/Steam/DRM changes, never push to `upstream`, Krisscut identity);
- `docs/two-worlds/conventions.md`;
- the latest playtest reports, `docs/two-worlds/playtest/WAVE5-MERGE-RESULTS.md`, `docs/two-worlds/playtest/T75-T50-RESULTS.md` and `docs/two-worlds/playtest/WAVE4-RESULTS.md`.

## Build and test on Windows

```powershell
dotnet build Barotrauma\BarotraumaClient\WindowsClient.csproj -c Release -p:Platform=x64
dotnet test Barotrauma\BarotraumaTest\WindowsTest.csproj -c Release -p:Platform=x64 --filter "FullyQualifiedName!~TestLidgren"
```

- Client and test builds need `-p:Platform=x64` (same output folder): without it the client's OpenAL bindings have no `OpenAlDll` and fail to compile. From Git Bash, write `-p:`, not `/p:` (taken for a path).
- Close the game before building: the running exe locks the DLLs.
- The client is built to `Barotrauma\bin\ReleaseWindows\net8.0\`. It needs the Steam install's `Content` folder copied next to it. For Home & Harbor, also copy the DLC's `Content` to `DLC\Home & Harbor\Content` there.
- `StaticWorldStateTests.EveryStaticFieldIsClassified` fails on any static field missing from `docs/two-worlds/static-inventory.csv`, including platform-only ones (two Windows-only OpenAL statics were found this way).
- `scripts/two-worlds/verify.sh` uses the Linux project files. On Windows, build the `Windows*.csproj` files directly.

## Reaching the test state fast

```powershell
Barotrauma.exe -skipintro -shipyardkeepdlc -shipyardautoload "Save 5" -shipyardautorun "shipyard status;shipyard"
```

- `-shipyardautoload ["save"]` skips the "press any key" waits and loads that single player save (the newest without a name).
- `-shipyardautorun "cmd;cmd"` runs console commands once the round is on screen.
- `-shipyardkeepdlc` keeps the rebuilt DLC enabled. Without it, every rebuild changes the DLC DLL's MD5, `approvedassemblies.xml` no longer matches, and the game disables Home & Harbor at startup behind a "custom code" prompt.
- All three are in `ClientSource/Shipyard/ShipyardAutoload.cs` and are inert without the arguments.
- Console diagnostics:
  - `shipyard status`: entity, item, character, hull, submarine, physics-body and light counts per world;
  - `shipyard mouse`: after 3 s, shows what has `GUI.MouseOn` and every component under the cursor. Use it when a UI does not react to clicks.

## Driving the game with computer use

- The game ignores instant inputs. For clicks use mouse_move, wait 0.3, left_mouse_down, wait 0.3, left_mouse_up. For keys (F3, Return, E, WASD) use `hold_key` for about 0.15-0.2 s. Plain `key` presses are often lost.
- Text typed with `type` works once the console has focus.
- Right-clicks: the instant `right_click` is ignored too. Move the mouse there, then send a slow one from PowerShell with `mouse_event` (`8` = right down, wait 300 ms, `16` = right up) through `Add-Type`.
- When the editor opens, the open console loses keyboard focus: press F3 twice.
- A new campaign starts with an NPC conversation that blocks character movement (`ConversationAction.IsDialogOpen`). Click each reply line until the box closes before testing movement.
- Close the game with `(Get-Process Barotrauma).CloseMainWindow()`. A force-kill is reported as a crash at the next launch.

## Windows shell pitfalls

- Windows PowerShell 5.1 splits a here-string passed to a native exe at embedded double quotes. Write commit messages to a file and use `git commit -F <file>`.
- A shell opened before Git was installed needs `$env:Path += ";C:\Program Files\Git\cmd"`.
- The clone is blobless (`--filter=blob:none`): checking out old commits fetches file contents on demand.
