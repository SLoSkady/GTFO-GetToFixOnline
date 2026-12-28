# DuoArsenal

23 new items for GTFO on top of [Arsenality](https://thunderstore.io/c/gtfo/p/W33B/Arsenality/), balanced for **two players without bots**:
every gun has its own mechanic, and twelve of them have their own 3D models. The texts in the game are in Russian.

**Every player in the lobby needs the same version of this pack and of the mods it depends on.**
To compare, find the line `DuoArsenal <version>, data <code>` in `BepInEx/LogOutput.log`: it must be the same for both.

| Slot | Items |
|---|---|
| Main | **Accrat Kukri** PDW with homing bullets · **Raptus Wirbel 45** very fast SMG, every kill puts five rounds back · **Drekker Stille 9** silent carbine for shots in the back · **Hanaway MR14** gauss rifle that shoots through walls · **Malatack RK-12** marks enemies for the partner, marked ones take more damage from both of you · **Shelling R93** burst pistol that slowly refills itself |
| Special | **Buckland Q4** four-barrelled sawed-off, its recoil throws you back and up · **Drekker Drachen F9** flamethrower, the fire jumps to the neighbours of a dead enemy · **TechMan Turbina IX** machine gun with spin-up and no reloads · **Krieger GL6** grenade launcher with bouncing grenades · **RAD Labs Remedy M1** heals the partner, poisons enemies · **Kovac Strela** silent crossbow, five bolts that you pick up again · **Santonian Volta T6** lightning that jumps between enemies |
| Melee | **Santonian Halligan** for doors and locks · **Kovac Pacifier** foam baton |
| Tool | **Stalwart Web M1** foam mine · **Autotek 12 PUP** compact sentry that does not hurt friends · **RAD Labs Vita** healing beacon · **Mechatronic Cache** turns tool charge into ammo · **D-tek Pulse** defibrillator · **D-tek Echo** sonar · **Stalwart Siren** noise decoy for awake enemies · **MACO Grapnel** grappling hook |

It also has one fix: enemies do not hit or shoot players through walls. The host decides it for everyone, the switch is
`NoHitsThroughWalls` in `BepInEx/config/SLoSkady.DuoArsenal.cfg`.

## Installation

1. Install the mods from the dependency list.
2. r2modman → *Settings* → *Import local mod* → the zip from the [releases page](https://github.com/SLoSkady/GTFO-GetToFixOnline/releases).

## По-русски

23 новых предмета поверх Arsenality, баланс на двоих без ботов. Пак и все его зависимости нужны обоим игрокам в одной версии:
строка `DuoArsenal <версия>, data <код>` в `BepInEx/LogOutput.log` должна совпадать. Подробная таблица и инструкция для напарника:
[docs/ru](https://github.com/SLoSkady/GTFO-GetToFixOnline/tree/main/docs/ru).

## Credits

Developed by SLoSkady using AI tools (Claude Code) and the community mods Arsenality (W33B), ExtraWeaponCustomization and
ExtraToolCustomization (Dinorush), GearPartCustomization (Frog), MTFO (dakkhuza) and GTFO-API. No files of other mods are included.
The 3D models were made by other people and are used under free licences: all authors are named in `CREDITS.md`.
Source code and licence (MIT): [GitHub](https://github.com/SLoSkady/GTFO-GetToFixOnline).

An unofficial, non-commercial fan project, not affiliated with 10 Chambers.
