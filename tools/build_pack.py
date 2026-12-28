"""Build the DuoArsenal package and put it into the r2modman profiles.

Usage:
    py -3 -I tools/build_pack.py                 data + plugin + zip, installed into DuoArsenal-Dev and DuoArsenal
    py -3 -I tools/build_pack.py --dev           only DuoArsenal-Dev, no zip (while the pack is being made)
    py -3 -I tools/build_pack.py --data          no plugin build: only the data files changed

data/guns|melee|gadgets/*.json are the sources: one file = one item. Every block starts from a vanilla block ("parent")
and holds only what differs. The game must be closed.
"""
import argparse
import hashlib
import json
import shutil
import struct
import subprocess
import sys
import zipfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from gamedata import COMP, MODES, PROFILES, ROOT, VANILLA, by_id, gear_json, load_sources, merge  # noqa: E402

PACK = ROOT / "pack"
BUILD = ROOT / ".work" / "build"
STAGE = BUILD / "pack"
ID_RANGE = range(47100, 47200)  # checked against the game, Arsenality and every mod of the profile; must stay below 65536
AUTHOR = "SLoSkady"
LICENCES = {"CC BY 4.0": "[CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)", "CC0": "[CC0](https://creativecommons.org/publicdomain/zero/1.0/)", "own": "own work"}
TEXTS = ("manifest.json", "icon.png", "README.md", "CHANGELOG.md", "CREDITS.md")


def transform(item_id: int, name: str, parts: dict) -> dict:
    """Short form {"MagPart": {"pos": [..], "rot": [..], "scale": [..], "children": {...}}} -> file format of GearPartCustomization."""
    def xyz(values, default):
        x, y, z = values if values is not None else [default] * 3
        return {"X": x, "Y": y, "Z": z}

    def place(node):
        scale = node.get("scale")
        if isinstance(scale, (int, float)):
            scale = [scale] * 3
        return {"LocalPosition": xyz(node.get("pos"), 0), "Scale": xyz(scale, 1), "Rotation": xyz(node.get("rot"), 0)}

    def children(node):
        return [{"ChildName": child, "Enabled": sub.get("on", True), "PartTransform": place(sub), "Children": children(sub)}
                for child, sub in node.get("children", {}).items()]

    # The part object itself is replaced on every spawn, its child "" is the same object seen from inside: this is where
    # GearPartCustomization keeps the values (the same way Arsenality does it)
    return {
        "OfflineID": item_id, "Name": name, "InternalEnabled": True,
        "Parts": [{"PartHolderObject": part, "PartType": 0, "Enabled": node.get("on", True), "PartTransform": place(node), "Children": children(node)}
                  for part, node in parts.items()],
    }


def model_parts(item: dict) -> dict[str, dict]:
    """A gun with its own 3D model ("model": name of data/models/<name>.json) gets a front part, and a magazine if the model
    has one. The front keeps the animations and the hands of the game's part it is based on."""
    plan = json.loads((ROOT / "data" / "models" / f"{item['model']}.json").read_text(encoding="utf-8"))
    base = by_id(VANILLA, "GearFrontPart")[plan["front"]]
    aligns = {a["AlignType"]: a["AlignName"] for a in base["Aligns"]}
    kinds = {"Front_M": 0, "Front_SE": 1, "Sight": 4, "Front_Flash": 5, "Look": 6, "LeftHand": 7, "RightHand": 8}
    for point in plan["points"]:
        aligns[kinds[point]] = point if point.startswith("Front_") else f"DA_{point}"
    mag = "mag" in plan or "cartridges" in plan
    if mag:
        aligns[2] = "DA_Mag"
    fields = {"General": {"Model": f"DuoArsenal/{item['model']}"}, **plan.get("block", {})}
    fields["Aligns"] = [{"AlignType": kind, "AlignName": name} for kind, name in sorted(aligns.items())]
    parts = {"GearFrontPart": {"parent": plan["front"], "set": fields}}
    if mag:
        parts["GearMagPart"] = {"parent": plan.get("magLike", 5), "set": {"General": {"Model": f"DuoArsenal/{item['model']}_mag"}, **plan.get("magBlock", {})}}
    return parts


