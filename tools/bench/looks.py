"""Pictures of our guns and of part variants, joined into one sheet. The game must stand in the lobby (lobby.cs).

Usage:
    py -3 -I tools/bench/looks.py all                          every gun of data/guns
    py -3 -I tools/bench/looks.py 47101 47104                  only these
    py -3 -I tools/bench/looks.py 47101 FrontPart=41 "FrontPart=41 MagPart=5"     the gun as it is, then its variants
Result: .work/bench/looks.png
"""
import subprocess
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from gamedata import COMP, gear_json, load_sources  # noqa: E402

BENCH = ROOT / ".work" / "bench"


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")
    items = {i["id"]: i for kind in ("guns", "melee", "gadgets") for i in load_sources(kind)}
    ids = list(items) if sys.argv[1] == "all" else [int(a) for a in sys.argv[1:] if a.isdigit()]
    variants = [a for a in sys.argv[1:] if "=" in a]
    lines, titles = [], []
    for item_id in ids:
        item = items[item_id]
        for n, variant in enumerate([""] + (variants if len(ids) == 1 else [])):
            parts = {**item["parts"], "Category": item_id}
            for pair in variant.split():
                part, value = pair.split("=")
                assert part in COMP, part
                parts.pop(part, None)
                if value != "-":
                    parts[part] = int(value)
            name = f"{item_id}_v{n}" if n else str(item_id)
            lines.append(f"{name}\t{gear_json(item['name'], parts, item.get('mat'))}\t{item_id}")
            titles.append((name, f"{item_id} {item['name']}" if not n else f"{n}: {variant}"))
    table = BENCH / "in_looks" / "looks.txt"
    table.parent.mkdir(parents=True, exist_ok=True)
    table.write_text("\n".join(lines), encoding="utf-8")
    (BENCH / "icons").mkdir(exist_ok=True)
    for name, _ in titles:
        (BENCH / "icons" / f"{name}.png").unlink(missing_ok=True)
    done = subprocess.run([sys.executable, "-I", str(ROOT / "tools/bench/bench.py"), str(ROOT / "tools/bench/scripts/icons.cs"), "--timeout", "90", "--", str(table)],
                          capture_output=True, text=True, encoding="utf-8")
    print("\n".join(l for l in done.stdout.splitlines() if "не " in l or "rror" in l or "#DONE" in l) + done.stderr)

    cols, w, h = min(3, len(titles)), 520, 250
    rows = (len(titles) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * w, rows * h), (12, 14, 16))
    draw, font = ImageDraw.Draw(sheet), ImageFont.truetype("C:/Windows/Fonts/arial.ttf", 15)
    for n, (name, title) in enumerate(titles):
        x, y = n % cols * w, n // cols * h
        draw.text((x + 6, y + 3), title[:70], fill=(255, 220, 120), font=font)
        file = BENCH / "icons" / f"{name}.png"
        if not file.exists():
            continue
        icon = Image.open(file).convert("RGBA")
        box = icon.getchannel("A").getbbox()
        icon = icon.crop(box) if box else icon
        k = min((w - 12) / icon.width, (h - 34) / icon.height)
        icon = icon.resize((max(1, int(icon.width * k)), max(1, int(icon.height * k))))
        back = Image.new("RGBA", icon.size, (40, 48, 56, 255))
        back.alpha_composite(icon)
        sheet.paste(back.convert("RGB"), (x + (w - icon.width) // 2, y + 24 + (h - 30 - icon.height) // 2))
    sheet.save(BENCH / "looks.png")
    print(BENCH / "looks.png", sheet.size)


if __name__ == "__main__":
    main()
