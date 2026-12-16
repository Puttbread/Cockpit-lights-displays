"""AH-64D panels, as estimates: see hardware/panels/README.md for what is based on what.

Element ids are DCS-BIOS names without the PLT_/CPG_ prefix ({S} is added per seat).
"""
from __future__ import annotations

from panel_lib import Panel

SIZE = 2.2        # normal legend cap height, mm
SMALL = 1.8


def ids(*names):
    return [f"{{S}}_{n}" for n in names]


# ---------------------------------------------------------------------------------------------
# Instrument panel and glareshield
# ---------------------------------------------------------------------------------------------

def master_warn_caut():
    p = Panel("master-warning-caution", "MASTER WARNING / MASTER CAUTION", 70.0, 30.0, fasteners="corners",
              note="Glareshield pushbuttons. Real buttons are larger and separate; here they share a plate.")
    e = p.add("LPB", 21, 15, ids("INTL_MWARN_BTN", "MASTER_WARNING_L"), "MASTER WARNING")
    p.cap_legend(e, ["MASTER", "WARNING"], 1.9)
    e = p.add("LPB", 49, 15, ids("INTL_MCAUTION_BTN", "MASTER_CAUTION_L"), "MASTER CAUTION")
    p.cap_legend(e, ["MASTER", "CAUTION"], 1.9)
    return p


def armament():
    p = Panel("armament", "ARMAMENT", 80.0, 34.0, fasteners="corners")
    e = p.add("LPB", 22, 17, ids("MASTER_ARM_BTN", "MASTER_ARM_ARM_L", "MASTER_ARM_SAFE_L"), "A/S")
    p.cap_legend(e, ["ARM", "SAFE"])
    e = p.add("LPB", 58, 17, ids("GROUND_OVERRIDE_BTN", "GROUND_OVERRIDE_L"), "GND ORIDE")
    p.cap_legend(e, ["GND", "ORIDE"])
    p.text(40, 30.5, "ARMAMENT", SMALL)
    return p


def fire():
    p = Panel("fire", "FIRE DET / EXTG", 120.0, 66.7, fasteners="corners")
    for x, name, n, lamp in ((24, "ENG 1", "ENG1", "ENG_1"), (60, "APU", "APU", "APU"), (96, "ENG 2", "ENG2", "ENG_2")):
        e = p.add("GLPB", x, 23, ids(f"FIRE_{n}_BTN", f"FIRE_{n}_CVR", f"{lamp}_FIRE_L", f"{lamp}_READY_L"), f"{name} FIRE")
        p.cap_legend(e, ["FIRE", "RDY"])
        p.text(x, 7.5, name, SIZE)
    for x, name, n, lamp in ((24, "PRI", "PRIME_EXT", "PRI"), (52, "RES", "RES_EXT", "RES")):
        e = p.add("LPB", x, 53, ids(f"FIRE_{n}", f"FIRE_EXT_DISCH_{lamp}_L"), f"{name} DISCH")
        p.cap_legend(e, ["DISCH"])
        p.text(x, 41, name, SIZE)
    p.text(38, 41, "EXTG", SMALL)
    e = p.add("TOG", 96, 53, ids("FIRE_DETECT_TEST"), "FIRE TEST")
    p.toggle_labels(e, top="TEST", left="1", right="2")
    return p


def emergency():
    p = Panel.dzus("emergency", "EMERGENCY", 4)
    e = p.add("LPB", 26, 20, ids("EMERG_GUARD_BTN", "EMERG_GUARD_L"), "GUARD")
    p.cap_legend(e, ["GUARD"])
    e = p.add("LPB", 50, 20, ids("EMERG_XPNDR_BTN", "EMERG_XPNDR_L"), "XPNDR")
    p.cap_legend(e, ["XPNDR"])
    p.text(38, 33.5, "EMERG", SMALL)
    e = p.add("TOG", 80, 21, ids("EMERG_ZERO_SW"), "ZEROIZE")
    p.toggle_labels(e, top="ZEROIZE", bottom="OFF", size=SMALL)
    e = p.add("GTOG", 116, 19, ids("INST_MZERO_SW", "INST_MZERO_CVR"), "MSTR ZEROIZE")
    p.text(103, 19, "MSTR ZEROIZE", SMALL, angle=-90)
    return p


