# AH-64D panel drawings (DXF and SVG)

Cut-and-engrave drawings for the Apache cockpit panels, for a laser cutter, CNC router or a
cutting service. Every panel's switches, lamps and DCS-BIOS names are listed in
[ah-64d/parts.md](ah-64d/parts.md), and what to buy for both cockpits is in
[ah-64d/shopping-list.md](ah-64d/shopping-list.md) (also as CSV).

> **These are estimates.** They aren't copies of the real Apache panels: see
> [How accurate are they?](#how-accurate-are-they). They suit a cockpit that looks and works like
> the DCS Apache, built around the parts listed below. Check every part's hole size against the
> part you buy before cutting.

![Fire panel](ah-64d/fire-preview.svg)

## Files

Each panel in `ah-64d/` has three files:

| File | Use |
|---|---|
| `<panel>.dxf` | For laser/CNC software (LightBurn, RDWorks, Fusion, LibreCAD…). Millimetres. |
| `<panel>.svg` | The same drawing as SVG (Inkscape, LightBurn), 1:1 in millimetres. |
| `<panel>-preview.svg` | A picture of the finished panel. |

Both the DXF and SVG have four layers:

| Layer | Colour | What to do with it |
|---|---|---|
| **CUT** | red | Cut through: outline, fastener holes, switch holes, display windows |
| **ENGRAVE** | black | Engrave the legends and marks (single-line font) |
| **CAPS** | blue | The legends for the button caps that sit in those holes: don't engrave these on the panel |
| **REF** | grey, dashed | Outlines of knobs, caps and covers, to check the fit: don't cut |

`caps.dxf` / `caps.svg` has every button cap with its legend (16 mm lit pushbutton caps,
13 × 11 mm bezel button caps, 12 mm keyboard caps), laid out to cut and engrave on clear or
white acrylic.

## The panels

| Panel | File | Size (mm) | Pilot | CPG |
|---|---|---|---|---|
| Master WARNING / CAUTION | `master-warning-caution` | 70 × 30 | 1 | 1 |
| Armament (A/S, GND ORIDE) | `armament` | 80 × 34 | 1 | 1 |
| Fire (FIRE DET / EXTG) | `fire` | 120 × 66.7 | 1 | 1 |
| Emergency (GUARD, XPNDR, zeroize) | `emergency` | 146 × 38.1 | 1 | 1 |
| EUFD bezel | `eufd` | 200 × 80 | 1 | 1 |
| MPD bezel | `mpd` | 230 × 230 | 2 | 2 |
| Keyboard unit | `ku` | 146 × 114.3 | 1 | 1 |
| CMWS display panel | `cmws-upper` | 146 × 47.6 | 1 | |
| CMWS control panel | `cmws-lower` | 146 × 47.6 | 1 | |
| NVS mode | `nvs-mode` | 146 × 38.1 | 1 | 1 |
| Video control | `video` | 146 × 57.1 | 1 | |
| Jettison | `jettison` | 146 × 57.1 | 1 | 1 |
| EMERG HYD / TAIL WHEEL | `emerg-hyd-tail-wheel` | 146 × 28.6 | 1 | 1 |
| APU / engine start / rotor brake | `apu-engine-start` | 146 × 47.6 | 1 | |
| COMM | `comm` | 146 × 114.3 | 1 | 1 |
| Generator | `generator` | 146 × 38.1 | 1 | |
| Exterior lights | `exterior-lights` | 146 × 38.1 | 1 | |
| Interior lights | `interior-lights-plt` / `-cpg` | 146 × 38.1 | 1 | 1 |
| Utility (master ignition, wiper, defog) | `utility-plt` / `-cpg` | 146 × 47.6 | 1 | 1 |
| Processor select | `processor-select` | 146 × 28.6 | | 1 |
| TEDAC bezel | `tedac` | 240 × 240 | | 1 |

The **utility** panels aren't real Apache panels: they gather controls that are spread around
the real cockpit. Not drawn: the power levers, the cyclic and collective grips and the TEDAC
handgrips (buy or build those as mechanical parts), and the standby instruments (gauges).

## How accurate are they?

- **Panel sizes.** The console panels use the standard DZUS console size: 5.75 in (146.05 mm)
  wide, heights in steps of 3/8 in (9.525 mm). The DCS textures of the CMWS and keyboard panels
  show fasteners down both sides and fit this size: the CMWS is two 1.875 in panels and the KU is
  4.5 in. The other console panels are given a height that fits their parts.
- **Layouts from the DCS cockpit textures:** CMWS (both panels), KU, the EUFD's rockers, knob and
  buttons, the MPD's 6 × 4 bezel buttons and knob positions, and the TEDAC's knobs and mode switch.
  The textures came from the Helios AH-64D interface.
- **Layouts that are my estimates:** all the other panels. Their switches, lamps, legends and
  switch positions come from DCS-BIOS (what each panel has and what each position is called), but
  where they sit on the panel is arranged to fit, not measured. The same goes for the positions of
  the MPD's seven page buttons and the TEDAC's buttons and rockers. Compare them with the DCS
  cockpit and move what you like (see [Changing a panel](#changing-a-panel)).
- **Display bezels.** The real display sizes aren't known here. The windows are sized for easy-to-
  buy screens: EUFD for a 5 in 800 × 480 LCD, MPD 150 × 150 mm, TEDAC 170 × 170 mm. Change them to
  your screens' active area.
- **Fastener holes.** DZUS holes are 5 mm, 4.76 mm (3/16 in) from the side edges, at the 3/8 in
  rail pitch. Instrument-panel parts have 3.2 mm (M3) holes 4 mm from each corner. Check both
  against your fasteners and rails.
- **Font.** Hershey "futural" single-line font (MIT licence), close to the plain lettering used
  on military panels (MS33558 style). Single-line text engraves fast and lasers cleanly through
  paint for backlighting.

## Parts the holes are sized for

| Part | Hole | Front footprint |
|---|---|---|
| Lit pushbutton: 12 × 12 mm tactile switch on a PCB behind the panel, 16 mm translucent cap through the hole, LED under the cap | 16.4 mm square | 18 mm |
| Guarded lit pushbutton: as above with a hinged flip cover | 16.4 mm square | 22 × 24 mm |
| Bezel button (MPD, TEDAC): tactile switch with a 13 × 11 mm cap | 13.4 × 11.4 mm | |
| Keyboard key: tactile switch with a 12 mm cap | 12.4 mm square | |
| Miniature toggle (MTS-102 / 103 / 123) | 6.4 mm | 12 mm |
| Guarded toggle: MTS-102 with a flip-up safety cover | 6.4 mm | 16 × 32 mm |
| Potentiometer or EC11 encoder, M7 bushing | 7.2 mm | 15 mm knob |
| Rotary switch, 1-pole 12-way with adjustable stop | 9.6 mm | 20 mm knob |
| Pushbutton, 7 mm / 12 mm | 7.2 / 12.2 mm | |
| Rocker: two tactile switches under a rocking cap | 9.4 × 18.4 mm | |
| Indicator LED, 5 mm in a clip | 5.2 mm | |

The full list per panel, with the DCS-BIOS name of every switch and lamp, is in
[ah-64d/parts.md](ah-64d/parts.md). `docs/ah-64d-panels.md` explains the switch types.

## Making backlit panels

The usual sim-pit method, with these files:

1. Cut the panel from 3 mm white or clear acrylic (CUT layer).
2. Paint the top face: white first (diffuses the light), then the panel colour (dark grey or
   black).
3. Laser the ENGRAVE layer through the top coat only, down to the white. The legends glow when
   lit from behind.
4. Behind it, a PCB or a 3 mm spacer with LEDs (or LED strip) lights the legends, and holds the
   tactile switches for the lit pushbuttons. Wire the backlight to an output mapped to the
   aircraft's panel lighting level (`PLT_INT_PANEL_L`), so it dims with the cockpit.
5. Cut the button caps (`caps`) from clear or white acrylic, paint and engrave them the same way,
   and put each lamp's LED under its cap on a DM13A output.

For a plain panel, cut aluminium or plywood and engrave or paint-fill the legends.

## Changing a panel

The drawings are generated: edit `generator/ah64d.py` (one function per panel; x, y in mm from
the top-left corner), then run:

```
pip install ezdxf Hershey-Fonts
python3 hardware/panels/generator/make_panels.py
```

The generator reports any parts, fasteners or legends that overlap or run off the edge, and any
DCS-BIOS name that isn't in `docs/ah-64d-controls.csv`, and then exits with an error. GitHub runs it
on every push. Part sizes are in
`generator/panel_lib.py` (`PARTS`).
