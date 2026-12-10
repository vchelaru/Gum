import math, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

OUT = sys.argv[1]
os.makedirs(OUT, exist_ok=True)
S = 3  # supersample
W, H = 1180, 600
CANVAS_W = 860
FONT = "C:/Windows/Fonts/segoeui.ttf"
FONTB = "C:/Windows/Fonts/segoeuib.ttf"

WHITE = (255, 255, 255, 255)
YELLOW = (255, 220, 40, 255)
GREY = (200, 200, 200, 255)
RED = (230, 40, 40, 255)
GREEN = (40, 170, 40, 255)
DIM = (255, 255, 255, 110)

def font(sz, bold=False):
    return ImageFont.truetype(FONTB if bold else FONT, int(sz * S))

def P(x, y):
    return (x * S, y * S)

class Mock:
    def __init__(self, title, rows, focused, hovered=None):
        self.img = Image.new("RGBA", (W * S, H * S), (43, 43, 43, 255))
        self.d = ImageDraw.Draw(self.img, "RGBA")
        self.title = title
        self.rows = rows
        self.focused = focused
        self.hovered = hovered
        # screen bounds with checkerboard
        self.sx, self.sy, self.sw, self.sh = 40, 70, 780, 500
        c = 16
        for yy in range(self.sy, self.sy + self.sh, c):
            for xx in range(self.sx, self.sx + self.sw, c):
                col = 150 if ((xx - self.sx) // c + (yy - self.sy) // c) % 2 == 0 else 170
                self.d.rectangle([P(xx, yy), P(min(xx + c, self.sx + self.sw) - 0.01, min(yy + c, self.sy + self.sh) - 0.01)], fill=(col, col, col, 255))
        self.d.rectangle([P(self.sx, self.sy), P(self.sx + self.sw, self.sy + self.sh)], outline=(255, 255, 255, 90), width=S)
        # header
        self.d.rectangle([P(0, 0), P(W, 50)], fill=(30, 30, 30, 255))
        self.d.text(P(16, 12), title, font=font(18, True), fill=WHITE)
        self.panel()

    def panel(self):
        x0 = CANVAS_W
        d = self.d
        d.rectangle([P(x0, 50), P(W, H)], fill=(37, 37, 38, 255))
        d.text(P(x0 + 14, 62), "Variables", font=font(14, True), fill=(220, 220, 220, 255))
        d.text(P(x0 + 14, 88), "Gradient", font=font(12, True), fill=(160, 160, 160, 255))
        y = 112
        for name, val in self.rows:
            bg = None
            if name == self.hovered:
                bg = (62, 62, 66, 255)
            d.rectangle([P(x0 + 8, y), P(W - 8, y + 30)], fill=bg or (37, 37, 38, 255))
            d.text(P(x0 + 16, y + 6), name, font=font(12), fill=(210, 210, 210, 255))
            bx = x0 + 165
            box_outline = (0, 122, 204, 255) if name == self.focused else (85, 85, 85, 255)
            bw = 2 if name == self.focused else 1
            d.rectangle([P(bx, y + 3), P(W - 14, y + 27)], fill=(30, 30, 30, 255), outline=box_outline, width=bw * S)
            d.text(P(bx + 6, y + 6), val, font=font(12), fill=(230, 230, 230, 255))
            y += 32

    # ---------- shape ----------
    def shape(self, x, y, w, h, colfn, radius=18):
        self.bx, self.by, self.bw, self.bh = x, y, w, h
        xs = np.arange(int(x * S), int((x + w) * S)) / S
        ys = np.arange(int(y * S), int((y + h) * S)) / S
        X, Y = np.meshgrid(xs, ys)
        rgb = colfn(X, Y)
        tile = Image.fromarray(rgb.astype(np.uint8), "RGB").convert("RGBA")
        mask = Image.new("L", tile.size, 0)
        ImageDraw.Draw(mask).rounded_rectangle([0, 0, tile.size[0] - 1, tile.size[1] - 1], radius=radius * S, fill=255)
        self.img.paste(tile, (int(x * S), int(y * S)), mask)

    def selection(self):
        d = self.d
        x, y, w, h = self.bx, self.by, self.bw, self.bh
        # origin lines to parent (screen) edges
        self.line(self.sx, y, x, y, (230, 40, 40, 180), 1)
        self.line(x, self.sy, x, y, (40, 170, 40, 180), 1)
        d.rectangle([P(x, y), P(x + w, y + h)], outline=WHITE, width=S)
        hs = 12  # ResizeHandleLayout.HandleSize; white outer LineRectangle + black inner one inset 1px
        for hx in (x, x + w / 2, x + w):
            for hy in (y, y + h / 2, y + h):
                if hx == x + w / 2 and hy == y + h / 2:
                    continue
                d.rectangle([P(hx - hs / 2, hy - hs / 2), P(hx + hs / 2, hy + hs / 2)], outline=WHITE, width=S)
                d.rectangle([P(hx - hs / 2 + 1, hy - hs / 2 + 1), P(hx + hs / 2 - 1, hy + hs / 2 - 1)], outline=(0, 0, 0, 255), width=S)
        # origin X
        self.line(x - 5, y - 5, x + 5, y + 5, WHITE, 1)
        self.line(x - 5, y + 5, x + 5, y - 5, WHITE, 1)

    # ---------- primitives ----------
    def line(self, x1, y1, x2, y2, col, width=1.0, shadow=False):
        if shadow:
            self.d.line([P(x1, y1), P(x2, y2)], fill=(0, 0, 0, 120), width=int((width + 2) * S))
        self.d.line([P(x1, y1), P(x2, y2)], fill=col, width=max(1, int(width * S)))

    def dashed(self, x1, y1, x2, y2, col, width=1.0, dash=6, gap=4, shadow=False):
        L = math.hypot(x2 - x1, y2 - y1)
        if L == 0:
            return
        ux, uy = (x2 - x1) / L, (y2 - y1) / L
        t = 0
        while t < L:
            e = min(t + dash, L)
            self.line(x1 + ux * t, y1 + uy * t, x1 + ux * e, y1 + uy * e, col, width, shadow)
            t += dash + gap

    def circle(self, cx, cy, r, col, width=1.0, dashed=False, shadow=False):
        if not dashed:
            if shadow:
                self.d.ellipse([P(cx - r, cy - r), P(cx + r, cy + r)], outline=(0, 0, 0, 110), width=int((width + 2) * S))
            self.d.ellipse([P(cx - r, cy - r), P(cx + r, cy + r)], outline=col, width=max(1, int(width * S)))
        else:
            n = max(12, int(2 * math.pi * r / 10))
            for i in range(n):
                a0 = 360 * i / n
                a1 = a0 + 360 / n * 0.6
                if shadow:
                    self.d.arc([P(cx - r, cy - r), P(cx + r, cy + r)], a0, a1, fill=(0, 0, 0, 110), width=int((width + 2) * S))
                self.d.arc([P(cx - r, cy - r), P(cx + r, cy + r)], a0, a1, fill=col, width=max(1, int(width * S)))

    def dot(self, cx, cy, r, fill, outline=WHITE, ow=1.5):
        self.d.ellipse([P(cx - r - 1, cy - r - 1), P(cx + r + 1, cy + r + 1)], fill=(0, 0, 0, 120))
        self.d.ellipse([P(cx - r, cy - r), P(cx + r, cy + r)], fill=fill, outline=outline, width=int(ow * S))

    def crosshair(self, cx, cy, r, col, width=1.5, swatch=None):
        if swatch:
            self.d.ellipse([P(cx - r + 3, cy - r + 3), P(cx + r - 3, cy + r - 3)], fill=swatch)
        self.circle(cx, cy, r, col, width, shadow=True)
        arm = r + 5
        for (ax, ay, bx, by) in ((cx - arm, cy, cx - r + 3, cy), (cx + r - 3, cy, cx + arm, cy), (cx, cy - arm, cx, cy - r + 3), (cx, cy + r - 3, cx, cy + arm)):
            self.line(ax, ay, bx, by, col, width, shadow=True)

    def arrow(self, x1, y1, x2, y2, col, size=10, back=0):
        L = math.hypot(x2 - x1, y2 - y1)
        ux, uy = (x2 - x1) / L, (y2 - y1) / L
        tx, ty = x2 - ux * back, y2 - uy * back
        px, py = -uy, ux
        pts = [(tx, ty), (tx - ux * size + px * size * 0.5, ty - uy * size + py * size * 0.5), (tx - ux * size - px * size * 0.5, ty - uy * size - py * size * 0.5)]
        self.d.polygon([P(a, b) for a, b in pts], fill=col)

    def label(self, x, y, text, col=WHITE, size=12, bold=False, anchor="la", box=False):
        f = font(size, bold)
        if box:
            bb = self.d.textbbox(P(x, y), text, font=f, anchor=anchor)
            pad = 3 * S
            self.d.rounded_rectangle([bb[0] - pad, bb[1] - pad, bb[2] + pad, bb[3] + pad], radius=3 * S, fill=(20, 20, 20, 200))
            self.d.text(P(x, y), text, font=f, fill=col, anchor=anchor)
        else:
            self.d.text(P(x, y), text, font=f, fill=col, anchor=anchor, stroke_width=int(2 * S), stroke_fill=(0, 0, 0, 200))

    def note(self, text):
        self.d.text(P(self.sx, H - 24), text, font=font(12), fill=(200, 200, 200, 255))

    def save(self, name):
        out = self.img.resize((W, H), Image.LANCZOS)
        p = os.path.join(OUT, name)
        out.convert("RGB").save(p)
        print(p)


C1 = np.array([255, 150, 40])
C2 = np.array([110, 50, 200])

def linear(ax, ay, bx, by):
    def f(X, Y):
        dx, dy = bx - ax, by - ay
        t = ((X - ax) * dx + (Y - ay) * dy) / (dx * dx + dy * dy)
        t = np.clip(t, 0, 1)[..., None]
        return C1 * (1 - t) + C2 * t
    return f

def radial(cx, cy, ri, ro):
    def f(X, Y):
        r = np.hypot(X - cx, Y - cy)
        t = np.clip((r - ri) / (ro - ri), 0, 1)[..., None]
        return C1 * (1 - t) + C2 * t
    return f

LIN_ROWS = [("Use Gradient", "True"), ("Gradient Type", "Linear"), ("Gradient X1", "90"), ("Gradient X1 Units", "Pixels from Left"),
            ("Gradient Y1", "60"), ("Gradient Y1 Units", "Pixels from Top"), ("Gradient X2", "-90"), ("Gradient X2 Units", "Pixels from Right"),
            ("Gradient Y2", "-60"), ("Gradient Y2 Units", "Pixels from Bottom"), ("Color 1 / Color 2", "orange / purple")]

BX, BY, BW, BH = 160, 150, 540, 330

def linear_points():
    return BX + 90, BY + 60, BX + BW - 90, BY + BH - 60

# ---------- 1A: linear, dots ----------
def lin_A():
    m = Mock("1A  Linear, style A (dots)  -  Gradient X1 focused", LIN_ROWS, "Gradient X1")
    ax, ay, bx, by = linear_points()
    m.shape(BX, BY, BW, BH, linear(ax, ay, bx, by))
    m.selection()
    # connecting line + arrow
    m.line(ax, ay, bx, by, WHITE, 1.5, shadow=True)
    m.arrow(ax, ay, bx, by, WHITE, 12, back=9)
    # focused X component: from left edge to point, at point's Y
    m.dashed(BX, ay, ax, ay, YELLOW, 1.5, shadow=True)
    m.line(BX, ay - 5, BX, ay + 5, YELLOW, 1.5)
    m.label((BX + ax) / 2, ay - 8, "90 px from left", YELLOW, 12, True, anchor="ms")
    m.dot(ax, ay, 8, YELLOW)
    m.dot(bx, by, 6, (230, 230, 230, 255))
    m.label(ax + 12, ay - 10, "1", YELLOW, 13, True)
    m.label(bx + 10, by + 4, "2", WHITE, 13, True)
    m.note("Focused field's point turns yellow and is bigger; its X component is drawn from the reference edge (Pixels from Left).")
    m.save("01_linear_styleA_dots_X1focused.png")

# ---------- 1B: linear, crosshair rings with color swatch ----------
def lin_B():
    m = Mock("1B  Linear, style B (crosshair rings + color swatch)  -  Gradient Y2 focused", LIN_ROWS, "Gradient Y2")
    ax, ay, bx, by = linear_points()
    m.shape(BX, BY, BW, BH, linear(ax, ay, bx, by))
    m.selection()
    m.dashed(ax, ay, bx, by, WHITE, 1.2, dash=8, gap=5, shadow=True)
    # Y2 component from bottom edge up to point (Pixels from Bottom => negative value)
    m.dashed(bx, BY + BH, bx, by, YELLOW, 1.5, shadow=True)
    m.line(bx - 5, BY + BH, bx + 5, BY + BH, YELLOW, 1.5)
    m.label(bx + 8, (by + BY + BH) / 2 + 5, "-60 px from bottom", YELLOW, 12, True)
    m.crosshair(ax, ay, 12, WHITE, 1.5, swatch=tuple(C1) + (255,))
    m.crosshair(bx, by, 14, YELLOW, 2, swatch=tuple(C2) + (255,))
    m.label(ax - 4, ay - 18, "Start", WHITE, 12, True, anchor="rs", box=True)
    m.label(bx + 20, by - 12, "End", YELLOW, 12, True, anchor="ls", box=True)
    m.note("Ring filled with that stop's color: shows which color sits where. Labels use a dark box instead of an outline.")
    m.save("02_linear_styleB_crosshair_Y2focused.png")

RAD_ROWS = [("Use Gradient", "True"), ("Gradient Type", "Radial"), ("Gradient X1", "50"), ("Gradient X1 Units", "Percentage of Width"),
            ("Gradient Y1", "50"), ("Gradient Y1 Units", "Percentage of Height"), ("Inner Radius", "20"), ("Inner Radius Units", "Absolute"),
            ("Outer Radius", "40"), ("Outer Radius Units", "Percentage of Width"), ("Color 1 / Color 2", "orange / purple")]

def rad_common(m, focus):
    cx, cy = BX + BW / 2, BY + BH / 2
    ri, ro = 20, BW * 0.4
    m.shape(BX, BY, BW, BH, radial(cx, cy, ri, ro))
    m.selection()
    return cx, cy, ri, ro

def rad_A():
    m = Mock("2A  Radial, style A  -  Outer Radius focused", RAD_ROWS, "Outer Radius")
    cx, cy, ri, ro = rad_common(m, "outer")
    m.circle(cx, cy, ri, WHITE, 1.2, dashed=True, shadow=True)
    m.circle(cx, cy, ro, YELLOW, 2, shadow=True)
    # radius line to the right
    m.line(cx, cy, cx + ro, cy, YELLOW, 1.5, shadow=True)
    m.arrow(cx, cy, cx + ro, cy, YELLOW, 10)
    m.label(cx + ro / 2 + 10, cy - 8, "40% of width (216 px)", YELLOW, 12, True, anchor="ms")
    m.dot(cx, cy, 6, (230, 230, 230, 255))
    m.label(cx - ri - 6, cy - ri, "inner", WHITE, 11, anchor="rs")
    m.note("Inner circle dashed, outer solid. Focused radius turns yellow with a labeled radius line; outer circle may leave the shape.")
    m.save("03_radial_styleA_OuterFocused.png")

def rad_B():
    m = Mock("2B  Radial, style B (crosshair center)  -  Inner Radius focused", RAD_ROWS, "Inner Radius", hovered="Outer Radius")
    cx, cy, ri, ro = rad_common(m, "inner")
    m.circle(cx, cy, ro, WHITE, 1.2, shadow=True)
    m.circle(cx, cy, ri, YELLOW, 2, shadow=True)
    m.line(cx, cy, cx - ri, cy, YELLOW, 1.5, shadow=True)
    m.label(cx - ri - 6, cy + 4, "20 px", YELLOW, 12, True, anchor="rm", box=True)
    m.crosshair(cx, cy, 6, WHITE, 1.5)
    # small handle squares at 4 compass points on the focused circle, like resize handles
    for a in range(4):
        hx, hy = cx + ri * math.cos(a * math.pi / 2), cy + ri * math.sin(a * math.pi / 2)
        m.d.rectangle([P(hx - 3, hy - 3), P(hx + 3, hy + 3)], fill=(0, 0, 0, 200), outline=YELLOW, width=S)
    m.label(cx + ro * 0.72, cy - ro * 0.72 - 4, "outer", WHITE, 11, anchor="ls", box=True)
    m.note("Both circles solid; the focused one is yellow with handle-style ticks (would double as drag handles later).")
    m.save("04_radial_styleB_InnerFocused.png")

def outside():
    rows = list(LIN_ROWS)
    rows[6] = ("Gradient X2", "100")
    rows[8] = ("Gradient Y2", "60")
    m = Mock("3  Point outside the shape bounds  -  Gradient X2 focused", rows, "Gradient X2")
    ax, ay = BX + 90, BY + 60
    bx, by = BX + BW + 100, BY + BH + 60
    m.shape(BX, BY, BW, BH, linear(ax, ay, bx, by))
    m.selection()
    # inside part solid, outside part dashed dim
    t = (BX + BW - ax) / (bx - ax)
    ex, ey = BX + BW, ay + (by - ay) * t
    m.line(ax, ay, ex, ey, WHITE, 1.5, shadow=True)
    m.dashed(ex, ey, bx, by, DIM, 1.5, dash=6, gap=5)
    m.arrow(ax, ay, bx, by, (255, 220, 40, 200), 12, back=10)
    # X2 component: from right edge (Pixels from Right) to the point
    m.dashed(BX + BW, by, bx, by, YELLOW, 1.5, shadow=True)
    m.line(BX + BW, by - 5, BX + BW, by + 5, YELLOW, 1.5)
    m.label((BX + BW + bx) / 2, by + 18, "+100 px from right", YELLOW, 12, True, anchor="ms")
    m.dot(ax, ay, 6, (230, 230, 230, 255))
    m.d.ellipse([P(bx - 8, by - 8), P(bx + 8, by + 8)], outline=YELLOW, width=2 * S)
    m.d.ellipse([P(bx - 3, by - 3), P(bx + 3, by + 3)], fill=YELLOW)
    m.label(ax + 12, ay - 10, "1", WHITE, 13, True)
    m.label(bx + 12, by - 10, "2", YELLOW, 13, True)
    m.note("Outside the bounds the connector goes dashed/dim and the point becomes a hollow ring; color past the shape edge is clamped.")
    m.save("05_outside_bounds_X2focused.png")

def units():
    rows = list(LIN_ROWS)
    rows[2] = ("Gradient X1", "25")
    rows[3] = ("Gradient X1 Units", "Percentage of Width")
    rows[4] = ("Gradient Y1", "0")
    rows[5] = ("Gradient Y1 Units", "Pixels from Middle")
    m = Mock("4  Units shown on the guide  -  Gradient X1 Units hovered, X1 focused", rows, "Gradient X1", hovered="Gradient X1 Units")
    ax, ay = BX + BW * 0.25, BY + BH / 2
    bx, by = BX + BW - 90, BY + BH - 60
    m.shape(BX, BY, BW, BH, linear(ax, ay, bx, by))
    m.selection()
    m.line(ax, ay, bx, by, WHITE, 1.5, shadow=True)
    m.arrow(ax, ay, bx, by, WHITE, 12, back=8)
    # X1 as % of width: ruler along the top edge with tick at 25%
    ty = BY - 26
    m.line(BX, ty, BX + BW, ty, WHITE, 1)
    for f in (0, 0.25, 0.5, 0.75, 1):
        m.line(BX + BW * f, ty - (6 if f in (0, 1) else 3), BX + BW * f, ty + (6 if f in (0, 1) else 3), WHITE, 1)
    m.line(BX, ty, ax, ty, YELLOW, 2.5)
    m.label(BX + BW * 0.125, ty - 8, "25% of width", YELLOW, 12, True, anchor="ms")
    m.label(BX + BW, ty - 8, "100%", WHITE, 10, anchor="rs")
    m.dashed(ax, ty, ax, ay, YELLOW, 1, dash=4, gap=4)
    # Y1 pixels from middle: zero-length, show middle reference tick on the left edge
    m.dashed(BX, BY + BH / 2, ax, ay, (255, 255, 255, 140), 1, dash=3, gap=4)
    m.label(BX - 8, BY + BH / 2 + 4, "mid +0", WHITE, 11, anchor="rm", box=True)
    m.dot(ax, ay, 8, YELLOW)
    m.dot(bx, by, 6, (230, 230, 230, 255))
    m.label(ax - 4, ay - 14, "1", YELLOW, 13, True, anchor="rs")
    m.label(bx + 10, by + 4, "2", WHITE, 13, True)
    m.note("Each axis is measured from the edge its unit names (left/middle/right); % units get a ruler on the edge instead of a px label.")
    m.save("06_units_percent_and_middle.png")

# ---------- handle style (white fill, black outer outline) ----------
BLACK = (0, 0, 0, 255)

def hdot(m, cx, cy, focused=False, r=6):
    # 12 px diameter like the 12 px resize handle; 1 px black ring outside the white fill
    m.d.ellipse([P(cx - r - 1, cy - r - 1), P(cx + r + 1, cy + r + 1)], fill=BLACK)
    m.d.ellipse([P(cx - r, cy - r), P(cx + r, cy + r)], fill=YELLOW if focused else WHITE)

def hline(m, x1, y1, x2, y2, col=WHITE, dashed=False):
    if dashed:
        m.dashed(x1, y1, x2, y2, BLACK, 3, dash=7, gap=5)
        m.dashed(x1, y1, x2, y2, col, 1.2, dash=7, gap=5)
    else:
        m.line(x1, y1, x2, y2, BLACK, 3)
        m.line(x1, y1, x2, y2, col, 1.2)

def harrow(m, x1, y1, x2, y2, col=WHITE, back=8):
    L = math.hypot(x2 - x1, y2 - y1)
    ux, uy = (x2 - x1) / L, (y2 - y1) / L
    m.arrow(x1, y1, x2 + ux * 1.5, y2 + uy * 1.5, BLACK, 14, back=back)
    m.arrow(x1, y1, x2, y2, col, 11, back=back + 1)

def hcircle(m, cx, cy, r, col=WHITE, dashed=False):
    m.circle(cx, cy, r + 1, BLACK, 1.2, dashed=dashed)
    m.circle(cx, cy, r - 0.6, BLACK, 1.0, dashed=dashed)
    m.circle(cx, cy, r, col, 1.2, dashed=dashed)

def h_linear():
    m = Mock("1x  Linear, handle style  -  Gradient X1 focused (yellow fill)", LIN_ROWS, "Gradient X1")
    ax, ay, bx, by = linear_points()
    m.shape(BX, BY, BW, BH, linear(ax, ay, bx, by))
    m.selection()
    hline(m, ax, ay, bx, by)
    harrow(m, ax, ay, bx, by)
    hline(m, BX, ay, ax - 8, ay, YELLOW, dashed=True)
    m.label((BX + ax) / 2, ay - 8, "90 px from left", YELLOW, 12, True, anchor="ms")
    hdot(m, ax, ay, focused=True)
    hdot(m, bx, by)
    m.label(ax + 10, ay - 10, "1", YELLOW, 13, True)
    m.label(bx + 10, by + 4, "2", WHITE, 13, True)
    m.note("Points: 12 px white-filled dots with a 1 px black outer ring (handle size). Focused point: same size, yellow fill.")
    m.save("1x_linear_handles_X1focused.png")

def h_radial():
    m = Mock("1x  Radial, handle style  -  Outer Radius focused (yellow)", RAD_ROWS, "Outer Radius")
    cx, cy = BX + BW / 2, BY + BH / 2
    ri, ro = 20, BW * 0.4
    m.shape(BX, BY, BW, BH, radial(cx, cy, ri, ro))
    m.selection()
    hcircle(m, cx, cy, ri, WHITE, dashed=True)
    hcircle(m, cx, cy, ro, YELLOW)
    hline(m, cx + 7, cy, cx + ro, cy, YELLOW)
    m.label(cx + ro / 2 + 10, cy - 8, "40% of width (216 px)", YELLOW, 12, True, anchor="ms")
    hdot(m, cx, cy)
    hdot(m, cx + ro, cy, focused=True)
    m.note("Circles: white 1 px stroke with black outer stroke; inner dashed. Focused outer circle and its radius handle in yellow.")
    m.save("1x_radial_handles_OuterFocused.png")

def h_outside():
    rows = list(LIN_ROWS)
    rows[6] = ("Gradient X2", "100")
    rows[8] = ("Gradient Y2", "60")
    m = Mock("1x  Point outside bounds, handle style  -  Gradient X2 focused", rows, "Gradient X2")
    ax, ay = BX + 90, BY + 60
    bx, by = BX + BW + 100, BY + BH + 60
    m.shape(BX, BY, BW, BH, linear(ax, ay, bx, by))
    m.selection()
    t = (BX + BW - ax) / (bx - ax)
    ex, ey = BX + BW, ay + (by - ay) * t
    hline(m, ax, ay, ex, ey)
    hline(m, ex, ey, bx, by, WHITE, dashed=True)
    harrow(m, ax, ay, bx, by)
    hline(m, BX + BW, by, bx - 8, by, YELLOW, dashed=True)
    m.label((BX + BW + bx) / 2, by + 20, "+100 px from right", YELLOW, 12, True, anchor="ms")
    hdot(m, ax, ay)
    hdot(m, bx, by, focused=True)
    m.label(ax + 10, ay - 10, "1", WHITE, 13, True)
    m.label(bx + 10, by - 8, "2", YELLOW, 13, True)
    m.note("Outside the bounds the connector turns dashed; the point keeps the same handle look so it reads on the checkerboard too.")
    m.save("1x_outside_bounds_handles_X2focused.png")

which = sys.argv[2] if len(sys.argv) > 2 else "all"
fns = (h_linear, h_radial, h_outside) if which == "handles" else (lin_A, lin_B, rad_A, rad_B, outside, units, h_linear, h_radial, h_outside)
for fn in fns:
    fn()
