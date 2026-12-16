"""The Cockpit Light Bridge boards.

Each board is described once here: its schematic (symbols and nets) and its PCB placement.
The PCB is built from the schematic's netlist, so the two always match.

Port connector (10-pin IDC, same on the carrier and both sides of every LED board):
    1 +5V   2 +5V
    3 GND   4 DATA
    5 GND   6 CLK
    7 GND   8 LAT
    9 EN   10 RETURN
"""
from __future__ import annotations

from dataclasses import dataclass, field

REV = "1.0"
LIB = "CockpitLightBridge"


@dataclass
class BoardSpec:
    name: str
    title: str
    paper: str
    size: tuple[float, float]
    power_nets: list[str]
    schematic: callable
    placement: dict
    decorate: callable
    route_passes: int = 100
    notes: list[str] = field(default_factory=list)


def idc_pins(data: str, lat: str, ret: str, power="+5V", clk="CLK", en="EN") -> dict:
    return {"1": power, "2": power, "3": "GND", "4": data, "5": "GND", "6": clk, "7": "GND",
            "8": lat, "9": en, "10": ret}


PORT_PINOUT = ("Port connector (IDC-10):\n"
               " 1 +5V    2 +5V\n 3 GND    4 DATA\n 5 GND    6 CLK\n 7 GND    8 LAT\n 9 EN    10 RETURN")


# =====================================================================================
# LED16: one DM13A, 16 LED outputs, IN and OUT ports (generic daughter board)
# =====================================================================================

def led16_parts(variant: str) -> dict:
    if variant == "dip":
        return dict(
            u1="Package_DIP:DIP-24_W7.62mm",
            r1="Resistor_THT:R_Axial_DIN0207_L6.3mm_D2.5mm_P10.16mm_Horizontal",
            c1="Capacitor_THT:C_Disc_D5.0mm_W2.5mm_P5.00mm",
            c2=("Device:C_Polarized", "Capacitor_THT:CP_Radial_D5.0mm_P2.00mm"),
        )
    return dict(
        u1="Package_SO:SOIC-24W_7.5x15.4mm_P1.27mm",
        r1="Resistor_SMD:R_1206_3216Metric",
        c1="Capacitor_SMD:C_1206_3216Metric",
        c2=("Device:C", "Capacitor_SMD:C_1206_3216Metric"),
    )