def eufd():
    p = Panel("eufd", "EUFD (enhanced up-front display)", 200.0, 80.0, fasteners="corners",
              note="Window sized for a 5 in 800 × 480 LCD (108 × 65 mm active area); change it to suit your display.")
    p.window(98, 40, 108, 64, ids(*[f"EUFD_LINE{i}" for i in range(1, 15)]), "EUFD display")
    for x, y, n, name in ((18, 25, "WCA", "WCA"), (34, 25, "IDM", "IDM"), (26, 57, "RTS", "RTS")):
        p.add("ROCK", x, y, ids(f"EUFD_{n}"), name)
        p.text(x, y - 13, name, SMALL)
    e = p.add("KNOB", 182, 17, ids("EUFD_BRT"), "BRT")
    p.text(170, 17, "BRT", SMALL, anchor="end")
    for (x, y, n, name) in ((168, 41, "PRESET", "PRESET"), (186, 41, "ENT", "ENT"),
                            (168, 63, "SWAP", "SWAP"), (186, 63, "STOPWATCH", "STOPWATCH")):
        p.add("PB", x, y, ids(f"EUFD_{n}"), name)
        p.text(x, y - 8.5, name, 1.5)
    return p


def mpd():
    p = Panel("mpd", "MPD (multipurpose display), left and right", 230.0, 230.0, fasteners="corners",
              note="Window 150 × 150 mm; change it to suit your display. The 24 bezel buttons follow DCS; the "
                   "positions of the 7 page buttons and the knobs are estimates: check them in DCS.")
    p.window(115, 115, 150, 150, [], "MPD display")
    side = "{S}_MPD_{LR}_"
    for i in range(6):
        c = 115 + (i - 2.5) * 22
        p.add("MKEY", c, 20, [f"{side}T{i + 1}"], f"T{i + 1}")
        p.add("MKEY", c, 210, [f"{side}B{i + 1}"], f"B{i + 1}")
        p.add("MKEY", 20, c, [f"{side}L{i + 1}"], f"L{i + 1}", rot=90)
        p.add("MKEY", 210, c, [f"{side}R{i + 1}"], f"R{i + 1}", rot=90)
    for (x, y, n, legend, rot) in ((40, 20, "VID", "VID", 0), (190, 20, "COM", "COM", 0), (20, 192, "AC", "A/C", 90),
                                   (40, 210, "TSD", "TSD", 0), (190, 210, "WPN", "WPN", 0), (210, 192, "FCR", "FCR", 90),
                                   (210, 210, "AST", "*", 0)):
        part = "PB" if n == "AST" else "MKEY"
        e = p.add(part, x, y, [f"{side}{n}"], legend, rot=rot)
        if part == "MKEY":
            p.cap_legend(e, [legend], 2.2)
        else:
            p.text(x - 8, y, "*", 3.0, anchor="end")
    e = p.add("KNOB", 20, 20, [f"{side}BRT"], "BRT")
    p.text(20, 31.5, "BRT", SMALL)
    e = p.add("KNOB", 20, 210, [f"{side}VIDEO"], "VIDEO")
    p.text(20, 222, "VIDEO", SMALL)
    e = p.add("ROT", 210, 22, [f"{side}MODE"], "MODE")
    p.text(210, 36, "DAY NT MONO", 1.5)
    return p


