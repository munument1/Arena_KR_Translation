"""Bake Korean pixel glyphs into KRFN binary for the Arena Rebuilt KR mod.

Format (little-endian):
  "KRFN" u8 version=1 u8 tierCount
  per tier: u8 cellHeight, u8 minFontHeight, i32 glyphCount,
            glyphCount * (u16 codepoint, u8 width, cellHeight * u16 rows)
  Row bit for column x is (0x8000 >> x), same as Arena's FONT_*.DAT.
Tiers are picked at runtime: the tier with the largest minFontHeight <= font.Height.
"""
import os, struct, sys
from PIL import Image, ImageDraw, ImageFont

FD = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "fonts", "Galmuri-v2.40.4")
TIERS = [  # (font file, pt size, minFontHeight)  — Galmuri, SIL OFL 1.1
    ("Galmuri7.ttf", 8, 0),     # Hangul 7px, Arena fonts h<=6
    ("Galmuri9.ttf", 10, 7),    # Hangul 9px, h 7..10
    ("Galmuri11.ttf", 12, 11),  # Hangul 11px, h>=11
]
CODEPOINTS = list(range(0xAC00, 0xD7A4)) + list(range(0x3131, 0x318F)) + \
    [0x00B7, 0x2018, 0x2019, 0x201C, 0x201D, 0x2026, 0x300C, 0x300D]


def render(font, cp):
    im = Image.new("1", (32, 32), 0)
    ImageDraw.Draw(im).text((4, 4), chr(cp), font=font, fill=1)
    return im


def bake_tier(path, size):
    font = ImageFont.truetype(path, size)
    imgs = {cp: render(font, cp) for cp in CODEPOINTS}
    boxes = [im.getbbox() for im in imgs.values() if im.getbbox()]
    top = min(b[1] for b in boxes); bottom = max(b[3] for b in boxes)
    left = min(b[0] for b in boxes)
    h = bottom - top
    glyphs = []
    for cp, im in imgs.items():
        bb = im.getbbox()
        if not bb:
            continue
        w = bb[2] - left
        if w > 16:
            raise SystemExit(f"glyph U+{cp:04X} too wide ({w})")
        px = im.load()
        rows = []
        for y in range(top, bottom):
            r = 0
            for x in range(left, bb[2]):
                if px[x, y]:
                    r |= 0x8000 >> (x - left)
            rows.append(r)
        glyphs.append((cp, w, rows))
    return h, glyphs


def main(out):
    blob = bytearray(b"KRFN") + bytes([1, len(TIERS)])
    for name, size, min_h in TIERS:
        h, glyphs = bake_tier(os.path.join(FD, name), size)
        blob += struct.pack("<BBi", h, min_h, len(glyphs))
        for cp, w, rows in glyphs:
            blob += struct.pack("<HB", cp, w) + struct.pack(f"<{h}H", *rows)
        print(f"{name} {size}pt -> cell h={h}, {len(glyphs)} glyphs, minFontHeight={min_h}")
    with open(out, "wb") as f:
        f.write(blob)
    print(out, len(blob), "bytes")


if __name__ == "__main__":
    main(sys.argv[1])
