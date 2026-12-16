"""Writes KiCad 9 schematics from a parts list.

Every symbol pin gets a short wire stub ending in a net label (or a power symbol), so
the drawing stays readable without routing wires between symbols. UUIDs are derived from
names, so re-generating a board gives the same file.
"""
from __future__ import annotations

import os
import uuid
from dataclasses import dataclass, field

from .sexp import Q, S, Sym, dumps, find, find_all, parse

KICAD_SYMBOL_DIR = os.environ.get("KICAD9_SYMBOL_DIR", "/usr/share/kicad/symbols")
GRID = 1.27
STUB = 2.54

# Nets drawn with power symbols. Value = (library symbol, net name shown).
POWER_SYMBOLS = {
    "GND": "power:GND",
    "+5V": "power:+5V",
}
# Any other net in this set is drawn with a generic "VCC"-style power symbol named after the net.
GENERIC_POWER_SYMBOL = "power:VCC"


def snap(v: float) -> float:
    return round(round(v / GRID) * GRID, 4)


@dataclass
class Pin:
    number: str
    name: str
    x: float
    y: float
    angle: int
    etype: str
    unit: int


class SymbolLibrary:
    """Loads symbols from KiCad's library files and from extra project libraries."""

    def __init__(self, extra: dict[str, str] | None = None):
        self.extra = extra or {}
        self._files: dict[str, list] = {}

    def _lib(self, nick: str) -> list:
        if nick not in self._files:
            path = self.extra.get(nick) or os.path.join(KICAD_SYMBOL_DIR, f"{nick}.kicad_sym")
            with open(path, encoding="utf-8") as f:
                self._files[nick] = parse(f.read())
        return self._files[nick]

    def _raw(self, nick: str, name: str) -> list:
        for s in find_all(self._lib(nick), "symbol"):
            if s[1] == name:
                return s
        raise KeyError(f"symbol {nick}:{name} not found")

    def flattened(self, lib_id: str) -> list:
        """The symbol as it is embedded in a schematic: named "Lib:Name", with any "extends" resolved."""
        nick, name = lib_id.split(":", 1)
        raw = self._raw(nick, name)
        ext = find(raw, "extends")
        if ext is None:
            node = [Sym("symbol"), Q(lib_id)] + [x for x in raw[2:]]
            return node
        parent = self._raw(nick, ext[1])
        props = {p[1]: p for p in find_all(raw, "property")}
        node = [Sym("symbol"), Q(lib_id)]
        for x in parent[2:]:
            if isinstance(x, list) and x[0] == "property" and x[1] in props:
                node.append(props.pop(x[1]))
            elif isinstance(x, list) and x[0] == "symbol":
                sub = list(x)
                sub[1] = Q(str(sub[1]).replace(ext[1], name, 1))
                node.append(sub)
            else:
                node.append(x)
        node[2:2] = list(props.values())
        return node

    def pins(self, lib_id: str) -> list[Pin]:
        node = self.flattened(lib_id)
        out = []
        for sub in find_all(node, "symbol"):
            parts = str(sub[1]).rsplit("_", 2)
            unit, style = int(parts[-2]), int(parts[-1])
            if style not in (0, 1):
                continue
            for p in find_all(sub, "pin"):
                at = find(p, "at")
                out.append(Pin(number=str(find(p, "number")[1]), name=str(find(p, "name")[1]),
                               x=float(at[1]), y=float(at[2]), angle=int(float(at[3])) if len(at) > 3 else 0,
                               etype=str(p[1]), unit=unit))
        return out

    def properties(self, lib_id: str) -> dict[str, list]:
        return {str(p[1]): p for p in find_all(self.flattened(lib_id), "property")}


# outward direction (sheet coordinates, y down) for each library pin angle
OUTWARD = {0: (-1, 0), 180: (1, 0), 90: (0, 1), 270: (0, -1)}
LABEL_ANGLE = {(1, 0): 0, (-1, 0): 180, (0, -1): 90, (0, 1): 270}
# rotation that makes a power symbol point along the outward direction
GND_ROT = {(0, 1): 0, (1, 0): 90, (0, -1): 180, (-1, 0): 270}
VCC_ROT = {(0, -1): 0, (-1, 0): 90, (0, 1): 180, (1, 0): 270}


def rotate(x: float, y: float, rot: int) -> tuple[float, float]:
    """Rotates a library-space point (y up) counter-clockwise by rot degrees."""
    r = rot % 360
    if r == 0:
        return x, y
    if r == 90:
        return -y, x
    if r == 180:
        return -x, -y
    return y, -x