def ku():
    p = Panel.dzus("ku", "KU (keyboard unit)", 12,
                   note="Layout from the DCS KU texture; the window suits a 1-line text display about 100 × 13 mm.")
    p.window(62, 14, 100, 13, ids("KU_DISPLAY"), "KU display")
    p.add("KNOB", 127, 14, ids("KU_BRT"), "BRT")
    p.text(127, 24, "BRT", 1.5)
    rows = [["A", "B", "C", "D", "E", "F", "1", "2", "3"],
            ["G", "H", "I", "J", "K", "L", "4", "5", "6"],
            ["M", "N", "O", "P", "Q", "R", "7", "8", "9"],
            ["S", "T", "U", "V", "W", "X", ".", "0", "+/-"],
            ["Y", "Z", "/", "BKS", "SPC", "*", "DIV", "+", "-"],
            ["CLR", "<", ">", None, None, None, None, None, "ENT"]]
    names = {".": "DOT", "+/-": "SIGN", "/": "SLASH", "*": "MULTI", "DIV": "DIV", "+": "PLUS", "-": "MINUS",
             "<": "LEFT", ">": "RIGHT"}
    for r, row in enumerate(rows):
        for c, k in enumerate(row):
            if k is None:
                continue
            x, y = 19 + 13.5 * c, 32 + 13.5 * r
            e = p.add("KEY", x, y, ids(f"KU_{names.get(k, k)}"), k)
            p.cap_legend(e, ["/" if k == "DIV" else k], 2.6 if len(k) == 1 else 2.0)
    return p


# ---------------------------------------------------------------------------------------------
# Consoles (standard 5.75 in wide panels)
# ---------------------------------------------------------------------------------------------

def cmws_upper():
    p = Panel.dzus("cmws-upper", "CMWS (upper: display panel)", 5, note="From the DCS CMWS texture.")
    e = p.add("ROT", 22, 22, ids("CMWS_PW"), "PWR")
    p.positions(e, ["OFF", "ON", "TEST"], radius=12.5, start=-40, end=40, size=SMALL)
    p.text(22, 41.5, "PWR", SIZE)
    p.window(72, 19, 52, 27, ids("CMWS_PAGE", "CMWS_FLARE_LETTER", "CMWS_FLARE_COUNT", "CMWS_CHAFF_LETTER",
                                  "CMWS_CHAFF_COUNT", "CMWS_BIT_LINE_1", "CMWS_BIT_LINE_2"), "CMWS display")
    p.text(59, 41.5, "STATUS", SIZE)
    p.text(86, 41.5, "THREAT", SIZE)
    p.add("KNOB", 123, 14, ids("CMWS_VOL"), "AUDIO")
    p.text(113, 14, "AUDIO", SMALL, anchor="end")
    p.add("KNOB", 123, 34, ids("CMWS_LAMP"), "LAMP")
    p.text(113, 34, "LAMP", SMALL, anchor="end")
    return p


def cmws_lower():
    p = Panel.dzus("cmws-lower", "CMWS CONTROL PANEL (lower)", 5, note="From the DCS CMWS texture.")
    p.text(62, 7, "CMWS CONTROL PANEL", 2.6)
    for x, n, top, bottom in ((30, "CMWS_ARM", "ARM", "SAFE"), (60, "CMWS_MODE", "CMWS", "NAV"),
                              (90, "CMWS_BYPASS", "BYPASS", "AUTO")):
        e = p.add("TOG", x, 28, ids(n), top)
        p.toggle_labels(e, top=top, bottom=bottom, dist=10)
    p.add("GTOG", 118, 26, ids("CMWS_JETT", "CMWS_JETT_CVR"), "JETTISON")
    p.text(131.5, 26, "JETTISON", SMALL, angle=90)
    # The 12 sector lamps are on the CMWS's threat display in DCS: see the README.
    return p


def nvs_mode():
    p = Panel.dzus("nvs-mode", "NVS MODE", 4)
    e = p.add("ROT", 80, 23, ids("NVS_MODE"), "NVS MODE")
    p.positions(e, ["OFF", "NORM", "FIXED"], radius=12.5, start=-165, end=-15, size=SMALL)
    p.text(40, 23, "NVS MODE", SIZE)
    return p


