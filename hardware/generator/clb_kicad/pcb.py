"""Builds a KiCad 9 board from the schematic's netlist with the pcbnew Python API.

The netlist (exported by kicad-cli from the generated schematic) is the single source of
truth: footprints, values, net names and the links back to the schematic symbols all come
from it, as with "Update PCB from Schematic" in KiCad.
"""
from __future__ import annotations

import math
import os
from dataclasses import dataclass

import pcbnew

from .sexp import find, find_all, parse

FOOTPRINT_DIR = os.environ.get("KICAD9_FOOTPRINT_DIR", "/usr/share/kicad/footprints")


def mm(v: float) -> int:
    return pcbnew.FromMM(v)


def pt(x: float, y: float):
    return pcbnew.VECTOR2I(mm(x), mm(y))


@dataclass
class Component:
    ref: str
    value: str
    footprint: str
    uuid: str


def read_netlist(path: str):
    with open(path, encoding="utf-8") as f:
        root = parse(f.read())
    comps = {}
    for c in find_all(find(root, "components"), "comp"):
        ref = str(find(c, "ref")[1])
        fp = find(c, "footprint")
        tstamps = find(c, "tstamps")
        comps[ref] = Component(ref, str(find(c, "value")[1]), str(fp[1]) if fp else "", str(tstamps[1]))
    nets = {}
    for n in find_all(find(root, "nets"), "net"):
        name = str(find(n, "name")[1])
        nodes = [(str(find(x, "ref")[1]), str(find(x, "pin")[1])) for x in find_all(n, "node")]
        nets[name] = nodes
    return comps, nets


def load_footprint(lib_id: str):
    lib, name = lib_id.split(":", 1)
    fp = pcbnew.FootprintLoad(os.path.join(FOOTPRINT_DIR, f"{lib}.pretty"), name)
    if fp is None:
        raise KeyError(f"footprint {lib_id} not found")
    return fp


class BoardBuilder:
    def __init__(self, name: str, netlist_path: str):
        self.name = name
        self.board = pcbnew.CreateEmptyBoard()
        self.board.SetCopperLayerCount(2)
        self.comps, self.nets = read_netlist(netlist_path)
        self.fps: dict[str, pcbnew.FOOTPRINT] = {}
        self.netinfo: dict[str, pcbnew.NETINFO_ITEM] = {}
        self.outline = None

    # ---- parts and nets ---------------------------------------------------------------

    def add_footprints(self, placement: dict[str, tuple]):
        missing = set(self.comps) - set(placement)
        extra = set(placement) - set(self.comps)
        if missing or extra:
            raise ValueError(f"placement mismatch: missing {sorted(missing)}, unknown {sorted(extra)}")
        for ref, c in sorted(self.comps.items()):
            x, y, rot = placement[ref][:3]
            fp = load_footprint(c.footprint)
            fp.SetReference(ref)
            fp.SetValue(c.value)
            fp.SetFPIDAsString(c.footprint)
            fp.SetPath(pcbnew.KIID_PATH(f"/{c.uuid}"))
            fp.SetSheetname("Root")
            fp.SetSheetfile(f"{self.name}.kicad_sch")
            self.board.Add(fp)
            fp.SetPosition(pt(x, y))
            fp.SetOrientationDegrees(rot)
            fp.Value().SetVisible(False)
            if ref.startswith("H"):          # mounting holes: no label
                fp.Reference().SetVisible(False)
            ref_text = fp.Reference()
            ref_text.SetTextSize(pcbnew.VECTOR2I(mm(0.9), mm(0.9)))
            ref_text.SetTextThickness(mm(0.15))
            self.fps[ref] = fp
        for name, nodes in self.nets.items():
            ni = pcbnew.NETINFO_ITEM(self.board, name)
            self.board.Add(ni)
            self.netinfo[name] = ni
            for ref, pin in nodes:
                pads = [p for p in self.fps[ref].Pads() if p.GetNumber() == pin]
                if not pads:
                    raise ValueError(f"{ref} has no pad {pin} (net {name})")
                for p in pads:
                    p.SetNet(ni)

    def move_reference(self, ref: str, dx: float, dy: float, angle: float | None = None):
        """Moves a footprint's reference text relative to the footprint position."""
        t = self.fps[ref].Reference()
        pos = self.fps[ref].GetPosition()
        t.SetPosition(pcbnew.VECTOR2I(pos.x + mm(dx), pos.y + mm(dy)))
        if angle is not None:
            t.SetTextAngleDegrees(angle)

    # ---- outline, text, zones -----------------------------------------------------------

    def _shape(self, layer, width=0.1):
        s = pcbnew.PCB_SHAPE(self.board)
        s.SetLayer(layer)
        s.SetWidth(mm(width))
        self.board.Add(s)
        return s

    def outline_rect(self, x0, y0, x1, y1, r=2.0):
        self.outline = (x0, y0, x1, y1)
        L = pcbnew.Edge_Cuts
        for (a, b) in [((x0 + r, y0), (x1 - r, y0)), ((x1, y0 + r), (x1, y1 - r)),
                       ((x1 - r, y1), (x0 + r, y1)), ((x0, y1 - r), (x0, y0 + r))]:
            s = self._shape(L)
            s.SetShape(pcbnew.SHAPE_T_SEGMENT)
            s.SetStart(pt(*a))
            s.SetEnd(pt(*b))
        k = r * (1 - 1 / math.sqrt(2))
        for (start, mid, end) in [((x0, y0 + r), (x0 + k, y0 + k), (x0 + r, y0)),
                                  ((x1 - r, y0), (x1 - k, y0 + k), (x1, y0 + r)),
                                  ((x1, y1 - r), (x1 - k, y1 - k), (x1 - r, y1)),
                                  ((x0 + r, y1), (x0 + k, y1 - k), (x0, y1 - r))]:
            s = self._shape(L)
            s.SetShape(pcbnew.SHAPE_T_ARC)
            s.SetArcGeometry(pt(*start), pt(*mid), pt(*end))

    def text(self, x, y, text, size=1.0, layer=None, angle=0.0, bold=False, justify=None):
        t = pcbnew.PCB_TEXT(self.board)
        t.SetText(text)
        t.SetLayer(pcbnew.F_SilkS if layer is None else layer)
        t.SetTextSize(pcbnew.VECTOR2I(mm(size), mm(size)))
        t.SetTextThickness(mm(max(0.15, size * (0.2 if bold else 0.15))))
        t.SetPosition(pt(x, y))
        t.SetTextAngleDegrees(angle)
        if justify == "left":
            t.SetHorizJustify(pcbnew.GR_TEXT_H_ALIGN_LEFT)
        elif justify == "right":
            t.SetHorizJustify(pcbnew.GR_TEXT_H_ALIGN_RIGHT)
        if layer in (pcbnew.B_SilkS, pcbnew.B_Cu):
            t.SetMirrored(True)
        self.board.Add(t)
        return t

    def silk_line(self, x0, y0, x1, y1, width=0.15):
        s = self._shape(pcbnew.F_SilkS, width)
        s.SetShape(pcbnew.SHAPE_T_SEGMENT)
        s.SetStart(pt(x0, y0))
        s.SetEnd(pt(x1, y1))

    def ground_zones(self, net="GND", inset=0.0):
        x0, y0, x1, y1 = self.outline
        for layer in (pcbnew.F_Cu, pcbnew.B_Cu):
            z = pcbnew.ZONE(self.board)
            z.SetLayer(layer)
            z.SetNet(self.netinfo[net])
            z.SetLocalClearance(mm(0.3))
            z.SetMinThickness(mm(0.25))
            z.SetThermalReliefGap(mm(0.4))
            z.SetThermalReliefSpokeWidth(mm(0.4))
            z.SetPadConnection(pcbnew.ZONE_CONNECTION_THERMAL)
            z.SetAssignedPriority(0)
            z.SetZoneName(f"{net} pour")
            outline = z.Outline()
            outline.NewOutline()
            for (x, y) in [(x0 + inset, y0 + inset), (x1 - inset, y0 + inset), (x1 - inset, y1 - inset), (x0 + inset, y1 - inset)]:
                outline.Append(mm(x), mm(y))
            self.board.Add(z)

    def fill_zones(self):
        pcbnew.ZONE_FILLER(self.board).Fill(self.board.Zones())

    def save(self, path: str):
        self.board.SetFileName(path)
        pcbnew.SaveBoard(path, self.board)


