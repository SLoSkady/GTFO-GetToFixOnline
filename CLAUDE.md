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

## Code conventions
- C# comments in Russian, one header comment per class; commits in English with the attribution line from the system reminder.