def video():
    p = Panel.dzus("video", "VIDEO CONTROL (pilot)", 6)
    for x, y, n, name in ((25, 19, "VIDEO_IHADSS_BRT", "IHADSS BRT"), (58, 19, "VIDEO_IHADSS_CON", "IHADSS CON"),
                          (91, 19, "VIDEO_SYM_BRT", "SYM BRT"), (25, 44, "VIDEO_FLIR_LVL", "FLIR LVL"),
                          (58, 44, "VIDEO_FLIR_GAIN", "FLIR GAIN")):
        p.add("KNOB", x, y, ids(n), name)
        p.text(x, y - 10.5, name, SMALL)
    e = p.add("TOG", 110, 44, ids("VIDEO_AUTO_CON"), "ACM")
    p.toggle_labels(e, top="ACM", right="ON", size=SMALL)
    return p


def processor_select():
    p = Panel.dzus("processor-select", "PROCESSOR SELECT (CPG)", 3)
    e = p.add("TOG", 73, 15, ids("PROC_SEL_SW"), "PROC SEL")
    p.toggle_labels(e, top="AUTO", size=SMALL)
    for x, n, name in ((50, "PROCESSOR_SP_1_L", "SP 1"), (96, "PROCESSOR_SP_2_L", "SP 2")):
        p.add("LED", x, 15, ids(n), name)
        p.text(x, 23.5, name, SMALL)
    return p


def jettison():
    p = Panel.dzus("jettison", "JETTISON (stores)", 6)
    stations = [("JETT_STORE_LW", "JETT_L_TIP_L", ["L TIP", "ARM"]),
                ("JETT_STORE_LO", "JETT_L_OUTBOARD_L", ["L OUTBD", "ARM"]),
                ("JETT_STORE_LI", "JETT_L_INBOARD_L", ["L INBD", "ARM"]),
                ("JETT_STORE_RI", "JETT_R_INBOARD_L", ["R INBD", "ARM"]),
                ("JETT_STORE_RO", "JETT_R_OUTBOARD_L", ["R OUTBD", "ARM"]),
                ("JETT_STORE_RW", "JETT_R_TIP_L", ["R TIP", "ARM"])]
    for i, (btn, lamp, legend) in enumerate(stations):
        e = p.add("LPB", 23 + 20 * i, 18, ids(btn, lamp), legend[0])
        p.cap_legend(e, legend, 1.7)
    p.add("BIGPB", 73, 43, ids("JETT_BTN"), "JETT")
    p.text(73, 31.5, "JETT", SIZE)
    return p


def emerg_hyd_tail_wheel():
    p = Panel.dzus("emerg-hyd-tail-wheel", "EMERG HYD / TAIL WHEEL", 3)
    e = p.add("LPB", 45, 14.3, ids("EMERG_HYD_BTN", "EMERG_HYD_L"), "EMERG HYD")
    p.cap_legend(e, ["EMERG", "HYD"], 1.9)
    e = p.add("LPB", 101, 14.3, ids("T_WHEEL_UNLOCK_BTN", "T_WHEEL_UNLOCK_L"), "TAIL WHEEL")
    p.cap_legend(e, ["TAIL WHL", "UNLOCK"], 1.7)
    return p


def apu_start():
    p = Panel.dzus("apu-engine-start", "APU / ENGINE START / ROTOR BRAKE (pilot)", 5)
    e = p.add("GLPB", 25, 26, ids("APU_BTN", "APU_BTN_CVR", "APU_L"), "APU")
    p.cap_legend(e, ["APU", "ON"])
    p.text(25, 7.5, "APU", SIZE)
    for x, n, name in ((60, "ENG1_START", "ENG 1"), (86, "ENG2_START", "ENG 2")):
        e = p.add("TOG", x, 27, ids(n), name)
        p.text(x, 7.5, name, SIZE)
        p.toggle_labels(e, top="START", bottom="IGN ORIDE", size=SMALL)
    e = p.add("TOG", 118, 27, ids("ROTOR_BRK"), "ROTOR BRK")
    p.text(118, 7.5, "ROTOR BRK", SIZE)
    p.toggle_labels(e, top="OFF", right="BRK", bottom="LOCK", size=SMALL)
    return p


