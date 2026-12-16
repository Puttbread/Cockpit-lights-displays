"""Panel drawing library: panels made of cut-outs and engraved legends, written as SVG and DXF.

Units are millimetres; x to the right, y down (as in SVG), origin at the panel's top-left corner.

Layers:
    CUT      panel outline, fastener holes, switch holes, display windows (cut through)
    ENGRAVE  legends and marks, single-stroke font (engrave, or laser through the paint for backlighting)
    CAPS     legends for the caps of lit pushbuttons (engrave on the caps, not the panel)
    REF      outlines of knobs, caps, covers and switch bodies (for checking only; don't cut)
"""
from __future__ import annotations

import math
from dataclasses import dataclass, field

from HersheyFonts import HersheyFonts

INCH = 25.4
DZUS_W = 5.75 * INCH          # standard console panel width
DZUS_STEP = 0.375 * INCH      # panel heights are multiples of 3/8 in
DZUS_HOLE = 5.0               # fastener hole diameter (check your fasteners)
DZUS_X = 0.1875 * INCH        # fastener hole centre from the side edges (check your rails)

_font = HersheyFonts()
_font.load_default_font("futural")


# ---------------------------------------------------------------------------------------------
# Parts: hole sizes and the space each part takes on the panel's front
# ---------------------------------------------------------------------------------------------

@dataclass(frozen=True)
class Part:
    code: str
    name: str
    hole: tuple              # ("circle", d) or ("rect", w, h)
    keepout: tuple           # ("circle", d) or ("rect", w, h): knob, cap or cover outline on the front
    note: str = ""


PARTS = {
    "LPB": Part("LPB", "Lit pushbutton, 16 mm cap", ("rect", 16.4, 16.4), ("rect", 18.0, 18.0),
                "12 × 12 mm tactile switch on a PCB behind the panel, 16 × 16 mm translucent cap through the "
                "cut-out, LED under the cap"),
    "GLPB": Part("GLPB", "Guarded lit pushbutton", ("rect", 16.4, 16.4), ("rect", 22.0, 24.0),
                 "As LPB, with a hinged flip cover (22 × 24 mm footprint) screwed to the panel"),
    "PB": Part("PB", "Pushbutton, 7 mm", ("circle", 7.2), ("circle", 11.0),
               "Round momentary pushbutton with M7 bushing"),
    "BIGPB": Part("BIGPB", "Pushbutton, 12 mm", ("circle", 12.2), ("circle", 16.0),
                  "Round momentary pushbutton with M12 bushing"),
    "TOG": Part("TOG", "Miniature toggle", ("circle", 6.4), ("circle", 12.0),
                "MTS-10x toggle, 6 mm bushing (MTS-102 2-pos, MTS-103 3-pos, MTS-123 spring-return)"),
    "GTOG": Part("GTOG", "Guarded toggle", ("circle", 6.4), ("rect", 16.0, 32.0),
                 "MTS-102 toggle under a flip-up safety cover (16 × 32 mm footprint)"),
    "KNOB": Part("KNOB", "Potentiometer knob", ("circle", 7.2), ("circle", 15.0),
                 "16 mm potentiometer, M7 bushing, 6 mm shaft, 15 mm knob"),
    "ENC": Part("ENC", "Encoder knob", ("circle", 7.2), ("circle", 15.0), "EC11 encoder, M7 bushing, 15 mm knob"),
    "PULL": Part("PULL", "Pull-off volume knob", ("circle", 7.2), ("circle", 15.0),
                 "Push-pull potentiometer, or EC11 encoder with push switch, 15 mm knob"),
    "ROT": Part("ROT", "Rotary selector", ("circle", 9.6), ("circle", 20.0),
                "1-pole 12-way rotary switch with adjustable stop, 9.5 mm bushing, 20 mm pointer knob"),
    "LED": Part("LED", "Indicator LED, 5 mm", ("circle", 5.2), ("circle", 7.0), "5 mm LED in a panel clip"),
    "KEY": Part("KEY", "Keyboard key, 12 mm cap", ("rect", 12.4, 12.4), ("rect", 12.4, 12.4),
                "12 × 12 mm tactile switch with a 12 × 12 mm cap through the cut-out"),
    "MKEY": Part("MKEY", "Display bezel button, 13 mm cap", ("rect", 13.4, 11.4), ("rect", 13.4, 11.4),
                 "12 × 12 mm tactile switch with a 13 × 11 mm cap through the cut-out"),
    "CAP16": Part("CAP16", "Cap, 16 mm", ("rect", 16.0, 16.0), ("rect", 18.0, 18.0)),
    "CAP12": Part("CAP12", "Cap, 12 mm", ("rect", 12.0, 12.0), ("rect", 14.0, 14.0)),
    "CAP13": Part("CAP13", "Cap, 13 × 11 mm", ("rect", 13.0, 11.0), ("rect", 15.0, 13.0)),
    "ROCK": Part("ROCK", "Rocker (two buttons)", ("rect", 9.4, 18.4), ("rect", 9.4, 18.4),
                 "Two tactile switches under a rocking cap, or an (ON)-OFF-(ON) rocker switch"),
}