@dataclass
class Placed:
    ref: str
    lib_id: str
    value: str
    footprint: str
    uuid: str
    x: float
    y: float
    rot: int
    unit: int
    in_bom: bool
    on_board: bool
    fields: dict = field(default_factory=dict)


class Schematic:
    def __init__(self, project: str, title: str, library: SymbolLibrary, paper: str = "A4",
                 rev: str = "1", company: str = "Cockpit Light Bridge", comments: list[str] | None = None):
        self.project = project
        self.title = title
        self.lib = library
        self.paper = paper
        self.rev = rev
        self.company = company
        self.comments = comments or []
        self.ns = uuid.uuid5(uuid.NAMESPACE_URL, f"cockpit-light-bridge/{project}")
        self.root_uuid = self.uid("root")
        self.items: list = []
        self.placed: list[Placed] = []
        self.used_libs: dict[str, list] = {}
        self._pwr = 0
        self._flg = 0
        self.power_nets: set[str] = set(POWER_SYMBOLS)

    def uid(self, key: str) -> str:
        return str(uuid.uuid5(self.ns, key))

    def _use(self, lib_id: str):
        if lib_id not in self.used_libs:
            self.used_libs[lib_id] = self.lib.flattened(lib_id)

    # ---- drawing primitives ---------------------------------------------------------

    def wire(self, x1, y1, x2, y2):
        self.items.append(S("wire", S("pts", S("xy", x1, y1), S("xy", x2, y2)),
                            S("stroke", S("width", 0), S("type", Sym("default"))),
                            S("uuid", Q(self.uid(f"wire/{x1},{y1},{x2},{y2}")))))

    def label(self, net: str, x, y, angle: int):
        justify = {0: "left", 90: "left", 180: "right", 270: "right"}[angle]
        self.items.append(S("label", Q(net), S("at", x, y, angle),
                            S("effects", S("font", S("size", 1.27, 1.27)), S("justify", Sym(justify), Sym("bottom"))),
                            S("uuid", Q(self.uid(f"label/{net}/{x},{y}")))))

    def no_connect(self, x, y):
        self.items.append(S("no_connect", S("at", x, y), S("uuid", Q(self.uid(f"nc/{x},{y}")))))

    def text(self, x, y, text: str, size: float = 1.27, bold: bool = False):
        font = S("font", S("size", size, size))
        if bold:
            font.append(S("bold", Sym("yes")))
        self.items.append(S("text", Q(text), S("exclude_from_sim", Sym("no")), S("at", snap(x), snap(y), 0),
                            S("effects", font, S("justify", Sym("left"), Sym("top"))),
                            S("uuid", Q(self.uid(f"text/{text[:40]}/{x},{y}")))))

    def rect(self, x1, y1, x2, y2):
        self.items.append(S("rectangle", S("start", snap(x1), snap(y1)), S("end", snap(x2), snap(y2)),
                            S("stroke", S("width", 0), S("type", Sym("dash"))), S("fill", S("type", Sym("none"))),
                            S("uuid", Q(self.uid(f"rect/{x1},{y1},{x2},{y2}")))))

    def _symbol_node(self, p: Placed) -> list:
        props = self.lib.properties(p.lib_id)
        node = S("symbol", S("lib_id", Q(p.lib_id)), S("at", p.x, p.y, p.rot), S("unit", p.unit),
                 S("exclude_from_sim", Sym("no")), S("in_bom", Sym("yes" if p.in_bom else "no")),
                 S("on_board", Sym("yes" if p.on_board else "no")), S("dnp", Sym("no")),
                 S("fields_autoplaced", Sym("yes")), S("uuid", Q(p.uuid)))
        values = {"Reference": p.ref, "Value": p.value, "Footprint": p.footprint,
                  "Datasheet": str(props["Datasheet"][2]) if "Datasheet" in props else "",
                  "Description": str(props["Description"][2]) if "Description" in props else ""}
        values.update(p.fields)
        for name, val in values.items():
            lp = props.get(name)
            if lp is not None and find(lp, "at") is not None:
                at = find(lp, "at")
                fx, fy = rotate(float(at[1]), float(at[2]), p.rot)
                fang = (float(at[3]) if len(at) > 3 else 0) + p.rot
                eff = find(lp, "effects")
            else:
                fx, fy, fang, eff = 0.0, 0.0, 0, None
            hidden = name not in ("Reference", "Value") or (p.ref.startswith("#") and name == "Reference")
            effects = S("effects", S("font", S("size", 1.27, 1.27)))
            if eff is not None and find(eff, "justify") is not None:
                effects.append(find(eff, "justify"))
            if hidden:
                effects.append(S("hide", Sym("yes")))
            node.append(S("property", Q(name), Q(val), S("at", round(p.x + fx, 4), round(p.y - fy, 4), int(fang) % 180),
                          effects))
        for pin in self.lib.pins(p.lib_id):
            if pin.unit in (0, p.unit):
                node.append(S("pin", Q(pin.number), S("uuid", Q(self.uid(f"pin/{p.uuid}/{pin.number}")))))
        node.append(S("instances", S("project", Q(self.project),
                                      S("path", Q("/" + self.root_uuid), S("reference", Q(p.ref)), S("unit", p.unit)))))
        return node

    def _power_symbol(self, net: str, x, y, outward):
        self._pwr += 1
        lib_id = POWER_SYMBOLS.get(net, GENERIC_POWER_SYMBOL)
        self._use(lib_id)
        rot = (GND_ROT if net == "GND" else VCC_ROT)[outward]
        p = Placed(ref=f"#PWR{self._pwr:02d}", lib_id=lib_id, value=net, footprint="",
                   uuid=self.uid(f"pwr/{self._pwr}"), x=x, y=y, rot=rot, unit=1, in_bom=False, on_board=True)
        self.items.append(self._symbol_node(p))

    def pwr_flag(self, net: str, x, y):
        """A PWR_FLAG on a power net: tells ERC that this net is supplied (e.g. from a connector)."""
        x, y = snap(x), snap(y)
        self._flg += 1
        self._use("power:PWR_FLAG")
        p = Placed(ref=f"#FLG{self._flg:02d}", lib_id="power:PWR_FLAG", value="PWR_FLAG", footprint="",
                   uuid=self.uid(f"flg/{net}"), x=x, y=y, rot=0, unit=1, in_bom=False, on_board=True)
        self.items.append(self._symbol_node(p))
        self.wire(x, y, x, y + STUB)
        self._attach(net, x, y + STUB, (0, 1))

    def _attach(self, net: str, x, y, outward):
        if net in self.power_nets:
            self._power_symbol(net, x, y, outward)
        else:
            self.label(net, x, y, LABEL_ANGLE[outward])

    # ---- parts ----------------------------------------------------------------------

    def place(self, ref: str, lib_id: str, value: str, x: float, y: float, footprint: str = "",
              pins: dict[str, str] | None = None, rot: int = 0, unit: int = 1, in_bom: bool = True,
              on_board: bool = True, fields: dict | None = None):
        """Places a symbol. ``pins`` maps pin number → net name, or "NC" for not connected.
        Every pin must be listed, so nothing is left unconnected by mistake."""
        x, y = snap(x), snap(y)
        self._use(lib_id)
        p = Placed(ref=ref, lib_id=lib_id, value=value, footprint=footprint, uuid=self.uid(f"sym/{ref}"),
                   x=x, y=y, rot=rot, unit=unit, in_bom=in_bom, on_board=on_board, fields=fields or {})
        self.placed.append(p)
        self.items.append(self._symbol_node(p))
        pins = pins or {}
        lib_pins = [q for q in self.lib.pins(lib_id) if q.unit in (0, unit)]
        missing = {q.number for q in lib_pins} - set(pins)
        if missing:
            raise ValueError(f"{ref}: pins not assigned: {sorted(missing, key=lambda s: (len(s), s))}")
        unknown = set(pins) - {q.number for q in lib_pins}
        if unknown:
            raise ValueError(f"{ref}: no such pins: {sorted(unknown)}")
        for q in lib_pins:
            dx, dy = rotate(q.x, q.y, rot)
            ex, ey = round(x + dx, 4), round(y - dy, 4)
            ang = (q.angle + rot) % 360
            ox, oy = OUTWARD[ang]
            net = pins[q.number]
            if net == "NC":
                self.no_connect(ex, ey)
                continue
            sx, sy = round(ex + ox * STUB, 4), round(ey + oy * STUB, 4)
            self.wire(ex, ey, sx, sy)
            self._attach(net, sx, sy, (ox, oy))
        return p

    # ---- output ---------------------------------------------------------------------

    def write(self, path: str):
        tb = S("title_block", S("title", Q(self.title)), S("rev", Q(self.rev)), S("company", Q(self.company)))
        for i, c in enumerate(self.comments, 1):
            tb.append(S("comment", i, Q(c)))
        doc = S("kicad_sch", S("version", 20250114), S("generator", Q("eeschema")), S("generator_version", Q("9.0")),
                S("uuid", Q(self.root_uuid)), S("paper", Q(self.paper)), tb,
                S("lib_symbols", *self.used_libs.values()),
                *self.items,
                S("sheet_instances", S("path", Q("/"), S("page", Q("1")))),
                S("embedded_fonts", Sym("no")))
        with open(path, "w", encoding="utf-8") as f:
            f.write(dumps(doc) + "\n")