def comm():
    p = Panel.dzus("comm", "COMM", 12, note="Volume knobs pull out to turn a radio off (IFF, RLWR, ATA don't).")
    row1 = [("VHF", True), ("UHF", True), ("FM1", True), ("FM2", True), ("HF", True)]
    row3 = [("IFF", False), ("RLWR", False), ("ATA", False), ("VCR", True), ("ADF", True)]
    for i, (n, pull) in enumerate(row1):
        x = 25 + 24 * i
        p.add("PULL", x, 21, ids(f"COM_{n}_VOL", f"COM_{n}_PW"), n)
        p.text(x, 10, n, SIZE)
        e = p.add("TOG", x, 43, ids(f"COM_{n}_SQL"), f"{n} SQL")
        p.text(x, 51.5, "SQL", SMALL)
    for i, (n, pull) in enumerate(row3):
        x = 25 + 24 * i
        names = [f"COM_{n}_VOL"] + ([f"COM_{n}_PW"] if pull else [])
        p.add("PULL" if pull else "KNOB", x, 71, ids(*names), n)
        p.text(x, 60, n, SIZE)
    p.add("KNOB", 25, 98, ids("COM_MASTER_VOL"), "MASTER")
    p.text(25, 87, "MASTER", SIZE)
    p.add("KNOB", 49, 98, ids("COM_SENS_KNB"), "SENS")
    p.text(49, 87, "SENS", SIZE)
    e = p.add("TOG", 82, 98, ids("COM_ICS_MODE"), "ICS")
    p.toggle_labels(e, top="HOT MIC", right="VOX", bottom="PTT", size=SMALL)
    p.text(68, 98, "ICS", SIZE, anchor="end")
    p.add("PB", 118, 98, ids("COM_IDENT_BTN"), "IDENT")
    p.text(118, 89, "IDENT", SIZE)
    return p


def generator():
    p = Panel.dzus("generator", "GENERATOR (pilot)", 4)
    e = p.add("TOG", 30, 23, ids("GEN_RESET"), "GEN RESET")
    p.text(30, 8, "GEN RESET", SIZE)
    p.toggle_labels(e, left="GEN 1", right="GEN 2", size=SMALL)
    for x, n, name in ((83, "CHK_OSPD_ENG_A", "OSPD A"), (120, "CHK_OSPD_ENG_B", "OSPD B")):
        e = p.add("TOG", x, 23, ids(n), name)
        p.text(x, 8, name, SIZE)
        p.toggle_labels(e, left="ENG 2", right="ENG 1", size=SMALL)
    return p


def ext_lights():
    p = Panel.dzus("exterior-lights", "EXTERIOR LIGHTS (pilot)", 4)
    e = p.add("TOG", 30, 23, ids("EXTL_NAV_L_SW"), "NAV")
    p.text(17, 23, "NAV", SIZE, anchor="end")
    p.toggle_labels(e, top="BRT", right="OFF", bottom="DIM", size=SMALL)
    p.add("KNOB", 73, 23, ids("EXTL_FROMATION_L_KNB"), "FORMATION")
    p.text(73, 11, "FORMATION", SMALL)
    e = p.add("TOG", 116, 23, ids("EXTL_ACOL_L_SW"), "ANTI COL")
    p.text(103, 23, "ANTI COL", SMALL, anchor="end")
    p.toggle_labels(e, top="WHT", right="OFF", bottom="RED", size=SMALL)
    return p


def int_lights(seat):
    knobs = [("INTL_SIGNAL_L_KNB", "SIGNAL"), ("INTL_PRIMARY_L_KNB", "PRIMARY"), ("INTL_FLOOD_L_KNB", "FLOOD")]
    if seat == "PLT":
        knobs.append(("INTL_STBYINST_L_KNB", "STBY INST"))
    p = Panel.dzus(f"interior-lights-{seat.lower()}", f"INTERIOR LIGHTS ({'pilot' if seat == 'PLT' else 'CPG'})", 4,
                   seat=seat)
    for i, (n, name) in enumerate(knobs):
        x = 24 + 26 * i
        e = p.add("KNOB", x, 23, ids(n), name)
        p.text(x, 10, name, SMALL)
    p.add("PB", 124, 23, ids("INTL_TEST_BTN"), "TEST")
    p.text(124, 14, "TEST", SMALL)
    return p


