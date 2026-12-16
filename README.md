# Cockpit Light Bridge

A Windows utility that reads cockpit light states (annunciators, warning lights, lit buttons,
backlight levels) live from **DCS World** and **X-Plane 12**, shows them as a lamp panel, and
drives real LEDs in your cockpit through an Arduino (Nano or Leonardo) and DM13A LED-driver boards.

| Phase | What | Status |
|---|---|---|
| 1 | Read lights from DCS (DCS-BIOS) and X-Plane 12, live lamp view, demo mode, sim emulator | **Done** |
| 2 | Map lights to board outputs, per-aircraft profiles, USB serial output, board firmware | **Done** |
| 3 | KiCad PCBs: Nano carrier, 16-LED DM13A boards (DIP and SMD), design blocks for your own boards ([hardware/README.md](hardware/README.md)) | **Done** (first revision, not yet built and tested) |

## Running it

Download `CockpitLightBridge-win-x64.zip`, unzip it anywhere and run `CockpitLightBridge.exe`.
Nothing needs installing; .NET is included. Windows SmartScreen may warn because the app isn't
code-signed: choose **More info → Run anyway**.

Pick a simulator at the top, check its settings and press **Connect**. Lamps light up as the sim
changes them; hover a lamp to see its ID, data source and raw value. The left-hand list filters by
panel; there's also a search box and an "only show lit" filter.

Settings are saved in `%AppData%\CockpitLightBridge\settings.json`. The hardware setup is in
`hardware.json` in the same folder, and the light mappings are in its `mappings` folder (one
file per simulator and aircraft).

### DCS World

1. Install **DCS-BIOS** (the maintained version is at github.com/DCS-Skunkworks/dcs-bios,
   follow its install guide). It sends cockpit data on UDP 239.255.50.10:5010.
2. Start a mission once with DCS-BIOS installed. DCS-BIOS then writes a description of every
   aircraft's controls to `Saved Games\DCS\Scripts\DCS-BIOS\doc\json`. This app reads those
   files to learn each aircraft's lights.
3. In the app choose **DCS World (DCS-BIOS)**. Leave the folder empty to auto-detect it (or use
   Browse… for a non-standard Saved Games location), and press **Connect**.

The app follows the aircraft you fly automatically. By default it shows indicator lamps
(DCS-BIOS `led` controls). Tick **Include dimmers & backlight levels** to also show panel
brightness knobs and light-intensity values, which will drive dimmable backlighting later.

It shares the port with other DCS-BIOS tools, so it can run alongside the DCS-BIOS Hub,
Arduino panels, etc.

### X-Plane 12

1. Nothing to install in X-Plane. The app uses X-Plane's built-in UDP "RREF" dataref
   subscriptions. X-Plane's UDP port is under *Settings → Network* (default 49000).
