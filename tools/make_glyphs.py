#!/usr/bin/env python3
"""Renders the glyph atlases for every font set, and writes Common/Defs/FontSets.xml.

Usage: python3 -I tools/make_glyphs.py [mod root]

Each atlas is a 16x16 grid of cells indexed by code page 437 code, row 0 at the
top, white glyphs on transparent. Cell 0 (NUL) is solid white in every atlas, for
background quads.

Each font set has one text atlas (1:2 cells) and square atlases, one per variant:
  native    a real square font, where the set has one
  centered  the text glyph centered in the square cell
  doubled   the text glyph stretched 2x horizontally
  mixed     line drawing and block glyphs doubled, everything else centered

Each square atlas records its ink offset: how far its letters' ink sits from the cell
center, so the game can center glyphs on map cells (except line drawing and blocks,
which fill the cell and stay on the grid).
"""

import os
import sys
from xml.sax.saxutils import escape

from fontTools.ttLib import TTFont
from PIL import Image, ImageDraw, ImageFont

CP437_LOW = "\u0000☺☻♥♦♣♠•◘○◙♂♀♪♫☼►◄↕‼¶§▬↨↑↓→←∟↔▲▼"


def cp437_chars():
    chars = list(CP437_LOW)
    for i in range(0x20, 0x100):
        chars.append(bytes([i]).decode("cp437"))
    chars[0x7F] = "⌂"
    return chars


CP437 = cp437_chars()

# Glyphs the mixed variant stretches, so lines and blocks join across cells:
# shades, box drawing, and blocks (176-223), plus '#'.
STRETCHED = set(range(176, 224)) | {ord("#")}

# Glyphs that fill the whole cell in TrueType sets: shades, box drawing, and blocks.
FILLS_CELL = set(range(176, 224))


class FontSet:
    def __init__(self, name, label, mode, text, square_native=None, license_dir=None, ui=None):
        self.name = name
        self.label = label
        self.mode = mode  # "bitmap" or "truetype"
        self.text = text  # (font file, size, cell w, cell h)
        # (font file, size, font cell, tile, scale) or None: a bitmap square font whose
        # font-cell glyphs are placed in tile x tile font pixels, stored at scale texels per
        # font pixel (see tile_from_bitmap).
        self.square_native = square_native
        self.license_dir = license_dir
        # Fonts for vanilla's UI text, by GameFont size: (font file, size, rendering), where
        # rendering is "raster" for pixel fonts at their native size and "smooth" otherwise.
        # tools/unity-fonts builds them into an AssetBundle.
        self.ui = ui or {}


FONT_SETS = [
    FontSet(
        "VGA",
        "Wyse 700 and IBM VGA (bitmap)",
        "bitmap",
        text=("int10h/Px437_IBM_VGA_8x16.ttf", 16, 8, 16),
        square_native=("int10h/Px437_Wyse700a.ttf", 16, 16, 16, 2),
        license_dir="int10h",
        # Vanilla's sizes are 12, 14, and 21; these are the nearest of the family at native size.
        ui={
            "Tiny": ("int10h/Px437_IBM_VGA_8x14.ttf", 14, "raster"),
            "Small": ("int10h/Px437_IBM_VGA_8x16.ttf", 16, "raster"),
            "Medium": ("int10h/Px437_IBM_XGA-AI_12x20.ttf", 20, "raster"),
        },
    ),
    FontSet(
        "DejaVu",
        "DejaVu Sans Mono Bold (TrueType)",
        "truetype",
        text=("dejavu/DejaVuSansMono-Bold.ttf", 52, 32, 64),
        license_dir="dejavu",
        ui={
            "Tiny": ("dejavu/DejaVuSansMono-Bold.ttf", 12, "smooth"),
            "Small": ("dejavu/DejaVuSansMono-Bold.ttf", 14, "smooth"),
            "Medium": ("dejavu/DejaVuSansMono-Bold.ttf", 21, "smooth"),
        },
    ),
]


def cmap_of(path):
    font = TTFont(path)
    return font.getBestCmap() or {}


