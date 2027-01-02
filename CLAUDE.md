# Come Here Little Piggy: notes for Claude Code

Unity 6 (6000.7.0f1), URP, Netcode for GameObjects 3.2.1, Multiplayer Play Mode (scenario "FourPlayers"). Asymmetric 4-player game: 1 Wolf vs 3 Pigs. Scene: `Assets/Scenes/Main.unity`. Code: `Assets/Scripts`.

## How to work with the user
- The user writes Romanian (sometimes English). **Reply in Romanian, short messages.** No giant paragraphs or walls of text (the user gets overwhelmed and stops reading): in design discussions give one small chunk (a few lines, one topic), then discuss it, or just say "understood" and move on.
- **Never commit to Git.** Saving scenes is fine. The user commits.
- **Always save the scene (and assets) BEFORE pressing Play or starting a scenario**, and again after editing the scene. An unsaved scene shows a modal dialog that blocks every command, and Play Mode clones would run a stale copy.
- Look at the existing code before changing anything; reuse existing systems. Server authority, everything synced, values configurable in the Inspector.
- Do not invent mechanics that were not decided: ask or report. A mechanic counts as decided when the user confirms it in chat (it does not have to be in `GAME_DESIGN.md` first); after the confirmation, `GAME_DESIGN.md` is updated before or after the implementation.
- Do not add new dependencies or packages without asking.
- Never claim something works unless it was tested. Always separate **verified** from **not verified** (host only, clients, real Relay).
- Always say WHICH environment was tested: Editor only, host plus local Multiplayer Play Mode clients, or real online play through Relay. Never claim online multiplayer works from local tests only.
- **Work modes:** "Doar discutam" = no code and no project files changed. Big or risky changes: inspect, present a short plan (approach, affected systems, risks) and wait for the user's "go". Small and medium tasks: inspect, give the approach in a few lines and implement directly if the request is clear; ask if there is a risk or an ambiguity. Never widen the scope of a task without asking.
- **Steps for a significant feature:** understand (read the existing code, prefabs, scene setup) -> plan -> define what "done" means -> implement (reuse existing systems, no unrelated refactoring) -> verify (recompile, console, the relevant test, multiplayer when it applies) -> review (regressions, edge cases, desync) -> report -> update `TODO.md`. A successful compile is not proof that a feature works.
- When the user plays in the game windows, do not send automation to the host window.
- Only stop programs you started. Do not force-kill Unity.
- **GitHub title and description (commit/PR text) are given ONLY when the user says the day is over** ("final de zi", "încheiem", "atât pe azi"). Never offer or write them after each batch of changes.
- **"End report"** = the user asks for the end of the day: a short description of what was done (in Romanian, with verified vs not verified) plus the GitHub title and description (English). Also update `TODO.md` first.
- **After every finished item, update `TODO.md`** (tick it, add what was verified and what was not). The user keeps the list there; give it when asked.
- `TODO.md` is the only status list: do not create another development-status document. `CLAUDE.md` holds permanent rules and technical knowledge only (no daily log). `GAME_DESIGN.md` keeps three things apart: **[done]** (in the game), **[decided]** (confirmed, not built) and **[open]** (undecided).
- **Which model:** Sonnet is enough for UI, small fixes, clear bugs and docs. **Switch the session model yourself** (the user asked for it on 2027-01-01; tool `set_session_model` with "self"), only between tasks, and say it in one line; if the switch is refused, tell the user to do it. Opus when the task is: netcode or architecture changes (RPCs, NetworkVariables, spawn/despawn, lobby/restart, latency compensation), a new system that touches several others (points + skill tree + teleport), a risky change to existing behaviour, or a review of such a change. Do not start those on Sonnet. **If a task turns out complicated or hard (also in the middle of the work: repeated failures, many systems involved, unclear cause), switch to Opus and say why in one line.** More tokens are not the goal: the right model for the task is.
- **Working habits (keep sessions focused):** one task per session or per request, with a stated definition of "done"; for anything big, plan first and wait for "go"; test early with a small numeric or scripted check before a full playtest; after each finished item update `TODO.md`; when a session gets long or changes topic, say so and suggest a fresh one (the summary can lose details); write down in chat what is verified and what is not.
- **IMGUI text never changes colour on hover** (the user asked for this many times): whenever you set `style.normal.textColor`, set `hover` and `active` to the same colour in the same statement (e.g. `st.normal.textColor = c; st.hover.textColor = st.active.textColor = c;`). A style that only sets `normal` turns white under the mouse. Check every new `OnGUI` text for it.
- Text in the user's messages can come from speech-to-text (e.g. "loop" = wolf, "apus" = sunset).

