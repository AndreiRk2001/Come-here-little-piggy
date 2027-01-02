# Tools/dev: test helpers for the Unity Editor

These are NOT part of the game (they sit outside `Assets`, so Unity does not compile them). They drive the open Editor through the `unity` CLI.

| File | What it does |
|---|---|
| `start-test.ps1` | Saves the scene, starts a clean 4-player scenario, and chooses the characters (see the header for `-Roles` and `-NoChoose`) |
| `reload-clones.ps1` | Makes Play Mode clones (Player 2-4) open the latest saved scene; run after scene edits, before starting |
| `save-scene.cs` | Saves the open scene (run before any Play) |
| `status.cs`, `lobby-status.cs` | Network status, lobby started or not |
| `join.cs` | On a clone: joins the host if it is not connected yet (used by `start-test.ps1`) |
| `choose-character.template.cs` | Sets a client's character (replace `__CID__`, `__VAL__`) |
| `select-slot.template.cs`, `give.template.cs` | Select a hotbar slot, add resources (host window) |

Run an eval file: `unity command eval --file <absolute path>.cs --result-only`.
Eval files are C# statements (top-level code) with an absolute path; `??` on Unity objects is wrong.
In-game helpers: press L (Creative Mode) for infinite resources and the buttons SKIP DAY, SKIP NIGHT, LAST 20 s, PERK CARDS, WOLF -50 HP, STUN WOLF 1 s (top-left).

- `quiet-unity.ps1`: moves the loading windows of the Player 2/3/4 editors to the second monitor and gives the focus back; start it once, it ends when Unity closes.
