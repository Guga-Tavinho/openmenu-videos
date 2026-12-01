"""Adds the Portuguese accented letters to openMenu's two fonts.

The fonts only cover ASCII. openMenu (ui/i18n.c) turns accented letters into
private codes 0x80-0x98; this script draws those glyphs:

- GDMNUFNT.PVR (8x16 pixel font, Folders/Scroll): the free cells after '~'.
- BASILEA.FNT + BASILEA_W/B.PVR (smooth font, LineDesc/Grid3): new entries in
  the .fnt and glyphs packed into the free part of the atlas, built from the
  font's own ` ^ ~ , . glyphs.

The untouched originals are kept in tools/i18n/font_orig/ on first run, and
every run starts from them, so running it again is safe.

usage: python add_accents.py <menu_data/font folder>
"""
import os
import shutil
import struct
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import pvrfont  # noqa: E402

# code -> (base letter, accent); must match accent_map in openMenu ui/i18n.c
GLYPHS = {
    0x80: ("a", "acute"), 0x81: ("a", "grave"), 0x82: ("a", "circ"), 0x83: ("a", "tilde"),
    0x84: ("e", "acute"), 0x85: ("e", "circ"), 0x86: ("i", "acute"), 0x87: ("o", "acute"),
    0x88: ("o", "circ"), 0x89: ("o", "tilde"), 0x8A: ("u", "acute"), 0x8B: ("c", "cedilla"),
    0x8C: ("u", "diaeresis"), 0x8D: ("A", "acute"), 0x8E: ("A", "grave"), 0x8F: ("A", "circ"),
    0x90: ("A", "tilde"), 0x91: ("E", "acute"), 0x92: ("E", "circ"), 0x93: ("I", "acute"),
    0x94: ("O", "acute"), 0x95: ("O", "circ"), 0x96: ("O", "tilde"), 0x97: ("U", "acute"),
    0x98: ("C", "cedilla"),
}

HERE = os.path.dirname(os.path.abspath(__file__))
ORIG = os.path.join(HERE, "font_orig")
FILES = ["GDMNUFNT.pvr", "basilea.fnt", "basilea_w.pvr", "basilea_b.pvr"]

# ---------------------------------------------------------------------------
# 8x16 pixel font
# ---------------------------------------------------------------------------
# Two rows each; the font draws every pixel row twice, so these become 4 rows
# above lowercase letters and 2 rows (squeezed) above capitals.
PIX_ACCENT = {
    "acute": ["....##..", "...##..."],
    "grave": ["..##....", "...##..."],
    "circ": ["...##...", "..#..#.."],
    "tilde": ["..##.#..", ".#.##..."],
    "diaeresis": [".##..##.", "........"],
}
PIX_CEDILLA = ["...##...", "..##...."]
# codes of the accent-only cells; must match ACCENT_* in openMenu ui/dc/font_bitmap.c
PIX_CAP_ACCENTS = {0x99: "acute", 0x9A: "grave", 0x9B: "circ", 0x9C: "tilde"}