def stitch_ground(board, outline, pitch=6.0, margin=2.5, net="GND"):
    """Adds GND vias on a grid wherever they fit, tying the two ground pours together."""
    x0, y0, x1, y1 = outline
    ni = board.FindNet(net)
    added = 0
    y = y0 + margin
    while y <= y1 - margin:
        x = x0 + margin
        while x <= x1 - margin:
            if _via_fits(board, x, y, net):
                v = pcbnew.PCB_VIA(board)
                v.SetPosition(pt(x, y))
                v.SetWidth(mm(0.7))
                v.SetDrill(mm(0.35))
                v.SetNet(ni)
                board.Add(v)
                added += 1
            x += pitch
        y += pitch
    return added


def _via_fits(board, x, y, net, radius=0.35, clearance=0.45):
    p = pt(x, y)
    keep = mm(radius + clearance)
    for fp in board.GetFootprints():
        if fp.GetCourtyard(pcbnew.F_CrtYd).Contains(p) or fp.GetCourtyard(pcbnew.B_CrtYd).Contains(p):
            return False
        for pad in fp.Pads():
            if pad.GetEffectivePolygon(pcbnew.F_Cu).Collide(p, keep):
                return False
            if pad.HasHole() and (pad.GetPosition() - p).EuclideanNorm() < mm(2.2):
                return False
        # Mounting holes and other non-copper keep-outs.
        if fp.GetReference().startswith("H") and (fp.GetPosition() - p).EuclideanNorm() < mm(4.5):
            return False
    for t in board.GetTracks():
        if t.GetNetname() == net and t.Type() != pcbnew.PCB_VIA_T:
            continue
        if t.Type() == pcbnew.PCB_VIA_T:
            if (t.GetPosition() - p).EuclideanNorm() < mm(1.6):
                return False
            continue
        seg = pcbnew.SEG(t.GetStart(), t.GetEnd())
        if seg.Distance(p) < keep + t.GetWidth() // 2:
            return False
    for d in board.GetDrawings():
        if d.GetLayer() == pcbnew.Edge_Cuts:
            continue
    return True
