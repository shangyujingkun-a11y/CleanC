"""Build the final multi-size CleanC.ico.

Classic layout: DIB frames (32bpp BGRA + AND mask) for 16..128, PNG frame for 256.
Small sizes (<=24) come from the sparkle-free master so the C stays a clean glyph.
"""
import io
import math
import struct
from PIL import Image

import gen_icon as g


def make_masters():
    # monkey-patch sparkle size a touch larger for the full-detail master
    orig_sparkle = g.sparkle

    def bigger_sparkle(img, center, size, color, inner=0.16):
        return orig_sparkle(img, center, size * 1.08, color, inner)

    g.sparkle = bigger_sparkle
    full = g.build_master(2048, "bright")
    g.sparkle = lambda *a, **k: None
    plain = g.build_master(2048, "bright")
    g.sparkle = orig_sparkle
    return full, plain


def frame_resize(master, s):
    return master.resize((s, s), Image.LANCZOS)


def dib_bytes(frame):
    """BITMAPINFOHEADER + bottom-up BGRA pixels + zero AND mask."""
    s = frame.width
    header = struct.pack("<IiiHHIIiiII", 40, s, s * 2, 1, 32, 0, s * s * 4, 0, 0, 0, 0)
    raw = frame.convert("RGBA").tobytes("raw", "BGRA")
    rows = [raw[y * s * 4:(y + 1) * s * 4] for y in range(s)]
    pixels = b"".join(reversed(rows))
    and_row = ((s + 31) // 32) * 4
    and_mask = b"\x00" * (and_row * s)
    return header + pixels + and_mask


def png_bytes(frame):
    buf = io.BytesIO()
    frame.save(buf, "PNG", optimize=True)
    return buf.getvalue()


def write_ico(path, frames):
    # frames: list of (size, bytes)
    frames = sorted(frames, key=lambda t: t[0])
    n = len(frames)
    out = bytearray()
    out += struct.pack("<HHH", 0, 1, n)
    offset = 6 + 16 * n
    entries = bytearray()
    blobs = bytearray()
    for s, data in frames:
        entries += struct.pack("<BBBBHHII", s if s < 256 else 0, s if s < 256 else 0, 0, 0, 1, 32, len(data), offset)
        blobs += data
        offset += len(data)
    out += entries + blobs
    with open(path, "wb") as f:
        f.write(out)
    return len(out)


if __name__ == "__main__":
    import os
    here = os.path.dirname(os.path.abspath(__file__))
    out_ico = os.path.normpath(os.path.join(here, "..", "CleanC.ico"))
    full, plain = make_masters()
    full.save(os.path.join(here, "master_final.png"))
    frames = []
    for s in (16, 20, 24):
        frames.append((s, dib_bytes(frame_resize(plain, s))))
    for s in (32, 40, 48, 64, 128):
        frames.append((s, dib_bytes(frame_resize(full, s))))
    frames.append((256, png_bytes(frame_resize(full, 256))))
    total = write_ico(out_ico, frames)

    # quick sanity: reopen with PIL and list sizes
    im = Image.open(out_ico)
    print("wrote:", out_ico)
    print("ico bytes:", total, "sizes:", sorted(im.info.get("sizes", [])))
