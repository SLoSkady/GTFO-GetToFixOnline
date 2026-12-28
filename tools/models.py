"""Turn free 3D models from the internet into guns of the pack. No Unity and no Blender needed.

Usage (Python with numpy, Pillow, opencv, scipy and etcpak):
    models.py fetch [name ...]     download the sources listed in data/models/*.json into .work/models/src
    models.py list name            the pieces of a model with their places, to write its recipe
    models.py look name ...        pictures for lining a model up with the game's gun: .work/models/look/<name>.jpg
    models.py build [name ...]     .work/models/built/<name>.dam, tools/build_pack.py puts them into the pack

A recipe (data/models/<name>.json) says where the model comes from, how it is turned, which part of the game's gun it
replaces ("front": the number of a front part, its skeleton and animations stay), what is thrown away ("drop"), and where
the muzzle, the sight and the hands are ("points"). "bones" are the pieces that move or can be hidden:
    "a_Bolt": ...             moves with that bone of the skeleton
    "Bolt@a_Shell": ...       the same, but the piece gets a name of its own, by which the plugin finds it
    "Rest@": ...              a named piece that does not move
    {"take": ..., "shift": [x, y, z], "pivot": [x, y, z]}   any of them moved, or turning around an axis through the pivot
"mag" is the magazine, "cartridges" are the rounds seen in it (the game hides them one by one), "tubes" are plain round
rods that the model lacks. All places are in the space of the gun: X right, Y up, Z along the barrel, metres.
"""
import concurrent.futures as futures
import fnmatch
import gzip
import hashlib
import io
import json
import struct
import sys
import urllib.request
import zlib
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, str(Path(__file__).resolve().parent))
import modelkit as mk  # noqa: E402

ROOT = Path(__file__).resolve().parent.parent
RECIPES = ROOT / "data" / "models"
WORK = ROOT / ".work" / "models"
VANILLA_FRONT = ROOT / ".work" / "dump" / "vanilla" / "GameData_GearFrontPartDataBlock_bin.json"
SET = "https://huggingface.co/datasets/allenai/objaverse/resolve/main/"  # open set of models, downloads need no account


def recipe(name: str) -> dict:
    data = json.loads((RECIPES / f"{name}.json").read_text(encoding="utf-8"))
    data["name"] = name
    return data


def names(asked: list[str]) -> list[str]:
    return asked or sorted(p.stem for p in RECIPES.glob("*.json"))


# ---------------------------------------------------------------- sources

def fetch(name: str) -> str:
    source = recipe(name)["source"]
    file = WORK / "src" / source["uid"] / "model.glb"
    if not file.exists():
        index = WORK.parent / "downloads" / "objaverse" / "object-paths.json.gz"
        if not index.exists():
            index.parent.mkdir(parents=True, exist_ok=True)
            index.write_bytes(download(SET + "object-paths.json.gz"))
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_bytes(download(SET + json.loads(gzip.decompress(index.read_bytes()))[source["uid"]]))
    digest = hashlib.sha256(file.read_bytes()).hexdigest()
    if source.get("sha256") and source["sha256"] != digest:
        raise SystemExit(f"{name}: the downloaded file is not the one the recipe was written for")
    return f"{name}: {file.stat().st_size / 1e6:.1f} MB, sha256 {digest}"


def download(url: str) -> bytes:
    return urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "model-fetch/1.0"}), timeout=120).read()


# ---------------------------------------------------------------- shape

def shape(plan: dict) -> mk.Model:
    """The model in the space of the gun. Its pieces get unique names: name#number."""
    model = mk.load(WORK / "src" / plan["source"]["uid"] / "model.glb")
    ahead, up = (np.array(plan["axes"][k], float) for k in ("forward", "up"))
    ahead /= np.linalg.norm(ahead)
    up = up - ahead * (up @ ahead)
    up /= np.linalg.norm(up)
    axes = np.stack([np.cross(ahead, up), up, ahead])  # turns a right-handed file into the left-handed space of the game
    for i, piece in enumerate(model.pieces):
        piece.name = f"{piece.name}#{i}"
        piece.v = piece.v @ axes.T * plan["scale"] + np.array(plan.get("offset", (0, 0, 0)), float)
        piece.n = piece.n @ axes.T
        piece.f = piece.f[:, ::-1]
        piece.uv = np.stack([piece.uv[:, 0], 1 - piece.uv[:, 1]], 1)
    return model


