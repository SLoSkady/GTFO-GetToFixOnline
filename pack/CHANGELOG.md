# Changelog

Both players need the same version.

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
