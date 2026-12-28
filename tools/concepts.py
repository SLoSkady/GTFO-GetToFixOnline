"""Table of everything in the pack (slot, prototype, role, mechanics, numbers, model parts, breakpoints) -> docs/ru/02-arsenal.md

Usage:
    py -3 -I tools/concepts.py

All numbers come from the same files the pack is built from, so the document cannot disagree with the game.
"""
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from balance import PACK, load_guns  # noqa: E402
from gamedata import ROOT, VANILLA, by_id, load_sources, merge  # noqa: E402

START, CAP = 100, 150  # charge of a tool at the start of a level and at most
SENTRY_COST = 0.285  # one sentry shot costs CostOfBullet * this
PARTS = {
    "FrontPart": "перед", "ReceiverPart": "ствольная коробка", "StockPart": "приклад", "SightPart": "прицел", "MagPart": "магазин",
    "FlashlightPart": "фонарь", "MeleeHeadPart": "голова", "MeleeNeckPart": "шейка", "MeleeHandlePart": "рукоять", "MeleePommelPart": "навершие",
    "ToolMainPart": "корпус", "ToolGripPart": "рукоять", "ToolDeliveryPart": "подача", "ToolPayloadPart": "заряд",
    "ToolTargetingPart": "датчик", "ToolScreenPart": "экран",
}


def number(value: float) -> str:
    return f"{value:.2f}".rstrip("0").rstrip(".").replace(".", ",")


def table(head: list[str], rows: list[list]) -> str:
    lines = ["| " + " | ".join(head) + " |", "|" + "---|" * len(head)]
    return "\n".join(lines + ["| " + " | ".join(str(x) for x in row) + " |" for row in rows])


def goals(item: dict) -> str:
    part = {"head": "голова", "body": "тело"}
    return "; ".join(f"{enemy}, {part[where]}, {distance} м: {shots}" for enemy, where, distance, shots in item.get("goals", []))


def model(item: dict) -> str:
    found = []
    if "model" in item:
        source = json.loads((ROOT / "data" / "models" / f"{item['model']}.json").read_text(encoding="utf-8"))["source"]
        found.append(f"своя модель «{source['title']}», автор {source['author']}")
    for part, word in PARTS.items():
        value = item["parts"].get(part)
        if value:
            block = by_id(VANILLA, "Gear" + part)[value]
            found.append(f"{word} {value} `{block['name'].removeprefix('Gear_')}`")
    return ", ".join(found)


