"""Shopping list for the AH-64D panels: counts every part on the drawings and names easy-to-buy parts.

Called by make_panels.py, which writes shopping-list.md and shopping-list.csv.
"""
from __future__ import annotations

import csv
import io
import math
from dataclasses import dataclass

from panel_lib import Panel


@dataclass(frozen=True)
class Item:
    group: str
    name: str
    buy: str            # what to look for (generic search terms)
    examples: str       # known part families / manufacturer parts
    fit: str = ""       # how it fits the drawing's hole, or what to change
    spares: bool = True


GROUPS = ["Switches", "Knobs and caps", "Lamps and LED drivers", "Displays", "Panels and fixings"]

ITEMS = {
    # ---- switches ----
    "tog2": Item("Switches", "Miniature toggle, 2 position, ON-ON",
                 "MTS-102 mini toggle switch SPDT ON-ON, 6 mm bushing",
                 "MTS-102 (generic); C&K 7101 (1/4 in bushing)", "6.4 mm hole"),
    "tog3": Item("Switches", "Miniature toggle, 3 position, ON-OFF-ON",
                 "MTS-103 mini toggle switch SPDT ON-OFF-ON, 6 mm bushing",
                 "MTS-103 (generic); C&K 7103", "6.4 mm hole"),
    "tog3m": Item("Switches", "Miniature toggle, 3 position, spring-return (ON)-OFF-(ON)",
                  "MTS-123 mini toggle switch SPDT (ON)-OFF-(ON) momentary, 6 mm bushing",
                  "MTS-123 (generic); C&K 7105", "6.4 mm hole"),
    "covtog": Item("Switches", "Flip-up safety cover for a miniature toggle",
                   "safety flip cover for MTS mini toggle switch, 6 mm hole (\"missile switch cover\")",
                   "Generic red or black flip covers sold for 6 mm toggles",
                   "Clamped under the toggle's nut; the drawing allows 16 × 32 mm. Covers sold for 12 mm "
                   "car toggles need a 12 mm hole: change the drawing if you buy those."),
    "tact12": Item("Switches", "Tactile switch 12 × 12 mm, through-hole",
                   "12x12x7.3 mm tactile push button switch, 4 pin THT (often sold with A24 square caps)",
                   "Omron B3F-4055; generic TS-1212 / \"12x12 tact switch\" kits",
                   "On a board or perfboard 3–4 mm behind the panel; the cap comes through the hole"),
    "tact6": Item("Switches", "Tactile switch 6 × 6 mm, through-hole",
                  "6x6 mm tactile switch THT, 5–7 mm stem",
                  "Omron B3F-1000 series; generic 6x6 tact switch kits",
                  "Two under each rocker cap"),
    "pb7": Item("Switches", "Momentary pushbutton, 7 mm hole",
                "PBS-110 momentary push button, 7 mm hole, normally open",
                "PBS-110 (generic); APEM / C&K 8125-style subminiature pushbuttons (M6, open the hole to suit)",
                "7.2 mm hole"),
    "pb12": Item("Switches", "Momentary pushbutton, 12 mm hole",
                 "12 mm metal momentary push button, flat head, normally open",
                 "Generic \"12 mm anti-vandal momentary switch\"", "12.2 mm hole"),
    "rot": Item("Switches", "Rotary switch, 1 pole 12 way, adjustable stop",
                "1P12T rotary switch with adjustable stop washer, 3/8 in (M9/M10) bushing, 6 mm shaft",
                "Lorlin CK1049 / CK series; generic RS26 1P12T",
                "9.6 mm hole; set the stop washer to the number of positions (3 or 4). Check the "
                "bushing: M10 ones need a 10.2 mm hole."),
    "pot": Item("Switches", "Potentiometer 16 mm, B10K linear",
                "16 mm rotary potentiometer B10K linear, M7 bushing, 6 mm shaft, 15 mm shaft length",
                "WH148 B10K (generic); Alpha RV16 series",
                "7.2 mm hole. A 9 mm pot with an M7 bushing fits too."),
    "pushpull": Item("Switches", "Pull-off volume knob control",
                     "EC11 rotary encoder with push switch, M7 bushing, 20 mm shaft (or B10K push-pull pot)",
                     "Alps EC11E with switch; generic EC11 encoder modules (use the bare part, not the module)",
                     "7.2 mm hole. In DCS each is a volume pot plus a pull switch: an encoder's push "
                     "switch toggles pull/push. Guitar push-pull pots have a 3/8 in bushing: open the "
                     "hole to 9.6 mm."),
    "enc": Item("Switches", "Rotary encoder",
                "EC11 rotary encoder with push switch, M7 bushing",
                "Alps EC11E series; generic EC11", "7.2 mm hole"),
    # ---- knobs and caps ----
    "knob15": Item("Knobs and caps", "Knob, about 15 mm",
                   "15 mm aluminium or black plastic knob for 6 mm shaft (D or knurled 18T to match)",
                   "Generic \"15x17 mm knob 6 mm shaft\"; Kilo / Sifam style collet knobs",
                   "Match the shaft: knurled (18T) for most pots and EC11, D-shaft for others"),
    "knob20": Item("Knobs and caps", "Pointer knob, about 20 mm",
                   "20 mm pointer (skirted) knob for 6 mm shaft, black with white line",
                   "Generic \"pointer knob 6 mm shaft\"; Sifam / Kilo pointer knobs"),
    "cap16": Item("Knobs and caps", "Lit pushbutton cap 16 × 16 mm",
                  "Cut from 3 mm clear or opal acrylic with caps.dxf (or 3D print in clear/white PETG)",
                  "No common ready-made part: make these", "16.4 mm square hole"),
    "cap13": Item("Knobs and caps", "Bezel button cap 13 × 11 mm",
                  "Cut from 3 mm acrylic with caps.dxf, or buy A24 12 × 12 mm square caps",
                  "A24 caps for 12 × 12 tact switches (black)",
                  "Ready-made 12 mm caps need a 12.4 mm square hole: change MKEY in panel_lib.py"),
    "cap12": Item("Knobs and caps", "Keyboard cap 12 × 12 mm",
                  "A24 square cap for 12x12x7.3 mm tactile switches, black or grey",
                  "Generic A24 caps (often in the tact switch kits); legends from caps.dxf as stickers "
                  "or engraved acrylic caps", "12.4 mm square hole"),
    "rockcap": Item("Knobs and caps", "Rocker cap 9 × 18 mm",
                    "3D print (PETG) a rocking cap that presses two 6 × 6 tact switches",
                    "No common ready-made part this small: mini rocker switches (KCD1, 21 × 15 mm "
                    "cut-out) are larger than the real ones",
                    "9.4 × 18.4 mm hole. A spring-return MTS-123 toggle is the off-the-shelf "
                    "alternative (6.4 mm hole)."),
    # ---- lamps ----
    "ledlamp": Item("Lamps and LED drivers", "LED under a lit pushbutton cap",
                    "3 mm or 5 mm LED, diffused or flat top, bare (no built-in resistor), in the lamp's colour",
                    "Generic 3 mm / 5 mm LED assortments; 2 × 5 × 7 mm rectangular LEDs light a cap evenly",
                    "One per lamp. The DM13A sets the current, so no resistors. Check each lamp's colour in DCS."),
    "led5": Item("Lamps and LED drivers", "Indicator LED 5 mm, on the panel face",
                 "5 mm LED, bare (no resistor), in the lamp's colour",
                 "Generic 5 mm LEDs",
                 "5.2 mm hole: push in from behind (the flange stops it) and glue. A two-piece plastic "
                 "clip needs a 6.3 mm hole."),
    "cmwslamp": Item("Lamps and LED drivers", "LED for the CMWS threat display",
                     "3 mm LED, bare, in the lamp's colour (as on the DCS CMWS)",
                     "Generic 3 mm LEDs",
                     "Behind the CMWS window: the 4 sector lamps and the R and D lamps. Each has a bright "
                     "and a dim state in DCS: map both to one output at two brightness levels."),
    "dm13a": Item("Lamps and LED drivers", "DM13A LED driver (16 outputs)",
                  "DM13A, DIP-24 (you already have some), one per LED16 board",
                  "SiTI DM13A; LED16 board: hardware/boards", "", spares=False),
    "backlight": Item("Lamps and LED drivers", "Backlight LED strip (metres)",
                      "5 V warm white LED strip, 2835, 60 LED/m, cut to length",
                      "Generic 2835 / 5050 strip; or 3 mm warm white LEDs on the LED16 boards",
                      "Estimate: one run per panel width. Dim it with the panel lighting output.",
                      spares=False),
    # ---- displays ----
    "disp_eufd": Item("Displays", "EUFD display, 5 in 800 × 480",
                      "5 inch 800x480 HDMI LCD (active area about 108 × 65 mm)",
                      "Generic 5 in HDMI LCDs (Waveshare-type); shown by DCS as an exported viewport",
                      "Window 108 × 64 mm", spares=False),
    "disp_mpd": Item("Displays", "MPD display, about 150 mm square",
                     "9.7 inch 4:3 LCD 2048x1536 or 1024x768 with HDMI driver board (active about 197 × 148 mm)",
                     "LP097QX1 / LP097X02 panels with HDMI boards; or a 10.4 in 4:3 (211 × 158 mm active)",
                     "Window 150 × 150 mm: set it to your screen's active height (148 mm for a 9.7 in). "
                     "Exported DCS viewport.", spares=False),
    "disp_tedac": Item("Displays", "TEDAC display, about 170 mm square",
                       "10.4 inch 4:3 LCD 1024x768 with HDMI driver board (active about 211 × 158 mm)",
                       "Generic 10.4 in industrial LCDs; a 12.1 in 4:3 (246 × 184 mm active) is wider than the bezel",
                       "Window 170 × 170 mm: set it to your screen's active height (158 mm for 10.4 in)",
                       spares=False),
    "disp_ku": Item("Displays", "KU scratchpad display",
                    "3.12 inch 256x64 OLED (SSD1322, active about 77 × 19 mm), SPI",
                    "Generic SSD1322 3.12 in OLED modules",
                    "Window 100 × 13 mm: set it to about 77 × 19 mm for this OLED", spares=False),
    "disp_cmws": Item("Displays", "CMWS display",
                      "2.42 inch 128x64 OLED (SSD1309, active about 55 × 27.5 mm)",
                      "Generic SSD1309 2.42 in OLED modules", "Window 52 × 27 mm", spares=False),
    # ---- panels ----
    "acrylic": Item("Panels and fixings", "3 mm acrylic, white or clear (m², for panels and caps)",
                    "3 mm cast acrylic sheet, white (opal) or clear, laser-cut grade",
                    "Any laser-cut acrylic; cast cuts and engraves better than extruded",
                    "Area of the panels plus 30 % for offcuts", spares=False),
    "paint": Item("Panels and fixings", "Spray paint (cans): white primer coat + panel colour",
                  "Acrylic-safe spray paint: white, then dark grey or black (matt)",
                  "Any plastic-safe spray paint", "", spares=False),
    "dzus": Item("Panels and fixings", "DZUS console fasteners",
                 "DZUS-style quarter-turn panel fasteners, or M4 / #8 screws into rail nuts",
                 "Sim-pit DZUS replicas; M4 pan-head screws with cage or rivet nuts in the rails",
                 "5 mm holes on the 3/8 in rail pitch"),
    "m3": Item("Panels and fixings", "M3 screws for the bezels",
               "M3 × 10 mm button-head screws and nuts or M3 standoffs",
               "Generic M3 assortments", "3.2 mm holes in each corner"),
}

