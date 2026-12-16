#!/usr/bin/env python3
"""Writes docs/ah-64d-panels.md and docs/ah-64d-controls.csv: every AH-64D panel in DCS, with its
lamps (LED outputs) and its switches (inputs), and a suggested real part for each switch.

    python3 tools/make_ah64_panel_list.py <path to a dcs-bios checkout>

The control list comes from DCS-BIOS (Scripts/DCS-BIOS/lib/modules/aircraft_modules/AH-64D.lua),
read as text: nothing in it is run. DCS-BIOS puts all lamps in one "Internal Lights" group; the
panel each lamp sits on is taken from the Helios AH-64D interface, which groups them by panel.
"""
from __future__ import annotations

import csv
import os
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

# ---------------------------------------------------------------------------------------------
# Reading DCS-BIOS's AH-64D.lua (as text)
# ---------------------------------------------------------------------------------------------


def read_controls(lua_path: str) -> dict[str, dict]:
    src = open(lua_path, encoding="utf-8").read()
    consts = dict(re.findall(r'^local\s+(\w+)\s*=\s*"([^"]*)"', src, re.M))
    tables = {"positions." + m.group(1): re.findall(r'"([^"]*)"', m.group(2))
              for m in re.finditer(r'^\t(\w+)\s*=\s*\{([^{}]*)\},', src, re.M)}

    def skip_string(t, j):
        q, k = t[j], j + 1
        while t[k] != q:
            k += 2 if t[k] == "\\" else 1
        return k + 1

    def call_text(i):
        depth, j = 0, i
        while j < len(src):
            ch = src[j]
            if ch in "\"'":
                j = skip_string(src, j)
                continue
            if src.startswith("--", j):
                j = src.index("\n", j)
                continue
            if ch in "({":
                depth += 1
            elif ch in ")}":
                depth -= 1
                if depth == 0:
                    return src[i + 1:j]
            j += 1
        raise ValueError("unbalanced call")

    def split_args(t):
        out, cur, depth, blocks, j = [], "", 0, 0, 0
        while j < len(t):
            ch = t[j]
            if t.startswith("--", j):
                j = t.find("\n", j)
                j = len(t) if j < 0 else j
                continue
            if ch in "\"'":
                k = skip_string(t, j)
                cur += t[j:k]
                j = k
                continue
            if j == 0 or not (t[j - 1].isalnum() or t[j - 1] == "_"):
                m = re.match(r'(function|if|do|repeat|end|until)\b', t[j:])
                if m:
                    w = m.group(1)
                    blocks += 1 if w in ("function", "if", "do", "repeat") else -1
                    cur += w
                    j += len(w)
                    continue
            if ch in "({":
                depth += 1
            elif ch in ")}":
                depth -= 1
            if ch == "," and depth == 0 and blocks == 0:
                out.append(cur.strip())
                cur = ""
            else:
                cur += ch
            j += 1
        out.append(cur.strip())
        return out

    def is_str(a):
        return re.fullmatch(r'"[^"]*"', a) or a in consts

    def val(a):
        return a[1:-1] if re.fullmatch(r'"[^"]*"', a) else consts.get(a, a)

    controls = {}
    for m in re.finditer(r'^AH_64D:(\w+)\(', src, re.M):
        args = split_args(call_text(m.end() - 1))
        strs = [val(a) for k, a in enumerate(args) if k > 0 and is_str(a)]
        if len(strs) < 2:
            continue
        pm = re.search(r'positions\s*=\s*(\{[^{}]*\}|positions\.\w+)', ",".join(args))
        pos = (tables.get(pm.group(1)) or re.findall(r'"([^"]*)"', pm.group(1))) if pm else None
        cid = val(args[0])
        controls[cid] = {"fn": m.group(1).removeprefix("define"), "id": cid, "category": strs[0],
                         "description": strs[1], "positions": pos}
    return controls


# ---------------------------------------------------------------------------------------------
# Panels. "{S}" is PLT or CPG. Lamps that sit in a button are listed with that button.
# ---------------------------------------------------------------------------------------------

