# GTFO: GetToFixOnline — working notes for Claude

Mod setup for a GTFO duo (no bots, private lobbies): sync/projectile/melee fixes plus our own pack **DuoArsenal**
on top of Arsenality. User: SLoSkady (beginner). Talk Russian, short, explain what and why.

## Where things are
- r2modman profiles: `%APPDATA%\r2modmanPlus-local\GTFO\profiles\`
  - `Default` — the user's own profile. **Never change it.** Source of the copies below.
  - `DuoArsenal` — profile to play in. `DuoArsenal-Dev` — same plus test tools.
- Game: `E:\SteamLibrary\steamapps\common\GTFO`. Saves/settings: `%USERPROFILE%\AppData\LocalLow\10 Chambers Collective\GTFO`.
- `.work/` (git-ignored) — backups, downloads, datablock dumps, tools, logs, screenshots.
- `docs/ru/` — reports, decisions, checklists for the user. Python is `py -3` (`python` is a Windows stub).

## Rules from the user
- Back up a profile before changing it. Edit files only while the game is closed: BepInEx rewrites configs on exit.
- Do not edit files of other mods in place. Everything of ours is a separate local mod; if a change is unavoidable,
  work on our own copy or keep a backup so that it can be rolled back.
- Never invent datablock fields or mod parameters: take them from the dump, templates and documentation.
- The second player must have the same mods in the same versions: keep the list in `docs/ru` up to date.
- Never publish on Thunderstore without consent. GitHub Releases with the zip are allowed.
- The viewmodel slider (`Projects\ViewmodelOffset`) is a separate project: do not mix.
- Errors: look at `BepInEx\LogOutput.log` of the profile first.
- No game dumps and no assets of other mods in the repository.

## Build and test
- `py -3 -I tools/build_pack.py [--dev]`: data + plugin + zip, installs into both profiles (`--dev`: only the test one). Then `tools/balance.py`
  (all goals must say ok) and `tools/concepts.py` (rewrites `docs/ru/02-arsenal.md`), `tools/mod_list.py` (table in `04-friend.md`).
- `py -3 -I tools/friend_pack.py`: one archive for the second player (mod list `.r2z`, our zip, instructions from `tools/friend_readme.txt`)
  in `.work/release`. Needs one start of the profile `DuoArsenal` with the new version.
- Sources are `data/guns|melee|gadgets/*.json`; ids 47100-47199, a gun keeps its concept number (7 and 16 = 47107 removed, 47130 Volta).
- Own 3D models: recipes in `data/models`, `tools/models.py fetch|list|look|build` with `.work/tools/pyenv/Scripts/python.exe -X utf8` -> `.work/models/built/*.dam`
  (not in git, only in the release zip). Loaded by `Models.cs`. Guide for the user: `docs/ru/06-models.md`. Only CC0 / CC BY, authors go to `pack/CREDITS.md` by themselves.
- Test launch: `py -3 -I tools/run_game.py DuoArsenal-Dev --bench` in the background (window, silent, settings put back on exit), then
  `py -3 -I tools/bench/bench.py tools/bench/scripts/<script>.cs --timeout 60 -- args`: `lobby`, `drop` (repeat until ok), `range`, `fire`, `effects`,
  `bolts` (all bolts of the crossbow), `partner_bolts`, `flames`, `gadgets`, `lure`, `hook`, `walls` (enemy hits through walls, arguments at its top), `melee`, `view`, `third`, `partner_fire`, `second_player`, `sounds`, `abort` (back to the lobby, then `drop` for a second level), `quit`. One script at a time: they share the player.
- The user tests with `tools/dev.cmd`. New version: raise it in `pack/manifest.json`, write `pack/CHANGELOG.md`, build, GitHub release with the zip.

## Traps already found
- MTFO reads only one GameData folder (Arsenality's): never name our files `GameData_*.json`. Blocks are added in memory by the plugin.
- r2modman flattens folders of a zip that it does not know: everything of ours stays under `plugins/` in the zip.
- Harmony calls patch methods named `Prepare`, `Cleanup`, `TargetMethod` itself: never use these names.
- Magazine part 3 multiplies clip and reload. Muzzle flash blocks 26-28 are empty and log an error, no flash block at all breaks the gun
  in the partner's hands: use a real one plus `"own": {"kind": "noflash"}`.
- EWC `ThickBullet` with `HitSizeFriendly` loses the shot when the partner stands inside the shooter: use `Projectile` instead.
- Doors take damage by the kind of hit, not by the number of the weapon (`Breach.cs`).
- The game merges methods with the same machine code (all `BarrierDamage.IDamageable_*Damage` are one): a patch on one of them catches all.
  Before patching a very short method check that its address is its own.
- A C# delegate that returns a string (`m_updateInteractionMessage`) crashed the game: set `InteractionMessage` instead.
- Things on the floor are removed with `ItemReplicationManager.DeSpawn` on the host. `Object.Destroy` breaks the level snapshots.
- The NavMesh also covers scenery nobody can reach (17 m up). A landing spot must pass `NavMesh.CalculatePath` == `PathComplete`:
  closed doors cut the path, so this also stops skipping locked zones.
- An enemy led by our own code needs `m_navMeshAgent.isStopped = false` when it is released, or it stands there forever.
- A bot with its AI switched off is never downed, and a walking bot sets off mines: both once looked like broken gadgets.
- `AIG_CourseNode.GetEnemiesInNodes(node, 1, list)` looks only into the same room, 2 adds the neighbours.
- A ray that starts inside a solid collider does not see it: look for walls with `Physics.Linecast` in both directions (`FairHits.cs`).
- `CharacterController.bounds` is wider than what enemy shots really hit (0.80 m against 0.60 m): measure such things by shooting.
- The user's crouch key is a toggle: in bench scripts use `World.Crouch(bool)`, a held key leaves the player crouching.
- `dotnet build` past `build_pack.py` leaves `src/DuoArsenal/obj` and the next build fails with CS0579: delete that folder.
- ToolBugFix, already in the profiles, contains DoorEnemyFixUpdated (deprecated) and BioScannerFix: do not add them.
- Test runs have the volume at 0 and the sound engine drops silent voices: a sound that "does not play" there proves nothing.
  Audio set 28 (flare gun) is empty, a gun with it is mute.

- EWC live edit: `DataAPI.ReadDirectory(folder, false)` rereads weapon properties in the running game, own numbers and blocks can be changed by reflection:
  tune first, write into the files afterwards. A restart costs three minutes.
- No gun fires while the player is in the air. EWC `Push` upwards therefore blocks shooting: `Recoil.cs` lifts the player only for shots at the floor.
- Several pellets per shot need `BaseItem` 110, 108 and 109 fire one. `ShellCasing` may be left out: no casing flies.
- EWC projectiles are pooled and shared by all guns: whatever is changed on one must be changed back (`Shots.cs`).
- The game kept a cut flamethrower: `Fx_BurningEffect` and `BurnableSkinnedMesh` on every enemy (`Flames.cs`). Engine functions stripped from the game
  can still be called with `IL2CPP.ResolveICall`.
- Never end a test expedition as a success (`TryEndPlaying` with 2, `ExpeditionSuccess`): the game reports it to its server and the user's
  progress counts it. `abort.cs` sends 0.
- Checkpoint test: `CheckpointManager.StoreCheckpoint` + `SNet.Capture.CaptureGameState(Checkpoint)`, then state `ExpeditionFail` and `ReloadCheckpoint`.

## Code conventions
- C# comments in Russian, one header comment per class; commits in English with the attribution line from the system reminder.