def take(pieces: list, wanted) -> tuple[list, list]:
    """Split pieces into (chosen, rest). A selector is a name pattern, or {"of": pattern, "box": [[x,y,z],[x,y,z]]} = whole
    connected lumps inside of the box, or {"of": .., "cut": box} = every triangle whose middle is in the box."""
    chosen, rest = [], []
    for piece in pieces:
        mask = np.zeros(len(piece.f), bool)
        for want in wanted if isinstance(wanted, list) else [wanted]:
            if isinstance(want, str):
                want = {"of": want}
            if not fnmatch.fnmatchcase(piece.name, want.get("of", "*")) or want.get("mat", piece.material) != piece.material:
                continue
            if "box" in want:
                lo, hi = np.array(want["box"], float)
                lump = mk.islands(piece)
                low, high = np.full((lump.max() + 1, 3), np.inf), np.full((lump.max() + 1, 3), -np.inf)
                corners = piece.v[piece.f]
                np.minimum.at(low, lump, corners.min(1))
                np.maximum.at(high, lump, corners.max(1))
                mask |= ((low >= lo) & (high <= hi)).all(1)[lump]
            elif "cut" in want:
                lo, hi = np.array(want["cut"], float)
                middle = piece.v[piece.f].mean(1)
                mask |= ((middle >= lo) & (middle <= hi)).all(1)
            else:
                mask[:] = True
        if mask.any():
            chosen.append(piece.part(mask))
        if not mask.all():
            rest.append(piece.part(~mask))
    return chosen, rest


def tube(like: mk.Piece, a, b, radius: float, sides: int = 8) -> mk.Piece:
    """A round rod from a to b, painted with the colour of another piece."""
    a, b = np.array(a, float), np.array(b, float)
    along = (b - a) / np.linalg.norm(b - a)
    side = np.cross(along, (0, 1, 0) if abs(along[1]) < 0.9 else (1, 0, 0))
    side /= np.linalg.norm(side)
    angle = np.arange(sides) * 2 * np.pi / sides
    ring = np.cos(angle)[:, None] * side + np.sin(angle)[:, None] * np.cross(along, side)
    v = np.concatenate([a + ring * radius, b + ring * radius])
    i, j = np.arange(sides), (np.arange(sides) + 1) % sides
    f = np.concatenate([np.stack([i, i + sides, j], 1), np.stack([j, i + sides, j + sides], 1)])
    outward = np.einsum("ij,ij->i", np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]]), v[f].mean(1) - (a + b) / 2 - (((v[f].mean(1) - (a + b) / 2) @ along)[:, None] * along))
    f[outward < 0] = f[outward < 0][:, ::-1]
    return mk.Piece("tube", like.material, v, np.concatenate([ring, ring]), np.tile(np.median(like.uv, 0), (2 * sides, 1)), f)


def groups(plan: dict, model: mk.Model) -> dict[str, list]:
    """{"": body, "a_Bolt": moving pieces, "mag": magazine, "Cartridge1": ..} after throwing away what is not needed."""
    _, left = take(model.pieces, plan.get("drop", []))
    wanted = {**plan.get("bones", {})}
    wanted.update({f"Cartridge{i + 1}": one for i, one in enumerate(plan.get("cartridges", []))})
    if "mag" in plan:
        wanted["mag"] = plan["mag"]
    out = {}
    for key, want in wanted.items():
        shift = want.get("shift") if isinstance(want, dict) else None
        out[key], left = take(left, want["take"] if isinstance(want, dict) and "take" in want else want)
        if not out[key]:
            raise SystemExit(f"{plan['name']}: nothing was found for \"{key}\"")
        for piece in out[key]:
            if shift:
                piece.v = piece.v + np.array(shift, float)
    for rod in plan.get("tubes", []):
        like = take(model.pieces, rod["like"])[0][0]
        out.setdefault(rod["bone"], []).append(tube(like, rod["from"], rod["to"], rod["radius"]))
    return {"": left, **out}


# ---------------------------------------------------------------- pictures for the eye

