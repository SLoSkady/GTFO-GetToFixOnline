# Changelog

Both players need the same version.

## 0.13.0
Every gun works in its own way now, after the first evening of real play. Twelve guns have their own 3D models (authors in `CREDITS.md`).
- **Kovac Strela**: five bolts for the whole expedition, ammo packs do not refill them. A bolt stays where it hit and can be picked up,
  a bolt in an enemy drops when the enemy dies. Every bolt has a light and shows its distance.
- **Accrat Kukri**: slow homing bullets that find the body of an enemy next to the crosshair.
- **Raptus Wirbel 45**: magazine of 45, every kill puts five rounds back into it.
- **Drekker Stille 9**: damage 8.1 -> 5.3, less ammo. A head shot from the front no longer kills, a shot in the back does triple damage.
- **Hanaway MR14**: gauss rifle. Damage 10.4 -> 6.9, weaker head shots, a bit less ammo, a short charge before every shot.
  It shoots through walls when there is an open way to the enemy.
- **Malatack RK-12**: marked enemies take 25 % more damage from both players.
- **Buckland Q4** instead of the AF20: four barrels as fast as you click, the recoil throws you back, a shot at the floor lifts you up.
- **Drekker Drachen F9** instead of the Drachen 23: flamethrower. It burns through three enemies, a burning enemy that dies burns its neighbours.
- **TechMan Turbina IX**: the whole ammo is in the belt, no reloads at all.
- **Krieger GL6**: grenades bounce twice, touch an enemy or wait 2.5 seconds to explode.
- New: **Santonian Volta T6**, lightning that jumps to four more enemies and staggers all of them.
- **Stalwart Web M1**: the foam covers about half the width it did.
- Removed: Köning AMR 82, Krieger D1 Sector, Kovac Bastion.

## 0.12.0
- Fixed: enemies no longer hit players through walls. For an arm strike the game only measures the distance from the hand to the player,
  so giants and chargers could hit you right through a wall or after you had run around a corner.
- Fixed: a shooter pressed against a wall no longer shoots through it, and a tongue does not reach you in its last moment
  when you are already behind the wall.
- The host decides this for both players. It can be switched off: `NoHitsThroughWalls` in `BepInEx/config/SLoSkady.DuoArsenal.cfg`.

## 0.11.0
- New gadget: **Stalwart Siren**, a noise decoy. Awake enemies within 15 m run to it and beat it instead of you: about 25 seconds against
  six strikers on a full charge. Sleepers do not wake up. Bosses, flyers and enemies you have just wounded do not care about it.
- New gadget: **MACO Grapnel**, a grappling hook. It pulls you up to 20 m in about a second and the landing does not hurt.
  It only holds in places that can also be reached on foot, so it does not skip locked doors.

## 0.10.0
- New gadget: **Kovac Bastion**, a folding shield that blocks a doorway. Three on a full charge, a picked up shield gives the charge back.
- Fixed: the Krieger GL6 grenade launcher fired and reloaded without a sound.
- Fixed: the D-tek Pulse defibrillator had no sound of the discharge.
- The Drekker Stille 9 and the Kovac Strela sound quiet now, not like a loud pistol.

## 0.9.0
- First full build: 13 guns, 2 melee weapons, 7 gadgets on top of Arsenality 1.0.7.
- Own gadget code: healing beacon, ammo crate, sonar, defibrillator, foam mine. The Halligan tool breaks doors twice as fast.
- Tested by one player in R1A1 with automatic checks. Version 1.0.0 will follow after the first real game for two.

## 0.1.0
- Loader and one test gun.
