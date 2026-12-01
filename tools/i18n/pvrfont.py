"""Read/write the small twiddled 16-bit PVR textures openMenu uses for fonts."""
import struct
import numpy as np

def _twiddle_index(x, y):
    # bit0 = y, bit1 = x (matches KOS TWIDOUT)
    r = 0
    b = 0
    while (1 << b) <= max(x, y) or b == 0:
        r |= ((y >> b) & 1) << (2 * b)
        r |= ((x >> b) & 1) << (2 * b + 1)
        b += 1
        if b > 12:
            break
    return r

def _twiddle_map(w, h):
    n = min(w, h)
    idx = np.zeros((h, w), dtype=np.int64)
    for y in range(h):
        for x in range(w):
            # square blocks of n x n stacked along the long side
            bx, by = x // n, y // n
            block = bx + by
            idx[y, x] = block * n * n + _twiddle_index(x % n, y % n)
    return idx

def read(path):
    d = open(path, "rb").read()
    o = d.find(b"PVRT")
    size, pixfmt, datafmt, _, w, h = struct.unpack_from("<IBBHHH", d, o + 4)
    data = np.frombuffer(d, dtype="<u2", count=w * h, offset=o + 16)
    if datafmt == 1:
        img = data[_twiddle_map(w, h)]
    else:
        img = data.reshape(h, w)
    return dict(header=d[:o + 16], pixfmt=pixfmt, datafmt=datafmt, w=w, h=h, px=img.copy())

def write(path, t):
    img = t["px"]
    if t["datafmt"] == 1:
        flat = np.zeros(t["w"] * t["h"], dtype="<u2")
        flat[_twiddle_map(t["w"], t["h"]).ravel()] = img.ravel()
    else:
        flat = img.ravel().astype("<u2")
    open(path, "wb").write(t["header"] + flat.tobytes())

def to_rgba(t):
    p = t["px"].astype(np.uint32)
    if t["pixfmt"] == 0:  # ARGB1555
        a = np.where(p & 0x8000, 255, 0); r = ((p >> 10) & 31) * 255 // 31; g = ((p >> 5) & 31) * 255 // 31; b = (p & 31) * 255 // 31
    elif t["pixfmt"] == 2:  # ARGB4444
        a = ((p >> 12) & 15) * 17; r = ((p >> 8) & 15) * 17; g = ((p >> 4) & 15) * 17; b = (p & 15) * 17
    else:
        raise ValueError("pixel format %d" % t["pixfmt"])
    return np.stack([r, g, b, a], -1).astype(np.uint8)
