# Aircraft notes

## DCS World: no profiles needed

DCS-BIOS describes every control of every aircraft it supports, and the app reads that
description from your DCS-BIOS install (`Saved Games\DCS\Scripts\DCS-BIOS\doc\json`). Any
DCS-BIOS aircraft therefore works straight away, including the **F/A-18C** and the
**AH-64D**. Fly it once with DCS-BIOS installed so its JSON is written, then connect.

| Aircraft | Lamps | Lighting levels (tick *Include dimmers & backlight levels*) | Displays (for the future display controller) |
|---|---|---|---|
| F/A-18C Hornet | 77: master caution, caution light panel, left and right advisory panels, flaps/gear/stores panel, master arm, RWR, AoA indexer, fire and APU lights, lock/shoot, station jettison, hook, spin | console, instrument, flood, chart, standby compass, IFEI lighting, plus all the dimmer knobs | UFC scratchpad and options, IFEI fuel/engine/clock, comm channels |
| AH-64D Apache | 49 pilot and CPG lamps (master warning and caution, engine and APU fire, engine ready, extinguisher, emergency, jettison, master arm ARM/SAFE, …), plus the pilot's 12 CMWS lamps | the interior lighting knobs for each seat (signal, primary, flood, standby instrument) | the EUFD lines and the keyboard-unit scratchpad, for both seats |

Counts come from the DCS-BIOS modules (`FA-18C_hornet.lua`, `AH-64D.lua`) at the time of
writing.

For building an Apache cockpit, [ah-64d-panels.md](ah-64d-panels.md) lists every panel in both
seats with its lamps, its switches and suggested parts.

Tip: for backlit panels, map the panel's LEDs with **Dim with** set to the aircraft's
console or instrument lighting level. Your panel then follows the cockpit's own dimmer knob.

## X-Plane 12: profiles

X-Plane has no catalogue of "lights", so the app uses a profile: a list of datarefs. Pick one
in the *Light profile* box. The bundled profiles:

| Profile | For | Notes |
|---|---|---|
| `xplane12-generic.json` | Default Laminar fleet, including the **Cessna 172** | Standard annunciator datarefs for twins and singles, gear, autopilot, lighting levels. |
| `pc12.json` | Pilatus **PC-12** | Single turboprop: CAB PRESS, door, gear, oil/fuel/chip/generator, starter, ignition, inertial separator, prop de-ice, autopilot, cabin signs. |
| `c208-caravan.json` | Cessna **208 Caravan** | Caravan-style annunciator panel: OIL PRESS, RESERVOIR FUEL LOW, GENERATOR OFF, VOLTAGE LOW, STARTER, IGNITION, AUX FUEL PUMP, CHIP DETECTOR, inertial separator, ice protection. |

Every dataref in these profiles has been checked against a list of datarefs exported from
X-Plane 12.

**Add-on aircraft.** As far as I know, neither the PC-12 nor the Caravan is in X-Plane 12's
default fleet, so you'll be flying an add-on. Add-ons usually drive X-Plane's standard
annunciators, which is what these profiles read. Some model parts of their systems in their own
plugin, with their own datarefs. If a lamp never lights:

1. Install the free **DataRefTool** plugin and search it for the light (e.g. `oil`, `annun`, `caws`).
2. Copy the profile into *My profiles folder* (button on the X-Plane toolbar), and change that
   light's `dataref`.
3. Use `"threshold"` for lights driven by a number (e.g. `"threshold": 0.5`), and `"max"` with
   `"dimmable": true` for brightness values.

Names and categories are just labels: rename them to match the legends on your panel.