DISPLAYS = {"EUFD display": "disp_eufd", "MPD display": "disp_mpd", "TEDAC display": "disp_tedac",
            "KU display": "disp_ku", "CMWS display": "disp_cmws"}

# Lamps that are in DCS-BIOS but not drawn as parts: (item, LEDs) per panel.
EXTRA_LAMPS = {"cmws-upper": ("cmwslamp", 6)}

TOGGLES = {"T2": "tog2", "GT": "tog2", "T3": "tog3", "T3M": "tog3m"}


def items_of(e, codes: list[str]) -> list[tuple[str, float]]:
    """The items one element needs. `codes` are the DCS-BIOS part codes of its names."""
    lamps = codes.count("LAMP")
    p = e.part
    if p is None:
        key = DISPLAYS.get(e.label)
        return [(key, 1)] if key else []
    if p in ("TOG", "GTOG"):
        out = [(TOGGLES.get(codes[0], "tog3m"), 1)]
        return out + [("covtog", 1)] if p == "GTOG" else out
    return {
        "LPB": [("tact12", 1), ("cap16", 1), ("ledlamp", lamps)],
        "GLPB": [("tact12", 1), ("cap16", 1), ("ledlamp", lamps)],   # cover: see the note in the list
        "KEY": [("tact12", 1), ("cap12", 1)],
        "MKEY": [("tact12", 1), ("cap13", 1)],
        "PB": [("pb7", 1)],
        "BIGPB": [("pb12", 1)],
        "KNOB": [("pot", 1), ("knob15", 1)],
        "PULL": [("pushpull", 1), ("knob15", 1)],
        "ENC": [("enc", 1), ("knob15", 1)],
        "ROT": [("rot", 1), ("knob20", 1)],
        "ROCK": [("tact6", 2), ("rockcap", 1)],
        "LED": [("led5", max(lamps, 1))],
    }[p]