@dataclass
class Element:
    part: str | None          # PARTS code, or None for a window
    x: float
    y: float
    ids: list[str]            # DCS-BIOS names served by this element
    label: str = ""           # what it is, for the parts list
    rot: float = 0            # rotation of rect holes and keepouts (0 or 90)
    window: tuple | None = None   # (w, h) for display windows
    keepout_override: tuple | None = None
    cap: tuple | None = None      # (lines, size): legend for the part's cap


@dataclass
class Panel:
    key: str
    title: str
    w: float
    h: float
    seat: str = "PLT"
    note: str = ""
    fasteners: str = "dzus"   # "dzus" (holes on the side edges) or "corners" (4 screw holes)
    radius: float = 1.5
    elements: list[Element] = field(default_factory=list)
    engrave: list[list[tuple]] = field(default_factory=list)   # polylines
    caps: list[list[tuple]] = field(default_factory=list)
    ref: list = field(default_factory=list)                     # ("circle", x, y, d) / ("rect", x, y, w, h)
    texts: list[tuple] = field(default_factory=list)            # (x0, y0, x1, y1, text) boxes, for checks

    # ---- building -------------------------------------------------------------------------

    @staticmethod
    def dzus(key, title, slots, **kw):
        return Panel(key, title, DZUS_W, slots * DZUS_STEP, **kw)

    def add(self, part, x, y, ids=(), label="", rot=0, **kw) -> Element:
        e = Element(part, x, y, list(ids), label, rot, **kw)
        self.elements.append(e)
        return e

    def window(self, x, y, w, h, ids=(), label="Display window"):
        return self.add(None, x, y, ids, label, window=(w, h))

    def text(self, x, y, s, size=2.5, anchor="middle", layer="ENGRAVE", angle=0, check=True):
        """Single-stroke text. (x, y) is the middle of the text's cap height at the anchor."""
        strokes, (x0, x1) = text_strokes(s, size)
        if anchor == "middle":
            dx = -(x0 + x1) / 2
        elif anchor == "start":
            dx = -x0
        else:
            dx = -x1
        out = []
        ca, sa = math.cos(math.radians(angle)), math.sin(math.radians(angle))
        for line in strokes:
            pts = []
            for (px, py) in line:
                lx, ly = px + dx, py + size / 2       # py: up = negative (already flipped)
                pts.append((x + lx * ca - ly * sa, y + lx * sa + ly * ca))
            out.append(pts)
        (self.caps if layer == "CAPS" else self.engrave).extend(out)
        if check and layer == "ENGRAVE":
            xs = [p[0] for l in out for p in l]
            ys = [p[1] for l in out for p in l]
            if xs:
                self.texts.append((min(xs), min(ys), max(xs), max(ys), s))
        return out

    def line(self, x0, y0, x1, y1):
        self.engrave.append([(x0, y0), (x1, y1)])

    def cap_legend(self, e: Element, lines: list[str], size=2.2):
        """Legend for a lit pushbutton's cap, centred on the button."""
        e.cap = (lines, size)
        n = len(lines)
        gap = size * 1.7
        for i, s in enumerate(lines):
            self.text(e.x, e.y + (i - (n - 1) / 2) * gap, s, size, layer="CAPS", check=False)

    def positions(self, e: Element, labels: list[str], radius=13.0, start=-135, end=-45, size=2.0, ticks=True):
        """Pointer positions around a rotary knob: labels on an arc (angles in degrees, 0 = right, -90 = up)."""
        n = len(labels)
        for i, s in enumerate(labels):
            a = math.radians(start + (end - start) * (i / (n - 1) if n > 1 else 0.5))
            if ticks:
                r0, r1 = 8.5 if e.part == "KNOB" else 10.5, radius - 2.8
                self.line(e.x + r0 * math.cos(a), e.y + r0 * math.sin(a), e.x + r1 * math.cos(a), e.y + r1 * math.sin(a))
            tx, ty = e.x + (radius + 1.0) * math.cos(a), e.y + (radius + 1.0) * math.sin(a)
            c = math.cos(a)
            anchor = "middle" if abs(c) < 0.35 else ("start" if c > 0 else "end")
            self.text(tx, ty, s, size, anchor=anchor)

    def toggle_labels(self, e: Element, top="", bottom="", left="", right="", size=2.2, dist=9.0):
        if top:
            self.text(e.x, e.y - dist, top, size)
        if bottom:
            self.text(e.x, e.y + dist, bottom, size)
        if left:
            self.text(e.x - dist + 1.5, e.y, left, size, anchor="end")
        if right:
            self.text(e.x + dist - 1.5, e.y, right, size, anchor="start")

    # ---- geometry -------------------------------------------------------------------------

    def fastener_holes(self):
        if self.fasteners == "none":
            return []
        if self.fasteners == "corners":
            m = 4.0
            return [(m, m), (self.w - m, m), (m, self.h - m), (self.w - m, self.h - m)]
        slots = round(self.h / DZUS_STEP)
        rows = [1, slots - 2] if slots >= 4 else [slots // 2] if slots % 2 else [0, slots - 1]
        ys = sorted({(r + 0.5) * DZUS_STEP for r in rows})
        return [(x, y) for y in ys for x in (DZUS_X, self.w - DZUS_X)]

    def fastener_d(self):
        return DZUS_HOLE if self.fasteners == "dzus" else 3.2

    def keepouts(self):
        """(x0, y0, x1, y1, name) boxes of every element and fastener, for overlap checks."""
        out = []
        for e in self.elements:
            if e.window:
                w, h = e.window
            else:
                k = e.keepout_override or PARTS[e.part].keepout
                w, h = (k[1], k[1]) if k[0] == "circle" else ((k[2], k[1]) if e.rot == 90 else (k[1], k[2]))
            out.append((e.x - w / 2, e.y - h / 2, e.x + w / 2, e.y + h / 2, e.label or ",".join(e.ids) or e.part))
        d = self.fastener_d() + 3.0
        for (x, y) in self.fastener_holes():
            out.append((x - d / 2, y - d / 2, x + d / 2, y + d / 2, "fastener"))
        return out

    def check(self) -> list[str]:
        problems = []
        boxes = self.keepouts()
        edge = 1.0
        for b in boxes:
            if b[4] != "fastener" and (b[0] < edge or b[1] < edge or b[2] > self.w - edge or b[3] > self.h - edge):
                problems.append(f"{b[4]} is too close to the edge")
        for i, a in enumerate(boxes):
            for b in boxes[i + 1:]:
                if a[0] < b[2] and b[0] < a[2] and a[1] < b[3] and b[1] < a[3]:
                    problems.append(f"{a[4]} overlaps {b[4]}")
        for t in self.texts:
            if t[0] < edge or t[1] < edge or t[2] > self.w - edge or t[3] > self.h - edge:
                problems.append(f"text '{t[4]}' runs off the panel")
            for b in boxes:
                m = 0.4
                if t[0] < b[2] - m and b[0] + m < t[2] and t[1] < b[3] - m and b[1] + m < t[3]:
                    problems.append(f"text '{t[4]}' overlaps {b[4]}")
        for i, a in enumerate(self.texts):
            for b in self.texts[i + 1:]:
                if a[0] < b[2] and b[0] < a[2] and a[1] < b[3] and b[1] < a[3]:
                    problems.append(f"text '{a[4]}' overlaps text '{b[4]}'")
        return problems

    # ---- output ---------------------------------------------------------------------------

    def cut_shapes(self):
        """("circle", x, y, d) and ("rect", x, y, w, h, r) shapes for the CUT layer (rect x, y = centre)."""
        shapes = [("rect", self.w / 2, self.h / 2, self.w, self.h, self.radius)]
        d = self.fastener_d()
        shapes += [("circle", x, y, d) for (x, y) in self.fastener_holes()]
        for e in self.elements:
            if e.window:
                shapes.append(("rect", e.x, e.y, e.window[0], e.window[1], 1.5))
                continue
            hole = PARTS[e.part].hole
            if hole[0] == "circle":
                shapes.append(("circle", e.x, e.y, hole[1]))
            else:
                w, h = (hole[2], hole[1]) if e.rot == 90 else (hole[1], hole[2])
                shapes.append(("rect", e.x, e.y, w, h, 0.5))
        return shapes

    def ref_shapes(self):
        shapes = []
        for e in self.elements:
            if e.window:
                continue
            k = e.keepout_override or PARTS[e.part].keepout
            if k[0] == "circle":
                shapes.append(("circle", e.x, e.y, k[1]))
            else:
                w, h = (k[2], k[1]) if e.rot == 90 else (k[1], k[2])
                shapes.append(("rect", e.x, e.y, w, h, 1.0))
        return shapes + self.ref


def text_strokes(s: str, size: float):
    """Polylines for text with cap height `size`, baseline at y = 0 and y pointing down."""
    n = size / 0.75
    _font.normalize_rendering(n)
    base = 0.25 * n
    lines = [[(x, -(y - base)) for (x, y) in seg] for seg in _font.lines_for_text(s)]
    # join consecutive segments into polylines
    poly = []
    for seg in lines:
        if poly and math.dist(poly[-1][-1], seg[0]) < 1e-6:
            poly[-1].append(seg[1])
        else:
            poly.append(list(seg))
    xs = [p[0] for l in poly for p in l] or [0.0]
    return poly, (min(xs), max(xs))


# ---------------------------------------------------------------------------------------------
# Writers
# ---------------------------------------------------------------------------------------------

def _rect_path(x, y, w, h, r):
    x0, y0 = x - w / 2, y - h / 2
    r = min(r, w / 2, h / 2)
    if r <= 0:
        return f"M{x0:.3f},{y0:.3f}h{w:.3f}v{h:.3f}h{-w:.3f}Z"
    return (f"M{x0 + r:.3f},{y0:.3f}h{w - 2 * r:.3f}a{r},{r} 0 0 1 {r},{r}v{h - 2 * r:.3f}a{r},{r} 0 0 1 {-r},{r}"
            f"h{-(w - 2 * r):.3f}a{r},{r} 0 0 1 {-r},{-r}v{-(h - 2 * r):.3f}a{r},{r} 0 0 1 {r},{-r}Z")


def _shape_svg(s, style):
    if s[0] == "circle":
        return f'<circle cx="{s[1]:.3f}" cy="{s[2]:.3f}" r="{s[3] / 2:.3f}" {style}/>'
    return f'<path d="{_rect_path(*s[1:6])}" {style}/>'


def _poly_svg(lines, style):
    d = " ".join("M" + " L".join(f"{x:.3f},{y:.3f}" for x, y in l) for l in lines if len(l) > 1)
    return f'<path d="{d}" {style}/>' if d else ""


def write_svg(p: Panel, path: str, preview=False):
    """Laser/CNC file (preview=False: hairlines in layers) or a picture of the finished panel."""
    w, h = p.w, p.h
    hdr = (f'<svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" '
           f'width="{w:.3f}mm" height="{h:.3f}mm" viewBox="0 0 {w:.3f} {h:.3f}">\n<title>{p.title}</title>\n')
    out = [hdr]
    cut, ref = p.cut_shapes(), p.ref_shapes()
    if preview:
        out.append(f'<path d="{_rect_path(w / 2, h / 2, w, h, p.radius)}" fill="#2b2f33"/>')
        for s in ref:
            out.append(_shape_svg(s, 'fill="#1b1d20" stroke="#5a6068" stroke-width="0.3"'))
        for s in cut[1:]:
            out.append(_shape_svg(s, 'fill="#0d0e10" stroke="#888" stroke-width="0.2"'))
        out.append(_poly_svg(p.engrave, 'fill="none" stroke="#f2f2ee" stroke-width="0.35" stroke-linecap="round" '
                                        'stroke-linejoin="round"'))
        out.append(_poly_svg(p.caps, 'fill="none" stroke="#ffd27a" stroke-width="0.3" stroke-linecap="round"'))
    else:
        def layer(name, body):
            return f'<g inkscape:groupmode="layer" inkscape:label="{name}" id="{name}">\n{body}\n</g>\n'
        out.append(layer("CUT", "\n".join(_shape_svg(s, 'fill="none" stroke="#ff0000" stroke-width="0.1"') for s in cut)))
        out.append(layer("ENGRAVE", _poly_svg(p.engrave, 'fill="none" stroke="#000000" stroke-width="0.1"')))
        out.append(layer("CAPS", _poly_svg(p.caps, 'fill="none" stroke="#0000ff" stroke-width="0.1"')))
        out.append(layer("REF", "\n".join(_shape_svg(s, 'fill="none" stroke="#999999" stroke-width="0.1" '
                                                     'stroke-dasharray="0.6 0.6"') for s in ref)))
    out.append("</svg>\n")
    with open(path, "w", encoding="utf-8") as f:
        f.write("".join(out))


def write_dxf(p: Panel, path: str):
    import ezdxf
    ezdxf.options.write_fixed_meta_data_for_testing = True   # no timestamps or random ids: same file every run
    doc = ezdxf.new("R2010", setup=False)
    doc.units = ezdxf.units.MM
    for name, color in (("CUT", 1), ("ENGRAVE", 7), ("CAPS", 5), ("REF", 8)):
        doc.layers.add(name, color=color)
    msp = doc.modelspace()
    fy = lambda y: p.h - y                       # DXF y points up

    def shape(s, layer):
        if s[0] == "circle":
            msp.add_circle((s[1], fy(s[2])), s[3] / 2, dxfattribs={"layer": layer})
            return
        x, y, w, h, r = s[1:6]
        r = min(r, w / 2, h / 2)
        x0, x1, y0, y1 = x - w / 2, x + w / 2, fy(y + h / 2), fy(y - h / 2)
        if r <= 0:
            msp.add_lwpolyline([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], close=True, dxfattribs={"layer": layer})
            return
        b = math.tan(math.radians(90) / 4)       # bulge for a 90° arc
        pts = [(x0 + r, y0, 0), (x1 - r, y0, b), (x1, y0 + r, 0), (x1, y1 - r, b), (x1 - r, y1, 0), (x0 + r, y1, b),
               (x0, y1 - r, 0), (x0, y0 + r, b)]
        msp.add_lwpolyline(pts, format="xyb", close=True, dxfattribs={"layer": layer})

    for s in p.cut_shapes():
        shape(s, "CUT")
    for s in p.ref_shapes():
        shape(s, "REF")
    for layer, lines in (("ENGRAVE", p.engrave), ("CAPS", p.caps)):
        for l in lines:
            if len(l) > 1:
                msp.add_lwpolyline([(x, fy(y)) for x, y in l], dxfattribs={"layer": layer})
    doc.saveas(path)
