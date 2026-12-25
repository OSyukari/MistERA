# OcgCore — patched ygopro-core for Mist Era

Spike build of the duel engine described in `Docs/OCG/Plan_OcgCoreMigration.md`.

## Contents

| Path | What |
|---|---|
| `core/` | `Fluorohydride/ygopro-core` @ `5b97f8c` (2026-11-26, MIT) + arena patch |
| `lua/` | Lua 5.4.7 sources (MIT, license at the end of `lua.h`) |
| `arena.patch` | Diff of the changed / added `core/` files against upstream (13 files). Re-apply after updating upstream. |
| `lua_det.h` | Forced-include for Lua: fixed string-hash seed, so `pairs` order is deterministic |
| `build.cmd` | MSVC build → `build/ocgcore.dll` (+ `build/build_id.txt`) |
| `core/inspection.cpp` | Read-only card, activation and chain metadata exported by `inspect_effects_v1` |
| `test_inspection.py` | Regression tests for the isolated plugin, including unchanged arena snapshots |
| `build_id.ps1` | Computes the automatic build id (hash of sources + flags) |
| `msvcenv.cmd` | Compiler / SDK paths for this machine (`vcvars64.bat` fails here: `vswhere.exe` not found) |
| `export_cdb.py` | Exports card stats from a `cards.cdb` to `cards.bin` for the harness |

Card scripts are not stored here. They come from `Fluorohydride/ygopro-scripts` (GPL-2.0); the spike used
commit `032545d` (2026-11-29). Keep core and scripts updated together.

## Arena patch (what differs from upstream)

- `arena.h/.cpp` — per-duel memory region (reserve 512 MB, commit in 4 MB steps), size-class free lists inside the
  region. Module-local `operator new/delete` route to a thread-local current arena.
- `interpreter.cpp` — Lua state created with `lua_newstate(arena_lua_alloc, arena)`.
- `ocgapi.cpp` — every API entry point runs inside its duel's arena; `duel_set` behind a mutex; `end_duel` releases
  the region; new exports `snapshot_size`, `snapshot_save`, `snapshot_load`, and `state_save`, `state_load`,
  `state_free`: in-core snapshots that share unchanged memory pages (Windows write watch), used by the bot search.
- `duel.h` — `arena_host* arena` field.

## Win interception (dark duel / boss revival)

- Lua: `Duel.SetWinIntercept(enabled)` (`libduel.cpp`, `scriptlib.h`).
- While enabled, the win check (`processor.cpp`, `adjust_step` case 1 — LP 0, deck-out and `Duel.Win` all pass
  through it) emits `MSG_WIN_INTERCEPTED` (181: winner u8, reason u8, `common.h`) once per new win state and the
  duel continues. State in `field.h` (`core.win_intercept`, `core.win_reported`).

## Stage events and host reads (`libmistera.cpp`)

| Lua | Effect |
|---|---|
| `Stage.Notify(id [, player [, ints...]])` | Writes `MSG_STAGE_NOTIFY` (182) into the message stream, ordered with every other message. Action contexts only. |
| `Stage.Ask(player, id, options, botDefault [, ints...])` → index | Prompt `MSG_STAGE_ASK` (183), pauses like `Duel.SelectOption` (`playerop.cpp` `select_option` writes it when `core.stage_ask` is set). Effect operations only. |
| `Era.Get(key [, player [, code]])` → integer | Synchronous host read through `set_era_reader` (`ocgapi`). Usable in conditions and filters. |

## Determinism note and build id

Game results depend on memory layout (most likely Lua tables keyed by cards/effects iterate in address order).
Same core build + same inputs → identical games (snapshot and thread tests). A different core build can play a
recorded game differently, so replay logs / saved paused duels must record the core build.

The build id is automatic — no version numbers to maintain:
- `build_id.ps1` hashes `core/*.cpp|h`, `lua/*.c|h`, `lua_det.h` and the compiler flags (SHA-256, first 16 hex,
  line endings normalized). `build.cmd` bakes it in as `OCGCORE_BUILD_ID` and writes `build/build_id.txt`.
- Export `const char* get_core_build_id()`. Same sources → same id on every rebuild; any change (a new rule, a
  struct field, a flag) → new id. Not a build date, so rebuilding unchanged code never invalidates saves.
- The id is a diagnostic label. Saved paused duels are validated by outcome (board fingerprint after replay),
  not by hashing scripts — see `Docs/OCG/Plan_OcgCoreMigration.md`, "Saving a paused duel to disk".

Not handled yet: WebGL (module-local `operator new` does not hold when linked into the IL2CPP binary).

## Build

1. Edit `msvcenv.cmd` if MSVC / Windows SDK live elsewhere.
2. Run `build.cmd`, or in Unity **Tools → OCG → Build Core DLL** (runs it in the background, logs to the Console).
   Output: `build/ocgcore.dll`, deployed to `Assets/Plugins/x86_64/ocgcore.dll`. Unity never unloads a native
   plugin once a duel or test has used it: if the copy is locked, the menu writes `build/deploy.pending` and the
   new DLL is copied in at the next editor start (`Assets/Editor/OcgCoreBuildMenu.cs`), so build → restart Unity.

Built binaries are not tracked by git (`Assets/Plugins` and `build/` are ignored). A fresh checkout must run
`build.cmd` before the duel engine works. Release builds copy the DLL into the Demo build (step added when the
Demo packaging gets there).

For an isolated native check from the checkout root, run `Tools/OcgCore/build.cmd isolated`
then `python -B Tools/OcgCore/test_inspection.py` with 64-bit Python. This builds into the sibling
`MistEra_workspace/OcgInspectionBuild` and skips Unity deployment. The test requires the local OcgScripts mod.
Keep the inspection record layout synchronized with `OcgInspection.cs`. Inspection reads the currently paused
duel without invoking Lua callbacks. Script-dependent protections are reported as conditional.

Game data used by the Unity side: `Data/OcgScripts/` (upstream scripts, GPL-2.0, LICENSE inside) and
`Data/OcgCards/cards.json` (card stats exported from a `cards.cdb` `datas` table).

## Harness

`Tools/OcgHarness` (.NET 11 console app) drives the DLL:

```
cd Tools/OcgCore && python export_cdb.py <workdir>/cards.bin
git clone https://github.com/Fluorohydride/ygopro-scripts <workdir>/ygopro-scripts
dotnet run -c Release --project Tools/OcgHarness -- <workdir> playout 100
dotnet run -c Release --project Tools/OcgHarness -- <workdir> snapshot 200
dotnet run -c Release --project Tools/OcgHarness -- <workdir> threads 80
dotnet run -c Release --project Tools/OcgHarness -- <workdir> stage 60
dotnet run -c Release --project Tools/OcgHarness -- <workdir> wins 60
```

Test stage scripts live in `Tools/OcgHarness/stages/`.

`<workdir>` must contain `cards.bin` and `ygopro-scripts/`. Decks are read from
`D:\Game\MDPro3\Data\Windbot\Decks` (hard-coded in `Program.cs`).
