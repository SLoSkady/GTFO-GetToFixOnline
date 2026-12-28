"""3D models of the pack: read a glb, cut it into parts, draw it without any 3D program.

Coordinates after load(): those of the file (glTF: Y up, right-handed). to_unity() turns a model the way the game wants it:
Z along the barrel, Y up, X to the right, metres.
"""
import io
import json
import struct
from dataclasses import dataclass
from pathlib import Path

import numpy as np
from PIL import Image


@dataclass
class Piece:
    name: str
    material: int
    v: np.ndarray   # points
    n: np.ndarray   # normals
    uv: np.ndarray  # 0..1, first row of the picture is v = 0
    f: np.ndarray   # triangles

    def part(self, keep: np.ndarray) -> "Piece":
        """The same piece with only some of its triangles."""
        faces = self.f[keep]
        used, index = np.unique(faces, return_inverse=True)
        return Piece(self.name, self.material, self.v[used], self.n[used], self.uv[used], index.reshape(-1, 3))


@dataclass
class Model:
    pieces: list
    materials: list
    images: list  # raw bytes of the pictures


TYPES = {5120: "i1", 5121: "u1", 5122: "i2", 5123: "u2", 5125: "u4", 5126: "f4"}
WIDTH = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


def load(path: Path) -> Model:
    raw = Path(path).read_bytes()
    size = struct.unpack("<I", raw[12:16])[0]
    doc, data = json.loads(raw[20:20 + size]), raw[28 + size:]
    views = doc["bufferViews"]

    def read(index: int) -> np.ndarray:
        acc = doc["accessors"][index]
        view, width, kind = views[acc["bufferView"]], WIDTH[acc["type"]], np.dtype("<" + TYPES[acc["componentType"]])
        start, stride = view.get("byteOffset", 0) + acc.get("byteOffset", 0), view.get("byteStride") or kind.itemsize * width
        rows = np.lib.stride_tricks.as_strided(np.frombuffer(data, "u1", stride * (acc["count"] - 1) + kind.itemsize * width, start),
                                               (acc["count"], kind.itemsize * width), (stride, 1))
        out = np.ascontiguousarray(rows).view(kind).reshape(acc["count"], width)
        if acc.get("normalized"):
            out = out / np.iinfo(kind).max
        return out.astype(np.float64) if kind.kind == "f" or acc.get("normalized") else out

    def local(node: dict) -> np.ndarray:
        if "matrix" in node:
            return np.array(node["matrix"], float).reshape(4, 4).T
        x, y, z, w = node.get("rotation", (0, 0, 0, 1))
        turn = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                         [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                         [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
        out = np.eye(4)
        out[:3, :3], out[:3, 3] = turn * np.array(node.get("scale", (1, 1, 1)), float), node.get("translation", (0, 0, 0))
        return out

    pieces, places = [], {}

    def place(index: int, parent: np.ndarray) -> None:
        places[index] = parent @ local(doc["nodes"][index])
        for child in doc["nodes"][index].get("children", []):
            place(child, places[index])

    for root in doc["scenes"][doc.get("scene", 0)]["nodes"]:
        place(root, np.eye(4))
    for index, world in places.items():
        node = doc["nodes"][index]
        for prim in doc["meshes"][node["mesh"]]["primitives"] if "mesh" in node else []:
            if prim.get("mode", 4) != 4:
                continue
            have = prim["attributes"]
            points, normals = read(have["POSITION"]), read(have["NORMAL"])
            faces = read(prim["indices"]).reshape(-1, 3).astype(np.int64) if "indices" in prim else np.arange(len(points)).reshape(-1, 3)
            uv = read(have["TEXCOORD_0"]) if "TEXCOORD_0" in have else np.zeros((len(points), 2))
            if "skin" in node:  # a model on bones: put every point where its bones hold it
                skin = doc["skins"][node["skin"]]
                bind = read(skin["inverseBindMatrices"]).reshape(-1, 4, 4).transpose(0, 2, 1)
                bones = np.stack([places[j] for j in skin["joints"]]) @ bind
                world = np.einsum("nk,nkij->nij", read(have["WEIGHTS_0"]).astype(float), bones[read(have["JOINTS_0"]).astype(int)])
            else:
                world = np.broadcast_to(world, (len(points), 4, 4))
            points = np.einsum("nij,nj->ni", world[:, :3, :3], points) + world[:, :3, 3]
            normals = np.einsum("nj,nji->ni", normals, np.linalg.inv(world[:, :3, :3]))
            normals /= np.maximum(np.linalg.norm(normals, axis=1, keepdims=True), 1e-12)
            if np.linalg.det(world[0, :3, :3]) < 0:
                faces = faces[:, ::-1]
            pieces.append(Piece(node.get("name", ""), prim.get("material", 0), points, normals, uv, faces))
    pictures = []
    for image in doc.get("images", []):
        view = views[image["bufferView"]]
        pictures.append(data[view.get("byteOffset", 0):view.get("byteOffset", 0) + view["byteLength"]])
    materials = doc.get("materials", [{}])
    for material in materials:  # texture number -> picture number
        for slot in (material, material.get("pbrMetallicRoughness", {})):
            for key, value in slot.items():
                if key.endswith("Texture"):
                    value["image"] = doc["textures"][value["index"]].get("source", 0)
    return Model(pieces, materials, pictures)


def picture(model: Model, material: int, key: str) -> Image.Image | None:
    mat = model.materials[material] if material < len(model.materials) else {}
    slot = mat.get("pbrMetallicRoughness", {}).get(key) or mat.get(key)
    return Image.open(io.BytesIO(model.images[slot["image"]])) if slot else None


def islands(piece: Piece, tolerance: float = 1e-5) -> np.ndarray:
    """Number of the connected piece every triangle belongs to. Points at the same place count as one."""
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    span = max(np.ptp(piece.v, axis=0).max(), 1e-9)
    _, same = np.unique(np.round(piece.v / (span * tolerance)).astype(np.int64), axis=0, return_inverse=True)
    same = same.reshape(-1)
    f = same[piece.f]
    n = same.max() + 1
    graph = coo_matrix((np.ones(len(f) * 2), (np.r_[f[:, 0], f[:, 1]], np.r_[f[:, 1], f[:, 2]])), shape=(n, n))
    return connected_components(graph, directed=False)[1][f[:, 0]]


def draw(pieces: list, colors: list, right: np.ndarray, up: np.ndarray, size: tuple[int, int], box=None, back=(236, 236, 236), left_handed=False):
    """Flat picture along an axis. colors: one array of per-triangle RGB (0..255) per piece. Returns the picture and to_pixel()."""
    import cv2
    right, up = np.asarray(right, float), np.asarray(up, float)
    look = np.cross(right, up) if left_handed else np.cross(up, right)  # away from the eye
    tri = np.concatenate([p.v[p.f] for p in pieces])
    rgb = np.concatenate(colors).astype(float)
    xy = np.stack([tri @ right, tri @ up], -1)
    lo, hi = (xy.reshape(-1, 2).min(0), xy.reshape(-1, 2).max(0)) if box is None else map(np.asarray, box)
    zoom = min(size[0] / (hi[0] - lo[0]), size[1] / (hi[1] - lo[1])) * 0.96
    middle = (lo + hi) / 2

    def to_pixel(points):
        p = (np.asarray(points, float) - middle) * zoom
        return np.stack([p[..., 0] + size[0] / 2, size[1] / 2 - p[..., 1]], -1)

    normal = np.cross(tri[:, 1] - tri[:, 0], tri[:, 2] - tri[:, 0])
    normal /= np.maximum(np.linalg.norm(normal, axis=1, keepdims=True), 1e-12)
    light = np.array(-look * 0.75 + up * 0.55 + right * 0.25)
    shade = 0.45 + 0.75 * np.abs(normal @ (light / np.linalg.norm(light)))
    rgb = np.clip(rgb * shade[:, None], 0, 255)
    pixels = (to_pixel(xy) * 16).astype(np.int32)
    canvas = np.full((size[1], size[0], 3), back, np.uint8)
    for i in np.argsort(tri.mean(1) @ look)[::-1]:  # far ones first
        cv2.fillConvexPoly(canvas, pixels[i], rgb[i].tolist(), cv2.LINE_AA, 4)
    return Image.fromarray(canvas), to_pixel


def face_colors(model: Model, piece: Piece, bright: float = 1.6) -> np.ndarray:
    image = picture(model, piece.material, "baseColorTexture")
    factor = np.array((model.materials[piece.material].get("pbrMetallicRoughness", {}).get("baseColorFactor", (1, 1, 1, 1)))[:3]) if model.materials else np.ones(3)
    if image is None:
        return np.tile(np.clip(factor ** (1 / 2.2) * 255 * bright, 0, 255), (len(piece.f), 1))
    pixels = np.asarray(image.convert("RGB").resize((512, 512)), float)
    uv = piece.uv[piece.f]
    spots = np.concatenate([uv, uv.mean(1, keepdims=True)], 1) % 1.0
    at = np.minimum((spots * 512).astype(int), 511)
    return np.clip(pixels[at[..., 1], at[..., 0]].mean(1) * bright + 12, 0, 255)