def render_cell(font, code, w, h, bitmap, coverage_report, cmap):
    """One glyph, white on transparent, at the font's natural position in a w x h cell."""
    ch = CP437[code]
    img = Image.new("L", (w, h), 0)
    if ch in (" ", "\u0000"):
        return img
    if ord(ch) not in cmap:
        coverage_report.append(ch)
        return img
    draw = ImageDraw.Draw(img)
    if bitmap:
        draw.fontmode = "1"
        draw.text((0, 0), ch, font=font, fill=255, anchor="la")
    elif code in FILLS_CELL and ord("█") in cmap:
        # Line drawing and blocks: scale so the font's full block fills the cell exactly,
        # so that lines and blocks meet their neighbors.
        l, t, r, b = font.getbbox("█", anchor="la")
        big = Image.new("L", (r - l, b - t), 0)
        ImageDraw.Draw(big).text((-l, -t), ch, font=font, fill=255, anchor="la")
        # These glyphs are rectilinear, so a hard edge is right and avoids seams between cells.
        img = big.resize((w, h), Image.LANCZOS).point(lambda a: 255 if a >= 128 else 0)
    else:
        ascent, descent = font.getmetrics()
        top = (h - (ascent + descent)) // 2
        advance = font.getlength(ch)
        left = (w - advance) / 2
        draw.text((left, top), ch, font=font, fill=255, anchor="la")
    return img


def text_cells(fs, root):
    path, size, w, h = fs.text
    full = os.path.join(root, "tools", "fonts", path)
    font = ImageFont.truetype(full, size)
    cmap = cmap_of(full)
    missing = []
    cells = [render_cell(font, i, w, h, fs.mode == "bitmap", missing, cmap) for i in range(256)]
    return cells, (w, h), missing


# Hand-drawn replacements for glyphs that do not work as map tiles in a set's native square
# font, in font pixels. They are placed like any other glyph (tile_from_bitmap).
GLYPH_OVERRIDES = {
    "VGA": {
        # Wyse 700a's * is 14x5, too flat for a tile; this one is as tall as the capitals,
        # in the font's own strokes (two pixels wide, one row tall).
        "*": [
            "......##......",
            "......##......",
            ".##...##...##.",
            "...##.##.##...",
            ".....####.....",
            "##############",
            ".....####.....",
            "...##.##.##...",
            ".##...##...##.",
            "......##......",
            "......##......",
        ],
    },
}


def bitmap_glyph(rows, cell):
    img = Image.new("L", (cell, cell), 0)
    for y, row in enumerate(rows):
        for x, ch in enumerate(row):
            if ch == "#":
                img.putpixel((x, y), 255)
    return img


def native_cells(fs, root):
    path, size, font_cell, tile, scale = fs.square_native
    full = os.path.join(root, "tools", "fonts", path)
    font = ImageFont.truetype(full, size)
    cmap = cmap_of(full)
    missing = []
    glyphs = [render_cell(font, i, font_cell, font_cell, True, missing, cmap) for i in range(256)]
    for ch, rows in GLYPH_OVERRIDES.get(fs.name, {}).items():
        glyphs[CP437.index(ch)] = bitmap_glyph(rows, font_cell)
    cap = cap_rows(glyphs)
    cells = [tile_from_bitmap(glyphs[i], i, tile, scale, cap) for i in range(256)]
    return cells, tile * scale, missing


def cap_rows(glyphs):
    """The rows the font's capital letters and digits span: (first, last + 1)."""
    y0, y1 = 10**9, -1
    for c in "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789":
        b = glyphs[ord(c)].getbbox()
        if b:
            y0, y1 = min(y0, b[1]), max(y1, b[3])
    return y0, y1


# Letters, digits, and punctuation whose height in the line carries meaning keep the font's
# baseline; every other glyph is centered vertically on its own ink.
KEEPS_BASELINE = set(
    ord(c) for c in "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_.,;:'\"`"
)


