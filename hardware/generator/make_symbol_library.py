"""Writes hardware/library/CockpitLightBridge.kicad_sym (the DM13A symbol).

DM13A pinout (same for the PDIP-24, SOP-24 and SSOP-24 packages), from three independent
published DM13A footprints/symbols: 1 GND, 2 DAI, 3 DCK, 4 LAT, 5-20 OUT0-OUT15, 21 /EN,
22 DAO, 23 REXT, 24 VDD.
"""
import os, sys
sys.path.insert(0, os.path.dirname(__file__))
from clb_kicad.sexp import Q, S, Sym, dumps

def font():
    return S("effects", S("font", S("size", 1.27, 1.27)))

def hidden():
    return S("effects", S("font", S("size", 1.27, 1.27)), S("hide", Sym("yes")))

def pin(etype, x, y, angle, name, number):
    return S("pin", Sym(etype), Sym("line"), S("at", x, y, angle), S("length", 2.54),
             S("name", Q(name), font()), S("number", Q(str(number)), font()))

pins = [pin("input", -10.16, 19.05, 0, "DAI", 2), pin("input", -10.16, 16.51, 0, "DCK", 3),
        pin("input", -10.16, 13.97, 0, "LAT", 4), pin("input", -10.16, 11.43, 0, "~{EN}", 21),
        pin("output", -10.16, 6.35, 0, "DAO", 22), pin("passive", -10.16, -11.43, 0, "REXT", 23),
        pin("power_in", 0, 25.4, 270, "VDD", 24), pin("power_in", 0, -25.4, 90, "GND", 1)]
for i in range(16):
    pins.append(pin("open_collector", 10.16, 19.05 - 2.54 * i, 180, f"OUT{i}", 5 + i))

sym = S("symbol", Q("DM13A"), S("exclude_from_sim", Sym("no")), S("in_bom", Sym("yes")), S("on_board", Sym("yes")),
        S("property", Q("Reference"), Q("U"), S("at", 0, 26.67, 0), font()),
        S("property", Q("Value"), Q("DM13A"), S("at", 0, -27.94, 0), font()),
        S("property", Q("Footprint"), Q("Package_DIP:DIP-24_W7.62mm"), S("at", 0, 0, 0), hidden()),
        S("property", Q("Datasheet"), Q("https://www.siti.com.tw"), S("at", 0, 0, 0), hidden()),
        S("property", Q("Description"), Q("16-channel constant-current LED sink driver with shift register (SiTI DM13A). PDIP-24, SOP-24 or SSOP-24."), S("at", 0, 0, 0), hidden()),
        S("property", Q("ki_keywords"), Q("LED driver shift register constant current"), S("at", 0, 0, 0), hidden()),
        S("property", Q("ki_fp_filters"), Q("DIP*W7.62mm* SOIC*7.5x15.4mm*P1.27mm* SSOP*3.9x8.7mm*P0.635mm*"), S("at", 0, 0, 0), hidden()),
        S("symbol", Q("DM13A_0_1"),
          S("rectangle", S("start", -7.62, 22.86), S("end", 7.62, -22.86),
            S("stroke", S("width", 0.254), S("type", Sym("default"))), S("fill", S("type", Sym("background"))))),
        S("symbol", Q("DM13A_1_1"), *pins),
        S("embedded_fonts", Sym("no")))
lib = S("kicad_symbol_lib", S("version", 20241209), S("generator", Q("cockpit_light_bridge")), S("generator_version", Q("9.0")), sym)
out = os.path.join(os.path.dirname(__file__), "..", "library", "CockpitLightBridge.kicad_sym")
open(out, "w").write(dumps(lib) + "\n")
print("wrote", os.path.normpath(out))