2. In the app choose **X-Plane 12**, keep `127.0.0.1` if X-Plane is on the same PC (or enter the
   other PC's IP), pick a light profile and press **Connect**. You can connect before X-Plane
   is running; it starts receiving once a flight is loaded.

**Light profiles.** X-Plane has thousands of datarefs and add-on aircraft add their own, so the
lights to show are listed in a profile file. `X-Plane 12 generic annunciators` covers the
standard X-Plane annunciators, gear, autopilot modes, marker beacons and panel brightness.
To make your own (e.g. for the Zibo 737), copy it into **My profiles folder**, edit it, and press
**Reload**. Use the DataRefTool plugin in X-Plane to find dataref names.

```json
{
  "name": "My aircraft",
  "lights": [
    { "name": "MASTER CAUTION", "category": "Master", "dataref": "sim/cockpit2/annunciators/master_caution", "color": "amber" },
    { "name": "ENG 1 FIRE", "category": "Fire", "dataref": "sim/cockpit2/annunciators/engine_fires[0]", "color": "red" },
    { "name": "NOSE GEAR", "category": "Gear", "dataref": "sim/flightmodel2/gear/deploy_ratio[0]", "color": "green", "threshold": 0.99 },
    { "name": "Backlight", "category": "Lighting", "dataref": "sim/cockpit2/switches/instrument_brightness_ratio[0]", "color": "white", "dimmable": true }
  ]
}
```

| Field | Meaning |
|---|---|
| `dataref` | X-Plane dataref; array elements as `name[index]` |
| `name`, `category` | Label on the lamp and the panel group it's shown under |
| `color` | `amber`, `red`, `green`, `yellow`, `white` or `blue` |
| `max` | Value meaning "fully on" (default 1) |
| `threshold` | Optional: fully on at or above this value, off below it |
| `dimmable` | `true` for brightness values (shown as a percentage) |

### Which aircraft?

Any DCS-BIOS aircraft works without setup (F/A-18C, AH-64D, …). X-Plane comes with profiles
for the default fleet (including the C172), the PC-12 and the C208 Caravan. See
[docs/aircraft.md](docs/aircraft.md).

### Demo mode

**Demo (no simulator)** runs an animated made-up aircraft: caution lights, gear cycle, autopilot
modes, AOA indexer and breathing backlights. It's for trying the app, and later for testing the LED
board without a sim.

## Testing without a simulator: SimEmulator

`SimEmulator.exe` (in the same folder) imitates the simulators on the network, so the whole
receive path can be tested on any PC. Run it from a command prompt in the app folder:

```
SimEmulator dcs                      # imitate DCS-BIOS with the bundled sample aircraft
SimEmulator dcs --json "%USERPROFILE%\Saved Games\DCS\Scripts\DCS-BIOS\doc\json" --aircraft FA-18C_hornet
SimEmulator xplane                   # imitate X-Plane on port 49000 (don't run with X-Plane open)
```

To test the DCS path with the bundled sample aircraft, set the app's DCS-BIOS JSON folder to the
`samples\dcs-bios-json` folder next to the exe. With `--json` pointing at your real DCS-BIOS
folder, the app shows the real aircraft's lights.

## Driving LEDs (Phase 2)

The hardware: an Arduino Nano or Leonardo on a carrier board with 4 ports, each driving a chain
of DM13A daughter boards (16 LEDs per chip, up to 16 chips per Arduino). See
**[docs/wiring.md](docs/wiring.md)** for pinouts, connectors, power and cable lengths, and
**[docs/protocol.md](docs/protocol.md)** for the USB protocol.

1. **Flash the firmware.** In the Arduino IDE, open
   `firmware/CockpitLightBridge/CockpitLightBridge.ino`, choose *Arduino Nano* or *Arduino
   Leonardo* and click Upload. It needs no extra libraries.
2. **Outputs tab: describe the hardware.**
   - Each *controller* is one Arduino. Pick its COM port. `VIRTUAL` is a simulated board inside
     the app, so you can set everything up before the hardware exists.
   - Add its *daughter boards*: name, port (1–4), number of DM13A chips. List them in chain
     order: the board plugged into the carrier first.
   - The status turns green once the board answers. **Walk** lights one LED at a time, and the
     app names the board and output it is lighting, so you can check the wiring. **Check
     chains** counts the chips on each port (this needs the optional RETURN wire).
   - Click any output to name it, set a brightness **trim** (to balance bright green or white
     LEDs against dim red ones), or light only that one.
3. **Mapping tab: connect lights to outputs.** Connect to a simulator (or the demo) first, so
   the app knows the aircraft. Then add mappings: simulator light → board → output. Options:
   - *Invert*: the LED is on when the light is off.
   - *Blink*: slow or fast.
   - *Dim with*: follow a sim dimmer knob, such as the panel or annunciator brightness.
   - *Intensity*: a brightness for this mapping only.

   A quicker way: right-click a lamp on the **Lights** tab → *Map to an output…* picks the next
   free output. Each aircraft keeps its own mapping, and the right one loads when you switch
   aircraft.
4. **Safety:** the board turns its LEDs off if the app stops sending for 3 s (the failsafe,
   adjustable), and it runs a short lamp test at power-up.

### Firmware tests (Linux, optional)

`firmware/tools/test_firmware.sh` builds the real firmware with avr-gcc. It then runs it in the
**simavr** AVR simulator, with modelled DM13A chains, and drives it with the app's own
connection code. 14 tests check brightness, chain order, multi-port latching, the failsafe,
the lamp test, the chain check and error handling. It needs `gcc-avr avr-libc libelf-dev
pkg-config git` and the .NET 8 SDK.

## Building from source

Requires the .NET 8 SDK (Windows, or Linux/macOS for the library, tools and tests).

```
dotnet build                      # everything
dotnet test                       # unit + end-to-end tests (UDP on localhost)
dotnet run --project src/CockpitLightBridge.App            # the Windows app
dotnet publish src/CockpitLightBridge.App -c Release -r win-x64 --self-contained -o out
```

## Project layout

```
src/CockpitLightBridge.Core       Simulator readers, no UI (works on any OS)
  Model/                          LightDefinition, LightSet (live values), colours
  Sources/DcsBios/                DCS-BIOS stream parser, memory map, control-reference JSON reader
  Sources/XPlane/                 RREF protocol, light profiles, X-Plane source
  Sources/Demo/                   Animated demo aircraft
  Hardware/                       Board protocol (COBS + CRC), hardware setup, mappings, output engine,
                                  serial connection + virtual board
src/CockpitLightBridge.App        WPF Windows app (Lights / Outputs / Mapping tabs)
firmware/CockpitLightBridge       Arduino firmware (Nano / Leonardo, up to 4 ports × DM13A chains)
firmware/test, firmware/tools     simavr test harness and build/test scripts
tools/CockpitLightBridge.SimEmulator   Fake DCS-BIOS / fake X-Plane for testing
tests/CockpitLightBridge.Core.Tests    Unit and end-to-end tests
tests/CockpitLightBridge.Firmware.Tests  Firmware tests in the AVR simulator (skipped unless set up)
docs/                             Protocol and wiring guide
profiles/xplane                   Bundled X-Plane light profiles
samples/dcs-bios-json             Sample DCS-BIOS control reference ("LightBridgeDemo" aircraft)
```

### How the data flows

- **DCS:** DCS-BIOS sends ~30 updates/s. Each starts with `55 55 55 55`, followed by blocks of
  `[address][length][16-bit words]`; a write to `0xFFFE` ends the update. The app keeps a copy of
  that 64 KB memory map. Each light is a (address, mask, shift) from the aircraft's JSON, and the
  aircraft name is the string at `0x0000`.
- **X-Plane:** the app sends one 413-byte `RREF` request per dataref (frequency, index, path);
  X-Plane replies with `(index, float)` pairs at that rate. Subscriptions are re-sent if X-Plane
  restarts, and cancelled when you disconnect.
- Each source fills a `LightSet` (definitions + latest values, 0–1 brightness per light). The UI
  reads it 30 times a second.
- **Outputs:** 30 times a second the output engine turns each mapped light into an output brightness
  (invert → blink → dimmer → intensity → trim → master → gamma 2.2). It sends each controller only
  the outputs that changed, plus a full refresh each second and keepalives. The firmware shifts
  them out to the DM13A chains, dimming them with binary-code modulation.