def make_blocks() -> tuple[dict[str, list], dict[str, list], list, dict[str, list], list]:
    blocks: dict[str, list] = {}
    ewc: dict[str, list] = {"guns": [], "melee": []}
    etc: dict[str, list] = {"mine": [], "sentry": []}
    transforms, own = [], []
    vanilla: dict[str, dict[int, dict]] = {}
    seen: dict[tuple[str, int], str] = {}

    def add(kind: str, item_id: int, spec: dict, where: str, **fixed) -> None:
        if item_id not in ID_RANGE:
            raise SystemExit(f"{where}: id {item_id} is outside of {ID_RANGE}")
        if (kind, item_id) in seen:
            raise SystemExit(f"{where}: {kind} {item_id} is already used in {seen[kind, item_id]}")
        seen[kind, item_id] = where
        known = vanilla.setdefault(kind, by_id(VANILLA, kind))
        block = merge(known[spec["parent"]], spec.get("set", {}), f"{where} {kind}")
        block.update(fixed)
        block.update({"persistentID": item_id, "internalEnabled": True})
        blocks.setdefault(kind, []).append(block)

    for item in load_sources("guns") + load_sources("melee") + load_sources("gadgets"):
        where, item_id = item["_file"], item["id"]
        tag = f"DuoArsenal_{Path(where).stem}"
        parts = dict(item["parts"])
        if "model" in item:
            for kind, spec in model_parts(item).items():
                parts[kind.removeprefix("Gear")] = item_id
                add(kind, item_id, spec, where, name=tag)
        unknown = set(parts) - set(COMP)
        if unknown:
            raise SystemExit(f"{where}: unknown parts {unknown}")
        mag = by_id(VANILLA, "GearMagPart").get(parts.get("MagPart"), {})  # our own magazines never multiply
        if mag.get("ClipSizeMultiplier", 1) != 1 or mag.get("ReloadTimeMultiplier", 1) != 1:
            raise SystemExit(f"{where}: magazine {parts['MagPart']} multiplies the clip and the reload time, the numbers of the file would be wrong")
        category = item.get("category", {})
        change = dict(category.get("set", {}))
        change["PublicName"] = item["name"]
        change["BaseItem"] = parts["BaseItem"]  # decides which ammo the gun eats: with a foreign value it empties another slot
        for kind, spec in item.get("blocks", {}).items():  # extra blocks: recoil, melee animations, ...
            add(kind, spec.get("id", item_id), spec, where, name=tag)
        if "archetype" in item:
            mode = parts.get("FireMode", 0)
            fixed = {"name": tag, "PublicName": item["hud"], "Description": item.get("description", "")}
            if mode in MODES:
                fixed["FireMode"] = mode
            add("Archetype", item_id, item["archetype"], where, **fixed)
            for field in MODES.values():
                change[field] = item_id
        if "meleeArchetype" in item:
            add("MeleeArchetype", item_id, item["meleeArchetype"], where, name=tag, PublicName=item["hud"])
            change["MeleeArchetype"] = item_id
        if "archetype" not in item:  # melee weapons and most tools show the texts of their category
            change.update(PublicName=item["hud"], Description=item["description"])
        add("GearCategory", item_id, {"parent": category["parent"], "set": change}, where, name=tag)
        parts["Category"] = item_id
        gear = {"parent": item.get("gearParent", 5)}
        add("PlayerOfflineGear", item_id, gear, where, name=tag, GearJSON=gear_json(item["name"], parts, item.get("mat")))
        if item.get("transforms"):
            transforms.append(transform(item_id, item["name"], item["transforms"]))
        if item.get("ewc"):
            melee = "meleeArchetype" in item
            ewc["melee" if melee else "guns"].append(
                {"MeleeArchetypeID" if melee else "ArchetypeID": item_id, "Name": item["name"], "Properties": item["ewc"]})
        for kind, spec in item.get("etc", {}).items():
            keys = {"ArchetypeID": item_id} if kind == "sentry" else {"OfflineID": item_id}
            etc[kind].append({**keys, "Name": item["name"], **spec})
        if item.get("own"):  # behaviour written by us: src/DuoArsenal/Gadgets.cs
            own.append({"id": item_id, **item["own"]})
    return blocks, ewc, transforms, etc, own


