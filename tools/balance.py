"""Balance table: weapon and enemy numbers from the game data -> damage, ammo and shots to kill for every gun.

Usage:
    py -3 -I tools/balance.py                    our guns against their comparators -> docs/ru/balance.md, everything -> .work/balance/guns.csv
    py -3 -I tools/balance.py --list standard    print one slot (standard, special) sorted by damage per second

Formulas checked in the game with real shots (tools/bench/scripts/fire.cs):
    falloff  = max(1 - (distance - x) / (y - x), 0.1), full damage up to x metres
    head     = damage * max(weakspot multiplier of the enemy * precision multiplier of the gun, 1)
    ammo     = 460 units for the standard slot, 230 for the special one; bullets at most = units / cost + clip
    ammo pack = 90 units per use for the standard slot and 90 for the special one (measured on a real pack)
Pellets: the first one flies straight, the rest lie on a ring of ShotgunConeSize degrees, each with a random ShotgunBulletSpread.
"""
import argparse
import csv
import json
import math
import random
import sys
from dataclasses import dataclass, field
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from gamedata import ARSENALITY, COMP, MODES, ROOT, VANILLA, by_id, comps_of, load_sources, public_name, read_blocks, vec2  # noqa: E402

NEAR, FAR = 5.0, 20.0
CAP = {"standard": 460.0, "special": 230.0}
START = {"standard": 300.0, "special": 150.0}
PACK = {"standard": 90.0, "special": 90.0}
SLOTS = {1: "standard", 2: "special"}  # InventorySlot of the base item
CLICKS = 6.5  # shots per second that a finger can do with a semi-automatic gun
ENEMIES = {"Страйкер": 24, "Шутер": 26, "Скаут": 20, "Чарджер": 30, "Б. страйкер": 28, "Б. шутер": 18, "Паунсер": 46}
TUMORS = {"Опухоль мамки": 36, "Опухоль танка": 29}
MARGIN = 0.03  # a breakpoint has to hold with at least this much to spare
BODY, HEAD = (0.24, 0.45), (0.11, 0.13)  # half width and half height of a striker's chest and head, metres