def pixel_font(path):
    t = pvrfont.read(path)
    px = t["px"]
    cw, ch = 8, 16
    per_row = t["w"] // cw

    def cell(code):
        i = code - 32
        return (i // per_row) * ch, (i % per_row) * cw

    ink = int(px[px != 0][0])  # the font's white
    for code, (base, accent) in GLYPHS.items():
        by, bx = cell(ord(base))
        glyph = px[by:by + ch, bx:bx + cw].copy()
        on = glyph != 0
        if accent == "cedilla":
            for r, row in enumerate(PIX_CEDILLA):
                on[14 + r] = [c == "#" for c in row]
        else:
            pattern = PIX_ACCENT[accent]
            if base.islower():
                if base == "i":
                    on[0:4] = False  # drop the dot
                for r, row in enumerate(pattern):
                    on[2 * r] = on[2 * r + 1] = [c == "#" for c in row]
            else:
                # capitals fill rows 0-13: drop 3 repeated rows to make room
                body = [on[r].copy() for r in range(14)]
                for _ in range(3):
                    for r in range(len(body) - 1, 0, -1):
                        if (body[r] == body[r - 1]).all():
                            del body[r]
                            break
                on[0:14] = False
                for r, row in enumerate(body):
                    on[14 - len(body) + r] = row
                for r, row in enumerate(pattern):
                    on[r] = [c == "#" for c in row]
        cy, cx = cell(code)
        px[cy:cy + ch, cx:cx + cw] = np.where(on, ink, 0)

    # Accent-only cells: openMenu draws a full-size capital and puts one of
    # these 3 pixels above it (font_bitmap.c), so capitals keep their height.
    # The squeezed capitals above stay as the fallback for older builds.
    for code, accent in PIX_CAP_ACCENTS.items():
        on = np.zeros((ch, cw), dtype=bool)
        for r, row in enumerate(PIX_ACCENT[accent]):
            on[r] = [c == "#" for c in row]  # single rows: thin enough for the line gap
        cy, cx = cell(code)
        px[cy:cy + ch, cx:cx + cw] = np.where(on, ink, 0)
    pvrfont.write(path, t)


# ---------------------------------------------------------------------------
# BMFont (binary v3) + ARGB4444 atlas
# ---------------------------------------------------------------------------
CHAR = struct.Struct("<IHHHHhhhBB")


def read_fnt(path):
    d = open(path, "rb").read()
    blocks, p = [], 4
    while p < len(d):
        btype, size = d[p], struct.unpack_from("<I", d, p + 1)[0]
        blocks.append([btype, d[p + 5:p + 5 + size]])
        p += 5 + size
    return d[:4], blocks


def write_fnt(path, magic, blocks):
    out = bytearray(magic)
    for btype, data in blocks:
        out += bytes([btype]) + struct.pack("<I", len(data)) + data
    open(path, "wb").write(bytes(out))


def alpha(img):
    return (img >> 12) & 15


def crop(img, c):
    return img[c["y"]:c["y"] + c["h"], c["x"]:c["x"] + c["w"]].copy()


def ink_box(img):
    a = alpha(img)
    ys, xs = np.nonzero(a > 2)
    return ys.min(), ys.max(), xs.min(), xs.max()


def overlay(dst, src, y, x):
    region = dst[y:y + src.shape[0], x:x + src.shape[1]]
    take = alpha(src) > alpha(region)
    region[take] = src[take]


def find_free(occupied, h, w, pad=1):
    H, W = occupied.shape
    # integral image for fast emptiness checks
    ii = np.pad(occupied.astype(np.int32).cumsum(0).cumsum(1), ((1, 0), (1, 0)))
    hh, ww = h + 2 * pad, w + 2 * pad
    for y in range(0, H - hh + 1):
        s = ii[y + hh, ww:] - ii[y, ww:] - ii[y + hh, :W - ww + 1] + ii[y, :W - ww + 1]
        xs = np.nonzero(s == 0)[0]
        if len(xs):
            return y + pad, int(xs[0]) + pad
    return None


def smooth_font(folder):
    magic, blocks = read_fnt(os.path.join(folder, "basilea.fnt"))
    chars_block = next(b for b in blocks if b[0] == 4)
    data = chars_block[1]
    chars = {}
    for i in range(0, len(data), CHAR.size):
        cid, x, y, w, h, xo, yo, xa, page, chnl = CHAR.unpack_from(data, i)
        chars[cid] = dict(x=x, y=y, w=w, h=h, xo=xo, yo=yo, xa=xa, page=page, chnl=chnl)

    atlases = {n: pvrfont.read(os.path.join(folder, n)) for n in ["basilea_w.pvr", "basilea_b.pvr"]}
    ref = atlases["basilea_w.pvr"]["px"]
    occupied = np.zeros(ref.shape, dtype=bool)
    for c in chars.values():
        occupied[c["y"]:c["y"] + c["h"], c["x"]:c["x"] + c["w"]] = True
    occupied |= alpha(ref) > 0

    gap = 2
    new_chars = {}
    for code, (base, accent) in GLYPHS.items():
        b = chars[ord(base)]
        parts = {}
        for name, t in atlases.items():
            img = crop(t["px"], b)
            if base == "i":
                # dotless i: clear everything above the first empty row under the dot
                a = alpha(img).max(1)
                top = np.nonzero(a > 2)[0][0]
                gap_row = top + np.nonzero(a[top:] <= 2)[0][0]
                img[:gap_row] = 0
            parts[name] = img
        by0, by1, bx0, bx1 = ink_box(parts["basilea_w.pvr"])
        base_mid = (bx0 + bx1) / 2.0

        if accent == "cedilla":
            src = chars[ord(",")]
            acc = {n: crop(t["px"], src) for n, t in atlases.items()}
            a0, a1, ax0, ax1 = ink_box(acc["basilea_w.pvr"])
            acc = {n: v[a0:a1 + 1, ax0:ax1 + 1] for n, v in acc.items()}
            ah, aw = next(iter(acc.values())).shape
            H = max(b["h"], by1 + ah)
            W = max(b["w"], int(round(base_mid - aw / 2.0)) + aw)
            canvas = {n: np.zeros((H, W), np.uint16) for n in atlases}
            for n in atlases:
                overlay(canvas[n], parts[n], 0, 0)
                overlay(canvas[n], acc[n], by1 + 1 - 1, int(round(base_mid - aw / 2.0)))
            yo = b["yo"]
        else:
            if accent == "diaeresis":
                src = chars[ord(".")]
                dot = {n: crop(t["px"], src) for n, t in atlases.items()}
                d0, d1, dx0, dx1 = ink_box(dot["basilea_w.pvr"])
                dot = {n: v[d0:d1 + 1, dx0:dx1 + 1] for n, v in dot.items()}
                dh, dw = next(iter(dot.values())).shape
                acc = {n: np.zeros((dh, dw * 3), np.uint16) for n in atlases}
                for n in atlases:
                    acc[n][:, :dw] = dot[n]
                    acc[n][:, 2 * dw:] = dot[n]
            else:
                src = chars[{"acute": ord("`"), "grave": ord("`"), "circ": ord("^"), "tilde": ord("~")}[accent]]
                acc = {n: crop(t["px"], src) for n, t in atlases.items()}
                a0, a1, ax0, ax1 = ink_box(acc["basilea_w.pvr"])
                acc = {n: v[a0:a1 + 1, ax0:ax1 + 1] for n, v in acc.items()}
                if accent == "acute":
                    acc = {n: v[:, ::-1] for n, v in acc.items()}
            ah, aw = next(iter(acc.values())).shape
            ax = int(round(base_mid - aw / 2.0))
            shift = max(0, -ax)
            body_top = by0  # first ink row of the base glyph
            H = ah + gap + (b["h"] - body_top)
            W = max(b["w"] + shift, ax + shift + aw)
            canvas = {n: np.zeros((H, W), np.uint16) for n in atlases}
            for n in atlases:
                overlay(canvas[n], parts[n][body_top:], ah + gap, shift)
                overlay(canvas[n], acc[n], 0, ax + shift)
            yo = b["yo"] + body_top - ah - gap
            b = dict(b, xo=b["xo"] - shift)

        h, w = next(iter(canvas.values())).shape
        spot = find_free(occupied, h, w)
        if spot is None:
            raise SystemExit("no room left in the BASILEA atlas for glyph 0x%02X" % code)
        y, x = spot
        for n, t in atlases.items():
            t["px"][y:y + h, x:x + w] = canvas[n]
        occupied[y - 1:y + h + 1, x - 1:x + w + 1] = True
        new_chars[code] = dict(x=x, y=y, w=w, h=h, xo=b["xo"], yo=yo, xa=chars[ord(base)]["xa"],
                               page=b["page"], chnl=b["chnl"])

    chars.update(new_chars)
    chars_block[1] = b"".join(
        CHAR.pack(cid, c["x"], c["y"], c["w"], c["h"], c["xo"], c["yo"], c["xa"], c["page"], c["chnl"])
        for cid, c in sorted(chars.items()))
    write_fnt(os.path.join(folder, "basilea.fnt"), magic, blocks)
    for n, t in atlases.items():
        pvrfont.write(os.path.join(folder, n), t)


def main(folder):
    os.makedirs(ORIG, exist_ok=True)
    for f in FILES:
        if not os.path.exists(os.path.join(ORIG, f)):
            shutil.copy2(os.path.join(folder, f), os.path.join(ORIG, f))
        shutil.copy2(os.path.join(ORIG, f), os.path.join(folder, f))
    pixel_font(os.path.join(folder, "GDMNUFNT.pvr"))
    smooth_font(folder)
    print("accented glyphs added in", folder)


if __name__ == "__main__":
    main(sys.argv[1])
