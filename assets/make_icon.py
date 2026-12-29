# Draws the Map Collector icon: a collection list with a hit circle and a plus.
from PIL import Image, ImageDraw
import os
S = 1024
def draw(small):
    img = Image.new('RGBA', (S, S))
    top, bottom = (76, 103, 190), (28, 34, 92)
    grad = Image.new('RGBA', (S, S))
    g = ImageDraw.Draw(grad)
    for y in range(S):
        t = y / S
        g.line([(0, y), (S, y)], fill=tuple(int(a + (b - a) * t) for a, b in zip(top, bottom)) + (255,))
    mask = Image.new('L', (S, S))
    ImageDraw.Draw(mask).rounded_rectangle([24, 24, S - 24, S - 24], 230, fill=255)
    img.paste(grad, (0, 0), mask)
    d = ImageDraw.Draw(img)
    white, soft = (255, 255, 255, 255), (178, 192, 245, 255)
    def line(x0, x1, y, w, c):
        d.rounded_rectangle([x0, y - w // 2, x1, y + w // 2], w // 2, fill=c)
    def dot(x, y, r, c):
        d.ellipse([x - r, y - r, x + r, y + r], fill=c)
    w = 118 if small else 92
    rows = (282, 512, 742)
    for i, y in enumerate(rows):
        dot(200, y, w // 2 + 8, soft)
        line(340, (840, 600, 540)[i], y, w, white)
    # hit circle with a plus: "add this map"
    cx, cy, r = 722, 690, 214
    dot(cx, cy, r + 40, (30, 38, 100, 255))
    dot(cx, cy, r, white)
    ink = (48, 66, 148, 255)
    arm, t = 118, 66 if small else 52
    line(cx - arm, cx + arm, cy, t, ink)
    d.rounded_rectangle([cx - t // 2, cy - arm, cx + t // 2, cy + arm], t // 2, fill=ink)
    return img
sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
frames = [draw(n <= 32).resize((n, n), Image.LANCZOS) for n in sizes]
frames[-1].save('assets/icon.ico', sizes=[(n, n) for n in sizes], append_images=frames[:-1])
draw(False).resize((64, 64), Image.LANCZOS).save('ui/icon.png')
draw(False).resize((512, 512), Image.LANCZOS).save('assets/icon.png')
