# Wiring guide: Arduino controller + DM13A LED boards

This guide covers the hardware for Phase 2: one Arduino (Nano or Leonardo) on a carrier
board, with up to 4 **ports**. Each port drives a chain of DM13A LED-driver boards
(16 LEDs per DM13A chip). One controller handles up to **16 chips (256 LEDs)** in total. For
more LEDs, add a second controller on another USB port.

> **Check against your datasheet.** I couldn't download the DM13A datasheet while writing
> this, so the pin numbers and the current-setting resistor below are the usual values for
> this kind of 16-channel driver. Check them against the datasheet for the exact part you
> have (DM13A, DM13A-E, …) before you make a PCB. The two details that change between
> drivers, the EN polarity and the bit order, can be set in the app (Outputs tab →
> *Advanced board settings*), so you don't need to change the firmware.

## 1. Arduino pins

| Signal | What it does | Nano (ATmega328P) | Leonardo (ATmega32U4) |
|---|---|---|---|
| **CLK** (→ DM13A DCK) | data clock, shared by all ports | D13 | ICSP pin 3 (SCK) |
| **DATA** (→ DM13A DAI) | serial data, shared by all ports | D11 | ICSP pin 4 (MOSI) |
| **EN** (→ DM13A EN) | output enable, shared by all ports | D9 | D9 |
| **LAT 1** (→ DM13A LAT) | latch for port 1 | D10 | D10 |
| **LAT 2** | latch for port 2 | D8 | D8 |
| **LAT 3** | latch for port 3 | D7 | D7 |
| **LAT 4** | latch for port 4 | D6 | D6 |
| **RETURN 1–4** (optional) | DAO of the last chip on each port, used by the chain check | A0–A3 | A0–A3 |
| +5 V / GND | logic supply | 5V / GND | 5V / GND |

On a Leonardo, CLK and DATA are only on the 6-pin ICSP header, not on D13/D11. On a Micro or
Pro Micro they are labelled SCK (15) and MOSI (16).

All ports share CLK, DATA and EN. Only the latch is per port: the controller shifts one
port's data along all the chains, then pulses that port's LAT. Only the chips on that port
take the data. This is why one SPI bus can drive four independent chains.

## 2. The DM13A chip

The usual pinout for a 24-pin 16-channel constant-current sink (check your datasheet):

```
 GND  1 ┌──────┐ 24 VDD (+5 V)
 DAI  2 │      │ 23 REXT  ── resistor to GND sets the LED current
 DCK  3 │      │ 22 DAO   ── data out, to the next chip's DAI
 LAT  4 │ DM13A│ 21 EN    ── output enable (active LOW on DM13A)
OUT0  5 │      │ 20 OUT15
  …     │      │  …
OUT7 12 └──────┘ 13 OUT8
```

- **LEDs:** connect the anode to the LED supply (+V_LED) and the cathode to an OUTx pin. The
  chip *sinks* a fixed current, so **you don't need a resistor for each LED**, whatever the
  colour. A red LED (about 2 V) and a white LED (about 3 V) on the same chip get the same
  current.
- **REXT:** one resistor per chip sets the current for all 16 outputs. Pick it from the
  current-vs-REXT table in your datasheet. For LEDs behind panel inserts, 5–10 mA is usually
  plenty. For directly visible indicators, 10–20 mA. Lower current also means less heat.
- **Balancing colours:** at the same current, green and white look much brighter than red.
  Balance them with the per-output **Trim** in the app (Outputs tab → click an output). You
  don't need to change resistors.
- **Heat:** the chip drops whatever voltage the LED doesn't use. With a 5 V LED supply, a red
  LED at 20 mA leaves about 3 V × 20 mA = 60 mW in the chip, per output. 16 of them make about
  1 W, which is too much for a small package. Use less current, or power red, yellow or amber
  boards from a lower V_LED (3.3–4 V). Blue and white LEDs, at about 3 V, leave much less heat.
- **Decoupling:** put a 100 nF ceramic capacitor next to each chip's VDD pin, and 10 µF per
  board.

## 3. Chaining chips and boards

```
Carrier                Board A (2 chips)                       Board B (1 chip)
PORT 1 ── DATA ──► DAI[chip 0]DAO ─► DAI[chip 1]DAO ── OUT ──► DAI[chip 0]DAO ─┐
          CLK, LAT, EN ──────── to every chip, passed through ──────────►       │
          RETURN ◄──────────────────────────────────────────────────────────── ┘ (optional)
```

- Within a board, connect each chip's DAO to the next chip's DAI. Connect CLK, LAT and EN to
  every chip.
- Each board has an **IN** connector and an **OUT** connector. OUT carries CLK, LAT, EN and
  power straight through. Its DATA pin comes from the **last** chip's DAO.
- In the app, list the boards on each port **in chain order**, the board nearest the
  controller first (Outputs tab → Daughter boards). The app works out the output numbers
  from that.