def main() -> None:
    ours = {gun.id: gun for gun in load_guns() if gun.source == "DuoArsenal"}
    guns, melee, gadgets = (load_sources(kind) for kind in ("guns", "melee", "gadgets"))
    out = ["# Арсенал DuoArsenal", "",
           f"{len(guns)} пушек, {len(melee)} оружия ближнего боя, {len(gadgets)} гаджетов. Файл строит `tools/concepts.py` из файлов пака, руками не править.",
           "Подробное сравнение с ванилью и Arsenality: [balance.md](balance.md).", "",
           "- **Голова**: во сколько раз больше урон по голове страйкера и шутера (у них множитель 3 и 5, пушка умножает его на свой).",
           "- **Брейкпоинты**: сколько попаданий нужно на врага на этой дистанции. Каждый проверен с запасом не меньше 3 %.",
           "- **Урон** через плюс: сразу и потом, от огня или яда.", ""]
    for slot, title in (("standard", "Основной слот"), ("special", "Спецслот")):
        items = [item for item in guns if item["slot"] == slot]
        out += [f"## {title}", "",
                table(["Пушка", "Прототип", "Роль", "Чем платишь", "Механика"],
                      [[f"**{i['name']}**", i["prototype"], i["role"], i["price"], i["mechanics"]] for i in items]), ""]
        rows = []
        for item in items:
            gun = ours[item["id"]]
            data = gun.data
            falloff = data["DamageFalloff"]
            x, y = (falloff["x"], falloff["y"]) if isinstance(falloff, dict) else falloff
            pellets = f" × {gun.pellets}" if gun.pellets > 1 else ""
            damage = number(data["Damage"]) + pellets
            if (boom := gun.prop("Explosive")) and "MaxDamage" in boom and boom.get("Trigger") != "Kill":
                damage = f"{number(data['Damage'])} + взрыв {number(boom['MaxDamage'])}"
            if (burn := gun.prop("DamageOverTime").get("TotalDamage")):
                damage = f"({number(data['Damage'])} + {number(burn)}) × {gun.pellets}" if gun.pellets > 1 else f"{damage} + {number(burn)}"
            if (arc := gun.prop("Shrapnel").get("Damage")):
                damage += f", соседям {number(arc)}"
            multi = data["PrecisionDamageMulti"]
            rows.append([f"**{item['name']}**", damage, f"×{number(3 * multi)} / ×{number(5 * multi)}", f"{number(x)}–{number(y)}", gun.clip, gun.bullets,
                         number(PACK[slot] / data["CostOfBullet"]), number(data["DefaultReloadTime"]) + " с", goals(item)])
        out += [table(["Пушка", "Урон", "Голова", "Спад, м", "Магазин", "Всего", "Пачка дает", "Перезарядка", "Брейкпоинты (попаданий)"], rows), ""]

    vanilla = by_id(VANILLA, "MeleeArchetype")
    rows = []
    for item in melee:
        data = merge(vanilla[item["meleeArchetype"]["parent"]], item["meleeArchetype"]["set"], item["_file"])
        rows.append([f"**{item['name']}**", item["prototype"], item["role"], item["price"], f"{number(data['LightAttackDamage'])} / {number(data['ChargedAttackDamage'])}", item["mechanics"]])
    out += ["## Ближний бой", "", table(["Оружие", "Прототип", "Роль", "Чем платишь", "Урон легкий / с замахом", "Механика"], rows), "",
            "Для сравнения: обычная кувалда бьет 3 / 20, бита 3 / 12.", ""]

    rows = []
    archetypes = by_id(VANILLA, "Archetype")
    for item in gadgets:
        cost = item.get("blocks", {}).get("Item", {}).get("set", {}).get("ClassAmmoCostFactor")
        if cost:
            stock = f"{int(START // cost)} / {int(CAP // cost)} шт."
        else:
            price = merge(archetypes[item["archetype"]["parent"]], item["archetype"]["set"], item["_file"])["CostOfBullet"] * SENTRY_COST
            unit = {"heal": "% здоровья", "ammo": "% запаса", "sonar": "сигналов"}.get(item.get("own", {}).get("kind"), "выстрелов")
            stock = f"{int(START / price + 0.01)} / {int(CAP / price + 0.01)} {unit}"
        rows.append([f"**{item['name']}** ({item['hud'].lower()})", item["prototype"], item["role"], item["price"], stock, item["mechanics"]])
    out += ["## Гаджеты (слот инструмента)", "", table(["Гаджет", "Прототип", "Роль", "Чем платишь", "На старте / полный запас", "Механика"], rows), "",
            "Одно применение набора для инструментов дает 30 единиц заряда из 150. Как гаджеты работают по сети: [03-gadgets.md](03-gadgets.md).", ""]
    out += ["## Детали моделей", "", "Номера из блоков `Gear…Part` это детали самой игры. Авторы своих моделей: [CREDITS.md](../../pack/CREDITS.md),",
            "как такие модели вставляются: [06-models.md](06-models.md).", "",
            table(["Предмет", "Номер", "Детали"], [[item["name"], item["id"], model(item)] for item in guns + melee + gadgets]), ""]
    target = ROOT / "docs" / "ru" / "02-arsenal.md"
    target.write_text("\n".join(out), encoding="utf-8", newline="\n")
    print(target.relative_to(ROOT), f"{len(guns)} guns, {len(melee)} melee, {len(gadgets)} gadgets")


if __name__ == "__main__":
    main()