def copies(p: Panel) -> int:
    """Copies of a panel per seat: 2 when it is drawn once for a left and a right unit (MPD)."""
    return 2 if any("{LR}" in i for e in p.elements for i in e.ids) else 1


def count(rows: list[tuple[Panel, list[str]]], codes_of) -> dict[str, dict[str, float]]:
    """{item: {"PLT": n, "CPG": n}} over all panels."""
    need: dict[str, dict[str, float]] = {k: {"PLT": 0, "CPG": 0} for k in ITEMS}
    for p, seats in rows:
        n = copies(p)
        for seat in seats:
            lamps = 0
            for e in p.elements:
                codes = codes_of(e, seat)
                lamps += codes.count("LAMP")
                for key, q in items_of(e, codes):
                    need[key][seat] += q * n
            if p.key in EXTRA_LAMPS:
                key, q = EXTRA_LAMPS[p.key]
                need[key][seat] += q * n
                lamps += q
            need["acrylic"][seat] += p.w * p.h * n / 1e6
            need["backlight"][seat] += p.w * n / 1000
            holes = len(p.fastener_holes()) * n
            need["dzus" if p.fasteners == "dzus" else "m3"][seat] += holes
            need["_lamps"] = need.get("_lamps", {"PLT": 0, "CPG": 0})
            need["_lamps"][seat] += lamps * n
    for seat in ("PLT", "CPG"):
        need["dm13a"][seat] = math.ceil(need["_lamps"][seat] / 16)
        need["paint"][seat] = 1
    del need["_lamps"]
    return need