@dataclass
class Gun:
    id: int
    name: str
    source: str
    slot: str
    data: dict
    recoil: dict
    ewc: list = field(default_factory=list)
    item: dict | None = None

    def prop(self, name: str) -> dict:
        return next((p for p in self.ewc if p["Name"] == name), {})

    @property
    def pellets(self) -> int:
        return max(1, self.data["ShotgunBulletCount"])

    @property
    def clip(self) -> int:
        return self.data["DefaultClipSize"]

    @property
    def bullets(self) -> int:
        """Most bullets one can carry, with the loaded clip."""
        return int(CAP[self.slot] / self.data["CostOfBullet"]) + self.clip

    @property
    def pack(self) -> float:
        return PACK[self.slot] / self.data["CostOfBullet"]

    @property
    def reload(self) -> float:
        return self.data["DefaultReloadTime"]

    def fall(self, distance: float) -> float:
        x, y = vec2(self.data["DamageFalloff"])
        return max(1 - min(max((distance - x) / max(y - x, 0.001), 0), 1), 0.1)

    def hits(self, distance: float, target: tuple[float, float]) -> float:
        """How many pellets of one shot land on the target, on average."""
        if self.pellets == 1:
            return 1.0
        chance = random.Random(1)
        thick = self.prop("Projectile").get("HitSize", 0)  # flames are wider than pellets
        target = (target[0] + thick, target[1] + thick)
        cone, spread, landed, rounds = self.data["ShotgunConeSize"], self.data["ShotgunBulletSpread"], 0, 300
        for _ in range(rounds):
            for i in range(self.pellets):
                angle = 2 * math.pi * i / self.pellets
                x, y = (cone * math.cos(angle), cone * math.sin(angle)) if i else (0.0, 0.0)
                turn, away = chance.uniform(0, 2 * math.pi), spread * math.sqrt(chance.random())
                x, y = x + away * math.cos(turn), y + away * math.sin(turn)
                x, y = distance * math.tan(math.radians(x)), distance * math.tan(math.radians(y))
                landed += (x / target[0]) ** 2 + (y / target[1]) ** 2 <= 1
        return landed / rounds

    def shot(self, distance: float, multi: float = 0.0) -> float:
        """Damage of one shot into the body (multi = 0) or into a weak spot with this multiplier, burning included."""
        boom = self.prop("Explosive")
        burn = self.prop("DamageOverTime").get("TotalDamage", 0)
        if boom and boom.get("Trigger") != "Kill":  # flames that jump to the neighbours of a dead enemy are a bonus, not counted
            return boom["MaxDamage"] + burn
        factor = max(multi * self.data["PrecisionDamageMulti"], 1) if multi else 1
        arc = self.prop("Shrapnel").get("Damage", 0)  # measured in the game: one of the jumping arcs goes through the target itself
        landed = self.hits(distance, HEAD if multi else BODY)
        fall = self.fall(distance)
        burn *= 1 if self.prop("DamageOverTime").get("IgnoreFalloff") else fall
        rest = max(self.hits(distance, BODY) - landed, 0) if multi and self.pellets > 1 else 0  # pellets around the head still hit the body
        return landed * (self.data["Damage"] * fall * factor + burn) + rest * 0.5 * (self.data["Damage"] * fall + burn) + arc

    @property
    def clip_time(self) -> float:
        """Seconds to empty the clip while holding (or quickly clicking) the trigger."""
        d, n = self.data, self.clip
        delay, charge = d["ShotDelay"], d["SpecialChargetupTime"] + d["SpecialCooldownTime"]
        if d["FireMode"] == 1 and d["BurstShotCount"] > 1:  # one press per burst
            burst = (d["BurstShotCount"] - 1) * delay + d["BurstDelay"]
            return n / d["BurstShotCount"] * (max(burst, 1 / CLICKS) + charge)
        if d["FireMode"] < 2:  # one press per shot
            return n * (max(delay, 1 / CLICKS) + charge)
        speed = self.prop("Accelerate")
        if speed:
            time = 0.0
            for _ in range(n):  # the delay goes from ShotDelay to EndShotDelay, the rate grows evenly
                part = min(time / speed["AccelTime"], 1) ** speed.get("AccelExponent", 1)
                rate = 1 / delay + (1 / speed["EndShotDelay"] - 1 / delay) * part
                time += 1 / rate
            return time + charge
        return n * delay + charge  # automatic fire warms up once

    def dps(self, distance: float) -> float:
        return self.shot(distance) * self.clip / self.clip_time

    def sustained(self, distance: float) -> float:
        """Damage per second when reloads count too."""
        return self.shot(distance) * self.clip / (self.clip_time + self.reload)

    @property
    def total(self) -> float:
        """Damage of everything one can carry, body shots at close range."""
        return self.shot(NEAR) * self.bullets

    @property
    def kick(self) -> float:
        p = self.recoil["power"]
        return (p["Min"] + p["Max"]) / 2 * max(self.recoil["verticalScale"]["Max"], 0.01)

    @property
    def traits(self) -> set[str]:
        found = {p["Name"] for p in self.ewc} - {"EnforceFireRate"}
        if self.data["PiercingBullets"] and self.data["PiercingDamageCountLimit"] > 1:
            found.add("pierce")
        return found


def load_guns() -> list[Gun]:
    guns = []
    recoil = by_id(VANILLA, "Recoil") | by_id(ARSENALITY, "Recoil")
    items = by_id(VANILLA, "Item")
    vanilla_ids = {b["persistentID"] for b in read_blocks(VANILLA, "PlayerOfflineGear")}
    for source, folder in (("ваниль", VANILLA), ("Arsenality", ARSENALITY)):
        archetypes, categories = by_id(folder, "Archetype"), by_id(folder, "GearCategory")
        for block in read_blocks(folder, "PlayerOfflineGear"):
            if not block["internalEnabled"] or (source == "Arsenality" and block["persistentID"] in vanilla_ids):
                continue
            comps = comps_of(block)
            slot = SLOTS.get(items.get(comps.get(3), {}).get("inventorySlot"))
            archetype = archetypes.get(categories[comps[2]][MODES.get(comps.get(1, 0), "SemiArchetype")]) if slot else None
            if archetype:
                guns.append(Gun(block["persistentID"], public_name(block), source, slot, archetype, recoil.get(archetype["RecoilDataID"], recoil[2])))
    from build_pack import make_blocks
    blocks = make_blocks()[0]
    ours = {b["persistentID"]: b for b in blocks.get("Archetype", [])}
    recoil |= {b["persistentID"]: b for b in blocks.get("Recoil", [])}
    for item in load_sources("guns"):
        data = ours[item["id"]]
        guns.append(Gun(item["id"], item["name"], "DuoArsenal", item["slot"], data, recoil[data["RecoilDataID"]], item.get("ewc", []), item))
    return guns


