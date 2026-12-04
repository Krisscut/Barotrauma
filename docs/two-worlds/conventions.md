# "Two worlds" fork: conventions

> MODIFIED: this repository is a modified version of Barotrauma (© Undertow Games / FakeFish), for non-commercial use under the Barotrauma EULA. It is not the original software.

## Goal

Let several worlds exist at the same time in one process: typically the world of a running round and a submarine-editor world. All world state lives in `WorldContext`. The static accessors of the game redirect to `WorldContext.Current`.

## `WorldContext` API

```csharp
WorldContext.Default            // the context used when none was entered on this thread
WorldContext.Current            // the context of the current thread (falls back to Default)
using (WorldContext.Enter(ctx)) // makes ctx current on this thread until disposed
ctx.Kind                        // Game / Editor / Test
```

Until wave 4, only `Default` exists, and its `Kind` is derived from the selected screen exactly like the original game (`Screen.Selected is SubEditorScreen` gives `Editor`).

## How to move a static into the context (waves 1 and 2)

1. Add the state to `WorldContext` in **your task's own partial file**, `Barotrauma/BarotraumaShared/SharedSource/Map/WorldContext/WorldContext.<Domain>.cs`. For client-only or server-only state, use `BarotraumaClient/ClientSource/Map/WorldContext/` or `BarotraumaServer/ServerSource/Map/WorldContext/`. Never edit another task's partial file.
2. Replace the static field by a static property with **the same name, type and visibility**:
   ```csharp
   // before
   public static readonly List<Item> ItemList = new List<Item>();
   // after
   public static List<Item> ItemList => WorldContext.Current.Items;
   ```
   - The type must stay identical (no `IReadOnlyList` instead of `List`), so call sites compile unchanged.
   - A field that was assigned (not readonly) gets a setter that writes into the context.
   - Keep the original initializer in the context (same capacity, same comparer...).
3. **Do not touch call sites.** If a call site does not compile anymore (e.g. `ref`, `out`, `Interlocked`), stop and report it.
4. Mark each moved member with a comment: `// MODIFIED (two worlds): moved to WorldContext.<Domain>`.
5. Update the inventory (`docs/two-worlds/static-inventory.csv`): set `status` to `moved` for the lines you moved.

## Rules for every task

- **No behavior change** in waves 1 to 3. One context only, and the game must behave exactly as before.
- Touch only the files allowed by the task card.
- No reformatting, no renaming, no "while I'm here" fixes.
- Every new file starts with `// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.`
- Keep the DLC ownership checks and Steam integration untouched (EULA).
- When in doubt, stop and write the question in your report (`docs/two-worlds/reports/<task>.md`).

## Validation

```bash
scripts/two-worlds/verify.sh --scope docs/two-worlds/scopes/<task>.txt          # full
scripts/two-worlds/verify.sh --scope docs/two-worlds/scopes/<task>.txt --no-tests
```

The scope file lists the globs of files the task may change.