def led16_schematic(sch, variant: str):
    p = led16_parts(variant)
    pkg = "PDIP-24 (through-hole)" if variant == "dip" else "SOP-24 / SOIC-24W 7.5 mm (surface mount)"
    sch.text(20, 18, "LED16: 16-output DM13A LED board", size=2.5, bold=True)
    sch.text(20, 24, f"Driver package: {pkg}. One board = 16 LEDs. Chain boards OUT → IN.", size=1.5)

    # Driver
    sch.place("U1", f"{LIB}:DM13A", "DM13A", 132.08, 95.25, p["u1"], pins={
        "2": "DATA_IN", "3": "CLK", "4": "LAT", "21": "EN", "22": "DATA_OUT", "23": "REXT",
        "24": "+5V", "1": "GND", **{str(5 + i): f"OUT{i}" for i in range(16)}})
    sch.place("R1", "Device:R", "5k", 101.6, 128.27, p["r1"], pins={"1": "REXT", "2": "GND"},
              fields={"Description": "Sets the LED current of all 16 outputs: see the DM13A datasheet's REXT table. 5k is common for indicator LEDs."})
    sch.place("C1", "Device:C", "100nF", 165.1, 53.34, p["c1"], pins={"1": "+5V", "2": "GND"})
    sch.place(*(("C2",) + (p["c2"][0], "10uF", 177.8, 53.34, p["c2"][1])), pins={"1": "+5V", "2": "GND"})
    sch.text(95.25, 142.24, "REXT: one resistor per chip sets the\ncurrent of all 16 outputs. No resistor\nis needed per LED.", size=1.27)
    sch.text(160.02, 40.64, "Decoupling: close to U1 VDD", size=1.27)

    # Ports
    sch.place("J1", "Connector_Generic:Conn_02x05_Odd_Even", "IN", 45.72, 63.5,
              "Connector_IDC:IDC-Header_2x05_P2.54mm_Vertical", pins=idc_pins("DATA_IN", "LAT", "RETURN"))
    sch.place("J2", "Connector_Generic:Conn_02x05_Odd_Even", "OUT", 45.72, 101.6,
              "Connector_IDC:IDC-Header_2x05_P2.54mm_Vertical", pins=idc_pins("DATA_OUT", "LAT", "RETURN"))
    sch.place("JP2", "Connector_Generic:Conn_01x02", "TERM", 45.72, 135.89,
              "Connector_PinHeader_2.54mm:PinHeader_1x02_P2.54mm_Vertical", pins={"1": "DATA_OUT", "2": "RETURN"})
    sch.text(20.32, 43.18, "J1 IN: from the controller or the previous board", size=1.27)
    sch.text(20.32, 87.63, "J2 OUT: to the next board (optional)", size=1.27)
    sch.text(20.32, 143.51, "JP2 TERM: fit a jumper on the LAST board of a\nchain only. It returns the data to the\ncontroller for the chain check.", size=1.27)
    sch.text(20.32, 160.02, PORT_PINOUT, size=1.27)
    sch.pwr_flag("+5V", 30.48, 48.26)
    sch.pwr_flag("GND", 38.1, 48.26)

    # LED outputs and LED power
    sch.place("J3", "Connector_Generic:Conn_02x16_Odd_Even", "LEDS", 223.52, 95.25,
              "Connector_PinHeader_2.54mm:PinHeader_2x16_P2.54mm_Vertical",
              pins={**{str(2 * i + 1): f"OUT{i}" for i in range(16)}, **{str(2 * i + 2): "VLED" for i in range(16)}})
    sch.text(200.66, 50.8, "J3 LEDS: LED n = pins 2n+1 (cathode, OUTn)\nand 2n+2 (anode, VLED)", size=1.27)
    sch.place("J4", "Connector:Screw_Terminal_01x02", "LED POWER", 190.5, 152.4,
              "TerminalBlock_Phoenix:TerminalBlock_Phoenix_MKDS-1,5-2-5.08_1x02_P5.08mm_Horizontal",
              pins={"1": "VLED", "2": "GND"})
    sch.place("C3", "Device:C_Polarized", "47uF", 223.52, 152.4, "Capacitor_THT:CP_Radial_D5.0mm_P2.00mm",
              pins={"1": "VLED", "2": "GND"})
    sch.place("JP1", "Jumper:SolderJumper_2_Open", "VLED=5V", 160.02, 152.4,
              "Jumper:SolderJumper-2_P1.3mm_Open_RoundedPad1.0x1.5mm", pins={"1": "VLED", "2": "+5V"}, in_bom=False)
    sch.text(147.32, 162.56, "LED power: wire a supply to J4, OR bridge JP1\nto run the LEDs from the ribbon's +5V\n(only for a few LEDs at low current).", size=1.27)
    sch.pwr_flag("VLED", 205.74, 140.97)

    for i, (x, y) in enumerate([(254, 160), (264.16, 160), (254, 172.72), (264.16, 172.72)], 1):
        sch.place(f"H{i}", "Mechanical:MountingHole", "MountingHole", x, y, "MountingHole:MountingHole_3.2mm_M3",
                  pins={}, in_bom=False)


LED16_W, LED16_H = 74.0, 56.0


def led16_placement(variant: str) -> dict:
    pl = {
        "J1": (5.0, 15.0, 0), "J2": (66.5, 15.0, 0), "JP2": (57.0, 6.0, 90),
        "J3": (17.0, 50.5, 90), "J4": (24.0, 8.0, 0), "JP1": (43.5, 7.0, 0), "C3": (49.0, 9.5, 0),
        "H1": (4.0, 4.0, 0), "H2": (70.0, 4.0, 0), "H3": (4.0, 52.0, 0), "H4": (70.0, 52.0, 0),
    }
    if variant == "dip":
        pl.update({"U1": (22.0, 35.0, 90), "R1": (14.0, 21.5, 0), "C1": (17.5, 36.0, 90), "C2": (55.0, 27.0, 0)})
    else:
        pl.update({"U1": (36.0, 30.5, 90), "R1": (22.0, 24.0, 0), "C1": (24.5, 32.0, 90), "C2": (21.5, 32.0, 90)})
    return pl