def vanilla(part: str):
    """Shape and named points of a part of the game, if they were read out on this computer (never in the repository)."""
    file = WORK / "vanilla" / f"{part}.npz"
    if not file.exists():
        return None
    data = np.load(file)
    return mk.Piece(part, -1, data["v"], None, None, data["f"]), {k: np.array(m).reshape(4, 4) for k, m in json.loads(str(data["points"])).items()}


def front_block(number: int) -> dict:
    return next(b for b in json.loads(VANILLA_FRONT.read_text(encoding="utf-8-sig"))["Blocks"] if b["persistentID"] == number)


VIEWS = (("right side", (0, 0, 1), (0, 1, 0)), ("top", (0, 0, 1), (-1, 0, 0)), ("from behind", (1, 0, 0), (0, 1, 0)))


def look(name: str) -> Path:
    import cv2
    plan = recipe(name)
    model = shape(plan)
    parts = groups(plan, model)
    ghosts, points = [], {}
    base = front_block(plan["front"])["General"]["Model"].split("/")[-1].removesuffix(".prefab")
    for part in (base, *plan.get("compare", ())):
        found = vanilla(part)
        if found:
            ghosts.append(found[0])
            points.update({k: m[:3, 3] for k, m in found[1].items() if part == base or k in ("RightHand", "LeftHand")})
    ours = {k: np.array(v[:3], float) for k, v in plan.get("points", {}).items()}
    tint = {"": (1, 1, 1), "mag": (0.55, 0.8, 1.35)}
    pieces, colors = [], []
    for key, group in parts.items():
        for piece in group:
            pieces.append(piece)
            colors.append(np.clip(mk.face_colors(model, piece) * np.array(tint.get(key, (1.3, 0.75, 0.45))), 0, 255))
    font = ImageFont.truetype("arial.ttf", 15)
    small = ImageFont.truetype("arial.ttf", 12)
    everything = np.concatenate([p.v for p in pieces] + [g.v for g in ghosts if len(g.v)])
    sheet = Image.new("RGB", (1500, 1500), "white")
    pen = ImageDraw.Draw(sheet)
    at = {0: (0, 24, 1500, 700), 1: (0, 750, 1000, 740), 2: (1010, 750, 490, 740)}
    for i, (title, right, up) in enumerate(VIEWS):
        x, y, w, h = at[i]
        flat = np.stack([everything @ np.array(right), everything @ np.array(up)], -1)
        box = flat.min(0) - 0.02, flat.max(0) + 0.02
        picture, to_pixel = mk.draw(pieces, colors, right, up, (w, h), box, left_handed=True)
        canvas = np.array(picture)
        for ghost in ghosts:  # outline of the game's own part
            if not len(ghost.f):
                continue
            shade = np.zeros((h, w), np.uint8)
            tri = np.stack([ghost.v[ghost.f] @ np.array(right), ghost.v[ghost.f] @ np.array(up)], -1)
            for t in to_pixel(tri).astype(np.int32):
                cv2.fillConvexPoly(shade, t, 255)
            lines, _ = cv2.findContours(shade, cv2.RETR_LIST, cv2.CHAIN_APPROX_SIMPLE)
            cv2.drawContours(canvas, lines, -1, (230, 60, 60), 1, cv2.LINE_AA)
        picture = Image.fromarray(canvas)
        marks = ImageDraw.Draw(picture)
        lo, hi = box
        for tick in np.arange(np.ceil(lo[0] * 20) / 20, hi[0], 0.05):  # ruler, 5 cm
            a = to_pixel((tick, lo[1]))
            marks.line([(a[0], h - (14 if abs(tick * 10 - round(tick * 10)) < 1e-6 else 7)), (a[0], h)], fill="black")
            if abs(tick * 10 - round(tick * 10)) < 1e-6:
                marks.text((a[0] + 2, h - 16), f"{tick:.1f}", fill="black", font=small)
        for tick in np.arange(np.ceil(lo[1] * 20) / 20, hi[1], 0.05):
            a = to_pixel((lo[0], tick))
            marks.line([(0, a[1]), (7, a[1])], fill="black")
            marks.text((9, a[1] - 7), f"{tick:.2f}", fill="black", font=small)
        for source, color in ((points, (200, 0, 0)), (ours, (0, 120, 0))):
            for label, place in source.items():
                if label.startswith(("Front_M", "Front_SE", "Front_Flash", "Front_Mag", "a_", "rig:a_", "LeftHand", "RightHand", "Receiver_S", "Sight_Align", "DA_")) or source is ours:
                    px = to_pixel((place @ np.array(right), place @ np.array(up)))
                    marks.ellipse([px[0] - 3, px[1] - 3, px[0] + 3, px[1] + 3], fill=color)
                    marks.text((px[0] + 5, px[1] - 7), label.replace("rig:", ""), fill=color, font=small)
        sheet.paste(picture, (x, y))
        pen.text((x + 4, y - 20 if i == 0 else y - 22), title if i else f"{name}: {title}, red = {base} of the game, blue = magazine, orange = moving", fill="black", font=font)
    out = WORK / "look" / f"{name}.jpg"
    out.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out, quality=88)
    return out