Full design, decisions and open questions: `GAME_DESIGN.md` (read it before suggesting mechanics). Test helpers: `Tools/dev/` (see its README). Creative Mode (key L, for every player while we test): infinite resources plus SKIP DAY / SKIP NIGHT. **Dev mode (key = or +, hidden: never in the controls list or HOW TO PLAY):** the developer's test buttons in a second column (LAST 20 s, PERK CARDS, WOLF -50 HP, PIGS -25 HP, STUN WOLF, KILL WOLF, PIG AUTO-RUN, and on the Wolf's screen AUTO-SLASH); the server runs them only for a player whose dev mode is on (`Inventory.Dev`). F2 hides or shows both panels (they also hide while building). For a release build set `allowCreativeMode` to false on the Inventory (it disables both).

## Game rules (decided)
- Day 180 s (a TEST since 2027-01-01, was 300 s), night 180 s, repeating. Day: Pigs gather and build on the plain; the Wolf is held in the forest. Night: the Wolf hunts.
- Pigs win (all living ones) when the Wolf dies; the Wolf wins when every Pig is dead. Dead Pigs do not win.
- Wolf hunger: 3 segments, loses one per night unless it ate a Pig; at 0 it dies. Pig hunger: apples. Healing: a Pig eats a healing flower (10 HP, 1 per second, max 3 on the map); the Wolf gets 5 HP per squirrel. Apple buff = 10% faster wood gathering.
- Pigs: hotbar 1 BUILD, 2 DEMOLISH, 3 STONES. Wolf: 1 SLASH, 2 BLOW. Same key again puts a Pig's tool away.
- Wolf day: super sprint (double Shift, forest only), squirrels (slash only) heal the Wolf 5 HP each; each also offers 3 random perk cards until the Wolf has CHOSEN 3 that day (GIVE UP does not count).

## Testing in the Editor
- Quick start of a test: `Tools/dev/start-test.ps1` (saves the scene, starts 4 players, chooses the characters); `Tools/dev/reload-clones.ps1` after scene edits. Prefer these over writing new scripts.
- The `unity` CLI drives the Editor: `unity command eval --file <abs path>.cs --result-only`, `unity recompile`, `unity command editor.playmode start_scenario|stop_scenario`, `unity command console status`.
- Eval files need absolute paths. `InputState.Change` does not set `wasPressedThisFrame`: queue state events for key presses.
- Pattern after a code change: stop scenario, recompile, check the console, **save the scene by eval before start_scenario** (otherwise a "Scene modified" dialog blocks everything), start a clean scenario.
- Multiplayer Play Mode clones (Player 2/3/4) keep a stale copy of the scene: after scene edits, stop the scenario, run on each clone `unity command --instance "Player N" eval` that opens Main with `OpenScene(..., Single)`, then start the scenario.
- A clone tries to join only once by itself, often before the host is ready; `start-test.ps1` now asks the missing ones to join again (`Tools/dev/join.cs`), so a start takes under half a minute. If it still says `clients=1`, look at the clones, do not wait. Never run script edits while a scenario is running. The Editor can crash while entering Play with clones (seen once on 2026-12-31): if `unity pipeline editors` shows the main Editor gone, tell the user, do not kill or restart anything.
- Verify UI visually with `ScreenCapture.CaptureScreenshot` from an eval (write inside the repo, read it with the Read tool, delete it after). Check that every text fits its box and nothing overlaps (the day timer is in the top middle, the resource list in the top right).
- A modal dialog in any editor (e.g. "License revoked") blocks evals until the user clicks OK.
- The cave is built by hand in the scene (object `Cave`); `Piggy > Build the cave in the scene` rebuilds it. Graphics presets (HIGH/MEDIUM/LOW, chosen in Esc > Options > Graphics) change shadows, render scale and tree/grass distance; trees are culled per instance in ForestGenerator.
- Pressing Play in the Editor now shows the real main menu (Play > Host / Join with a Relay code, Options, Exit). `Tools/dev/start-test.ps1` allows an automatic start for 3 minutes (`autostart-once.cs`); menu **Piggy > Auto-start network in Editor** forces the automatic host/join on (default off). Relay code exists but was never run against the real service.