def led16_decorate(b, variant: str):
    import pcbnew
    W, H = LED16_W, LED16_H
    b.text(37.0, 18.0, "COCKPIT LIGHT BRIDGE", size=1.2, bold=True)
    b.text(37.0, 20.2, f"LED16 {variant.upper()}  rev {REV}", size=1.0)
    b.text(5.0 + 1.27, 32.4, "IN", size=1.2, bold=True)
    b.text(66.5 + 1.27, 32.4, "OUT", size=1.2, bold=True)
    b.text(57.0 + 1.27, 3.2, "TERM", size=0.9)
    b.text(24.0 + 2.54, 14.7, "+VLED   GND", size=0.9)
    b.text(43.5, 4.4, "VLED=5V", size=0.8)
    # LED header: column numbers and row legend
    for i in range(16):
        b.text(17.0 + 2.54 * i, 53.4, str(i), size=0.8)
    b.text(15.2, 50.5, "K", size=0.9, justify="right")
    b.text(15.2, 47.96, "+", size=0.9, justify="right")
    b.text(37.0, 43.6, "LED n: K = OUTn (cathode), + = VLED (anode)", size=0.8)
    for ref, dx in (("J1", 1.27), ("J2", 1.27)):
        b.move_reference(ref, dx, -7.0)
    b.move_reference("J3", 41.5, -1.27)
    if variant == "soic":
        b.move_reference("C1", 0, -3.6)
        b.move_reference("C2", 0, -3.6)
    b.move_reference("JP1", 0, 2.4)
    b.move_reference("J4", 2.54, -4.0)


# =====================================================================================
# Carrier for an Arduino Nano: 4 ports, series resistors, power input
# =====================================================================================

CARRIER_W, CARRIER_H = 100.0, 80.0