def to_buy(item: Item, total: float) -> float:
    if not item.spares:
        return total
    return max(math.ceil(total * 1.1), total + 2)


def fmt(key: str, v: float) -> str:
    if key == "acrylic":
        return f"{v:.2f}"
    if key == "backlight":
        return f"{v:.1f}"
    return f"{v:g}"


def write(rows, codes_of, caps_area_m2: float, md_path: str, csv_path: str):
    need = count(rows, codes_of)
    need["acrylic"]["PLT"] += caps_area_m2 / 2
    need["acrylic"]["CPG"] += caps_area_m2 / 2
    lines = []
    for key, item in ITEMS.items():
        plt, cpg = need[key]["PLT"], need[key]["CPG"]
        total = plt + cpg
        if total == 0:
            continue
        if key == "acrylic":
            plt, cpg, total = plt * 1.3, cpg * 1.3, total * 1.3
        buy = to_buy(item, total)
        lines.append((key, item, plt, cpg, total, buy))

    md = ["# AH-64D panels: shopping list\n",
          "Generated by `hardware/panels/generator/make_panels.py` from the panel drawings "
          "([parts.md](parts.md)): every part on both cockpits' panels, with parts that are easy to buy "
          "and fit the holes in the drawings. Quantities count the MPD twice per seat. **Buy** adds about "
          "10 % (at least 2) spares to small parts.\n",
          "The search terms work on the usual electronics shops and marketplaces (Mouser, Digi-Key, LCSC, "
          "AliExpress, Amazon, eBay). Before cutting, check each part's hole size against the part you "
          "bought, and change `PARTS` in `generator/panel_lib.py` if it differs.\n",
          "Also in `shopping-list.csv`.\n"]
    for g in GROUPS:
        md.append(f"## {g}\n")
        md.append("| Part | Pilot | CPG | Total | Buy | Look for | Examples | Fit |\n|---|--:|--:|--:|--:|---|---|---|")
        for key, item, plt, cpg, total, buy in lines:
            if item.group == g:
                md.append(f"| {item.name} | {fmt(key, plt)} | {fmt(key, cpg)} | {fmt(key, total)} | "
                          f"**{fmt(key, buy)}** | {item.buy} | {item.examples} | {item.fit} |")
        md.append("")
    md += ["## Notes\n",
           "- **Guarded lit pushbuttons** (fire panel): there's no common flip cover for a 16 mm cap. "
           "3D-print a hinged cover (22 × 24 mm footprint), or use a toggle safety cover screwed beside "
           "the cap.",
           "- **Lit pushbuttons, bought instead of made:** square illuminated momentary pushbuttons of "
           "16–19 mm work if the hole is changed to suit (`LPB` in `panel_lib.py`). Pick ones sold with a "
           "bare LED or for 5 V: a built-in resistor for 12 V or 24 V leaves the lamp dim or dark on the "
           "DM13A's 5 V supply.",
           "- **DM13A count** is the LEDs on these panels divided by 16, per seat (the CMWS's 12 DCS "
           "lamps counted as 6 LEDs). One LED16 board "
           "usually serves a group of nearby panels; split it differently and you may need one or two "
           "more.",
           "- **Displays** show DCS exported viewports (EUFD, MPD, TEDAC) or are driven by the "
           "controller (KU, CMWS). The screen sizes are suggestions: set each window in "
           "`generator/ah64d.py` to the active area of the screen you buy.",
           "- **Not on this list:** the controllers and wiring (Arduino Nano / Leonardo, carrier and "
           "LED16 boards, IDC ribbon, hook-up wire, headers), the power levers, cyclic, collective and "
           "TEDAC grips, and the standby instruments.",
           ""]
    with open(md_path, "w", encoding="utf-8") as f:
        f.write("\n".join(md))

    buf = io.StringIO()
    w = csv.writer(buf, lineterminator="\n")
    w.writerow(["Group", "Part", "Pilot", "CPG", "Total", "Buy", "Look for", "Examples", "Fit"])
    for key, item, plt, cpg, total, buy in lines:
        w.writerow([item.group, item.name, fmt(key, plt), fmt(key, cpg), fmt(key, total), fmt(key, buy),
                    item.buy, item.examples, item.fit])
    with open(csv_path, "w", encoding="utf-8", newline="") as f:
        f.write(buf.getvalue())