- You can mix: a port can have one board, a chain of several, or nothing at all.

### Suggested port connector: 10-pin IDC (2×5, 2.54 mm) ribbon

| Pin | Signal | | Pin | Signal |
|---|---|---|---|---|
| 1 | +5 V (logic) | | 2 | +5 V (logic) |
| 3 | GND | | 4 | DATA |
| 5 | GND | | 6 | CLK |
| 7 | GND | | 8 | LAT |
| 9 | EN | | 10 | RETURN |

In a ribbon cable, a ground wire sits between DATA, CLK and LAT. This cuts crosstalk on
longer runs.

**RETURN (chain check):** on each board, connect IN pin 10 straight through to OUT pin 10. On
the **last** board, fit a jumper or a small "terminator" plug on OUT that joins pin 4 (DATA)
to pin 10 (RETURN). The last chip's DAO then comes back to the controller, and **Check
chains** in the app counts the chips on each port. It reports a broken cable or a missing
board, and "no return wire" if you skip this. The check is optional. Everything else works
without it.

**LED power** doesn't need to go through the ribbon. For anything more than a few dozen LEDs,
give each board its own +V_LED and GND from a 2-pin screw terminal. Join the grounds.

## 4. Cable length and signal quality

| Distance between boards | What to do |
|---|---|
| up to ~1 m | Plain ribbon is fine at the default 2000 kHz data clock. |
| 1–3 m | Fit 33–100 Ω series resistors on CLK, DATA and LAT at the sending end (the carrier and each board's OUT). Lower the data clock to 500–1000 kHz (Advanced board settings). |
| over 3 m, or through a noisy cockpit frame | Use twisted pair (e.g. CAT5 with RJ45, one signal plus ground per pair). Add a 74HC244 or 74HCT125 buffer at each board's IN. Use 250 kHz. |

Even at 250 kHz, a full refresh of 256 LEDs takes a few milliseconds, which is far faster
than you can see. The firmware measures the time it needs and adjusts the brightness
resolution to match. You'll usually get 5–7 bits of dimming at roughly 170–200 Hz.

## 5. Power

- **USB** gives about 500 mA in total. That covers the Arduino and the logic, plus a modest
  number of LEDs at low current.
- For more LEDs, use a separate **5 V supply** for V_LED (a 2–5 A supply is plenty for a full
  cockpit). Connect its GND to the Arduino's GND. Don't feed it into the Arduino's 5V pin
  while USB is plugged in, unless the carrier has a diode or ideal-diode to keep the two
  supplies apart.
- Put a 470 µF electrolytic where the LED supply enters the carrier.
- Fit a **10 kΩ pull-up from EN to +5 V** on the carrier. EN is active-low, so the pull-up
  keeps the LEDs off while the Arduino resets or boots. The firmware takes over from there.

## 6. Firmware and first test

1. Install the [Arduino IDE](https://www.arduino.cc/en/software). A Nano clone with a CH340
   USB chip may need the CH340 driver on Windows.
2. Open `firmware/CockpitLightBridge/CockpitLightBridge.ino`.
3. *Tools → Board*: pick **Arduino Nano** or **Arduino Leonardo**. For a Nano clone, also try
   *Processor → ATmega328P (Old Bootloader)* if the upload fails. Then **Upload**.
4. In Cockpit Light Bridge, go to **Outputs**. Pick the Arduino's COM port for a controller
   and describe its boards. The status should turn green with
   "Nano (ATmega328P) firmware 1.0, ports 2/1/0/0 chips, …".
5. Click **Walk**. Each LED lights in turn, and the app shows which board and output should
   be lit.
   - If the LEDs on each chip light in reverse order (15 → 0), tick *Reverse output order*.
   - If everything is on when it should be off, and the other way round, your driver's EN is
     active-high. Tick *EN is active-high*.
6. Click **Check chains** if you've wired RETURN lines.

Safety behaviour: the board turns all LEDs off if the PC goes quiet for longer than the
failsafe time (3 s by default), for example if the app closes or the USB cable is pulled.
It also runs a short lamp test at power-up (you can turn this off).

## 7. Carrier board checklist (for the Phase 3 PCB)

- Socket for a Nano (2× 15-pin female headers), or footprints for both Nano and Pro Micro
  (the signals are on different pins).
- 4 × IDC-10 port connectors (pinout above). Optionally, RJ45 footprints in parallel for long
  runs.
- 33–100 Ω series resistors on CLK, DATA and each LAT; 10 kΩ pull-up on EN.
- LED power input (screw terminal), 470 µF bulk capacitor, optional polyfuse.
- Optional: one DM13A on the carrier itself, as "port 1, board 0", for LEDs mounted on the
  same panel.
- Test points for CLK, DATA, LAT1–4 and EN.

Daughter boards get the same DM13A section repeated: chip, REXT, 100 nF, IN/OUT connectors.
This is the kind of reusable layout block planned for Phase 3, so instrument-specific boards
can include it.