def utility(seat):
    p = Panel.dzus(f"utility-{seat.lower()}", f"UTILITY ({'pilot' if seat == 'PLT' else 'CPG'}): not a real panel", 5,
                   seat=seat, note="Controls that sit around the cockpit in the real aircraft, gathered on one panel.")
    x = 30
    if seat == "PLT":
        e = p.add("ROT", 30, 27, ids("MASTER_IGN_SW"), "MASTER IGN")
        p.positions(e, ["OFF", "BATT", "EXT PWR"], radius=12.5, start=-160, end=-20, size=SMALL)
        p.text(30, 43, "MASTER IGN", SMALL)
        x = 80
    e = p.add("ROT", x, 27, ids("WIPER_SW"), "WIPER")
    p.positions(e, ["PARK", "OFF", "LO", "HI"], radius=12.5, start=-160, end=-20, size=SMALL)
    p.text(x, 43, "WIPER", SMALL)
    p.add("PB", 122, 27, ids("DEFOG_BTN"), "DEFOG")
    p.text(122, 18, "DEFOG", SMALL)
    return p


def tedac():
    p = Panel("tedac", "TEDAC (CPG sight display)", 240.0, 240.0, seat="CPG", fasteners="corners",
              note="Bezel from the DCS TEDAC texture; window 170 × 170 mm. Button and rocker positions are estimates.")
    p.window(120, 120, 170, 170, [], "TEDAC display")
    for i, (n, name) in enumerate((("TEDAC_TAD_SEL", "TAD"), ("TEDAC_FCR_SEL", "FCR"), ("TEDAC_PNV_SEL", "PNV"),
                                   ("TEDAC_GS_SEL", "G/S"))):
        e = p.add("MKEY", 75 + 30 * i, 17, ids(n), name)
        p.cap_legend(e, [name])
    e = p.add("ROT", 220, 20, ids("TEDAC_DISP_MODE"), "MODE")
    p.text(207, 8, "DAY  NT  OFF", SMALL, anchor="end")
    for y, n, name in ((62, "TEDAC_FLIR_LEV", "LEV"), (100, "TEDAC_FLIR_GAIN", "GAIN")):
        p.add("KNOB", 17, y, ids(n), name)
        p.text(17, y - 11, name, SMALL)
    for y, n, name in ((140, "TEDAC_ACM", "ACM"), (165, "TEDAC_FREEZE", "FRZ"), (190, "TEDAC_FILTER", "FLTR")):
        p.add("PB", 17, y, ids(n), name)
        p.text(17, y - 8.5, name, SMALL)
    for y, n, name in ((70, "TEDAC_SYM", "SYM"), (100, "TEDAC_BRT", "BRT"), (130, "TEDAC_CON", "CON")):
        p.add("ROCK", 222, y, ids(n), name)
        p.text(214, y, name, SMALL, anchor="end")
    for x, n, name in ((70, "TEDAC_RF", "R/F"), (105, "TEDAC_EL", "EL"), (140, "TEDAC_AZ", "AZ")):
        p.add("ROCK", x, 223, ids(n), name, rot=90)
        p.text(x, 211, name, SMALL)
    for x, n, name in ((175, "TEDAC_MULTI", "*"), (200, "TEDAC_BORESIGHT", "B/S")):
        p.add("PB", x, 223, ids(n), name)
        p.text(x, 213, name, SMALL)
    return p


def all_panels():
    return [master_warn_caut(), armament(), fire(), emergency(), eufd(), mpd(), ku(),
            cmws_upper(), cmws_lower(), nvs_mode(), video(), jettison(), emerg_hyd_tail_wheel(), apu_start(),
            comm(), generator(), ext_lights(), int_lights("PLT"), int_lights("CPG"), utility("PLT"), utility("CPG"),
            processor_select(), tedac()]