LIT = {  # lamp -> the button (or switch) it lights
    "MASTER_WARNING_L": "INTL_MWARN_BTN", "MASTER_CAUTION_L": "INTL_MCAUTION_BTN",
    "MASTER_ARM_ARM_L": "MASTER_ARM_BTN", "MASTER_ARM_SAFE_L": "MASTER_ARM_BTN",
    "GROUND_OVERRIDE_L": "GROUND_OVERRIDE_BTN",
    "ENG_1_FIRE_L": "FIRE_ENG1_BTN", "ENG_1_READY_L": "FIRE_ENG1_BTN",
    "APU_FIRE_L": "FIRE_APU_BTN", "APU_READY_L": "FIRE_APU_BTN",
    "ENG_2_FIRE_L": "FIRE_ENG2_BTN", "ENG_2_READY_L": "FIRE_ENG2_BTN",
    "FIRE_EXT_DISCH_PRI_L": "FIRE_PRIME_EXT", "FIRE_EXT_DISCH_RES_L": "FIRE_RES_EXT",
    "EMERG_GUARD_L": "EMERG_GUARD_BTN", "EMERG_XPNDR_L": "EMERG_XPNDR_BTN",
    "EMERG_HYD_L": "EMERG_HYD_BTN", "T_WHEEL_UNLOCK_L": "T_WHEEL_UNLOCK_BTN",
    "JETT_L_TIP_L": "JETT_STORE_LW", "JETT_L_OUTBOARD_L": "JETT_STORE_LO", "JETT_L_INBOARD_L": "JETT_STORE_LI",
    "JETT_R_INBOARD_L": "JETT_STORE_RI", "JETT_R_OUTBOARD_L": "JETT_STORE_RO", "JETT_R_TIP_L": "JETT_STORE_RW",
    "APU_L": "APU_BTN", "PROCESSOR_SP_1_L": "PROC_SEL_SW", "PROCESSOR_SP_2_L": "PROC_SEL_SW",
}

