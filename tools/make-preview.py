# Generates Content/preview.png (512x512) for the Workshop page and the in-game mod list.
import os
import random

from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SIZE = 512
random.seed(20261201)


def load_font(candidates, size):
    """First font that exists; falls back to Pillow's built-in font."""
    for path in candidates:
        if os.path.exists(path):
            return ImageFont.truetype(path, size)
    try:
        return ImageFont.load_default(size)
    except TypeError:
        return ImageFont.load_default()

img = Image.new("RGB", (SIZE, SIZE), (7, 10, 20))
px = img.load()

# Deep-space background: vertical gradient plus a soft cyan nebula glow.
for y in range(SIZE):
    for x in range(0, SIZE, 2):
        t = y / SIZE
        r = int(7 + 8 * t)
        g = int(12 + 16 * t)
        b = int(26 + 30 * t)
        px[x, y] = (r, g, b)
        if x + 1 < SIZE:
            px[x + 1, y] = (r, g, b)

glow = Image.new("RGB", (SIZE, SIZE), (0, 0, 0))
gdraw = ImageDraw.Draw(glow)
gdraw.ellipse((60, 40, 470, 400), fill=(18, 70, 92))
gdraw.ellipse((150, 90, 400, 330), fill=(24, 96, 118))
glow = glow.filter(ImageFilter.GaussianBlur(70))
img = Image.blend(img, Image.blend(img, glow, 0.55), 0.8)

draw = ImageDraw.Draw(img)

# Stars.
for _ in range(140):
    x = random.randint(0, SIZE - 1)
    y = random.randint(0, SIZE - 1)
    a = random.randint(40, 210)
    s = 1 if random.random() < 0.85 else 2
    draw.ellipse((x, y, x + s, y + s), fill=(a, a + 20, min(255, a + 45)))

CYAN = (86, 232, 255)
AMBER = (255, 186, 84)
SLOT_FILL = (14, 24, 34)

# Inventory slot with a cyan frame.
slot = (128, 96, 384, 352)
shadow = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
sd = ImageDraw.Draw(shadow)
sd.rounded_rectangle((slot[0] + 6, slot[1] + 10, slot[2] + 6, slot[3] + 10), 26, fill=(0, 0, 0, 170))
shadow = shadow.filter(ImageFilter.GaussianBlur(14))
img = Image.alpha_composite(img.convert("RGBA"), shadow).convert("RGB")
draw = ImageDraw.Draw(img)

draw.rounded_rectangle(slot, 24, fill=SLOT_FILL, outline=CYAN, width=4)
draw.rounded_rectangle((slot[0] + 10, slot[1] + 10, slot[2] - 10, slot[3] - 10), 16, outline=(30, 96, 112), width=2)

# Item silhouette: a compact sci-fi tool/weapon made of simple shapes.
cx, cy = 256, 214
body = (168, 176, 344, 244)
draw.rounded_rectangle(body, 10, fill=(198, 214, 226))
draw.rounded_rectangle((176, 186, 300, 214), 8, fill=(232, 241, 247))
draw.rounded_rectangle((338, 198, 372, 222), 6, fill=(150, 166, 178))
draw.polygon([(196, 244), (232, 244), (222, 286), (186, 286)], fill=(126, 106, 78))
draw.rounded_rectangle((162, 232, 214, 256), 6, fill=(96, 108, 120))
draw.rounded_rectangle((250, 196, 268, 216), 4, fill=CYAN)

# Equip arrow badge overlapping the slot's bottom-right corner.
badge_center = (368, 336)
draw.ellipse((badge_center[0] - 54, badge_center[1] - 54, badge_center[0] + 54, badge_center[1] + 54),
             fill=(10, 18, 26), outline=AMBER, width=5)
draw.polygon([(368, 300), (398, 334), (378, 334), (378, 368), (358, 368), (358, 334), (338, 334)],
             fill=AMBER)

# Mouse cursor hint.
cur = [(404, 372), (404, 430), (418, 418), (430, 444), (442, 438), (430, 412), (448, 412)]
draw.polygon(cur, fill=(245, 250, 255), outline=(12, 18, 26))

zh_font = load_font([
    r"C:\Windows\Fonts\msyhbd.ttc",
    "/System/Library/Fonts/PingFang.ttc",
    "/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc",
    "/usr/share/fonts/truetype/noto/NotoSansCJK-Bold.ttc",
], 54)
en_font = load_font([
    r"C:\Windows\Fonts\consolab.ttf",
    "/System/Library/Fonts/Menlo.ttc",
    "/usr/share/fonts/truetype/dejavu/DejaVuSansMono-Bold.ttf",
], 21)

title = "双击装备"
tw = draw.textlength(title, font=zh_font)
draw.text(((SIZE - tw) / 2, 388), title, font=zh_font, fill=(240, 249, 255),
          stroke_width=3, stroke_fill=(4, 12, 20))

sub = "DOUBLE-CLICK TO EQUIP"
sw = draw.textlength(sub, font=en_font)
draw.text(((SIZE - sw) / 2, 456), sub, font=en_font, fill=AMBER)

# Subtle vignette + scanlines for the CRT look of the game.
vignette = Image.new("L", (SIZE, SIZE), 0)
vd = ImageDraw.Draw(vignette)
vd.ellipse((-90, -90, SIZE + 90, SIZE + 90), fill=120)
vignette = vignette.filter(ImageFilter.GaussianBlur(90))
dark = Image.new("RGB", (SIZE, SIZE), (2, 6, 12))
img = Image.composite(img, dark, vignette.point(lambda v: 120 + v))

draw = ImageDraw.Draw(img, "RGBA")
for y in range(0, SIZE, 3):
    draw.line((0, y, SIZE, y), fill=(0, 0, 0, 26))

out = os.path.join(ROOT, "Content", "preview.png")
img.save(out, "PNG", optimize=True)
print("written", out)
