"""Draw pack/icon.png: two sights side by side, one per player. Our own drawing, nothing is taken from the game.

Usage:
    py -3 tools/icon.py          (needs Pillow, so without -I)
"""
import math
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

SIZE, SCALE = 256, 4
N = SIZE * SCALE
CYAN, ORANGE = (62, 214, 232), (255, 138, 42)
BACK_TOP, BACK_LOW = (24, 30, 36), (9, 11, 14)


def reticle(draw: ImageDraw.ImageDraw, x: float, y: float, r: float, color: tuple, turn: float) -> None:
    box = lambda radius: (x - radius, y - radius, x + radius, y + radius)
    for start in range(0, 360, 90):  # ring of four arcs
        draw.arc(box(r), start + 14 + turn, start + 76 + turn, fill=color, width=int(r * 0.13))
    draw.arc(box(r * 0.62), 0, 360, fill=color + (120,), width=max(2, int(r * 0.03)))
    for step in range(4):  # four ticks through the gaps of the ring
        a = math.radians(step * 90 + turn)
        inner, outer = r * 0.42, r * 1.2
        draw.line((x + math.cos(a) * inner, y + math.sin(a) * inner, x + math.cos(a) * outer, y + math.sin(a) * outer), fill=color, width=int(r * 0.07))
    draw.ellipse(box(r * 0.085), fill=color)


def main() -> None:
    back = Image.new("RGB", (N, N))
    pixels = ImageDraw.Draw(back)
    for y in range(N):
        t = y / N
        pixels.line((0, y, N, y), fill=tuple(int(a + (b - a) * t) for a, b in zip(BACK_TOP, BACK_LOW)))
    for x in range(-N, N, 44 * SCALE):  # faint diagonal plates
        pixels.line((x, N, x + N, 0), fill=(30, 37, 43), width=2 * SCALE)

    marks = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    draw = ImageDraw.Draw(marks)
    y, r = N * 0.42, N * 0.215
    reticle(draw, N * 0.335, y, r, CYAN, 0)
    reticle(draw, N * 0.665, y, r, ORANGE, 0)
    glow = marks.filter(ImageFilter.GaussianBlur(9 * SCALE))
    image = back.convert("RGBA")
    image.alpha_composite(glow)
    image.alpha_composite(marks)

    draw = ImageDraw.Draw(image)
    font = ImageFont.truetype("bahnschrift.ttf", int(N * 0.128))
    font.set_variation_by_name("Bold SemiCondensed")
    left, right = "DUO", "ARSENAL"
    gap = N * 0.035
    width = draw.textlength(left, font) + gap + draw.textlength(right, font)
    x = (N - width) / 2
    draw.text((x, N * 0.735), left, font=font, fill=CYAN)
    draw.text((x + draw.textlength(left, font) + gap, N * 0.735), right, font=font, fill=(236, 240, 242))
    draw.rounded_rectangle((3 * SCALE, 3 * SCALE, N - 3 * SCALE, N - 3 * SCALE), radius=14 * SCALE, outline=(74, 86, 94), width=2 * SCALE)

    target = Path(__file__).resolve().parent.parent / "pack" / "icon.png"
    image.convert("RGB").resize((SIZE, SIZE), Image.LANCZOS).save(target, optimize=True)
    print(target, target.stat().st_size, "bytes")


if __name__ == "__main__":
    main()