def tile_from_bitmap(glyph, code, tile, scale, cap):
    """A map tile from one bitmap font glyph: tile x tile font pixels, scale texels each.

    The scale of 2 makes the half-pixel shifts that centering needs whole texels, so every
    glyph is centered exactly, whatever its width, with no shift at draw time. Line drawing and blocks fill the tile instead:
    their edge pixels are repeated, so lines through the middle keep their thickness and
    still meet the next tile's lines."""
    n = tile * scale
    fc = glyph.size[0]
    big = glyph.resize((fc * scale, fc * scale), Image.NEAREST)
    out = Image.new("L", (n, n), 0)
    if code == 0:
        return out
    if code in FILLS_CELL:
        pad = n - fc * scale
        before = pad // 2
        out.paste(big, (before, before))
        # Repeat the edge rows and columns outward.
        for x in range(before):
            out.paste(out.crop((before, 0, before + 1, n)), (x, 0))
        for x in range(before + fc * scale, n):
            out.paste(out.crop((before + fc * scale - 1, 0, before + fc * scale, n)), (x, 0))
        for y in range(before):
            out.paste(out.crop((0, before, n, before + 1)), (0, y))
        for y in range(before + fc * scale, n):
            out.paste(out.crop((0, before + fc * scale - 1, n, before + fc * scale)), (0, y))
        return out
    box = glyph.point(lambda v: 255 if v > 127 else 0).getbbox()
    if box is None:
        return out
    x0, y0, x1, y1 = box
    ink = big.crop((x0 * scale, y0 * scale, x1 * scale, y1 * scale))
    left = (n - ink.size[0]) // 2
    if code in KEEPS_BASELINE:
        # The font's cap height is centered, and the glyph keeps its place relative to it.
        top = (n - (cap[1] - cap[0]) * scale) // 2 + (y0 - cap[0]) * scale
    else:
        top = (n - ink.size[1]) // 2
    out.paste(ink, (left, top))
    return out


