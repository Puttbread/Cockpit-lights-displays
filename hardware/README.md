# Cockpit Light Bridge PCBs (KiCad 9)

Three ready-to-order boards, plus a library of **design blocks** to build your own
instrument-specific boards from the same parts.

For the Apache cockpit's panels (DXF and SVG to cut and engrave), see [panels/](panels/README.md).

| Board | Folder | Size | What it is |
|---|---|---|---|
| **Nano carrier** | `boards/clb-carrier-nano` | 100 × 80 mm | Arduino Nano socket, 4 LED ports, series resistors, 5 V input |
| **LED16, through-hole** | `boards/clb-led16-dip` | 74 × 56 mm | One DM13A in **PDIP-24**, 16 LED outputs, IN and OUT ports |
| **LED16, surface mount** | `boards/clb-led16-soic` | 74 × 56 mm | The same board for the **SOP-24** DM13A (1.27 mm pin pitch) |

All three are 2-layer boards with ground pours on both sides. Every board passes KiCad's
electrical rules check (ERC) and design rules check (DRC) with 0 errors and 0 warnings.
The schematic and the PCB match: DRC's schematic parity check passes. CI checks this again on
every push.

![LED16 DIP](fab/clb-led16-dip/clb-led16-dip-top.svg)

## Which LED16 board?

For an all-through-hole build, use `clb-led16-dip` with the Nano carrier: every part on both
boards is through-hole. Look at your DM13A chips:

- **24 pins, legs that go through holes, about 32 mm long** → PDIP-24 → `clb-led16-dip`.
- **24 pins, flat legs, about 15 mm long, 1.27 mm between pins** → SOP-24 → `clb-led16-soic`.
- **24 pins, about 8 mm long, 0.65 mm between pins** → SSOP-24. Neither board fits it. Use
  the SMD design block and change U1's footprint to `Package_SO:SSOP-24_5.3x8.2mm_P0.65mm`
  (check the exact body size in your datasheet).

Before ordering, compare U1's pinout on the schematic with your datasheet:
1 GND, 2 DAI, 3 DCK, 4 LAT, 5–20 OUT0–15, 21 /EN, 22 DAO, 23 REXT, 24 VDD.

## The boards

### Nano carrier

- A Nano plugs into two 15-pin female headers (A1). Its USB socket points to the right.
- **PORT 1–4** (IDC-10 box headers) go to the LED boards with 10-way ribbon cable. All four
  share CLK, DATA and EN. Each has its own LAT and RETURN.
- **R1–R7** (47 Ω) are in series with every signal; they damp ringing on longer cables.
  **R8–R11** (1 kΩ) protect the RETURN inputs. **R12** (10 kΩ) holds EN high, so the LEDs
  stay off while the Nano resets.
- **JP1 PORT PWR** (3-pin header and jumper cap) sets where the ports' +5 V comes from:
  USB = from the Nano (fine for the driver chips), EXT = from the **J5** screw terminal.
- LED power is **not** carried by the ribbon cables: every LED board has its own LED supply
  terminal.

The Leonardo puts SPI on its ICSP header, not on D11/D13, so it doesn't fit this socket. Wire a
Leonardo to the carrier's port headers with jumper wires (see `docs/wiring.md`), or ask for a
Leonardo carrier.

### LED16 (DIP or SOIC)

- **J1 IN** from the carrier or the previous board, **J2 OUT** to the next board. The
  pinout is the same on every connector, so any number of boards chain with straight ribbon
  cables.
- **JP2 TERM**: fit a jumper on the **last** board of a chain only. It sends the data back on
  the RETURN line, so the app's *Check chains* can count the boards.
- **J3 LEDS** (2 × 16 header): LED *n* goes between pin K (cathode, OUTn) and pin + (anode,
  VLED). The column numbers are printed on the board.
- **J4 LED POWER**: the LED supply (+VLED, GND). Its GND is the same as the ribbon's GND.
- **JP1 VLED=5V** (2-pin header): fit a jumper cap to run the LEDs from the ribbon's +5 V
  instead of J4. Leave it off when J4 has its own supply. Only do this for a few LEDs at low current.
- **R1 REXT** sets the current of all 16 outputs. 5 kΩ is the value the MobiFlight DM13A
  breakout uses. **Pick it from the REXT table in your datasheet** for the current you want
  (`docs/wiring.md` → REXT). The LEDs need no resistors of their own.

## Ordering

Each board's `fab/<board>/` folder has:

| File | Use |
|---|---|
| `<board>-gerbers.zip` | Upload this to the PCB maker (JLCPCB, PCBWay, OSH Park, Aisler, …) |
| `<board>-bom.csv` | Parts list (reference, value, footprint, quantity) |
| `<board>-positions.csv` | Pick-and-place file for SMD assembly (SOIC board only) |
| `<board>-top.svg`, `-bottom.svg` | Pictures of the board |
| `<board>-schematic.pdf` | Schematic |

