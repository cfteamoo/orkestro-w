"""
Orkestro's own icons as a font (src/Orkestro/Assets/OrkestroIcons.ttf), drawn on a 24 grid with
lines of 1.5 (about 1 px at 16 px), as large in their box as Windows' own icons (Segoe Fluent
Icons): SSH (a terminal window, ">_"), FTP (a disk), SFTP (the disk with a lock), "Collapse all
folders" (a folder with a minus), and, drawn after Windows 11's, VPN (a shield with a keyhole), a
folder, RDP (a monitor) and "New folder" (the folder with a round plus in its corner), the same on
Windows 10, whose own icons are other drawings (owner, 0.37-0.39: one look everywhere). A font, as
Windows' icons are: FontIcon and FontIconSource show them anywhere, as often as needed, in the
colour of the text around them.

    pip install fonttools shapely
    python tools/icons/make_icons.py
"""
import math
import os
from fontTools.fontBuilder import FontBuilder
from shapely.geometry import MultiPolygon, Point, Polygon
from shapely.ops import unary_union
from fontTools.pens.ttGlyphPen import TTGlyphPen

W=1.5  # line width on the 24-unit grid (about 1 px at 16 px, as Windows' own icons)

def fmt(v): 
    s=f"{v:.2f}".rstrip('0').rstrip('.')
    return s if s!='-0' else '0'

class Icon:
    # outline: the drawing as one shape (shapely), for an icon with parts cut out of it; else its lines
    def __init__(self): self.polys=[]; self.circles=[]; self.outline=None
    def seg(self,p,q,w=W):
        (x1,y1),(x2,y2)=p,q
        dx,dy=x2-x1,y2-y1; L=math.hypot(dx,dy)
        if L==0: return
        nx,ny=-dy/L*w/2, dx/L*w/2
        self.polys.append([(x1+nx,y1+ny),(x2+nx,y2+ny),(x2-nx,y2-ny),(x1-nx,y1-ny)])
    def line(self,pts,closed=False,w=W):
        n=len(pts)
        for i in range(n-1 if not closed else n):
            self.seg(pts[i],pts[(i+1)%n],w)
        for p in pts: self.circles.append((p[0],p[1],w/2))
    def arc(self,cx,cy,r,a0,a1,steps=6):
        return [(cx+r*math.cos(math.radians(a0+(a1-a0)*i/steps)), cy+r*math.sin(math.radians(a0+(a1-a0)*i/steps))) for i in range(steps+1)]
    def dot(self,x,y,r): self.circles.append((x,y,r))
    def data(self):
        out=["F1"]
        for poly in self.polys:
            out.append("M"+fmt(poly[0][0])+","+fmt(poly[0][1])+" "+" ".join("L"+fmt(x)+","+fmt(y) for x,y in poly[1:])+" Z")
        for x,y,r in self.circles:
            out.append(f"M{fmt(x-r)},{fmt(y)} A{fmt(r)},{fmt(r)} 0 1 0 {fmt(x+r)},{fmt(y)} A{fmt(r)},{fmt(r)} 0 1 0 {fmt(x-r)},{fmt(y)} Z")
        return " ".join(out)

def rrect(ic,x0,y0,x1,y1,r,steps=4):
    pts=[]
    pts+=ic.arc(x1-r,y0+r,r,-90,0,steps)
    pts+=ic.arc(x1-r,y1-r,r,0,90,steps)
    pts+=ic.arc(x0+r,y1-r,r,90,180,steps)
    pts+=ic.arc(x0+r,y0+r,r,180,270,steps)
    ic.line(pts,closed=True)

def bezier(p0, p1, p2, p3, n=12):
    out = []
    for i in range(n + 1):
        t = i / n
        a, b, c, e = (1 - t) ** 3, 3 * (1 - t) ** 2 * t, 3 * (1 - t) * t * t, t ** 3
        out.append((a * p0[0] + b * p1[0] + c * p2[0] + e * p3[0], a * p0[1] + b * p1[1] + c * p2[1] + e * p3[1]))
    return out

# Every icon is as wide as its box, as Windows' own are (lines from 0.75 to 23.25, half a line in from
# the edge), and no taller than the folder (1.5 to 22.5): in a tree row of 22 px the room inside the
# selection frame is the icon's own size, and 0.38's monitor and terminal, as tall as the box, lost
# their top and bottom lines there (owner, 0.41).

# SSH: a terminal window, ">" and "_" (no "C:\\")
ssh = Icon(); rrect(ssh, 0.75, 2.25, 23.25, 21.75, 2.75)
ssh.line([(5.75, 8.0), (9.75, 12.0), (5.75, 16.0)])
ssh.line([(12.25, 16.0), (18.25, 16.0)])


