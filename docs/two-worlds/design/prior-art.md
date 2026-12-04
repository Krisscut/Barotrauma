# Prior art: multiplayer submarine editing

Looked at on 4 December 2026, before wave 4. Neither project edits the submarine **during a campaign round**; both open a separate editing session. Their ideas are still useful for waves 5 and 6.

## Upstream PR FakeFishGames/Barotrauma#16938, "Collaborative SubEditor"

- Author: girlyguppy, with Copilot. February 2026. Not merged at the time of reading.
- Fetched with `git fetch upstream pull/16938/head:refs/remotes/upstream/pr-16938`.
- Approach: a dedicated server started in a "sub editor" mode; clients join it and edit the same submarine.
- Sync: diff-based entity sync (changes are sent as entity diffs, not as editor commands).
- About 40 follow-up commits fix wire and connection sync, which shows that wiring is the hardest part to replicate.
- Also has entity locking, other players' cursors and per-user permissions.

## Workshop mod 3761719468, "MultiplayerSubEditor"

- Author: 永恒eternal. About 3,600 subscribers, updated 2 December 2026.
- Built on LuaCs: patches the game at runtime instead of forking it.
- A separate lobby mode for editing; the host starts and ends the editing round (ManageRound).
- A manual "sync" button resends the whole submarine.

## What to borrow

| Idea | For |
|---|---|
| Lock on the entity a player is changing | T65 |
| Other players' cursors and selections | T65 |
| Per-player permissions (who may edit, who may validate) | T51, T52 |
| Full resync of the plan when clients disagree (the mod's button, done automatically) | T62 (state hash, then snapshot) |
| Expect most sync bugs in wiring and connections | T61c, T63 |

Differences from this fork: here the editor runs **inside** the campaign round, in its own world (`WorldContext`), and wave 6 plans lockstep replication of editor commands (the server numbers and relays them) rather than entity diffs.