def copy_models(folder: Path) -> None:
    """Models of our guns, made beforehand by tools/models.py. They are not in the repository: only their recipes are."""
    folder.mkdir(parents=True, exist_ok=True)
    for name in sorted({item["model"] for item in load_sources("guns") if "model" in item}):
        built, plan = ROOT / ".work" / "models" / "built" / f"{name}.dam", ROOT / "data" / "models" / f"{name}.json"
        if not built.exists() or built.stat().st_mtime < plan.stat().st_mtime:
            raise SystemExit(f"The model {name} is not built or its recipe is newer: run tools/models.py build {name}")
        shutil.copy2(built, folder)


def write_credits() -> None:
    """pack/CREDITS.md: the licence of the models asks to name every author. Taken from the recipes, so nobody is forgotten."""
    rows = []
    for item in load_sources("guns"):
        if "model" in item:
            source = json.loads((ROOT / "data" / "models" / f"{item['model']}.json").read_text(encoding="utf-8"))["source"]
            if source["license"] not in LICENCES:
                raise SystemExit(f"{item['model']}: the licence must be one of {', '.join(LICENCES)}")
            title = f"[{source['title']}]({source['url']})" if source.get("url") else source["title"]
            rows.append(f"| {item['name']} | {title} | {source['author']} | {LICENCES[source['license']]} |")
    (PACK / "CREDITS.md").write_text("\n".join([
        "# 3D models", "",
        "The guns of this pack wear free models from Sketchfab. Thank you to their authors!", "",
        "| Gun | Model | Author | Licence |", "|---|---|---|---|", *rows, "",
        "Changes: some pieces were removed or moved, moving pieces were separated, sizes and colours were adjusted, everything was",
        "converted into the format of our loader. The authors have nothing to do with this pack and do not endorse it.", "",
        "The hands, the animations and the sounds belong to the game and are not included.", ""]), encoding="utf-8", newline="\n")


def dump(path: Path, data) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, ensure_ascii=False, indent=1), encoding="utf-8", newline="\n")


def build_plugin(version: str) -> Path:
    code = ROOT / "src" / "DuoArsenal"
    (code / "PackVersion.g.cs").write_text(
        "namespace DuoArsenal;\n\n// Пишет tools/build_pack.py: версия берётся из pack/manifest.json\n"
        f"internal static class PackVersion {{ public const string Value = \"{version}\"; }}\n", encoding="utf-8", newline="\n")
    out = BUILD / "plugin"
    done = subprocess.run(
        ["dotnet", "build", str(code / "DuoArsenal.csproj"), "-c", "Release", "-v", "q", "-nologo", f"-p:Version={version}",
         "-o", str(out), f"-p:BaseIntermediateOutputPath={(ROOT / '.work' / 'obj' / 'plugin').as_posix()}/"],
        capture_output=True, text=True, encoding="utf-8", errors="replace")
    if done.returncode:
        raise SystemExit("The plugin does not build:\n" + "\n".join(dict.fromkeys(l for l in done.stdout.splitlines() if "error" in l)))
    return out / "DuoArsenal.dll"


def check_icon(path: Path) -> None:
    head = path.read_bytes()[:24]
    if head[:8] != b"\x89PNG\r\n\x1a\n" or struct.unpack(">II", head[16:24]) != (256, 256):
        raise SystemExit("pack/icon.png must be a PNG of 256x256")


