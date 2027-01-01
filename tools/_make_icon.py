from PIL import Image, ImageDraw

S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
ink = (31, 58, 102, 255)
accent = (32, 128, 128, 255)
light = (232, 240, 248, 255)
w = 44

# --- disk: bottom-left ---
cx, cy, r = 400, 620, 250
d.ellipse([cx-r, cy-r, cx+r, cy+r], fill=light, outline=ink, width=w)
d.ellipse([cx-72, cy-72, cx+72, cy+72], outline=ink, width=w)
d.ellipse([cx-22, cy-22, cx+22, cy+22], fill=accent)
# platter track arcs
d.arc([cx-170, cy-170, cx+170, cy+170], start=200, end=260, fill=accent, width=26)
d.arc([cx-170, cy-170, cx+170, cy+170], start=20, end=80, fill=accent, width=26)

# --- broom: handle from top-right to collar; head fan pointing down-left ---
# handle
d.line([880, 96, 640, 408], fill=ink, width=w)
# collar (small rectangle perpendicular to handle)
import math
ang = math.radians(90)
hx, hy = 640, 408
d.line([hx - 70, hy - 40, hx + 60, hy - 80], fill=ink, width=w)

# bristle fan: from collar, spreading down-left toward disk gap
pts = [(600, 430), (520, 470), (440, 560), (430, 640),
       (500, 660), (580, 600), (650, 520)]
d.polygon(pts, fill=light, outline=ink)
d.line(pts + [pts[0]], fill=ink, width=w, joint="curve")
# bristle lines
for i, t in enumerate((0.3, 0.55, 0.8)):
    x0 = 600 - 160 * t
    y0 = 430 + 100 * t
    d.line([x0, y0, x0 - 60, y0 + 120], fill=ink, width=20)

# --- sparkles top-left ---
def star(x, y, r, color, width=28):
    d.line([x-r, y, x+r, y], fill=color, width=width)
    d.line([x, y-r, x, y+r], fill=color, width=width)

star(200, 190, 58, accent)
star(320, 100, 30, accent)

img.save("assets/app-256.png")
sizes = [(256,256),(128,128),(64,64),(48,48),(32,32),(24,24),(16,16)]
img.resize((256,256), Image.LANCZOS).save("assets/app.ico", format="ICO", sizes=sizes)
print("icon written")
