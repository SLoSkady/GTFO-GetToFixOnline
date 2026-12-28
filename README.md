# GTFO: GetToFixOnline

A mod setup for playing **GTFO** as a duo without bots, in private lobbies. Two parts:

1. **Fixes**: a checked list of community mods that repair enemy sync, shooter projectiles and melee hits.
2. **DuoArsenal**: our own pack of 13 guns, 2 melee weapons and 8 gadgets that is added on top of
   [Arsenality](https://thunderstore.io/c/gtfo/p/W33B/Arsenality/) without changing it. Every gun has a mechanic of its own: a crossbow
   whose bolts are picked up again, a flamethrower, lightning that jumps between enemies, a rifle that shoots through walls.
   It also stops enemies from hitting players through walls.

The ready pack for r2modman is on the [releases page](https://github.com/SLoSkady/GTFO-GetToFixOnline/releases).
Every player in the lobby needs the same version. Nothing here is published on Thunderstore.

## По-русски

Сборка модов для игры в GTFO вдвоём без ботов, в приватных лобби. С чего начать:

| Что нужно | Где лежит |
|---|---|
| Какие фиксы стоят и зачем | [docs/ru/01-fixes.md](docs/ru/01-fixes.md) |
| Все предметы пака: роль, цена, числа | [docs/ru/02-arsenal.md](docs/ru/02-arsenal.md) |
| Гаджеты и как они работают по сети | [docs/ru/03-gadgets.md](docs/ru/03-gadgets.md) |
| **Как поставить всё напарнику** и список модов | [docs/ru/04-friend.md](docs/ru/04-friend.md) |
| **Чек-лист на двоих**, что проверено и что нет | [docs/ru/05-testing.md](docs/ru/05-testing.md) |
| Таблица баланса против каждого врага | [docs/ru/balance.md](docs/ru/balance.md) |
| Как вставить в игру свою 3D-модель | [docs/ru/06-models.md](docs/ru/06-models.md) |

## Repository contents

| Folder | What is inside |
|---|---|
| `data` | One file per item: numbers, parts, effects, design goals. The pack is built from these files. `data/models`: recipes that turn free 3D models into guns |
| `src/DuoArsenal` | BepInEx plugin (C#): adds the items to the game data in memory, loads our 3D models, own behaviour of guns and gadgets, fix for hits through walls |
| `pack` | Files for the r2modman package: manifest, icon, readme, changelog |
| `tools` | Python scripts: build, balance table, archive for the second player, test launch of the game, test bench plugin |
| `docs/ru` | Notes in Russian: reports, decisions, checklists, the list for the second player |

Game files, game data dumps, files of other mods and the 3D models themselves are **not** stored here.

## Building

Windows, Python 3.12, .NET SDK 7 or newer, GTFO with the mods from `pack/manifest.json` in an r2modman profile.
The scripts expect the game data dump of MTFO in `.work/dump/vanilla` and the paths written at the top of
`tools/gamedata.py` and `tools/run_game.py`.

```
tools/models.py fetch, build          download the 3D models and convert them (Python with the libraries named in the file)
py -3 -I tools/build_pack.py          build, check, install into the profiles, make the zip
py -3 -I tools/balance.py             damage table against every enemy, checks the design goals
tools\dev.cmd                         menu for quick testing: straight into R1A1, any item, enemies, endless ammo
```

The build stops when an id is used twice or lies outside our range, or when a field does not exist in the game data or has
another type there.

## How this was made

Developed by SLoSkady using AI tools (Claude Code): the idea, the requirements and the play testing,
with code and data prepared by the tool. The 3D models are free works of other people, their authors and licences are listed in
[pack/CREDITS.md](pack/CREDITS.md).

An **unofficial, non-commercial fan project**, not affiliated with 10 Chambers. *GTFO* is a trademark
of its owner.

## License

[MIT](LICENSE) © 2026 SLoSkady. Other mods are separate works under their own licenses.
