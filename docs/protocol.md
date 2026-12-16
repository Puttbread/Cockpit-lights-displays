# Board protocol (version 1)

How the PC app talks to an LED controller board (Arduino Nano / Leonardo running the
Cockpit Light Bridge firmware) over USB serial.

* Serial: 250000 baud, 8N1 (the Leonardo's native USB ignores the baud rate). The app sets
  DTR, which resets a Nano. The app waits for the board to answer `HELLO`.
* All multi-byte numbers are little-endian.

## Framing

Each packet is `type (1 byte) | payload (0–296 bytes) | CRC (2 bytes)`, then
[COBS](https://en.wikipedia.org/wiki/Consistent_Overhead_Byte_Stuffing)-encoded and followed by a
single `0x00` delimiter. COBS removes every `0x00` from the encoded packet, so a receiver can
always find the start of the next packet after noise or a lost byte.

The CRC is CRC-16/CCITT-FALSE (poly 0x1021, init 0xFFFF, no reflection, no final XOR) over
`type | payload`. Packets with a bad CRC are dropped (the board answers `ERROR 1`).

## PC → board

| Type | Name | Payload |
|---|---|---|
| `0x01` | HELLO | (none). Board answers `INFO`. |
| `0x02` | CONFIG | `flags u8`, `failsafe_ms u16`, `clock_khz u16`, `port_count u8`, `chips u8 × port_count`. Board applies it, saves it to EEPROM and answers `INFO` (or `ERROR 4` + `INFO` if invalid). |
| `0x10` | SET_OUTPUTS | `start u16`, then one `brightness u8` per output from `start` on (0 = off, 255 = fully on, linear duty cycle). |
| `0x11` | KEEPALIVE | (none). Resets the failsafe timer, like SET_OUTPUTS does. |
| `0x12` | CHAIN_CHECK | (none). Board answers `CHAIN_STATUS`. |
| `0x13` | LAMP_TEST | `duration_ms u16`, `brightness u8`. All outputs at that brightness for that long, then back to normal. |
| `0x20`–`0x3F` | *reserved* | Display output (character LCD, 7-segment, OLED) in a later version. |

CONFIG flags:

| Bit | Meaning |
|---|---|
| 0 | EN pin is active-high (default: active-low, i.e. the chips are on while EN is low) |
| 1 | Reverse the output order within each chip (use if output 0 and 15 come out swapped) |
| 2 | Lamp test (all on for 1 s) at power-up |

`failsafe_ms`: if no SET_OUTPUTS/KEEPALIVE arrives for this long, the board turns all outputs
off (0 = never). `clock_khz`: requested shift clock; the board uses the nearest speed it can do
at or below it (lower is more reliable over long cables).

## Board → PC

| Type | Name | Payload |
|---|---|---|
| `0x81` | INFO | `protocol u8` (=1), `fw_major u8`, `fw_minor u8`, `mcu u8` (1 = ATmega328P (Nano/Uno), 2 = ATmega32U4 (Leonardo/Micro/Pro Micro)), `max_ports u8`, `max_chips u8`, `flags u8`, `failsafe_ms u16`, `clock_khz u16` (actual), `bcm_bits u8`, `refresh_hz u16`, `port_count u8`, `chips u8 × port_count` |
| `0x82` | CHAIN_STATUS | `port_count u8`, then per port `chips u8`: the number of chips found, `0xFE` = return line not connected, `0xFF` = no data came back (broken chain, or longer than the maximum) |
| `0x83` | ERROR | `code u8`, then ASCII text. Codes: 1 bad CRC, 2 unknown type, 3 bad length, 4 bad config |
| `0x84` | TEXT | ASCII text (diagnostics) |

## Output numbering

Outputs are numbered across the whole board: port 1's chips first, then port 2's, and so on.
Within a port, chip 0 is the one nearest the controller; each chip has outputs 0–15.

```
index = (chips on earlier ports × 16) + (chip position in its port × 16) + output (0–15)
```

## How the board drives the DM13A chips

All ports share the clock (DCK) and data (DAI) lines and the enable (EN) line; each port has
its own latch (LAT). The board shifts a port's data and latches it, then moves on to the next
port. Shifting port 2 also clocks junk into port 1's shift registers, but that never reaches
port 1's LEDs because port 1 isn't latched again until its own next update.

Brightness uses binary code modulation: for a `b`-bit brightness, the board shows `b` "bit
planes", each for twice as long as the last, around 150–400 times a second. `bcm_bits` (in INFO)
depends on how many chips are connected and the clock speed: about 6 bits (64 levels) for a
few chips, 4–5 bits for 16 chips. A brightness that is above 0 never rounds down to off.
