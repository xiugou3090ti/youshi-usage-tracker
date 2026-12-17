"""Generate the YouShi app icon (dark tile + lime progress ring + play mark)."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "Assets"
ASSETS.mkdir(exist_ok=True)

S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))

# soft outer shadow
shadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
sd = ImageDraw.Draw(shadow)
sd.rounded_rectangle((64, 86, S - 64, S - 42), radius=238, fill=(0, 0, 0, 160))
shadow = shadow.filter(ImageFilter.GaussianBlur(34))
img.alpha_composite(shadow)

# main rounded tile, vertical dark gradient
tile = Image.new("RGBA", (S, S), (0, 0, 0, 0))
td = ImageDraw.Draw(tile)
top = (30, 42, 58, 255)
bottom = (12, 18, 27, 255)
mask = Image.new("L", (S, S), 0)
ImageDraw.Draw(mask).rounded_rectangle((70, 60, S - 70, S - 60), radius=232, fill=255)
grad = Image.new("RGBA", (S, S))
gd = ImageDraw.Draw(grad)
for y in range(60, S - 60):
    t = (y - 60) / (S - 120)
    gd.line((0, y, S, y), fill=(int(top[0] * (1 - t) + bottom[0] * t), int(top[1] * (1 - t) + bottom[1] * t), int(top[2] * (1 - t) + bottom[2] * t), 255))
img.paste(grad, (0, 0), mask)
d = ImageDraw.Draw(img)

# lime progress ring: nearly closed, rounded ends
cx, cy = S // 2, S // 2
r = 292
ring_w = 96
bbox = (cx - r, cy - r, cx + r, cy + r)
# start at -82 degrees, sweep 322 degrees (clockwise)
d.arc(bbox, start=-86, end=236, fill=(200, 243, 106, 255), width=ring_w)
import math
for ang in (-86, 236):
    rad = math.radians(ang)
    px = cx + math.cos(rad) * r
    py = cy + math.sin(rad) * r
    cap = ring_w / 2
    d.ellipse((px - cap, py - cap, px + cap, py + cap), fill=(200, 243, 106, 255))

# inner dark disc to sharpen ring
d.ellipse((cx - r + ring_w // 2, cy - r + ring_w // 2, cx + r - ring_w // 2, cy + r - ring_w // 2), fill=(16, 24, 34, 255))

# play mark (rounded triangle via polygon + round joins illusion)
offset_x = 26
play = [(cx - 96 + offset_x, cy - 150), (cx - 96 + offset_x, cy + 150), (cx + 176 + offset_x, cy)]
d.polygon(play, fill=(200, 243, 106, 255))
# round the corners
for (px, py) in play:
    rr = 26
    d.ellipse((px - rr, py - rr, px + rr, py + rr), fill=(200, 243, 106, 255))

# small dot accent top-right
d.ellipse((S - 222, 190, S - 162, 250), fill=(255, 158, 109, 255))

img.save(ASSETS / "logo.png")
sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
img.save(ASSETS / "app.ico", format="ICO", sizes=[(s, s) for s in sizes])
print("icon written:", ASSETS / "app.ico")
