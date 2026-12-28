"""Shared by the build and balance scripts: game blocks from the dump, our guns from data/, and how a gun is put together.

The vanilla dump is not in the repository (it belongs to the game). To make it: set "Dump GameData" to true in the MTFO
config of a spare profile, start the game once and copy BepInEx/GameData-Dump/<revision>/*.json to .work/dump/vanilla.
"""
import copy
import json
import os
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
VANILLA = ROOT / ".work" / "dump" / "vanilla"
PROFILES = Path(os.environ["APPDATA"]) / "r2modmanPlus-local" / "GTFO" / "profiles"
ARSENALITY = PROFILES / "DuoArsenal-Dev" / "BepInEx" / "plugins" / "W33B-Arsenality" / "arsenality"

# eGearComponent of the game: the number of every part and setting inside GearJSON
COMP = {
    "FireMode": 1, "Category": 2, "BaseItem": 3, "ItemFPSSettings": 4, "AudioSetting": 5, "MuzzleFlash": 6, "ShellCasing": 7,
    "Pattern": 8, "Palette": 9, "DecalA": 10, "DecalB": 11, "FrontPart": 12, "FrontPartAttachmentA": 13, "FrontPartAttachmentB": 14,
    "ReceiverPart": 16, "ReceiverPartAttachment": 17, "StockPart": 19, "SightPart": 21, "MagPart": 23, "FlashlightPart": 25,
    "ToolMainPart": 27, "ToolMainPartAttachment": 29, "ToolGripPart": 30, "ToolDeliveryType": 32, "ToolDeliveryPart": 33,
    "ToolDeliveryPartAttachment": 35, "ToolPayloadType": 36, "ToolPayloadPart": 37, "ToolTargetingType": 39, "ToolTargetingPart": 40,
    "ToolScreenPart": 42, "MeleeHeadPart": 44, "MeleeNeckPart": 46, "MeleeHandlePart": 48, "MeleePommelPart": 50,
}
MODES = {0: "SemiArchetype", 1: "BurstArchetype", 2: "AutoArchetype", 3: "SemiBurstArchetype"}  # eWeaponFireMode


def read_blocks(folder: Path, kind: str) -> list[dict]:
    """All blocks of one kind. A mod folder that has no such file falls back to the vanilla dump, as in the game."""
    file = folder / f"GameData_{kind}DataBlock_bin.json"
    if not file.is_file():
        file = VANILLA / file.name
    return json.loads(file.read_text(encoding="utf-8-sig"))["Blocks"]


def by_id(folder: Path, kind: str) -> dict[int, dict]:
    return {block["persistentID"]: block for block in read_blocks(folder, kind)}


def vec2(value) -> tuple[float, float]:
    """Vectors come as {"x":..,"y":..} with derived fields around them; ours are plain pairs."""
    return (value["x"], value["y"]) if isinstance(value, dict) else (value[0], value[1])


TEXTS = ("PublicName", "Description")  # the number of a game text or the text itself


def same_type(key: str, old, value, where: str):
    """The dump writes floats as 25.0 and whole numbers as 25. A wrong type does not just fail: the game closes at the start."""
    if isinstance(old, bool) or isinstance(value, bool):
        fits = isinstance(old, bool) and isinstance(value, bool)
    elif isinstance(old, int) and key not in TEXTS:
        fits = isinstance(value, (int, float)) and float(value).is_integer()
        value = int(value) if fits else value
    elif isinstance(old, float):
        fits = isinstance(value, (int, float))
    else:
        fits = isinstance(value, type(old)) or (key in TEXTS and isinstance(value, (int, str)))
    if not fits:
        raise SystemExit(f"{where}: '{key}' is {type(old).__name__} in the game, {value!r} does not fit")
    return value


def merge(base: dict, change: dict, where: str) -> dict:
    """Vanilla block + our changes. A field the game does not know is a typo, so it stops the build."""
    result = copy.deepcopy(base)
    for key, value in change.items():
        if key not in result:
            raise SystemExit(f"{where}: the game has no field '{key}'")
        old = result[key]
        if isinstance(old, dict) and {"x", "y"} <= set(old) and isinstance(value, list):
            value = {axis: float(number) for axis, number in zip("xyz", value, strict=False)}
        elif isinstance(old, dict) and isinstance(value, dict):
            value = merge(old, value, f"{where}.{key}")
        else:
            value = same_type(key, old, value, where)
        result[key] = value
    return result


def load_sources(kind: str) -> list[dict]:
    """Our source files of one kind (guns, melee, gadgets) in order of their names."""
    items = []
    for file in sorted((ROOT / "data" / kind).glob("*.json")):
        item = json.loads(file.read_text(encoding="utf-8"))
        item["_file"] = file.name
        items.append(item)
    return items


def gear_json(name: str, comps: dict[str, int], mat: dict | None = None) -> str:
    packed = {"Length": len(comps) + 1}
    letters = "abcdefghijklmnopqrstuvwxyz"
    for i, (part, value) in enumerate(sorted(comps.items(), key=lambda kv: COMP[kv[0]])):
        packed[letters[i]] = {"c": COMP[part], "v": value}
    packet = {"Comps": packed}
    if mat:
        packet["MatTrans"] = mat
    packet["publicName"] = {"data": name}
    return json.dumps({"Ver": 1, "Name": name, "Packet": packet}, ensure_ascii=False, separators=(",", ":"))


def comps_of(offline_block: dict) -> dict[int, int]:
    packet = json.loads(offline_block["GearJSON"])["Packet"]
    return {x["c"]: x["v"] for x in packet["Comps"].values() if isinstance(x, dict)}


def public_name(offline_block: dict) -> str:
    return json.loads(offline_block["GearJSON"])["Packet"]["publicName"]["data"]