def install(profile: str, manifest: dict) -> None:
    folder = PROFILES / profile
    full = f"{AUTHOR}-{manifest['name']}"
    target = folder / "BepInEx" / "plugins" / full
    if target.exists():
        shutil.rmtree(target)
    shutil.copytree(STAGE, target)
    from importlib import util
    spec = util.spec_from_file_location("install_mod", ROOT / "tools" / "install_mod.py")
    tool = util.module_from_spec(spec)
    spec.loader.exec_module(tool)
    tool.register(folder, AUTHOR, manifest, online=False)
    print(f"{profile}: {full} {manifest['version_number']}")


def installed_by_r2modman(names: list[str]) -> set[str]:
    """Where "Import local mod" puts the files of a zip, relative to the folder of the mod. Rules read from r2modman 3.2.22:
    a folder named like one of its rules is copied as it is, files of any other folder all land in one heap."""
    rules = {"plugins", "core", "patchers", "monomod", "config", "gamedata", "assets"}
    placed = []
    for name in names:
        *folders, file = name.split("/")
        at = next((i for i, folder in enumerate(folders) if folder.lower() in rules), None)
        if at is None:
            placed.append(file)
        elif folders[at].lower() == "plugins":
            placed.append("/".join(folders[at + 1:] + [file]))
        else:
            raise SystemExit(f"{name}: r2modman would not put this file into the plugin folder")
    if len(set(placed)) != len(placed):
        raise SystemExit("Two files of the zip would get the same place in the profile")
    return set(placed)


def make_zip(target: Path) -> None:
    """The plugin and its data go into "plugins", the texts and the icon stay in the root, as Thunderstore wants them."""
    target.parent.mkdir(parents=True, exist_ok=True)
    files = {p.relative_to(STAGE).as_posix(): p for p in sorted(STAGE.rglob("*")) if p.is_file()}
    with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as pack:
        for name, file in files.items():
            pack.write(file, name if name in TEXTS else f"plugins/{name}")
        names = pack.namelist()
    if installed_by_r2modman(names) != set(files):
        raise SystemExit("r2modman would install the zip differently from this script")
    print(f"zip: {target} ({target.stat().st_size // 1024} KB, sha256 {hashlib.sha256(target.read_bytes()).hexdigest()[:16]})")


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser()
    parser.add_argument("--dev", action="store_true")
    parser.add_argument("--data", action="store_true")
    args = parser.parse_args()
    running = subprocess.run(["tasklist", "/FI", "IMAGENAME eq GTFO.exe", "/NH"], capture_output=True, text=True, errors="replace").stdout
    if "GTFO.exe" in running:
        raise SystemExit("Close the game first: it keeps the files open")

    manifest = json.loads((PACK / "manifest.json").read_text(encoding="utf-8"))
    version = manifest["version_number"]
    blocks, ewc, transforms, etc, own = make_blocks()
    if STAGE.exists():
        shutil.rmtree(STAGE)
    data = STAGE / "data"
    for kind, items in blocks.items():
        dump(data / "blocks" / f"{kind}DataBlock.json", items)
    for kind, items in ewc.items():
        if items:
            dump(data / "ewc" / f"{kind}.json", items)
    for kind, items in etc.items():
        if items:
            dump(data / "etc" / kind / f"{kind}.json", items)
    dump(data / "transforms.json", transforms)
    dump(data / "gadgets.json", own)
    copy_models(data / "models")

    dll = BUILD / "plugin" / "DuoArsenal.dll" if args.data else build_plugin(version)
    shutil.copy2(dll, STAGE)
    check_icon(PACK / "icon.png")
    write_credits()
    for name in TEXTS:
        shutil.copy2(PACK / name, STAGE)
    print(f"DuoArsenal {version}: " + ", ".join(f"{kind} {len(items)}" for kind, items in blocks.items()))

    install("DuoArsenal-Dev", manifest)
    if args.dev:
        return
    install("DuoArsenal", manifest)
    make_zip(ROOT / ".work" / "release" / f"{AUTHOR}-{manifest['name']}-{version}.zip")


if __name__ == "__main__":
    main()
