#!/usr/bin/env python3
"""Renders the mod icon: a metal ring badge with an @ in place of RimWorld's star.

Usage: python3 -I tools/make_icon.py [mod root] [--variants DIR]

Writes About/ModIcon.png (64x64). With --variants, also writes each style at 512 and
64 pixels into DIR for comparison, without touching About/.
"""

import os
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

SS = 4  # supersampling for the smooth styles


def gradient(size, top, bottom):
    """A vertical linear gradient, top color to bottom color."""
    w, h = size
    col = Image.new("RGBA", (1, h))
    col.putdata([tuple(int(top[i] + (bottom[i] - top[i]) * y / max(1, h - 1)) for i in range(4)) for y in range(h)])
    return col.resize((w, h), Image.NEAREST)


def dilate(mask, r):
    """The mask grown by about r pixels (a blur and threshold; much faster than MaxFilter)."""
    return mask.filter(ImageFilter.GaussianBlur(r)).point(lambda a: 255 if a > 24 else 0)


def disc(size, r, cx, cy):
    m = Image.new("L", size, 0)
    ImageDraw.Draw(m).ellipse((cx - r, cy - r, cx + r, cy + r), fill=255)
    return m


def glyph_mask(size, ch, font_path, height_frac, nudge=(0, 0)):
    """The glyph's ink, scaled so its height is height_frac of the image, centered."""
    w, h = size
    probe = ImageFont.truetype(font_path, 100)
    l, t, r, b = probe.getbbox(ch)
    scale = height_frac * h / (b - t)
    font = ImageFont.truetype(font_path, max(1, int(100 * scale)))
    l, t, r, b = font.getbbox(ch)
    m = Image.new("L", size, 0)
    ImageDraw.Draw(m).text(((w - (r - l)) / 2 - l + nudge[0], (h - (b - t)) / 2 - t + nudge[1]), ch, font=font, fill=255)
    return m


def metal_badge(root, px):
    """Silver ring and @ with thick black outlines, on transparent, in the style of the Core
    mod's icon (UI/HeroArt/RimWorldLogo): the @ stands free inside the ring, and each shape
    is a top-to-bottom light-to-gray gradient inside a black outline."""
    n = px * SS
    size = (n, n)
    c = n / 2
    outline = n * 0.032
    # The outline is drawn outside each shape, so the ring's black edges land at 0.495 and 0.355.
    outer, inner = 0.495 * n - outline, 0.355 * n + outline
    ring = ImageChops.subtract(disc(size, outer, c, c), disc(size, inner, c, c))
    at = glyph_mask(size, "@", os.path.join(root, "tools", "fonts", "dejavu", "DejaVuSansMono-Bold.ttf"), 0.56, (0, -0.005 * n))
    img = Image.new("RGBA", size, (0, 0, 0, 0))
    for shape, top, bottom in ((ring, (245, 245, 245, 255), (150, 150, 154, 255)), (at, (240, 240, 240, 255), (155, 155, 160, 255))):
        img.paste((0, 0, 0, 255), (0, 0), dilate(shape, outline))
        img.paste(gradient(size, top, bottom), (0, 0), shape)
    return img.resize((px, px), Image.LANCZOS)


# A hand-drawn @ for the pixel badge, two pixels thick so it survives 64x64.
PIXEL_AT = [
    "....######....",
    "..##########..",
    ".###......###.",
    "###........###",
    "##...######.##",
    "##..#######.##",
    "##.###..###.##",
    "##.##....##.##",
    "##.##....##.##",
    "##.###..####..",
    "##..#########.",
    "###...##..##..",
    ".###..........",
    "..##########..",
    "....#######...",
]


def pixel_badge(root, px):
    """The same badge as pixel art on a 32-cell grid."""
    g = 32
    size = (g, g)
    c = (g - 1) / 2
    big = disc((g * 8, g * 8), 0.48 * g * 8, g * 4, g * 4).resize(size, Image.BOX).point(lambda a: 255 if a > 127 else 0)
    hole = disc((g * 8, g * 8), 0.38 * g * 8, g * 4, g * 4).resize(size, Image.BOX).point(lambda a: 255 if a > 127 else 0)
    ring = ImageChops.subtract(big, hole)
    at = Image.new("L", size, 0)
    for y, row in enumerate(PIXEL_AT):
        for x, ch in enumerate(row):
            if ch == "#":
                at.putpixel((x + (g - len(row)) // 2, y + (g - len(PIXEL_AT)) // 2), 255)
    img = Image.new("RGBA", size, (0, 0, 0, 0))
    for shape, top, bottom in ((ring, (240, 240, 240, 255), (128, 128, 132, 255)), (at, (232, 232, 232, 255), (120, 120, 124, 255))):
        rim = shape.filter(ImageFilter.MaxFilter(3))  # 32x32, so MaxFilter is cheap here
        img.paste((60, 60, 64, 255), (0, 0), rim)
        img.paste(gradient(size, top, bottom), (0, 0), shape)
    return img.resize((px, px), Image.NEAREST)


def terminal_badge(root, px):
    """A black disc with a phosphor-green ring and @, as on a terminal."""
    n = px * SS
    size = (n, n)
    c = n / 2
    img = Image.new("RGBA", size, (0, 0, 0, 0))
    img.paste((8, 12, 8, 255), (0, 0), disc(size, 0.49 * n, c, c))
    ring = ImageChops.subtract(disc(size, 0.45 * n, c, c), disc(size, 0.385 * n, c, c))
    at = glyph_mask(size, "@", os.path.join(root, "tools", "fonts", "dejavu", "DejaVuSansMono-Bold.ttf"), 0.62, (0, -0.01 * n))
    shapes = ImageChops.lighter(ring, at)
    glow = shapes.filter(ImageFilter.GaussianBlur(n * 0.02))
    img.paste((40, 160, 60, 255), (0, 0), glow)
    img.paste((120, 255, 140, 255), (0, 0), shapes)
    return img.resize((px, px), Image.LANCZOS)


STYLES = {"metal": metal_badge, "pixel": pixel_badge, "terminal": terminal_badge}
DEFAULT = "metal"


def main():
    args = sys.argv[1:]
    variants = None
    if "--variants" in args:
        i = args.index("--variants")
        variants = args[i + 1]
        del args[i:i + 2]
    root = os.path.abspath(args[0] if args else os.path.join(os.path.dirname(__file__), ".."))
    if variants:
        os.makedirs(variants, exist_ok=True)
        sheet = Image.new("RGBA", (3 * 512 + 4 * 16, 512 + 64 + 3 * 16), (40, 40, 44, 255))
        for i, (name, fn) in enumerate(STYLES.items()):
            big, small = fn(root, 512), fn(root, 64)
            big.save(os.path.join(variants, f"icon-{name}-512.png"))
            small.save(os.path.join(variants, f"icon-{name}-64.png"))
            x = 16 + i * (512 + 16)
            sheet.alpha_composite(big, (x, 16))
            sheet.alpha_composite(small, (x + 224, 512 + 32))
        sheet.save(os.path.join(variants, "icons.png"))
        return
    STYLES[DEFAULT](root, 64).save(os.path.join(root, "About", "ModIcon.png"))


if __name__ == "__main__":
    main()