def square_from_text(cell, w, h, how, bitmap):
    """A square h x h cell from a w x h text cell."""
    out = Image.new("L", (h, h), 0)
    if how == "centered":
        out.paste(cell, ((h - w) // 2, 0))
    else:
        resample = Image.NEAREST if bitmap else Image.LANCZOS
        out = cell.resize((h, h), resample)
    return out


# Glyphs whose combined ink box defines where a font's ink sits in its cell.
INK_REFERENCE = [ord(c) for c in "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789@"]


def ink_offset(cells, cell):
    """How far (in font pixels, +x right, +y down) the reference glyphs' ink must move to be
    centered in the cell. Bitmap fonts leave their spacing on the right and bottom."""
    x0 = y0 = 10**9
    x1 = y1 = -1
    for c in INK_REFERENCE:
        b = cells[c].point(lambda v: 255 if v > 127 else 0).getbbox()
        if b:
            x0, y0, x1, y1 = min(x0, b[0]), min(y0, b[1]), max(x1, b[2]), max(y1, b[3])
    if x1 < 0:
        return 0.0, 0.0
    return cell / 2 - (x0 + x1) / 2, cell / 2 - (y0 + y1) / 2


def at_bottom(cells, cell, ink_offset_y):
    """How far below the cell center the @ glyph's ink reaches, in cells, after the ink
    offset is applied. The game puts pawn name labels just below the lowest of these."""
    b = cells[ord("@")].point(lambda v: 255 if v > 127 else 0).getbbox()
    if not b:
        return 0.0
    return (b[3] + ink_offset_y) / cell - 0.5


def atlas(cells, cw, ch):
    img = Image.new("RGBA", (cw * 16, ch * 16), (255, 255, 255, 0))
    for i, cell in enumerate(cells):
        alpha = Image.new("L", (cw, ch), 255) if i == 0 else cell
        tile = Image.new("RGBA", (cw, ch), (255, 255, 255, 255))
        tile.putalpha(alpha)
        img.paste(tile, ((i % 16) * cw, (i // 16) * ch))
    return img


def ui_asset(fs, size_name):
    return f"{fs.name}_{size_name}"


def ui_xml(fs):
    if not fs.ui:
        return ""
    items = "".join(f"\n      <{k}>{ui_asset(fs, k)}</{k}><{k}Size>{v[1]}</{k}Size>" for k, v in fs.ui.items())
    return f"\n    <uiFonts>{items}\n    </uiFonts>"


def copy_ui_fonts(root, fs):
    """Common/Fonts/<set>/ui/<asset>.ttf: the UI fonts, which 1.7 can load directly when the
    AssetBundle does not supply them."""
    import shutil
    d = os.path.join(root, "Common", "Fonts", fs.name, "ui")
    if os.path.isdir(d):
        shutil.rmtree(d)
    if not fs.ui:
        return
    os.makedirs(d)
    for size_name, (path, size, rendering) in fs.ui.items():
        shutil.copy(os.path.join(root, "tools", "fonts", path), os.path.join(d, ui_asset(fs, size_name) + ".ttf"))


def write_unity_font_list(root):
    """tools/unity-fonts/fonts.json: what the Unity project imports and bundles."""
    import json
    fonts = []
    for fs in FONT_SETS:
        for size_name, (path, size, rendering) in fs.ui.items():
            fonts.append({"asset": ui_asset(fs, size_name), "source": path, "size": size, "rendering": rendering})
    with open(os.path.join(root, "tools", "unity-fonts", "fonts.json"), "w", encoding="utf-8") as f:
        json.dump({"fonts": fonts}, f, indent=2)
        f.write("\n")


def main():
    root = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), ".."))
    defs = []
    for fs in FONT_SETS:
        out_dir = os.path.join(root, "Common", "Fonts", fs.name)
        os.makedirs(out_dir, exist_ok=True)
        bitmap = fs.mode == "bitmap"

        tcells, (tw, th), missing = text_cells(fs, root)
        atlas(tcells, tw, th).save(os.path.join(out_dir, "text.png"))

        squares = {}
        for how in ("centered", "doubled"):
            squares[how] = [square_from_text(c, tw, th, how, bitmap) for c in tcells]
        squares["mixed"] = [
            squares["doubled"][i] if i in STRETCHED else squares["centered"][i] for i in range(256)
        ]
        native_cell = None
        native_scale = fs.square_native[4] if fs.square_native else 1
        if fs.square_native:
            ncells, native_cell, nmissing = native_cells(fs, root)
            missing += nmissing
            squares["native"] = ncells
        offsets = {}
        bottoms = {}
        for how, cells in squares.items():
            size = native_cell if how == "native" else th
            atlas(cells, size, size).save(os.path.join(out_dir, f"square-{how}.png"))
            offsets[how] = ink_offset(cells, size)
            bottoms[how] = at_bottom(cells, size, offsets[how][1])

        if missing:
            shown = "".join(sorted(set(missing)))
            print(f"{fs.name}: {len(set(missing))} glyphs missing from the font: {shown}")
        print(f"{fs.name}: text {tw}x{th}, square {th}" + (f", native {native_cell}" if native_cell else ""))

        variants = "".join(
            f"\n      <li><variant>{how.capitalize()}</variant><path>Fonts/{fs.name}/square-{how}.png</path>"
            f"<cell>{native_cell if how == 'native' else th}</cell>"
            f"<inkOffsetX>{offsets[how][0]:g}</inkOffsetX><inkOffsetY>{offsets[how][1]:g}</inkOffsetY>"
            f"<texelsPerPixel>{native_scale if how == 'native' else 1}</texelsPerPixel>"
            f"<atBottom>{bottoms[how]:.4f}</atBottom></li>"
            for how in squares
        )
        defs.append(
            f"""  <ASCIIWorld.FontSetDef>
    <defName>{fs.name}</defName>
    <label>{escape(fs.label)}</label>
    <mode>{fs.mode}</mode>
    <text><path>Fonts/{fs.name}/text.png</path><width>{tw}</width><height>{th}</height></text>
    <squares>{variants}
    </squares>{ui_xml(fs)}
  </ASCIIWorld.FontSetDef>
"""
        )

    write_unity_font_list(root)
    for fs in FONT_SETS:
        copy_ui_fonts(root, fs)
    with open(os.path.join(root, "Common", "Defs", "FontSets.xml"), "w", encoding="utf-8") as f:
        f.write('<?xml version="1.0" encoding="utf-8"?>\n')
        f.write("<!-- Generated by tools/make_glyphs.py. Do not edit. -->\n<Defs>\n")
        f.write("".join(defs))
        f.write("</Defs>\n")


if __name__ == "__main__":
    main()