Order settings: 2 layers, 1.6 mm, 1 oz copper, any colour, HASL or ENIG. Every track and gap is
0.2 mm or more and every hole 0.3 mm or more, which all the usual makers can do at their
cheapest price.

The zips are also attached to every GitHub release, and to every CI run (Actions → the run →
Artifacts → **pcb-fab**).

## Assembly tips

- Solder the lowest parts first: resistors, the DM13A (or its socket), ceramic capacitors,
  then headers, electrolytic capacitors and terminals.
- A 24-pin 0.3" (narrow) IC socket for the DIP DM13A makes swapping chips easy.
- The SOP-24 chip is fine to hand-solder: tack two corner pins, then drag-solder each side with
  flux and remove bridges with braid.
- Mind the polarity: the box header's key slot, the electrolytic capacitors' "+", the IC's
  pin 1 notch and dot, and the Nano's orientation (USB to the right, matching the outline).
- Test before connecting LEDs: power the carrier from USB, connect one LED16 board, set up the
  board in the app's **Outputs** tab and run *Check chains*.

## Your own instrument boards: design blocks

`library/CockpitLightBridge.kicad_blocks` is a KiCad 9 design block library:

| Block | Contents |
|---|---|
| `DM13A_16ch_THT` | DM13A (PDIP-24), REXT, 100 nF + 10 µF decoupling |
| `DM13A_16ch_SMD` | The same in SOP-24 with 1206 parts |
| `LED_board_ports` | IN and OUT IDC-10 connectors, TERM jumper |
| `LED_header_16` | 2×16 LED header, LED power terminal, 47 µF, VLED=5V jumper header |
| `Controller_port` | One extra controller port with its LAT and RETURN resistors |

The blocks connect through **labels** with matching names (DATA_IN, CLK, LAT, EN, DATA_OUT,
RETURN, OUT0–OUT15, VLED). For example, DM13A + ports + LED header together make a complete
LED16 board.

To use them:

1. Add the symbol library once: **Preferences → Manage Symbol Libraries → Global** → add
   `hardware/library/CockpitLightBridge.kicad_sym` with the nickname `CockpitLightBridge`.
2. Add the block library once: **Preferences → Manage Design Block Libraries → Global** → add
   the folder `hardware/library/CockpitLightBridge.kicad_blocks`.
3. In the schematic editor, open **View → Panels → Design Blocks**, then drag a block onto
   your sheet.
4. For a panel board with the LEDs on it, use the DM13A block and draw each LED from VLED (anode)
   to its OUTn label (cathode), instead of using `LED_header_16`.
5. Several DM13As on one board: place the DM13A block several times. Chain them on the board
   (DATA_OUT of one goes to DATA_IN of the next) by renaming those labels, for example to
   `D1`, `D2`, and rename the OUT labels to keep the outputs apart. Up to 16 chips per
   controller.

### Reusing the routed layout

KiCad 9 design blocks are schematic-only. To reuse the **routed** DM13A section too:

1. Annotate your board so the DM13A section uses the same references as LED16: U1, R1, C1, C2
   (or renumber after pasting).
2. **Update PCB from Schematic** in your board, so its footprints exist.
3. Open `boards/clb-led16-dip` (or `-soic`) in the PCB editor, select U1, R1, C1, C2 and the
   tracks between them, and **Copy**.
4. In your board, delete the unrouted U1, R1, C1, C2, then **Paste** and place the section.
5. Run **Update PCB from Schematic** again with *Re-link footprints to schematic symbols based
   on their reference designators* ticked. The pasted parts take your schematic's nets; then
   run DRC.

## Regenerating the boards

The boards are generated by Python scripts (`generator/`). You can also edit the KiCad files
by hand; once you do, stop regenerating that board or your edits are lost.

- `generator/boards.py`: each board's schematic (parts and nets), placement and silkscreen,
  and the design blocks.
- `generator/build.py`: schematic → netlist → PCB → ground pours → ERC/DRC → fab files. It runs
  in KiCad 9's Python.
- `tools/make_boards.sh [board…]`: the whole sequence, with autorouting by
  [Freerouting](https://github.com/freerouting/freerouting) (needs Java 25). With no KiCad 9
  installed, set `KICAD9_ROOT` to an unpacked `kicad/kicad:9.0` Docker image (see
  `tools/kicad.sh`).
- `generator/make_symbol_library.py`: writes the DM13A symbol.

The autorouter's tracks work, but they aren't pretty. Tidy them in KiCad if you like: select a
track and press **U** to select the whole connection, then reroute it.