PANELS = [
    ("Master WARNING and CAUTION", "Two lit pushbuttons, one per light. Press to acknowledge.",
     ["MASTER_WARNING_L", "MASTER_CAUTION_L", "INTL_MWARN_BTN", "INTL_MCAUTION_BTN"]),
    ("Armament panel", "Master arm (A/S) and ground override.",
     ["MASTER_ARM_BTN", "MASTER_ARM_ARM_L", "MASTER_ARM_SAFE_L", "GROUND_OVERRIDE_BTN", "GROUND_OVERRIDE_L"]),
    ("Fire panel (FIRE DET / EXTG)", "Guarded fire pushbuttons for each engine and the APU, extinguisher "
     "discharge buttons and the detector test switch.",
     ["FIRE_ENG1_CVR", "FIRE_ENG1_BTN", "ENG_1_FIRE_L", "ENG_1_READY_L", "FIRE_APU_CVR", "FIRE_APU_BTN",
      "APU_FIRE_L", "APU_READY_L", "FIRE_ENG2_CVR", "FIRE_ENG2_BTN", "ENG_2_FIRE_L", "ENG_2_READY_L",
      "FIRE_PRIME_EXT", "FIRE_EXT_DISCH_PRI_L", "FIRE_RES_EXT", "FIRE_EXT_DISCH_RES_L", "FIRE_DETECT_TEST"]),
    ("Emergency panel", "Emergency radio and transponder, zeroize.",
     ["EMERG_GUARD_BTN", "EMERG_GUARD_L", "EMERG_XPNDR_BTN", "EMERG_XPNDR_L", "EMERG_ZERO_SW",
      "INST_MZERO_CVR", "INST_MZERO_SW"]),
    ("Enhanced up-front display (EUFD)", "A 14-line text display with rockers and buttons around it.",
     ["EUFD_WCA", "EUFD_IDM", "EUFD_RTS", "EUFD_BRT", "EUFD_ENT", "EUFD_SWAP", "EUFD_PRESET", "EUFD_STOPWATCH"]
     + [f"EUFD_LINE{i}" for i in range(1, 15)]),
    ("Left MPD (multipurpose display)", "24 bezel buttons around the screen, 7 page buttons, 2 knobs, a mode knob.",
     "MPD_L_"),
    ("Right MPD (multipurpose display)", "Same as the left MPD.", "MPD_R_"),
    ("Keyboard unit (KU)", "Alphanumeric keyboard with a one-line scratchpad display.", "KU_"),
    ("TEDAC display (CPG)", "The CPG's sight display: video select buttons, rockers and knobs.", "TEDAC_"),
    ("TEDAC left handgrip (CPG)", "Switches on the TEDAC's left grip.", "LHG_"),
    ("TEDAC right handgrip (CPG)", "Switches on the TEDAC's right grip.", "RHG_"),
    ("Standby instruments (pilot)", "Standby attitude indicator (SAI), altimeter, airspeed, free air "
     "temperature and compass. Gauges only, apart from two knobs.",
     ["SAI_CAGE", "SAI_PITCH_TRIM", "ALT_SET_KNB", "SAI_PITCH", "SAI_BANK", "SAI_FLAG", "SAI_POINTER",
      "SAI_BALL", "SAI_TURN", "ALT_NEEDLE", "ALT_1000", "ALT_10000", "ALT_PRESS_1", "ALT_PRESS_10",
      "ALT_PRESS_1100", "IAS_NEEDLE", "FREE_AIR_TEMP", "STANDBY_COMPASS_HDG", "STANDBY_COMPASS_PITCH",
      "STANDBY_COMPASS_BANK"]),
    ("CMWS control panel (pilot)", "Missile warning system: switches, a small text display and 12 sector "
     "lamps (6 lamps, each with a bright and a dim state).", "CMWS_"),
    ("NVS mode switch", "Night vision system mode.", ["NVS_MODE"]),
    ("Video control panel (pilot)", "IHADSS and FLIR video adjustments.", "VIDEO_"),
    ("Processor select (CPG)", "Selects the mission processor; two lamps show which one is in use.",
     ["PROC_SEL_SW", "PROCESSOR_SP_1_L", "PROCESSOR_SP_2_L"]),
    ("Left console: jettison panel", "Station select buttons (each lights when armed) and JETT.",
     ["JETT_STORE_LW", "JETT_L_TIP_L", "JETT_STORE_LO", "JETT_L_OUTBOARD_L", "JETT_STORE_LI", "JETT_L_INBOARD_L",
      "JETT_STORE_RI", "JETT_R_INBOARD_L", "JETT_STORE_RO", "JETT_R_OUTBOARD_L", "JETT_STORE_RW", "JETT_R_TIP_L",
      "JETT_BTN"]),
    ("Left console: EMERG HYD and TAIL WHEEL", "Two lit pushbuttons.",
     ["EMERG_HYD_BTN", "EMERG_HYD_L", "T_WHEEL_UNLOCK_BTN", "T_WHEEL_UNLOCK_L"]),
    ("Left console: APU, engine start, rotor brake (pilot)", "",
     ["APU_BTN_CVR", "APU_BTN", "APU_L", "ENG1_START", "ENG2_START", "ROTOR_BRK"]),
    ("Left console: power levers", "Two power levers. The pilot's levers also have finger lifts, idle stops and "
     "a friction lever.",
     ["ENG_L_PW_LVR", "ENG_R_PW_LVR", "ENG_L_PW_LVR_LIFT", "ENG_R_PW_LVR_LIFT", "ENG_L_PW_LVR_IDLE",
      "ENG_R_PW_LVR_IDLE", "PW_LVR_FRIC"]),
    ("COMM panel", "Radio volume knobs (pull to turn a radio off), squelch switches, ICS mode, IDENT.", "COM_"),
    ("Generator panel (pilot)", "Generator reset and overspeed test switches.",
     ["GEN_RESET", "CHK_OSPD_ENG_A", "CHK_OSPD_ENG_B"]),
    ("External lights panel (pilot)", "", "EXTL_"),
    ("Interior lights panel", "Lighting dimmer knobs and the light test button. The four outputs at the end are "
     "the cockpit lighting levels: use them to dim your panel backlighting with the sim.",
     ["INTL_SIGNAL_L_KNB", "INTL_PRIMARY_L_KNB", "INTL_FLOOD_L_KNB", "INTL_STBYINST_L_KNB", "INTL_TEST_BTN",
      "INT_PANEL_L", "INT_FLOOD_L", "INT_GAUGES_L", "SIGNAL_L"]),
    ("Other cockpit controls", "Controls that aren't on a panel of their own.",
     ["MASTER_IGN_SW", "PARK_BRAKE", "WIPER_SW", "DEFOG_BTN", "CANOPY", "STICK_FOLD"]),
    ("Cyclic grip", "", "CYCLIC_"),
    ("Collective flight grip", "", ["COLLECTIVE_" + s for s in (
        "JETTISON_COVER", "JETTISON", "NVS_SELECT", "BS_PLRT", "STAB_CONTROL", "STAB_RESET", "SEARCHLIGHT",
        "SEARCHLIGHT_UD", "SEARCHLIGHT_LR", "CHOP_COVER", "CHOP", "TAIL_WHEEL", "BUCS_COVER", "BUCS")]),
    ("Collective mission grip", "", ["COLLECTIVE_" + s for s in (
        "FCR_SCAN_SIZE_UD", "FCR_SCAN_SIZE_LR", "SIGHT_SELECT_UD", "SIGHT_SELECT_LR", "FCR_MODE_UD", "FCR_MODE_LR",
        "CURSOR_UD", "CURSOR_LR", "CURSOR_ENTER", "ALT_CURSOR_ENTER", "CURSOR_DISPLAY", "FCR_SCAN",
        "CUED_SEARCH", "MISSILE_ADVANCE")]),
]