def listing(name: str) -> None:
    plan = recipe(name)
    for piece in shape(plan).pieces:
        lo, hi = piece.v.min(0), piece.v.max(0)
        print(f"{piece.name[:52]:52} mat {piece.material} tris {len(piece.f):5}  " + "  ".join(f"{a} {l:.3f}..{h:.3f}" for a, l, h in zip("xyz", lo, hi)) + f"  lumps {mk.islands(piece).max() + 1}")


# ---------------------------------------------------------------- textures

def mips(image: np.ndarray):
    """The picture and its halves, rows from the bottom as the game stores them. 2x2 and 1x1 also take a block of 4x4."""
    level = Image.fromarray(image[::-1])
    while level.width > 4:
        yield np.asarray(level)
        level = level.resize((level.width // 2, level.height // 2), Image.BOX)
    for _ in range(3):
        yield np.asarray(level)


def pack_texture(image: np.ndarray, kind: str) -> bytes:
    import etcpak
    out = b""
    for level in mips(image):
        h, w = level.shape[:2]
        rgba = np.dstack([level, np.full((h, w), 255, np.uint8)]) if level.shape[2] == 3 else level
        data = np.ascontiguousarray(rgba).tobytes()
        out += {"dxt1": etcpak.compress_bc1, "dxt5": etcpak.compress_bc3, "bc7": lambda *a: etcpak.compress_bc7(*a, None)}[kind](data, w, h)
    return out


def textures(plan: dict, model: mk.Model, number: int) -> dict[str, tuple[str, int, bytes]]:
    """Maps of one material the way the gun shader wants them: colour; metal (R) and smoothness (G); normals; glow."""
    look_ = {**plan.get("materials", {}).get("*", {}), **plan.get("materials", {}).get(str(number), {})}
    mat = model.materials[number] if number < len(model.materials) else {}
    pbr = mat.get("pbrMetallicRoughness", {})
    size = look_.get("size", 1024)

    def layer(key, default):
        image = mk.picture(model, number, key)
        if image is None:
            return np.full((size, size, 3), default, float)
        return np.asarray(image.convert("RGB").resize((size, size), Image.LANCZOS), float) / 255

    factor = np.array(pbr.get("baseColorFactor", (1, 1, 1, 1))[:3], float)
    if "color" in look_:  # a model without pictures: its colours are set in the recipe
        factor = np.array(look_["color"], float) ** 2.2
    color = layer("baseColorTexture", 1.0) * factor ** (1 / 2.2)
    if "occlusionTexture" in mat:
        color = color * (1 - look_.get("occlusion", 0.8) * (1 - layer("occlusionTexture", 1.0)[..., :1]))
    grey = color @ np.array((0.3, 0.59, 0.11))[:, None]
    color = np.clip((grey + (color - grey) * look_.get("saturation", 1.0)) * np.array(look_.get("bright", 1.0)), 0, 1)
    rough = layer("metallicRoughnessTexture", 1.0)
    metal = np.clip(rough[..., 2] * pbr.get("metallicFactor", 1.0) * look_.get("metal", 1.0), 0, 1)
    smooth = np.clip((1 - rough[..., 1] * pbr.get("roughnessFactor", 1.0)) * look_.get("smooth", 1.0), 0, 1)
    bump = mk.picture(model, number, "normalTexture")
    byte = lambda a: (np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)  # noqa: E731
    out = {
        "color": ("bc7", size, pack_texture(byte(color), "bc7")),
        "metal": ("dxt1", size, pack_texture(byte(np.dstack([metal, smooth, np.zeros_like(metal)])), "dxt1")),
    }
    if bump is not None:
        n = np.asarray(bump.convert("RGB").resize((size, size), Image.LANCZOS))
        out["normal"] = ("dxt5", size, pack_texture(np.dstack([np.full_like(n[..., 0], 255), n[..., 1], np.full_like(n[..., 0], 128), n[..., 0]]), "dxt5"))
    if ("emissiveTexture" in mat or "glowColor" in look_) and look_.get("glow", 1.0):
        glow = layer("emissiveTexture", 1.0) * np.array(mat.get("emissiveFactor", (1, 1, 1)), float)
        if "glowColor" in look_:  # repaint the light and keep its pattern
            glow = glow.max(-1, keepdims=True) * np.array(look_["glowColor"], float)
        out["glow"] = ("dxt1", size, pack_texture(byte(glow), "dxt1"))
    return out


# ---------------------------------------------------------------- the file for the plugin

def build(name: str) -> str:
    """<name>.dam: "DAM1", length of the text, JSON with the contents, then everything else packed with zlib."""
    plan = recipe(name)
    model = shape(plan)
    blob, meshes, materials = io.BytesIO(), [], {}

    def put(data: bytes) -> int:
        at = blob.tell()
        blob.write(data)
        return at

    def pivot(key: str) -> np.ndarray:
        want = plan.get("mag") if key == "mag" or key.startswith("Cartridge") else plan.get("bones", {}).get(key)
        return np.array(want["pivot"] if isinstance(want, dict) and "pivot" in want else (0, 0, 0), float)

    for key, group in groups(plan, model).items():
        by_material: dict[int, list] = {}
        for piece in group:
            by_material.setdefault(piece.material, []).append(piece)
        for number, pieces in by_material.items():
            v, n, uv = (np.concatenate([getattr(p, a) for p in pieces]) for a in ("v", "n", "uv"))
            v, n, uv = (v - pivot(key)).astype("<f4"), n.astype("<f4"), uv.astype("<f4")
            shift = np.cumsum([0] + [len(p.v) for p in pieces[:-1]])
            f = np.concatenate([p.f + s for p, s in zip(pieces, shift)]).astype("<i4")
            meshes.append({"bone": key, "material": number, "points": len(v), "indices": f.size,
                           "at": [put(v.tobytes()), put(n.tobytes()), put(uv.tobytes()), put(f.tobytes())]})
            if number not in materials:
                materials[number] = {k: {"format": kind, "size": size, "at": put(data), "length": len(data)}
                                     for k, (kind, size, data) in textures(plan, model, number).items()}
                glow = {**plan.get("materials", {}).get("*", {}), **plan.get("materials", {}).get(str(number), {})}.get("glow", 1.0)
                materials[number]["glowPower"] = float(glow)
    source = plan["source"]
    pivots = {key.split("@")[0]: want["pivot"] for key, want in {**plan.get("bones", {}), "mag": plan.get("mag")}.items() if isinstance(want, dict) and "pivot" in want}
    head = {"name": name, "front": plan["front"], "points": plan.get("points", {}), "keep": plan.get("keep", []), "pivots": pivots, "ownHand": plan.get("ownHand", False),
            "credit": f"{source['title']} by {source['author']} ({source['license']})",
            "meshes": meshes, "materials": {str(k): v for k, v in materials.items()}, "length": blob.tell()}
    text = json.dumps(head, ensure_ascii=False, separators=(",", ":")).encode()
    out = WORK / "built" / f"{name}.dam"
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_bytes(b"DAM1" + struct.pack("<I", len(text)) + text + zlib.compress(blob.getvalue(), 7))
    return f"{name}: {out.stat().st_size / 1e6:.2f} MB, {sum(m['indices'] for m in meshes) // 3} triangles, {len(meshes)} meshes, {len(materials)} materials"


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")
    command, *asked = sys.argv[1:] or ["help"]
    if command == "fetch":
        with futures.ThreadPoolExecutor(4) as pool:
            print("\n".join(pool.map(fetch, names(asked))))
    elif command == "list":
        listing(asked[0])
    elif command in ("look", "build"):
        with futures.ProcessPoolExecutor(4) as pool:
            for line in pool.map({"look": look, "build": build}[command], names(asked)):
                print(line)
    else:
        print(__doc__)


if __name__ == "__main__":
    main()