def disk(ic, cut=False):
    # top: a trapezoid down to the middle line; bottom: a box with round corners; two lights
    ic.line([(0.75, 12.0), (6.25, 2.25), (17.75, 2.25), (23.25, 12.0)])
    if not cut:
        ic.line([(23.25, 12.0), (23.25, 19.0)] + ic.arc(20.5, 19.0, 2.75, 0, 90, 4)[1:] + [(3.5, 21.75)]
                + ic.arc(3.5, 19.0, 2.75, 90, 180, 4)[1:] + [(0.75, 12.0)])
    else:
        # the lower right is under the lock: the box stops short of it
        ic.line([(12.75, 21.75), (3.5, 21.75)] + ic.arc(3.5, 19.0, 2.75, 90, 180, 4)[1:] + [(0.75, 12.0)])
    ic.line([(0.75, 12.0), (23.25, 12.0)])
    ic.dot(5.25, 16.9, 1.2); ic.dot(9.25, 16.9, 1.2)


ftp = Icon(); disk(ftp)
sftp = Icon(); disk(sftp, cut=True)
# the lock in the lower right corner: shackle and body
sftp.line(sftp.arc(19.25, 16.75, 2.3, 180, 360, 6))
rrect(sftp, 15.25, 16.75, 23.25, 21.75, 1.25, 3)
sftp.dot(19.25, 19.25, 0.85)

# A folder, after Windows 11's: a box with round corners, the tab at the top left going down to the
# box in a soft slope, and the tab's lower line across to that slope; as wide as its box
folder = Icon()
r = 2.25
folder.line([(12.5, 5.25), (21.0, 5.25)] + folder.arc(21.0, 7.5, r, -90, 0, 4)[1:] + [(23.25, 19.5)]
            + folder.arc(21.0, 19.5, r, 0, 90, 4)[1:] + [(3.0, 21.75)] + folder.arc(3.0, 19.5, r, 90, 180, 4)[1:]
            + [(0.75, 4.5)] + folder.arc(3.0, 4.5, r, 180, 270, 4)[1:] + [(8.12, 2.25)]
            + bezier((8.12, 2.25), (10.43, 2.25), (9.94, 5.25), (12.5, 5.25), 10)[1:-1], closed=True)
folder.line([(0.75, 6.39), (9.45, 6.39)] + bezier((9.45, 6.39), (10.91, 6.39), (10.91, 5.25), (12.5, 5.25), 8)[1:])

# Collapse all folders: the folder with a minus
fold = Icon(); fold.polys = list(folder.polys); fold.circles = list(folder.circles)
fold.line([(8.25, 14.0), (15.75, 14.0)])

# VPN: a shield after Windows 11's, its two halves alike, with a keyhole
vpn = Icon()
right = ([(12, 0.85)] + bezier((12, 0.85), (15.2, 2.0), (18.4, 3.4), (21.75, 4.5), 8)[1:] + [(21.75, 12.0)]
         + bezier((21.75, 12.0), (21.75, 17.5), (17.0, 21.0), (12, 22.9), 12)[1:])
vpn.line(right + [(24 - x, y) for x, y in reversed(right)][1:-1], closed=True)
vpn.dot(12, 10.1, 2.25)
vpn.polys.append([(11.2, 10.6), (12.8, 10.6), (13.05, 15.7), (10.95, 15.7)])
vpn.dot(11.45, 15.65, 0.5); vpn.dot(12.55, 15.65, 0.5)
vpn.polys.append([(10.95, 15.65), (13.05, 15.65), (12.55, 16.15), (11.45, 16.15)])

# RDP: a monitor after Windows 11's (whose is as tall as the box): a screen with round corners, two
# legs, a base
rdp = Icon(); r = 2.25
pts = (rdp.arc(23.25 - r, 2.25 + r, r, -90, 0, 4) + rdp.arc(23.25 - r, 16.75 - r, r, 0, 90, 4)
       + rdp.arc(0.75 + r, 16.75 - r, r, 90, 180, 4) + rdp.arc(0.75 + r, 2.25 + r, r, 180, 270, 4))
rdp.line(pts, closed=True)
rdp.line([(8.25, 16.75), (8.25, 21.0)]); rdp.line([(15.75, 16.75), (15.75, 21.0)])
rdp.line([(5.25, 21.75), (18.75, 21.75)])

def united(ic):
    """An icon's lines as one shape, to cut from or add to."""
    return unary_union([Polygon(p) for p in ic.polys] + [Point(x, y).buffer(r, 8) for x, y, r in ic.circles])


