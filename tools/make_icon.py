from PIL import Image, ImageDraw
import io
import os
import struct

BASE = 1024.0
SS = 8
TOP = (112, 176, 255)
BOT = (6, 74, 200)

P0 = (0.150, 0.845)
P1 = (0.480, 0.850)
P2 = (0.500, 0.400)
P3 = (0.790, 0.255)


def grad(size):
    g = Image.new("RGBA", (size, size))
    d = ImageDraw.Draw(g)
    for y in range(size):
        t = y / (size - 1)
        d.line([(0, y), (size, y)],
               fill=tuple(int(TOP[i] + (BOT[i] - TOP[i]) * t) for i in range(3)) + (255,))
    return g


def bezier(n=1400):
    pts = []
    for i in range(n + 1):
        t = i / float(n)
        u = 1.0 - t
        x = (u * u * u * P0[0] + 3 * u * u * t * P1[0]
             + 3 * u * t * t * P2[0] + t * t * t * P3[0])
        y = (u * u * u * P0[1] + 3 * u * u * t * P1[1]
             + 3 * u * t * t * P2[1] + t * t * t * P3[1])
        pts.append((x, y))
    return pts


def style(target):
    if target <= 24:
        # 小尺寸：加粗主茎、放大圆点，三点拉开，避免糊成一团
        return 0.018, 0.112, 0.244, (0.04, 0.545, 0.830)
    if target <= 48:
        return 0.024, 0.096, 0.222, (0.0, 0.480, 0.760)
    return 0.042, 0.058, 0.142, (0.0, 0.360, 0.690)


def build(target):
    px = int(target * SS)
    lw, rs, rb, ts = style(target)
    curve = [(x * px, y * px) for x, y in bezier()]
    r_line = lw * px / 2.0

    mask = Image.new("L", (px, px), 0)
    d = ImageDraw.Draw(mask)
    step = max(1, int(r_line / 3) or 1)
    for i in range(0, len(curve), step):
        cx, cy = curve[i]
        d.ellipse([cx - r_line, cy - r_line, cx + r_line, cy + r_line], fill=255)

    for t in ts:
        idx = int(round(t * (len(curve) - 1)))
        cx, cy = curve[idx]
        r = rs * px
        d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=255)

    bx, by = curve[-1]
    r = rb * px
    d.ellipse([bx - r, by - r, bx + r, by + r], fill=255)

    icon = Image.new("RGBA", (px, px), (0, 0, 0, 0))
    icon.paste(grad(px), (0, 0), mask)
    return icon.resize((target, target), Image.LANCZOS)


def write_ico(imgs, path):
    blobs = []
    for im in imgs:
        buf = io.BytesIO()
        im.save(buf, format="PNG")
        blobs.append((im.size[0], buf.getvalue()))
    n = len(blobs)
    out = bytearray(struct.pack("<HHH", 0, 1, n))
    offset = 6 + 16 * n
    for size, data in blobs:
        dim = 0 if size >= 256 else size
        out += struct.pack("<BBBBHHII", dim, dim, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    for _, data in blobs:
        out += data
    with open(path, "wb") as f:
        f.write(bytes(out))


base = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
frames = {s: build(s) for s in sizes}
for folder_path in (os.path.join(base, "assets"), os.path.join(base, "winui", "Assets")):
    os.makedirs(folder_path, exist_ok=True)
    frames[256].save(os.path.join(folder_path, "icon.png"))
    write_ico([frames[s] for s in sizes], os.path.join(folder_path, "icon.ico"))

pv = Image.new("RGBA", (900, 470), (255, 255, 255, 255))
pd = ImageDraw.Draw(pv)
pd.rectangle([0, 235, 900, 470], fill=(28, 28, 30, 255))
x = 26
for s in (16, 20, 24, 32, 48, 64):
    pv.alpha_composite(frames[s], (x, 118 - s // 2))
    pv.alpha_composite(frames[s], (x, 352 - s // 2))
    x += s + 24
big = frames[256].resize((200, 200), Image.LANCZOS)
pv.alpha_composite(big, (660, 14))
pv.alpha_composite(big, (660, 240))
pv.save(os.path.join(os.environ["TEMP"], "winremain_icon_preview.png"))

for s in (16, 24, 32, 48):
    frames[s].resize((s * 8, s * 8), Image.NEAREST).save(
        os.path.join(os.environ["TEMP"], "ico_%d.png" % s))
print("ICON_OK")