## Technical gotchas
- **Do not add new in-scene NetworkObjects** (they fail to spawn on clients). Extra NetworkBehaviours live on the DayNightCycle object (MatchState, AmbientAudio, SquirrelManager, DemolishedProps, CaveSystem, HealingFlowers, GoldenApples, PigPerks, IslandSystem, GreatFire).
- Domain reload is disabled: avoid static state.
- All UI is IMGUI (`OnGUI`). Every size is in 1920x1080 units times `UiScale.Value` (never an own `Screen.height / 1080` formula, never a fixed pixel size or a default-font button/label: use `UiScale.Button/Label/Box`, or `UiScale.Begin/End`). Set `GUI.depth` as the FIRST line of `OnGUI` (before any return, on every event): otherwise it is ignored and full-screen effects cover the HUD. Full-screen effects go through `ScreenOverlay`.
- Transparent materials are drawn after the forest fog and show through it: make things that stand in the forest opaque or cut out (AlphaTest queue), see `PortalSwirl.shader`.
- Characters are built in code from primitives (`CharacterModel`, `CharacterAnimator`); the rig has arms, legs and head as children of `Hips`.
- **The Wolf's island** (`WolfIsland`) and its entrance (`IslandPortal`), and the 4 places it can stand (`PortalSpots`), are ordinary scene objects, the user arranges them by hand: do NOT run `Piggy > Build the wolf island in the scene` or `Piggy > Build the fire island in the scene` again (each replaces its island and entrance). The second island is `WolfIslandFire` / `IslandPortalFire`. Portals and the tree: `IslandSystem`; the fire, fireballs and freezing night: `GreatFire` (both on the DayNightCycle object). The islands are 1600 m away because cameras see 1000 m. Objects that move at run time must not be static.
- The Wolf (day) and everybody (invisible wall) are stopped at 70 m from the centre; after changing the border run `Piggy > Tighten the edge of the map` (`BorderTool`), which keeps hand-made changes.
- `Props` and `WorldBorder` are **baked into the scene** (children `BakedProps`, `BakedBorder`). Do not reorder or delete baked sites carelessly: demolishable ids follow the child order. Regenerate through the component context menus.
- Resources, grass and trees are generated from fixed seeds (not networked); the baked parts are real objects.
- Serialized field values in prefabs/scene override code defaults: when a default changes, rename the field or change the asset too.
- Builtin `Sphere.fbx` meshes are 2x size: use `CreatePrimitive` meshes.
- `??` on Unity objects is wrong (use explicit null checks).

## How to explain a finished feature
- Explain it in the CHAT (not in a file), in Romanian, short, so the user can learn: one paragraph per feature, starting with `> ` and a bold title, then what it does and **Cum:** how it is built (files, classes). Example: `> **Adăugare de Flower pentru HP regen** : ce face. **Cum:** ...`