# New folder, after Windows 11's: the folder, its lower right corner cut away for a round badge with
# a plus cut out of it
newfolder = Icon()
cx, cy, R = 18.25, 18.25, 5.75
plus = Icon(); plus.line([(cx - 2.75, cy), (cx + 2.75, cy)]); plus.line([(cx, cy - 2.75), (cx, cy + 2.75)])
newfolder.outline = (united(folder).difference(Point(cx, cy).buffer(R + 1.5, 16))
                     .union(Point(cx, cy).buffer(R, 16)).difference(united(plus)))

# Info: the selected row's icon under the pointer in the list (a click opens Edit); as tall as the other icons
info = Icon()
info.outline = (Point(12, 12).buffer(10.5, 24).difference(Point(12, 12).buffer(9.0, 24))
                .union(Point(12, 7.4).buffer(1.15, 8)))
stem = Icon(); stem.line([(12, 11.0), (12, 17.0)])
info.outline = info.outline.union(united(stem))

# Private-use code points; Views/ConnectionIcons.cs uses the same.
GLYPHS = [("ssh", 0xE001, ssh), ("ftp", 0xE002, ftp), ("sftp", 0xE003, sftp), ("collapse", 0xE004, fold), ("vpn", 0xE005, vpn),
          ("folder", 0xE006, folder), ("rdp", 0xE007, rdp), ("newfolder", 0xE008, newfolder), ("info", 0xE009, info)]
EM = 2048


def turned(pts, outer):
    """
    The points turning one way: outer edges as every other shape here (against the clock on the grid,
    so clockwise in the font, whose y goes up), holes the other way.
    """
    area = sum(pts[i][0] * pts[(i + 1) % len(pts)][1] - pts[(i + 1) % len(pts)][0] * pts[i][1] for i in range(len(pts)))
    return pts[::-1] if (area > 0) == outer else pts


def contours(ic):
    """Every shape as a closed polygon, all turning the same way (they are united, nonzero)."""
    if ic.outline is not None:
        out = []
        polys = ic.outline.geoms if isinstance(ic.outline, MultiPolygon) else [ic.outline]
        for poly in polys:
            out.append(turned(list(poly.exterior.coords)[:-1], True))
            out += [turned(list(hole.coords)[:-1], False) for hole in poly.interiors]
        return out
    shapes = [list(p) for p in ic.polys]
    for x, y, r in ic.circles:
        shapes.append([(x + r * math.cos(2 * math.pi * i / 16), y + r * math.sin(2 * math.pi * i / 16)) for i in range(16)])
    out = []
    for pts in shapes:
        area = sum(pts[i][0] * pts[(i + 1) % len(pts)][1] - pts[(i + 1) % len(pts)][0] * pts[i][1] for i in range(len(pts)))
        if area > 0:
            pts = pts[::-1]
        out.append(pts)
    return out


def glyph(ic):
    pen = TTGlyphPen(None)
    k = EM / 24
    for pts in contours(ic):
        # The grid goes down, the font's y goes up.
        fp = [(round(x * k), round((24 - y) * k)) for x, y in pts]
        pen.moveTo(fp[0])
        for p in fp[1:]:
            pen.lineTo(p)
        pen.closePath()
    return pen.glyph()


def build(path):
    names = [".notdef"] + [n for n, _, _ in GLYPHS]
    fb = FontBuilder(EM, isTTF=True)
    fb.setupGlyphOrder(names)
    fb.setupCharacterMap({cp: n for n, cp, _ in GLYPHS})
    glyphs = {".notdef": TTGlyphPen(None).glyph()}
    for n, _, ic in GLYPHS:
        glyphs[n] = glyph(ic)
    fb.setupGlyf(glyphs)
    # The left side bearing is the drawing's own left edge: with 0 there, Windows moved every icon
    # left by its blank margin (0.37's shield stood 2 px left of the middle of its button).
    glyf = fb.font["glyf"]
    lsb = {}
    for n in names:
        g = glyf[n]
        g.recalcBounds(glyf)
        lsb[n] = getattr(g, "xMin", 0)
    fb.setupHorizontalMetrics({n: (EM, lsb[n]) for n in names})
    fb.setupHorizontalHeader(ascent=EM, descent=0)
    fb.setupNameTable({"familyName": "Orkestro Icons", "styleName": "Regular"})
    fb.setupOS2(sTypoAscender=EM, sTypoDescender=0, sTypoLineGap=0, usWinAscent=EM, usWinDescent=0)
    fb.setupPost()
    fb.save(path)


if __name__ == "__main__":
    here = os.path.dirname(os.path.abspath(__file__))
    out = os.path.join(here, "..", "..", "src", "Orkestro", "Assets", "OrkestroIcons.ttf")
    build(os.path.normpath(out))
    print("written", os.path.normpath(out))