def health() -> dict[str, tuple[float, float, float]]:
    """Name -> health, weak spot multiplier, health of the weak spot itself."""
    enemies, balance = by_id(VANILLA, "Enemy"), by_id(VANILLA, "EnemyBalancing")
    found = {}
    for name, enemy in (ENEMIES | TUMORS).items():
        h = balance[enemies[enemy]["BalancingDataId"]]["Health"]
        found[name] = (h["HealthMax"], h["WeakspotDamageMulti"], h["BodypartHealth"])
    return found


def shots(gun: Gun, enemy: tuple[float, float, float], part: str, distance: float) -> int:
    damage = gun.shot(distance, enemy[1] if part == "head" else 0)
    return math.ceil(enemy[0] / damage - 1e-6) if damage > 0 else 999


def beaten_by(gun: Gun, other: Gun) -> bool:
    """True when the other gun is at least as good in everything and better in something."""
    def marks(g: Gun) -> list[float]:
        stagger = g.data["StaggerDamageMulti"]
        return [g.shot(NEAR), g.shot(NEAR, 3), g.shot(FAR), g.dps(NEAR), g.dps(FAR), g.sustained(NEAR), g.shot(NEAR) * g.clip, g.total, g.pack * g.shot(NEAR),
                g.dps(NEAR) * stagger, -g.reload, -g.data["HipFireSpread"], -g.kick]
    a, b = marks(gun), marks(other)
    return gun.traits <= other.traits and all(y >= x * (0.999 if x > 0 else 1.001) for x, y in zip(a, b)) and any(y > x + abs(x) * 0.01 for x, y in zip(a, b))


def row(gun: Gun) -> dict:
    x, y = vec2(gun.data["DamageFalloff"])
    data = {
        "id": gun.id, "Пушка": gun.name, "Откуда": gun.source, "Слот": gun.slot,
        "Урон": round(gun.data["Damage"], 2), "Дробин": gun.pellets, "Точность": round(gun.data["PrecisionDamageMulti"], 2), "Спад, м": f"{x:g}–{y:g}",
        "Магазин": gun.clip, "Макс. патронов": gun.bullets, "Пачка даёт": round(gun.pack, 1), "Перезарядка": gun.reload,
        "Урон запаса": round(gun.total), "УВС": round(gun.dps(NEAR), 1), "УВС 20 м": round(gun.dps(FAR), 1), "УВС с перезар.": round(gun.sustained(NEAR), 1),
        "Стаггер": gun.data["StaggerDamageMulti"], "От бедра": gun.data["HipFireSpread"], "Отдача": round(gun.kick, 2), "Особенности": ", ".join(sorted(gun.traits)),
    }
    for name, enemy in health().items():
        if name in ENEMIES:
            data[name] = " · ".join(f"{shots(gun, enemy, 'head', d)}/{shots(gun, enemy, 'body', d)}" for d in (NEAR, FAR))
        else:
            damage = gun.shot(NEAR, enemy[1])
            data[name] = math.ceil(enemy[2] / damage - 1e-6)
    return data


def check_goals(gun: Gun) -> list[str]:
    """Breakpoints promised in the source file: enemy, head or body, distance, shots."""
    report = []
    known = health()
    for name, part, distance, wanted in gun.item.get("goals", []):
        enemy = known[name]
        damage = gun.shot(distance, enemy[1] if part == "head" else 0) * wanted
        spare = damage / enemy[0] - 1
        mark = "ok" if spare >= MARGIN else "ВПРИТЫК" if spare >= 0 else "НЕ ХВАТАЕТ"
        report.append(f"{name}, {'голова' if part == 'head' else 'тело'}, {distance} м: {wanted} выстр., запас {spare:+.0%} {mark}")
    return report


def table(rows: list[dict], columns: list[str]) -> str:
    lines = ["| " + " | ".join(columns) + " |", "|" + "---|" * len(columns)]
    return "\n".join(lines + ["| " + " | ".join(str(r[c]) for c in columns) + " |" for r in rows])