# Controls left out on purpose (not worth building, or not cockpit controls).
SKIP = re.compile(r"^(PLT|CPG)_(M4_|L_SUNVISOR|R_SUNVISOR|SUNVISOR_|CANOPY_POS)|^(VIB_|EXT_)")

# ---------------------------------------------------------------------------------------------
# Suggested parts
# ---------------------------------------------------------------------------------------------

PARTS = {
    "LPB": ("Lit pushbutton", "Momentary pushbutton with an LED behind a translucent legend. DIY: a 12 × 12 mm "
            "tactile switch under a 3D-printed or laser-cut cap, LED beside it. Bought: a square illuminated "
            "momentary pushbutton, 12–19 mm."),
    "PB": ("Pushbutton", "Momentary panel pushbutton, 7–12 mm round (e.g. the common PBS-110/R13-507 style, "
           "7 mm hole), or a 12 × 12 mm tactile switch with a cap on a PCB behind the panel."),
    "GPB": ("Guarded pushbutton", "A pushbutton under a hinged flip cover; a lit pushbutton where the list shows "
            "a lamp in it. The cover can be left unwired, or given a small microswitch for its DCS-BIOS cover "
            "input."),
    "T2": ("2-position toggle", "Miniature toggle switch ON-ON (MTS-102 type), 6 mm bushing, 6.2 mm hole."),
    "T3": ("3-position toggle", "Miniature toggle switch ON-OFF-ON (MTS-103 type), 6 mm bushing. Or a 3-position "
           "rotary switch if the real control is a knob."),
    "T3M": ("3-position momentary toggle", "Miniature toggle (ON)-OFF-(ON), spring return to centre (MTS-123 "
            "type), 6 mm bushing."),
    "T3P": ("3-position toggle, one side momentary", "Toggle ON-OFF-(ON) (one end spring-returns), 6 mm bushing."),
    "GT": ("Guarded toggle", "2-position toggle (MTS-102 type) under a flip-up \"missile switch\" safety cover."),
    "RCK": ("Spring-loaded rocker", "3-position momentary rocker or toggle, (ON)-OFF-(ON)."),
    "POT": ("Knob (potentiometer)", "16 mm panel potentiometer, 10 kΩ linear (B10K), M7 bushing (7 mm hole), "
            "6 mm shaft, with a knob."),
    "PULL": ("Volume knob, pull to switch off", "Potentiometer with a push-pull switch, or an EC11 rotary "
             "encoder with push switch (7 mm hole)."),
    "ENC": ("Rotary encoder", "EC11 rotary encoder, 20 detents, M7 bushing (7 mm hole), optional push switch."),
    "ROT": ("Rotary switch", "1-pole 12-position rotary switch with adjustable stop (Lorlin CK type), set to the "
            "number of positions shown; 9–10 mm hole."),
    "HAT": ("Hat switch", "4-way hat (or a 5-way navigation switch with centre push) for a pair of up/down and "
            "left/right switches."),
    "STK": ("Thumbstick", "Mini analog thumbstick (2 potentiometers, PSP style), for the cursor controller."),
    "TRG": ("Two-stage trigger", "Trigger with two microswitches (first and second detent)."),
    "KEY": ("Keyboard key", "12 × 12 mm tactile switch with a keycap, or a Cherry-MX-type key switch with a "
            "relegendable keycap."),
    "LVR": ("Lever", "Slide potentiometer (60 mm travel, 10 kΩ linear), or a rotary potentiometer on a lever "
            "pivot."),
    "MSW": ("Microswitch", "Snap-action microswitch (KW11 type) under a handle, lever or detent."),
    "COV": ("Switch guard", "The flip cover of the switch below it; see that switch."),
    "DISP": ("Display", "Text output, for a display (see the notes on displays)."),
    "GAUGE": ("Gauge", "Needle or drum position, for a servo or stepper gauge, or a screen."),
    "LAMP": ("Lamp", "One LED on a DM13A output."),
    "LEVEL": ("Lighting level", "Brightness level, for dimming your backlighting with the sim."),
}

