"""Generate CleanC icon candidates + preview sheet.

Design: rounded-square tile + bold geometric letter C (ring arc, round caps)
with a small 4-point 'clean' sparkle sitting in the C opening.
"""
import math
from PIL import Image, ImageDraw, ImageFilter

OUT = "."


def lerp(a, b, t):
    return a + (b - a) * t


def lerp_color(c1, c2, t):
    return tuple(int(round(lerp(c1[i], c2[i], t))) for i in range(3))


def gradient_tile(size, c_tl, c_br, radius_frac=0.225):
    """Rounded square filled with a diagonal linear gradient (RGBA)."""
    ss = size
    grad = Image.new("RGB", (ss, ss))
    px = grad.load()
    for y in range(ss):
        for x in range(ss):
            t = (x + y) / (2 * ss - 2)
            px[x, y] = lerp_color(c_tl, c_br, t)
    mask = Image.new("L", (ss, ss), 0)
    d = ImageDraw.Draw(mask)
    r = int(ss * radius_frac)
    d.rounded_rectangle([0, 0, ss - 1, ss - 1], radius=r, fill=255)
    out = Image.new("RGBA", (ss, ss), (0, 0, 0, 0))
    out.paste(grad, (0, 0), mask)
    return out


def arc_ring(img, center, radius, thickness, start_deg, end_deg, color):
    """Ring arc with round caps. Angles in screen degrees (0=right, clockwise)."""
    cx, cy = center
    d = ImageDraw.Draw(img)
    half = thickness / 2.0
    # body polygon between outer and inner radius
    steps = 240
    pts_outer = []
    pts_inner = []
    for i in range(steps + 1):
        a = math.radians(lerp(start_deg, end_deg, i / steps))
        pts_outer.append((cx + (radius + half) * math.cos(a), cy + (radius + half) * math.sin(a)))
        pts_inner.append((cx + (radius - half) * math.cos(a), cy + (radius - half) * math.sin(a)))
    poly = pts_outer + pts_inner[::-1]
    d.polygon(poly, fill=color)
    for a_deg in (start_deg, end_deg):
        a = math.radians(a_deg)
        ex = cx + radius * math.cos(a)
        ey = cy + radius * math.sin(a)
        d.ellipse([ex - half, ey - half, ex + half, ey + half], fill=color)


def sparkle(img, center, size, color, inner=0.16):
    """4-point sparkle (concave star) with slightly rounded feel."""
    cx, cy = center
    d = ImageDraw.Draw(img)
    pts = []
    n = 4
    for i in range(n * 2):
        ang = math.radians(-90 + i * (180.0 / n))
        r = size if i % 2 == 0 else size * inner
        pts.append((cx + r * math.cos(ang), cy + r * math.sin(ang)))
    # smooth concave edges by sampling quadratic-ish curves toward the center
    smooth = []
    for i in range(len(pts)):
        p0 = pts[i]
        p1 = pts[(i + 1) % len(pts)]
        # control point pulled toward center
        ctrl = (cx + (p0[0] + p1[0] - 2 * cx) * 0.28, cy + (p0[1] + p1[1] - 2 * cy) * 0.28)
        for k in range(12):
            t = k / 12.0
            x = (1 - t) ** 2 * p0[0] + 2 * (1 - t) * t * ctrl[0] + t ** 2 * p1[0]
            y = (1 - t) ** 2 * p0[1] + 2 * (1 - t) * t * ctrl[1] + t ** 2 * p1[1]
            smooth.append((x, y))
    d.polygon(smooth, fill=color)


def soft_highlight(size):
    """subtle top gloss overlay (white, low alpha, fading downward)."""
    ov = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    px = ov.load()
    for y in range(size):
        a = int(max(0.0, 38 - (y / size) * 46))
        for x in range(size):
            px[x, y] = (255, 255, 255, max(0, a))
    return ov


def build_master(size=2048, variant="bright"):
    S = size
    if variant == "bright":
        tile = gradient_tile(S, (0x2F, 0x8B, 0xF7), (0x0B, 0x8F, 0xB8), 0.225)  # blue -> teal-blue
        c_col = (0xFF, 0xFF, 0xFF, 255)
        spark_col = (0xFF, 0xE7, 0x8A, 255)
    elif variant == "dark":
        tile = gradient_tile(S, (0x14, 0x22, 0x38), (0x0C, 0x2B, 0x47), 0.225)
        c_col = (0x4C, 0xD4, 0xFF, 255)
        spark_col = (0xFF, 0xE7, 0x8A, 255)
    elif variant == "teal":
        tile = gradient_tile(S, (0x10, 0xB9, 0x81), (0x0E, 0x74, 0x90), 0.225)
        c_col = (0xFF, 0xFF, 0xFF, 255)
        spark_col = (0xD9, 0xFB, 0xFF, 255)
    else:
        raise ValueError(variant)

    img = tile
    # gloss
    hl = soft_highlight(S)
    mask = Image.new("L", (S, S), 0)
    md = ImageDraw.Draw(mask)
    md.rounded_rectangle([0, 0, S - 1, S - 1], radius=int(S * 0.225), fill=255)
    img.alpha_composite(Image.composite(hl, Image.new("RGBA", (S, S), (0, 0, 0, 0)), mask))

    # subtle rim: darker edge ring for depth
    rim = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    rd = ImageDraw.Draw(rim)
    rd.rounded_rectangle([0, 0, S - 1, S - 1], radius=int(S * 0.225), outline=(0, 0, 0, 46), width=max(2, int(S * 0.012)))
    img.alpha_composite(rim)

    cx = cy = S / 2.0
    R = S * 0.255          # centreline radius of the C
    T = S * 0.175          # stroke thickness
    arc_ring(img, (cx, cy), R, T, 42, 318, c_col)

    # sparkle in the opening (right side, slightly above centre)
    sx = cx + R * math.cos(math.radians(-6)) + S * 0.035
    sy = cy + R * math.sin(math.radians(-6)) - S * 0.005
    sparkle(img, (sx, sy), S * 0.072, spark_col)
    return img


def resize(img, size):
    return img.resize((size, size), Image.LANCZOS)


def preview_sheet(paths, out_png):
    """Sheet: each candidate on light / dark / blue backgrounds at several sizes."""
    sizes = [256, 128, 64, 48, 32, 24, 16]
    bg_light = (243, 243, 243)
    bg_dark = (30, 30, 30)
    pad = 24
    cell_w = max(sizes) + pad * 2
    row_h = max(sizes) + pad
    W = cell_w * len(sizes)
    H = row_h * len(paths) * 2
    sheet = Image.new("RGB", (W, H), bg_light)
    d = ImageDraw.Draw(sheet)
    y0 = 0
    for p in paths:
        im = Image.open(p).convert("RGBA")
        for bg in (bg_light, bg_dark):
            d.rectangle([0, y0, W, y0 + row_h], fill=bg)
            x = 0
            for s in sizes:
                ic = resize(im, s)
                ox = x + (cell_w - s) // 2
                oy = y0 + (row_h - s) // 2
                if bg == bg_dark or True:
                    sheet.paste(ic, (ox, oy), ic)
                x += cell_w
            y0 += row_h
    sheet.save(out_png)


if __name__ == "__main__":
    variants = ["bright", "dark", "teal"]
    paths = []
    for v in variants:
        m = build_master(2048, v)
        p = f"{OUT}/master_{v}.png"
        m.save(p)
        # also save a 256 png for viewing
        resize(m, 512).save(f"{OUT}/view_{v}.png")
        paths.append(p)
    preview_sheet(paths, f"{OUT}/sheet.png")
    print("done")