def report(guns: list[Gun]) -> str:
    known = {(g.id): g for g in guns}
    text = [
        "# Баланс DuoArsenal", "",
        "Таблицу строит `tools/balance.py` из дампа игры, файлов Arsenality и наших `data/guns`. Руками не править.", "",
        "- **УВС**: урон в секунду по телу с 5 м, пока жмём огонь. «С перезар.»: то же вместе с перезарядками.",
        "- **Урон запаса**: если выпустить в тело все патроны, которые можно унести.",
        "- **Пачка даёт**: патронов за одно применение сумки (20 %).",
        "- Враги: выстрелов до смерти, `голова/тело` вблизи (5 м) · на 20 м. Опухоли: выстрелов на одну.",
        "- Дробь считается с учётом разлёта: в среднем сколько дробин попадёт.", "",
    ]
    main_columns = ["Пушка", "Откуда", "Урон", "Дробин", "Точность", "Спад, м", "Магазин", "Макс. патронов", "Пачка даёт", "Перезарядка", "Урон запаса", "УВС", "УВС 20 м",
                    "УВС с перезар.", "Отдача"]
    kill_columns = ["Пушка", *ENEMIES, *TUMORS]
    for slot, title in (("standard", "Основной слот"), ("special", "Специальный слот")):
        text += [f"## {title}", ""]
        for gun in guns:
            if gun.source != "DuoArsenal" or gun.slot != slot:
                continue
            compare = gun.item.get("compare", {})
            group = [known[i] for i in compare.get("vanilla", []) + compare.get("arsenality", []) if i in known] + [gun]
            rows = [row(g) for g in group]
            rows[-1]["Пушка"] = f"**{gun.name}**"
            text += [f"### {gun.name}", "", f"{gun.item['role']}. Цена: {gun.item['price'][0].lower() + gun.item['price'][1:]}.", "",
                     table(rows, main_columns), "", table(rows, kill_columns), ""]
            goals = check_goals(gun)
            if goals:
                text += ["Обещанные брейкпоинты: " + "; ".join(goals) + ".", ""]
    return "\n".join(text)


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser()
    parser.add_argument("--list", choices=CAP)
    args = parser.parse_args()
    guns = load_guns()
    if args.list:
        for gun in sorted((g for g in guns if g.slot == args.list), key=lambda g: g.dps(NEAR)):
            r = row(gun)
            print(f"{gun.id:>5} {gun.name[:22]:22} {gun.source[:5]:5} D{r['Урон']:>6}x{gun.pellets:<2} clip{gun.clip:>4} max{gun.bullets:>4} rl{gun.reload:>5} total{r['Урон запаса']:>6} "
                  f"dps{r['УВС']:>7} far{r['УВС 20 м']:>6} sus{r['УВС с перезар.']:>6} kick{r['Отдача']:>5} str {r['Страйкер']:9} sht {r['Шутер']:9} sc {r['Скаут']:11} bs {r['Б. страйкер']:11} bsh {r['Б. шутер']}")
        return
    out = ROOT / ".work" / "balance" / "guns.csv"
    out.parent.mkdir(parents=True, exist_ok=True)
    rows = [row(g) for g in guns]
    with out.open("w", encoding="utf-8-sig", newline="") as file:
        writer = csv.DictWriter(file, rows[0].keys(), delimiter=";")
        writer.writeheader()
        writer.writerows(rows)
    page = ROOT / "docs" / "ru" / "balance.md"
    page.parent.mkdir(parents=True, exist_ok=True)
    page.write_text(report(guns), encoding="utf-8", newline="\n")
    print(f"{len(guns)} guns -> {out.relative_to(ROOT)}, {page.relative_to(ROOT)}")
    ours = [g for g in guns if g.source == "DuoArsenal"]
    for gun in ours:
        print(f"{gun.id} {gun.name}")
        for line in check_goals(gun):
            print("    " + line)
        for other in guns:
            if other is gun or other.slot != gun.slot:
                continue
            if beaten_by(gun, other):
                print(f"    ХУЖЕ ВО ВСЁМ, чем {other.name} ({other.source})")
            if beaten_by(other, gun):
                print(f"    ЛУЧШЕ ВО ВСЁМ, чем {other.name} ({other.source})")


if __name__ == "__main__":
    main()
