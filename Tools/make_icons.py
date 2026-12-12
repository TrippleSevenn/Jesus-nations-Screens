#!/usr/bin/env python3
"""Draws the Jesus Nations Screens app icon: a screen on its stand showing a cross.

Drawn as shapes at 4x and scaled down, so it is sharp at every size. Runs on macOS, Windows and Linux
(needs Pillow: `python3 -m pip install pillow`).

Usage: python3 Tools/make_icons.py
Writes Design/Icon/app-icon-1024.png, Resources/AppIcon.icns (macOS) and Resources/AppIcon.ico (Windows).
The toolbar mark (CueScreensLogo in Sources/CueScreens/UI/Style.swift) draws the same shapes.
"""
import math
import pathlib

from PIL import Image, ImageDraw

ROOT = pathlib.Path(__file__).resolve().parent.parent

MIDNIGHT = (0x09, 0x10, 0x18, 255)
EDGE = (0x4B, 0x50, 0x55, 255)
LIGHT = (0xDA, 0xED, 0xFA, 255)
DARK = (0x2F, 0x5F, 0x87, 255)
GOLD = (0xF2, 0xB8, 0x4B, 255)

SS = 4  # supersampling


def draw(size: int) -> Image.Image:
    big = size * SS
    img = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    k = big / 1024

    # Artwork coordinates (a 648 point tile, y down) map to the macOS icon tile 100...924 of 1024.
    def P(x, y):
        return ((100 + (x - 12) * 824 / 624) * k, (100 + (y - 12) * 824 / 624) * k)

    def L(v):
        return v * 824 / 624 * k

    def arc_points(cx, cy, r, a0, a1, n=24):
        return [(cx + r * math.cos(math.radians(a0 + (a1 - a0) * i / n)),
                 cy + r * math.sin(math.radians(a0 + (a1 - a0) * i / n))) for i in range(n + 1)]

    # A bar: round on the left, cut on a slant on the right.
    def bar(x0, y0, x1, y1, c):
        h = y1 - y0
        r = h / 2
        cx, cy = P(x0 + r, y0 + r)
        pts = [P(x0 + r, y0), P(x1, y0), P(x1 - h * 0.2, y1), P(x0 + r, y1)]
        pts += arc_points(cx, cy, L(r), 90, 270)
        d.polygon(pts, fill=c)

    # The screen frame: rounded on the left, slanted on the right.
    def frame(x0, y0, x1, y1, r, c):
        slant = (y1 - y0) * 0.124
        pts = [P(x0 + r, y0), P(x1, y0), P(x1 - slant, y1), P(x0 + r, y1)]
        cx, cy = P(x0 + r, y1 - r)
        pts += arc_points(cx, cy, L(r), 90, 180)
        cx, cy = P(x0 + r, y0 + r)
        pts += arc_points(cx, cy, L(r), 180, 270)
        d.polygon(pts, fill=c)

    # The tile.
    d.rounded_rectangle([100 * k, 100 * k, 924 * k, 924 * k], radius=180 * k, fill=MIDNIGHT,
                        outline=EDGE, width=max(1, round(5 * k)))
    # The stand.
    d.polygon([P(292, 405), P(360, 405), P(352, 458), P(284, 458)], fill=DARK)
    bar(177, 452, 465, 520, DARK)
    # The screen.
    frame(108, 112, 557, 413, 46, LIGHT)
    frame(130, 133, 531, 391, 28, MIDNIGHT)
    # The cross, centred on the screen.
    d.rounded_rectangle([*P(309, 158), *P(351, 368)], radius=L(6), fill=GOLD)
    d.rounded_rectangle([*P(250, 210), *P(410, 250)], radius=L(6), fill=GOLD)

    return img.resize((size, size), Image.LANCZOS)


def main():
    icon_dir = ROOT / "Design" / "Icon"
    icon_dir.mkdir(parents=True, exist_ok=True)
    master = draw(1024)
    master.save(icon_dir / "app-icon-1024.png")
    resources = ROOT / "Resources"
    master.save(resources / "AppIcon.icns",
                sizes=[(16, 16), (32, 32), (64, 64), (128, 128), (256, 256), (512, 512), (1024, 1024)])
    draw(256).save(resources / "AppIcon.ico",
                   sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
    print("wrote", icon_dir / "app-icon-1024.png", resources / "AppIcon.icns", resources / "AppIcon.ico")


if __name__ == "__main__":
    main()
