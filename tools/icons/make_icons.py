"""
Orkestro's own icons as a font (src/Orkestro/Assets/OrkestroIcons.ttf), drawn on a 24 grid with
lines of 1.5 (about 1 px at 16 px), as large in their box as Windows' own icons (Segoe Fluent
Icons): SSH (a terminal window, ">_"), FTP (a disk), SFTP (the disk with a lock), "Collapse all
folders" (a folder with a minus), VPN (a shield: Windows 10's own VPN icon is another drawing) and a
folder, drawn after Windows 11's (owner, 0.37: Windows 10's folder icon is another, taller drawing,
cut at low rows). A font, as Windows' icons are: FontIcon and FontIconSource show
them anywhere, as often as needed, in the colour of the text around them.

    pip install fonttools
    python tools/icons/make_icons.py
"""
import math
import os
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen

W=1.5  # line width on the 24-unit grid (about 1 px at 16 px, as Windows' own icons)

def fmt(v): 
    s=f"{v:.2f}".rstrip('0').rstrip('.')
    return s if s!='-0' else '0'

class Icon:
    def __init__(self): self.polys=[]; self.circles=[]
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

# SSH: a terminal window, ">" and "_" (no "C:\\"); as large as Windows' own icons (they fill the box)
ssh=Icon(); rrect(ssh,2,2,22,22,2.75)
ssh.line([(6.5,8),(10.25,11.75),(6.5,15.5)])
ssh.line([(12.5,15.5),(17.75,15.5)])

# Folder with a minus: collapse all folders
fold=Icon()
pts=[(4.5,3.5),(9,3.5),(11.25,6),(19.5,6)]+fold.arc(19.5,8.5,2.5,-90,0,3)[1:]+[(22,18.25)]+fold.arc(19.5,18.25,2.5,0,90,3)[1:]+[(4.5,20.75)]+fold.arc(4.5,18.25,2.5,90,180,3)[1:]+[(2,6)]+fold.arc(4.5,6,2.5,180,270,3)[1:]
fold.line(pts,closed=True)
fold.line([(8.25,13.5),(15.75,13.5)])

def disk(ic, cut=False):
    # top: a trapezoid down to the middle line; bottom: a box with round corners; two lights
    ic.line([(2,12.25),(6.75,3.5),(17.25,3.5),(22,12.25)])
    if not cut:
        ic.line([(22,12.25),(22,18.5)]+ic.arc(19.5,18.5,2.5,0,90,3)[1:]+[(4.5,21)]+ic.arc(4.5,18.5,2.5,90,180,3)[1:]+[(2,12.25)])
    else:
        # the lower right is under the lock: the box stops short of it
        ic.line([(12.75,21),(4.5,21)]+ic.arc(4.5,18.5,2.5,90,180,3)[1:]+[(2,12.25)])
    ic.line([(2,12.25),(22,12.25)])
    ic.dot(6,16.6,1.15); ic.dot(9.75,16.6,1.15)

ftp=Icon(); disk(ftp)
sftp=Icon(); disk(sftp,cut=True)
# the lock: shackle and body
sftp.line(sftp.arc(18.875,17.5,2.2,180,360,6))
rrect(sftp,14.75,17.5,23,23.25,1.25,3)
sftp.dot(18.875,20.4,0.85)

def bezier(p0, p1, p2, p3, n=12):
    out = []
    for i in range(n + 1):
        t = i / n
        a, b, c, e = (1 - t) ** 3, 3 * (1 - t) ** 2 * t, 3 * (1 - t) * t * t, t ** 3
        out.append((a * p0[0] + b * p1[0] + c * p2[0] + e * p3[0], a * p0[1] + b * p1[1] + c * p2[1] + e * p3[1]))
    return out

# VPN: a shield, its two halves alike
vpn = Icon()
right = [(12, 2.25), (19.75, 5.1), (19.75, 11.25)] + bezier((19.75, 11.25), (19.75, 16.2), (16.6, 19.6), (12, 21.75))[1:]
vpn.line(right + [(24 - x, y) for x, y in reversed(right)][1:-1], closed=True)

# A folder, after Windows 11's: a box with round corners, the tab at the top left going down to the
# box in a soft slope, and the tab's lower line across to that slope
folder = Icon()
r = 1.87
folder.line([(12.4, 6.5), (19.4, 6.5)] + folder.arc(19.4, 6.5 + r, r, -90, 0, 4)[1:] + [(21.25, 18.35)]
            + folder.arc(19.4, 18.35, r, 0, 90, 4)[1:] + [(4.6, 20.22)] + folder.arc(4.6, 18.35, r, 90, 180, 4)[1:]
            + [(2.75, 5.87)] + folder.arc(4.6, 5.87, r, 180, 270, 4)[1:] + [(8.8, 4.0)]
            + bezier((8.8, 4.0), (10.7, 4.0), (10.3, 6.5), (12.4, 6.5), 10)[1:-1], closed=True)
folder.line([(2.75, 7.45), (9.9, 7.45)] + bezier((9.9, 7.45), (11.1, 7.45), (11.1, 6.5), (12.4, 6.5), 8)[1:])

# Private-use code points; Views/ConnectionIcons.cs uses the same.
GLYPHS = [("ssh", 0xE001, ssh), ("ftp", 0xE002, ftp), ("sftp", 0xE003, sftp), ("collapse", 0xE004, fold), ("vpn", 0xE005, vpn),
          ("folder", 0xE006, folder)]
EM = 2048


def contours(ic):
    """Every shape as a closed polygon, all turning the same way (they are united, nonzero)."""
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
    fb.setupHorizontalMetrics({n: (EM, 0) for n in names})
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