HATS = re.compile(r"_(UD|LR|UP_DN|L_R)$")


def cover_of(cid: str, all_ids: set[str]) -> str | None:
    """The DCS-BIOS cover (guard) input of a switch or button, if it has one."""
    for c in (cid + "_CVR", cid + "_COVER", re.sub(r"_(BTN|SW)$", "_CVR", cid), re.sub(r"_(BTN|SW)$", "_BTN_CVR", cid)):
        if c != cid and c in all_ids:
            return c
    return None


def part_for(c: dict, all_ids: set[str]) -> str:
    fn, cid, pos = c["fn"], c["id"], c["positions"] or []
    base = cid.split("_", 1)[1] if cid[:4] in ("PLT_", "CPG_") else cid
    if fn == "IndicatorLight" or (fn == "IntegerFromGetter" and cid.endswith("_L")):
        return "LAMP"
    if fn == "Float" and base in ("INT_PANEL_L", "INT_FLOOD_L", "INT_GAUGES_L", "SIGNAL_L"):
        return "LEVEL"
    if fn in ("Float",):
        return "GAUGE"
    if fn == "String":
        return "DISP"
    if base.endswith(("_CVR", "_COVER")):
        return "COV"
    lit = any(b == base for b in LIT.values())
    if fn == "PushButton":
        if base.startswith("KU_"):
            return "KEY"
        if cover_of(cid, all_ids):
            return "GPB"
        if lit:
            return "LPB"
        return "PB"
    if fn in ("InputOnlyPushButton", "InputOnlySetStatePushButton", "LoSetCommand2Pos"):
        return "MSW"
    if fn == "Springloaded_3PosTumbWithRange":
        return "TRG"
    if fn == "ToggleSwitch":
        if pos == ["In", "Out"]:
            return "PULL"
        if base in ("PARK_BRAKE", "CANOPY"):
            return "MSW"
        if cover_of(cid, all_ids):
            return "GT"
        return "T2"
    if fn == "Springloaded_3PosTumb":
        if base.startswith(("LHG_", "RHG_", "CYCLIC_", "COLLECTIVE_")) and HATS.search(base):
            return "HAT"
        if base == "CMWS_PW":
            return "T3P"
        return "T3M"
    if fn == "RockerSwitch":
        return "HAT" if base.startswith("RHG_") else "RCK"
    if fn == "3PosTumb":
        return "T3"
    if fn == "Tumb":
        return "ROT"
    if fn == "Rotary":
        return "ENC"
    if fn == "Potentiometer":
        if base in ("COLLECTIVE_CURSOR_UD", "COLLECTIVE_CURSOR_LR"):
            return "STK"
        if base.endswith("_PW_LVR") or base == "PW_LVR_FRIC":
            return "LVR"
        if base == "ALT_SET_KNB":
            return "ENC"
        return "POT"
    raise ValueError(f"no part for {cid} ({fn})")