def carrier_schematic(sch, variant: str):
    sch.text(20, 18, "Nano carrier: 4 LED ports for an Arduino Nano", size=2.5, bold=True)
    sch.text(20, 24, "Firmware: firmware/CockpitLightBridge. Shared CLK, DATA and EN; one LAT and one RETURN per port.", size=1.5)

    nano = {str(n): "NC" for n in range(1, 31)}
    nano.update({"4": "GND", "29": "GND", "27": "NANO_5V",
                 "16": "D13_SCK", "14": "D11_MOSI", "12": "D9_EN",
                 "13": "D10_LAT1", "11": "D8_LAT2", "10": "D7_LAT3", "9": "D6_LAT4",
                 "19": "A0_RET1", "20": "A1_RET2", "21": "A2_RET3", "22": "A3_RET4"})
    sch.place("A1", "MCU_Module:Arduino_Nano_v3.x", "Arduino Nano", 96.52, 101.6, "Module:Arduino_Nano", pins=nano)
    sch.text(76.2, 134.62, "A1 is plugged into two 15-pin female headers.\nNano clones with a CH340 USB chip work too.", size=1.27)

    # Series resistors (damp ringing on long cables, protect the pins)
    series = [("R1", "D13_SCK", "CLK"), ("R2", "D11_MOSI", "DATA"), ("R3", "D9_EN", "EN"),
              ("R4", "D10_LAT1", "LAT1"), ("R5", "D8_LAT2", "LAT2"), ("R6", "D7_LAT3", "LAT3"), ("R7", "D6_LAT4", "LAT4")]
    tht_r = "Resistor_THT:R_Axial_DIN0207_L6.3mm_D2.5mm_P10.16mm_Horizontal"
    for i, (ref, a, b) in enumerate(series):
        sch.place(ref, "Device:R", "47", 165.1 + 12.7 * i, 63.5, tht_r, pins={"1": a, "2": b})
    sch.text(162.56, 48.26, "Series resistors 33-100 ohm on every signal to the ports", size=1.27)
    for i in range(4):
        sch.place(f"R{8 + i}", "Device:R", "1k", 165.1 + 12.7 * i, 101.6, tht_r, pins={"1": f"A{i}_RET{i + 1}", "2": f"RET{i + 1}"})
    sch.place("R12", "Device:R", "10k", 228.6, 101.6, tht_r, pins={"1": "+5VP", "2": "EN"})
    sch.text(162.56, 86.36, "RETURN lines (chain check): the firmware turns on\nthe Nano's internal pull-ups. EN pull-up keeps the\nLEDs off while the Nano resets.", size=1.27)

    # Ports
    for i in range(4):
        sch.place(f"J{i + 1}", "Connector_Generic:Conn_02x05_Odd_Even", f"PORT {i + 1}", 165.1 + 50.8 * (i % 2),
                  152.4 + 45.72 * (i // 2), "Connector_IDC:IDC-Header_2x05_P2.54mm_Vertical",
                  pins=idc_pins("DATA", f"LAT{i + 1}", f"RET{i + 1}", power="+5VP"))
    sch.text(279.4, 152.4, PORT_PINOUT, size=1.27)

    # Power
    sch.place("J5", "Connector:Screw_Terminal_01x02", "+5V EXT", 40.64, 190.5,
              "TerminalBlock_Phoenix:TerminalBlock_Phoenix_MKDS-1,5-2-5.08_1x02_P5.08mm_Horizontal",
              pins={"1": "+5V_EXT", "2": "GND"})
    sch.pwr_flag("+5V_EXT", 25.4, 172.72)
    sch.pwr_flag("GND", 33.02, 172.72)
    sch.place("C1", "Device:C_Polarized", "470uF", 71.12, 190.5, "Capacitor_THT:CP_Radial_D8.0mm_P3.50mm",
              pins={"1": "+5V_EXT", "2": "GND"})
    sch.place("JP1", "Connector_Generic:Conn_01x03", "PORT POWER", 101.6, 190.5,
              "Connector_PinHeader_2.54mm:PinHeader_1x03_P2.54mm_Vertical",
              pins={"1": "NANO_5V", "2": "+5VP", "3": "+5V_EXT"})
    sch.pwr_flag("+5VP", 132.08, 172.72)
    sch.place("C2", "Device:C", "100nF", 132.08, 190.5, "Capacitor_THT:C_Disc_D5.0mm_W2.5mm_P5.00mm", pins={"1": "+5VP", "2": "GND"})
    sch.place("C3", "Device:C_Polarized", "10uF", 144.78, 190.5, "Capacitor_THT:CP_Radial_D5.0mm_P2.00mm", pins={"1": "+5VP", "2": "GND"})
    sch.text(22.86, 205.74, "JP1 PORT POWER (jumper cap): 1-2 = ports powered from the Nano's USB 5V (small setups),\n"
                            "2-3 = ports powered from J5 (+5V EXT). LED power for the boards is wired separately to each board.", size=1.27)

    for i, (x, y) in enumerate([(330.2, 190.5), (342.9, 190.5), (330.2, 203.2), (342.9, 203.2)], 1):
        sch.place(f"H{i}", "Mechanical:MountingHole", "MountingHole", x, y, "MountingHole:MountingHole_3.2mm_M3",
                  pins={}, in_bom=False)


def carrier_placement(variant: str) -> dict:
    pl = {f"J{i + 1}": (8.0 + 24.0 * i, 9.5, 90) for i in range(4)}
    pl.update({
        "A1": (48.0, 72.0, 90),
        "J5": (21.0, 71.0, 180), "C1": (27.5, 59.0, 0), "JP1": (8.0, 52.0, 0), "C2": (36.0, 45.0, 90), "C3": (40.0, 52.5, 0),
        "H1": (4.0, 20.0, 0), "H2": (96.0, 20.0, 0), "H3": (4.0, 76.0, 0), "H4": (96.0, 76.0, 0),
    })
    for i in range(7):   # R1-R7 signal series resistors, vertical
        pl[f"R{i + 1}"] = (47.0 + 3.81 * i, 38.0, 90)
    for i in range(4):   # R8-R11 RETURN, vertical
        pl[f"R{8 + i}"] = (76.0 + 3.81 * i, 38.0, 90)
    pl["R12"] = (20.0, 30.0, 0)
    return pl


def carrier_decorate(b, variant: str):
    b.text(4.5, 38.5, "COCKPIT LIGHT BRIDGE", size=1.4, bold=True, justify="left")
    b.text(4.5, 41.1, f"Nano carrier rev {REV}", size=1.0, justify="left")
    for i in range(11):   # references under the resistor rows, not between the bodies
        b.move_reference(f"R{i + 1}", 0, 2.4, 0)
    for i in range(4):
        b.text(8.0 + 24.0 * i + 5.08, 15.2, f"PORT {i + 1}", size=1.2, bold=True)
    b.text(21.0 - 2.54, 64.2, "GND  +5V EXT", size=0.9)
    b.text(8.0, 48.6, "PORT PWR", size=0.8, justify="left")
    b.text(10.0, 52.0, "USB", size=0.8, justify="left")
    b.text(10.0, 57.08, "EXT", size=0.8, justify="left")
    b.text(66.0, 61.0, "ARDUINO NANO  (USB →)", size=1.0)
    b.text(58.4, 46.5, "SERIES 47R", size=0.8)
    b.text(81.7, 46.5, "RETURN 1k", size=0.8)


BOARDS = {
    "clb-led16-dip": BoardSpec("clb-led16-dip", "LED16 DM13A board (PDIP-24)", "A4", (LED16_W, LED16_H), ["GND", "+5V", "VLED"],
                               lambda s: led16_schematic(s, "dip"), led16_placement("dip"), lambda b: led16_decorate(b, "dip")),
    "clb-led16-soic": BoardSpec("clb-led16-soic", "LED16 DM13A board (SOP-24)", "A4", (LED16_W, LED16_H), ["GND", "+5V", "VLED"],
                                lambda s: led16_schematic(s, "soic"), led16_placement("soic"), lambda b: led16_decorate(b, "soic")),
    "clb-carrier-nano": BoardSpec("clb-carrier-nano", "Nano carrier, 4 ports", "A3", (CARRIER_W, CARRIER_H),
                                  ["GND", "+5VP", "+5V_EXT", "NANO_5V"],
                                  lambda s: carrier_schematic(s, "tht"), carrier_placement("tht"), lambda b: carrier_decorate(b, "tht")),
}


# =====================================================================================
# Design blocks: schematic sections to drop into your own instrument boards
# (KiCad 9: Place > Design Block). Local labels with the same names join the blocks up,
# so DM13A + LED ports + LED header together make an LED16 board.
# =====================================================================================

def block_dm13a(variant: str):
    def build(sch):
        p = led16_parts(variant)
        sch.text(20, 18, f"DM13A, 16 LED outputs ({'PDIP-24' if variant == 'dip' else 'SOP-24'})", size=2, bold=True)
        sch.place("U1", f"{LIB}:DM13A", "DM13A", 76.2, 76.2, p["u1"], pins={
            "2": "DATA_IN", "3": "CLK", "4": "LAT", "21": "EN", "22": "DATA_OUT", "23": "REXT",
            "24": "+5V", "1": "GND", **{str(5 + i): f"OUT{i}" for i in range(16)}})
        sch.place("R1", "Device:R", "5k", 45.72, 109.22, p["r1"], pins={"1": "REXT", "2": "GND"})
        sch.place("C1", "Device:C", "100nF", 127.0, 55.88, p["c1"], pins={"1": "+5V", "2": "GND"})
        sch.place(*(("C2",) + (p["c2"][0], "10uF", 139.7, 55.88, p["c2"][1])), pins={"1": "+5V", "2": "GND"})
        sch.text(20, 24, "Labels DATA_IN, CLK, LAT, EN, DATA_OUT and OUT0-OUT15 connect to the other blocks.\n"
                         "Place C1 next to U1 pin 24. R1 (REXT) sets the current of all 16 outputs.", size=1.27)
    return build


def block_led_ports(sch):
    sch.text(20, 18, "LED board ports: IN, OUT and chain terminator", size=2, bold=True)
    sch.place("J1", "Connector_Generic:Conn_02x05_Odd_Even", "IN", 45.72, 50.8,
              "Connector_IDC:IDC-Header_2x05_P2.54mm_Vertical", pins=idc_pins("DATA_IN", "LAT", "RETURN"))
    sch.place("J2", "Connector_Generic:Conn_02x05_Odd_Even", "OUT", 45.72, 83.82,
              "Connector_IDC:IDC-Header_2x05_P2.54mm_Vertical", pins=idc_pins("DATA_OUT", "LAT", "RETURN"))
    sch.place("JP2", "Connector_Generic:Conn_01x02", "TERM", 45.72, 111.76,
              "Connector_PinHeader_2.54mm:PinHeader_1x02_P2.54mm_Vertical", pins={"1": "DATA_OUT", "2": "RETURN"})
    sch.text(76.2, 45.72, PORT_PINOUT, size=1.27)
    sch.text(76.2, 106.68, "JP2: jumper on the last board of a chain only.\nLeave J2 and JP2 out of a board that is never chained,\nbut then link DATA_OUT to RETURN on the board.", size=1.27)


def block_led_header(sch):
    sch.text(20, 18, "16 LED header and LED power", size=2, bold=True)
    sch.place("J3", "Connector_Generic:Conn_02x16_Odd_Even", "LEDS", 50.8, 76.2,
              "Connector_PinHeader_2.54mm:PinHeader_2x16_P2.54mm_Vertical",
              pins={**{str(2 * i + 1): f"OUT{i}" for i in range(16)}, **{str(2 * i + 2): "VLED" for i in range(16)}})
    sch.place("J4", "Connector:Screw_Terminal_01x02", "LED POWER", 101.6, 63.5,
              "TerminalBlock_Phoenix:TerminalBlock_Phoenix_MKDS-1,5-2-5.08_1x02_P5.08mm_Horizontal",
              pins={"1": "VLED", "2": "GND"})
    sch.place("C3", "Device:C_Polarized", "47uF", 127.0, 63.5, "Capacitor_THT:CP_Radial_D5.0mm_P2.00mm",
              pins={"1": "VLED", "2": "GND"})
    sch.place("JP1", "Jumper:SolderJumper_2_Open", "VLED=5V", 101.6, 88.9,
              "Jumper:SolderJumper-2_P1.3mm_Open_RoundedPad1.0x1.5mm", pins={"1": "VLED", "2": "+5V"}, in_bom=False)
    sch.text(20, 24, "On an instrument board, wire each LED (anode to VLED, cathode to OUTn) directly\n"
                     "instead of using J3: replace J3 with your LEDs.", size=1.27)


def block_carrier_port(sch):
    sch.text(20, 18, "Extra controller port (one IDC-10 with its LAT and RETURN resistors)", size=2, bold=True)
    sch.place("J1", "Connector_Generic:Conn_02x05_Odd_Even", "PORT", 101.6, 63.5,
              "Connector_IDC:IDC-Header_2x05_P2.54mm_Vertical", pins=idc_pins("DATA", "LAT1", "RET1", power="+5VP"))
    tht_r = "Resistor_THT:R_Axial_DIN0207_L6.3mm_D2.5mm_P10.16mm_Horizontal"
    sch.place("R1", "Device:R", "47", 50.8, 63.5, tht_r, pins={"1": "D10_LAT1", "2": "LAT1"})
    sch.place("R2", "Device:R", "1k", 66.04, 63.5, tht_r, pins={"1": "A0_RET1", "2": "RET1"})
    sch.text(20, 24, "Rename LAT1/RET1 and the Arduino pin labels for each extra port.\n"
                     "CLK, DATA and EN are shared by all ports (one 47R each at the Arduino).", size=1.27)


DESIGN_BLOCKS = {
    "DM13A_16ch_THT": ("DM13A LED driver (PDIP-24) with REXT and decoupling: 16 outputs", "DM13A LED driver THT",
                       block_dm13a("dip")),
    "DM13A_16ch_SMD": ("DM13A LED driver (SOP-24) with REXT and decoupling: 16 outputs", "DM13A LED driver SMD SOIC",
                       block_dm13a("soic")),
    "LED_board_ports": ("IDC-10 IN and OUT ports with the chain terminator jumper", "IDC port chain connector",
                        block_led_ports),
    "LED_header_16": ("2x16 LED header, LED power terminal, bulk capacitor and VLED=5V jumper", "LED header power",
                      block_led_header),
    "Controller_port": ("One extra controller port with series LAT and RETURN resistors", "IDC port carrier controller",
                        block_carrier_port),
}