# ---------------------------------------------------------------------------------------------


def expand(spec, station: str, controls: dict) -> list[str]:
    if isinstance(spec, str):
        return [i for i in controls if i.startswith(f"{station}_{spec}")]
    return [f"{station}_{s}" for s in spec if f"{station}_{s}" in controls]


def positions_text(c):
    p = c["positions"]
    if c["fn"] == "Tumb" and p:
        return f"{len(p)} positions: " + " / ".join(p)
    return " / ".join(p) if p else ""


def clean(desc: str) -> str:
    return re.sub(r"^(Pilot|Gunner)\s+", "", desc).replace("Lightning", "Lighting")


def main():
    dcsbios = sys.argv[1]
    lua = os.path.join(dcsbios, "Scripts/DCS-BIOS/lib/modules/aircraft_modules/AH-64D.lua")
    controls = read_controls(lua)
    rev = subprocess.run(["git", "-C", dcsbios, "log", "-1", "--format=%h (%cs)"], capture_output=True,
                         text=True).stdout.strip()
    all_ids = set(controls)
    used: dict[str, str] = {}
    md, rows = [], []
    totals = {}

    for station, title in (("PLT", "Pilot (rear seat)"), ("CPG", "Copilot/gunner (front seat)")):
        md.append(f"## {title}\n")
        n_led = n_in = 0
        for name, note, spec in PANELS:
            ids = expand(spec, station, controls)
            if not ids:
                continue
            for i in ids:
                assert i not in used, f"{i} listed twice ({used[i]}, {name})"
                used[i] = name
            md.append(f"### {name}\n")
            if note:
                md.append(note + "\n")
            lamps = [i for i in ids if part_for(controls[i], all_ids) == "LAMP"]
            levels = [i for i in ids if part_for(controls[i], all_ids) == "LEVEL"]
            inputs = [i for i in ids if part_for(controls[i], all_ids) not in ("LAMP", "LEVEL", "DISP", "GAUGE", "COV")]
            covers = [i for i in ids if part_for(controls[i], all_ids) == "COV"]
            other = [i for i in ids if part_for(controls[i], all_ids) in ("DISP", "GAUGE")]
            if lamps:
                md.append(f"**LEDs ({len(lamps)})**\n")
                md.append("| Lamp | DCS-BIOS name | Where |\n|---|---|---|")
                for i in lamps:
                    base = i.split("_", 1)[1]
                    where = LIT.get(base)
                    where = f"in the {clean(controls[f'{station}_{where}']['description'])}" \
                        if where and f"{station}_{where}" in controls else ""
                    md.append(f"| {clean(controls[i]['description'])} | `{i}` | {where} |")
                md.append("")
                n_led += len(lamps)
            if inputs:
                md.append(f"**Switches ({len(inputs)})**\n")
                md.append("| Control | DCS-BIOS name | Type / positions | Suggested part |\n|---|---|---|---|")
                for i in inputs:
                    c = controls[i]
                    code = part_for(c, all_ids)
                    guard = cover_of(i, all_ids)
                    gtext = f" (cover: `{guard}`)" if guard else ""
                    md.append(f"| {clean(c['description'])} | `{i}`{gtext} | {positions_text(c)} | {PARTS[code][0]} |")
                md.append("")
                n_in += len(inputs)
            if levels:
                md.append("**Lighting levels (outputs, 0–65535)**: " + ", ".join(f"`{i}` ({clean(controls[i]['description'])})" for i in levels) + "\n")
            if other:
                kinds = {part_for(controls[i], all_ids) for i in other}
                label = "Displays" if kinds == {"DISP"} else "Gauges" if kinds == {"GAUGE"} else "Displays and gauges"
                md.append(f"**{label}**: " + ", ".join(f"`{i}`" for i in other) + "\n")
            for i in ids:
                c = controls[i]
                code = part_for(c, all_ids)
                rows.append([station, name, i, clean(c["description"]), c["fn"], positions_text(c), code, PARTS[code][0]])
        totals[station] = (n_led, n_in)

    missing = sorted(i for i in controls if i not in used and not SKIP.search(i))
    assert not missing, f"controls not on any panel: {missing}"

    head = f"""# AH-64D (DCS): panels, lamps and switches

Every panel in both Apache cockpits, with the lamps on it (LED outputs for the DM13A boards) and
its switches, and a suggested real part for each switch.

- **DCS-BIOS name** is the name the Cockpit Light Bridge shows for the lamp, and the name to use
  with DCS-BIOS for an input.
- Generated by `tools/make_ah64_panel_list.py` from DCS-BIOS {rev}. Panels follow DCS-BIOS's
  groups, with the lamps placed on their panels as the Helios AH-64D interface does. The full
  list is also in [ah-64d-controls.csv](ah-64d-controls.csv) for a spreadsheet.
- **LED colours:** look at each lamp in DCS (the Light Test button on the interior lights panel
  lights them) and pick LEDs to match.
- **Panel drawings** (DXF and SVG to cut and engrave) are in
  [hardware/panels](../hardware/panels/README.md).
- Left out: the M4 carbine, sun visors, and outside model items (rotor, gun position, external
  lights; those are in the app's DCS lamp list if you want them).

| | LEDs | Switches and knobs | DM13A chips (16 LEDs each) |
|---|---|---|---|
| Pilot | {totals['PLT'][0]} | {totals['PLT'][1]} | {-(-totals['PLT'][0] // 16)} |
| CPG | {totals['CPG'][0]} | {totals['CPG'][1]} | {-(-totals['CPG'][0] // 16)} |

The pilot's 12 CMWS lamps are 6 lamps with a bright and a dim state each: you can wire 6 LEDs
and map both states of each to the same output with different brightness.

**Switches and Cockpit Light Bridge:** the app and boards drive lamps (outputs) today. For the
switches, use the DCS-BIOS Arduino library on separate Arduinos (a Mega reads about 50 inputs
directly; shift registers or I/O expanders add more), or ask for switch inputs in a later phase.
The switch counts above include every button on the MPDs (34 inputs each) and keyboards (50
each), which is where most of the inputs are.

## Suggested parts

| Type | What to buy |
|---|---|
""" + "\n".join(f"| {PARTS[k][0]} | {PARTS[k][1]} |" for k in ("LPB", "GPB", "PB", "T2", "T3", "T3M", "T3P", "GT",
                                                               "RCK", "POT", "PULL", "ENC", "ROT", "HAT", "STK",
                                                               "TRG", "KEY", "LVR", "MSW")) + """

Notes:

- **Lit buttons and the DM13A:** the DM13A sinks a set current through the LED, so the LED needs
  no resistor. Pick lit buttons sold with a bare LED or for 5 V. A button with a resistor built in
  for 12 V or 24 V will be dim or dark on a 5 V LED supply.
- **Sizes:** measure from reference photos or the DCS cockpit. A 12 × 12 mm tactile switch with a
  printed cap of the right size is the cheap way to match any square button.
- **Grips:** cyclic and collective grips are hard to build well. Most builders buy a ready-made
  grip and map its buttons in DCS; the lists here show what each grip switch does.
- **Displays** (EUFD, KU, CMWS): the text is in the DCS-BIOS display outputs listed under each
  panel. The EUFD (14 lines) suits a small LCD or exported screen; the KU and CMWS suit a
  one-line character display. The app's protocol has room reserved for displays.

"""
    os.makedirs(os.path.join(ROOT, "docs"), exist_ok=True)
    with open(os.path.join(ROOT, "docs", "ah-64d-panels.md"), "w", encoding="utf-8") as f:
        f.write(head + "\n".join(md).rstrip() + "\n")
    with open(os.path.join(ROOT, "docs", "ah-64d-controls.csv"), "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["Seat", "Panel", "DCS-BIOS name", "Description", "DCS-BIOS type", "Positions",
                    "Part code", "Suggested part"])
        w.writerows(rows)
    print(f"pilot: {totals['PLT'][0]} LEDs, {totals['PLT'][1]} inputs; CPG: {totals['CPG'][0]} LEDs, "
          f"{totals['CPG'][1]} inputs; {len(rows)} rows")


if __name__ == "__main__":
    main()
