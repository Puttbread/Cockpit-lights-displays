// Cockpit Light Bridge - LED controller firmware
//
// Drives chains of DM13A 16-channel constant-current LED drivers from an Arduino Nano or
// Leonardo, with a brightness level per output, controlled from the Cockpit Light Bridge
// Windows app over USB serial. See docs/protocol.md and docs/wiring.md.
//
// Up to 4 ports. All ports share the clock (DCK), data (DAI) and enable (EN) lines; each
// port has its own latch (LAT). Each port can have a chain of DM13A chips (daughter boards).
//
// Brightness: binary code modulation (BCM). Each refresh shows one "bit plane" per brightness
// bit, each twice as long as the previous one. A port's next plane is shifted while the
// current one is showing, then latched, so every output's on-time is proportional to its level.

#include <Arduino.h>
#include <avr/eeprom.h>
#include <string.h>
#include "board_pins.h"
#include "protocol.h"

using namespace clb;

#define FW_MAJOR 1
#define FW_MINOR 0
#define PROTOCOL_VERSION 1

#define MAX_CHIPS 16                    // total over all ports (RAM limit on the Nano)
#define MAX_OUTPUTS (MAX_CHIPS * 16)
#define MAX_PAYLOAD 296
#define RX_BUFFER (MAX_PAYLOAD + 3 + 8)  // encoded packet incl. COBS overhead
#define TARGET_CYCLE_US 6500UL          // aim for a full refresh at least ~150 times a second
#define MIN_UNIT_US 40U                 // shortest bit plane
#define BAUD 250000UL                   // exact at 16 MHz; gives the Nano time to process big updates

#define FLAG_EN_ACTIVE_HIGH 0x01
#define FLAG_REVERSE_ORDER 0x02
#define FLAG_LAMP_TEST_AT_BOOT 0x04

struct Config {
  uint8_t flags;
  uint16_t failsafeMs;
  uint16_t clockKHz;
  uint8_t portCount;
  uint8_t chips[CLB_MAX_PORTS];
};

struct StoredConfig {
  uint8_t magic0, magic1, version;
  Config config;
  uint8_t checksum;
};

static Config cfg;
static uint8_t rawLevel[MAX_OUTPUTS];  // brightness from the PC, 0-255
// Bit planes, ready to shift out: planes[b] holds bit b of every output's quantised level,
// 8 outputs per byte, laid out so each byte can be sent as-is.
static uint8_t planes[8][MAX_OUTPUTS / 8];
#define PLANE_BLANK 0xFF
static uint8_t portFirstChip[CLB_MAX_PORTS];
static uint8_t totalChips;

static uint8_t bcmBits = 6;
static uint16_t unitUs = MIN_UNIT_US;
static uint16_t refreshHz;
static uint16_t actualKHz;
#ifdef CLB_DEBUG
static uint32_t debugShiftUs;
#endif

static volatile uint8_t* latchReg[CLB_MAX_PORTS];
static uint8_t latchMask[CLB_MAX_PORTS];

static uint8_t rxBuf[RX_BUFFER];
static uint16_t rxLen;
static bool rxOverflow;

static uint32_t lastHostMs;
static bool failsafeTripped;
static uint32_t lampTestUntilMs;
static uint8_t lampTestLevel;  // quantised
static bool lampTestActive;

// ---------------------------------------------------------------------------------------
// Configuration

static void defaultConfig() {
  cfg.flags = 0;
  cfg.failsafeMs = 3000;
  cfg.clockKHz = 2000;
  cfg.portCount = 1;
  memset(cfg.chips, 0, sizeof(cfg.chips));
  cfg.chips[0] = 1;
}

static uint8_t checksum(const Config& c) {
  const uint8_t* p = (const uint8_t*)&c;
  uint8_t sum = 0x5A;
  for (uint8_t i = 0; i < sizeof(Config); i++) sum = (uint8_t)((sum << 1) | (sum >> 7)) ^ p[i];
  return sum;
}

static bool validConfig(const Config& c) {
  if (c.portCount < 1 || c.portCount > CLB_MAX_PORTS || c.clockKHz == 0) return false;
  uint16_t total = 0;
  for (uint8_t i = 0; i < c.portCount; i++) total += c.chips[i];
  return total <= MAX_CHIPS;
}

static void loadConfig() {
  StoredConfig s;
  eeprom_read_block(&s, (const void*)0, sizeof(s));
  if (s.magic0 == 'C' && s.magic1 == 'L' && s.version == 1 && s.checksum == checksum(s.config) && validConfig(s.config)) {
    cfg = s.config;
  } else {
    defaultConfig();
  }
}

static void saveConfig() {
  StoredConfig s;
  s.magic0 = 'C';
  s.magic1 = 'L';
  s.version = 1;
  s.config = cfg;
  s.checksum = checksum(cfg);
  eeprom_update_block(&s, (void*)0, sizeof(s));
}

// ---------------------------------------------------------------------------------------
// Hardware: SPI, latch, enable

static void spiBegin() {
  pinMode(SS, OUTPUT);  // must be an output for SPI master mode (it's port 1's latch on a Nano)
  pinMode(MOSI, OUTPUT);
  pinMode(SCK, OUTPUT);
  // Dividers F_CPU/2 .. /128. Pick the fastest that doesn't exceed the requested clock.
  static const uint8_t spr[] = { 0, 0, 1, 1, 2, 2, 3 };
  static const uint8_t x2[] = { 1, 0, 1, 0, 1, 0, 0 };
  uint8_t idx = 0;
  uint32_t f = F_CPU / 2;
  while (idx < 6 && f / 1000 > cfg.clockKHz) {
    f /= 2;
    idx++;
  }
  actualKHz = (uint16_t)(f / 1000);
  SPCR = _BV(SPE) | _BV(MSTR) | spr[idx];  // mode 0, MSB first
  SPSR = x2[idx] ? _BV(SPI2X) : 0;
}

static void spiEnd() {
  SPCR = 0;
}

static bool spiPending;

static inline void spiPut(uint8_t b) {
  if (spiPending) {
    while (!(SPSR & _BV(SPIF))) {}
  }
  SPDR = b;
  spiPending = true;
}

static inline void spiFlush() {
  if (spiPending) {
    while (!(SPSR & _BV(SPIF))) {}
    spiPending = false;
  }
}

static inline void latch(uint8_t port) {
  *latchReg[port] |= latchMask[port];
  *latchReg[port] &= (uint8_t)~latchMask[port];
}

static void setEnabled(bool on) {
  bool activeHigh = cfg.flags & FLAG_EN_ACTIVE_HIGH;
  digitalWrite(ENABLE_PIN, on == activeHigh ? HIGH : LOW);
}

// Shifts one bit plane into a port's chain; the farthest chip's data goes first.
// Normal order sends output 15 first (it ends up at OUT15); reversed sends output 0 first.
// Each byte of planes[] already has its bits in sending order (see setLevel).
static void shiftPort(uint8_t port, uint8_t plane) {
  uint8_t chips = cfg.chips[port];
  if (chips == 0) return;
  bool reverse = cfg.flags & FLAG_REVERSE_ORDER;
  if (plane == PLANE_BLANK || lampTestActive) {
    uint8_t fill = (plane != PLANE_BLANK && (lampTestLevel >> plane) & 1) ? 0xFF : 0x00;
    for (uint8_t i = 0; i < chips * 2; i++) spiPut(fill);
  } else {
    const uint8_t* bytes = planes[plane] + (uint16_t)portFirstChip[port] * 2;
    for (int8_t c = chips - 1; c >= 0; c--) {
      // byte 2c holds outputs 0-7 of chip c, byte 2c+1 outputs 8-15
      if (!reverse) {
        spiPut(bytes[2 * c + 1]);
        spiPut(bytes[2 * c]);
      } else {
        spiPut(bytes[2 * c]);
        spiPut(bytes[2 * c + 1]);
      }
    }
  }
  spiFlush();
}

static uint8_t quantise(uint8_t v) {
  if (v == 0) return 0;
  uint8_t maxLevel = (uint8_t)((1 << bcmBits) - 1);
  uint16_t x = (uint16_t)v * maxLevel + 128;
  uint8_t l = (uint8_t)((x + (x >> 8)) >> 8);  // = round(v * maxLevel / 255), without a slow division
  return l ? l : 1;  // anything above 0 stays visibly on
}

// Stores an output's quantised level in the bit planes. Normal order: output 7 (or 15) in
// bit 7, since it's sent first; reversed: output 0 (or 8) in bit 7.
static void setLevel(uint16_t index, uint8_t q) {
  uint8_t byteIndex = (uint8_t)(index >> 3);
  uint8_t bit = (cfg.flags & FLAG_REVERSE_ORDER) ? (uint8_t)(7 - (index & 7)) : (uint8_t)(index & 7);
  uint8_t m = (uint8_t)(1 << bit);
  uint8_t notM = (uint8_t)~m;
  uint8_t* cell = &planes[0][byteIndex];
  for (uint8_t b = 0; b < bcmBits; b++, cell += MAX_OUTPUTS / 8, q >>= 1) {
    if (q & 1) *cell |= m;
    else *cell &= notM;
  }
}

static void requantise() {
  memset(planes, 0, sizeof(planes));
  for (uint16_t i = 0; i < MAX_OUTPUTS; i++) setLevel(i, quantise(rawLevel[i]));
}

// Works out how many brightness bits fit in the target refresh time for this many chips.
static void computeTiming() {
  totalChips = 0;
  for (uint8_t p = 0; p < CLB_MAX_PORTS; p++) {
    portFirstChip[p] = totalChips;
    if (p < cfg.portCount) totalChips += cfg.chips[p];
    else cfg.chips[p] = 0;
  }

  // Time shifting every port (without latching, so the LEDs don't change).
  uint32_t t0 = micros();
  for (uint8_t i = 0; i < 4; i++)
    for (uint8_t p = 0; p < cfg.portCount; p++) shiftPort(p, 0);
  uint32_t shiftUs = (micros() - t0) / 4;
#ifdef CLB_DEBUG
  debugShiftUs = shiftUs;
#endif

  uint32_t unit = shiftUs + 20;  // + latching and serial handling headroom
  if (unit < MIN_UNIT_US) unit = MIN_UNIT_US;
  uint8_t bits = 8;
  while (bits > 1 && unit * ((1UL << bits) - 1) > TARGET_CYCLE_US) bits--;
  bcmBits = bits;
  unitUs = (uint16_t)unit;
  refreshHz = (uint16_t)(1000000UL / (unit * ((1UL << bits) - 1)));
  requantise();
  lampTestLevel = quantise(255);
}

static void blankAll() {
  for (uint8_t p = 0; p < cfg.portCount; p++) {
    shiftPort(p, PLANE_BLANK);
    latch(p);
  }
}

static void applyConfig() {
  spiBegin();
  computeTiming();
}

// ---------------------------------------------------------------------------------------
// Sending

static void sendPacket(uint8_t type, const uint8_t* payload, uint16_t len) {
  static uint8_t raw[48];
  static uint8_t enc[52];
  if (len > sizeof(raw) - 3) len = sizeof(raw) - 3;
  raw[0] = type;
  memcpy(raw + 1, payload, len);
  uint16_t crc = crc16(raw, len + 1);
  raw[len + 1] = (uint8_t)crc;
  raw[len + 2] = (uint8_t)(crc >> 8);
  uint16_t n = cobsEncode(raw, len + 3, enc);
  enc[n++] = 0;
  Serial.write(enc, n);
}

static void sendInfo() {
  uint8_t p[15 + CLB_MAX_PORTS];
  p[0] = PROTOCOL_VERSION;
  p[1] = FW_MAJOR;
  p[2] = FW_MINOR;
  p[3] = CLB_MCU_ID;
  p[4] = CLB_MAX_PORTS;
  p[5] = MAX_CHIPS;
  p[6] = cfg.flags;
  p[7] = (uint8_t)cfg.failsafeMs;
  p[8] = (uint8_t)(cfg.failsafeMs >> 8);
  p[9] = (uint8_t)actualKHz;
  p[10] = (uint8_t)(actualKHz >> 8);
  p[11] = bcmBits;
  p[12] = (uint8_t)refreshHz;
  p[13] = (uint8_t)(refreshHz >> 8);
  p[14] = cfg.portCount;
  for (uint8_t i = 0; i < cfg.portCount; i++) p[15 + i] = cfg.chips[i];
  sendPacket(MSG_INFO, p, 15 + cfg.portCount);
}

static void sendError(uint8_t code, const char* text) {
  uint8_t p[40];
  p[0] = code;
  uint8_t n = (uint8_t)strlen(text);
  if (n > sizeof(p) - 1) n = sizeof(p) - 1;
  memcpy(p + 1, text, n);
  sendPacket(MSG_ERROR, p, n + 1);
}

// ---------------------------------------------------------------------------------------
// Chain check: shift a single 1 through each port's chain (bit-banged) and count the clocks
// until it comes back on the port's return line.

static void clockBit(bool v) {
  digitalWrite(MOSI, v ? HIGH : LOW);
  digitalWrite(SCK, HIGH);
  digitalWrite(SCK, LOW);
}

static uint8_t chainCheckPort(uint8_t port) {
  const uint16_t maxBits = MAX_CHIPS * 16 + 16;
  uint8_t pin = RETURN_PINS[port];
  for (uint16_t i = 0; i < maxBits; i++) clockBit(false);
  if (digitalRead(pin)) return 0xFE;  // still high after shifting zeros: nothing connected
  clockBit(true);
  for (uint16_t count = 0; count < maxBits; count++) {
    if (digitalRead(pin)) return (uint8_t)((count + 1 + 8) / 16);
    clockBit(false);
  }
  return 0xFF;
}

static void chainCheck() {
  uint8_t p[1 + CLB_MAX_PORTS];
  spiEnd();
  digitalWrite(SCK, LOW);
  p[0] = cfg.portCount;
  for (uint8_t i = 0; i < cfg.portCount; i++) p[1 + i] = chainCheckPort(i);
  digitalWrite(MOSI, LOW);
  spiBegin();
  sendPacket(MSG_CHAIN_STATUS, p, 1 + cfg.portCount);
}

// ---------------------------------------------------------------------------------------
// Receiving

static void handlePacket(uint8_t* pkt, uint16_t len) {
  if (len < 3) return;
  uint16_t bodyLen = len - 2;
  uint16_t crc = (uint16_t)pkt[bodyLen] | ((uint16_t)pkt[bodyLen + 1] << 8);
  if (crc != crc16(pkt, bodyLen)) {
    sendError(ERR_BAD_CRC, "bad crc");
    return;
  }
  uint8_t type = pkt[0];
  uint8_t* p = pkt + 1;
  uint16_t n = bodyLen - 1;

  switch (type) {
    case MSG_HELLO:
      sendInfo();
#ifdef CLB_DEBUG
      {
        char t[32];
        snprintf(t, sizeof(t), "shift %lu unit %u", (unsigned long)debugShiftUs, unitUs);
        sendPacket(MSG_TEXT, (const uint8_t*)t, strlen(t));
      }
#endif
      break;

    case MSG_CONFIG: {
      if (n < 6 || n < 6u + p[5]) {
        sendError(ERR_BAD_LENGTH, "config length");
        break;
      }
      Config c;
      memset(&c, 0, sizeof(c));
      c.flags = p[0];
      c.failsafeMs = (uint16_t)p[1] | ((uint16_t)p[2] << 8);
      c.clockKHz = (uint16_t)p[3] | ((uint16_t)p[4] << 8);
      c.portCount = p[5];
      for (uint8_t i = 0; i < c.portCount && i < CLB_MAX_PORTS; i++) c.chips[i] = p[6 + i];
      if (!validConfig(c)) {
        sendError(ERR_BAD_CONFIG, "max 4 ports, 16 chips");
      } else {
        setEnabled(false);
        cfg = c;
        saveConfig();
        applyConfig();
        blankAll();
        setEnabled(true);
      }
      sendInfo();
      break;
    }

    case MSG_SET_OUTPUTS: {
      if (n < 2) {
        sendError(ERR_BAD_LENGTH, "set length");
        break;
      }
      uint16_t start = (uint16_t)p[0] | ((uint16_t)p[1] << 8);
      for (uint16_t i = 2; i < n; i++) {
        uint16_t idx = start + i - 2;
        if (idx >= MAX_OUTPUTS) break;
        if (rawLevel[idx] == p[i]) continue;  // most outputs don't change between updates
        rawLevel[idx] = p[i];
        setLevel(idx, quantise(p[i]));
      }
      lastHostMs = millis();
      failsafeTripped = false;
      break;
    }

    case MSG_KEEPALIVE:
      lastHostMs = millis();
      break;

    case MSG_CHAIN_CHECK:
      chainCheck();
      break;

    case MSG_LAMP_TEST:
      if (n < 3) {
        sendError(ERR_BAD_LENGTH, "lamp test length");
        break;
      }
      lampTestLevel = quantise(p[2]);
      lampTestUntilMs = millis() + ((uint16_t)p[0] | ((uint16_t)p[1] << 8));
      lampTestActive = true;
      break;

    default:
      sendError(ERR_UNKNOWN_TYPE, "unknown type");
      break;
  }
}

static void serviceSerial() {
  int avail = Serial.available();
  while (avail-- > 0) {
    uint8_t b = (uint8_t)Serial.read();
    if (b != 0) {
      if (rxLen < RX_BUFFER) rxBuf[rxLen++] = b;
      else rxOverflow = true;
      continue;
    }
    if (rxLen > 0 && !rxOverflow) {
      int16_t len = cobsDecodeInPlace(rxBuf, rxLen);
      if (len >= 3) handlePacket(rxBuf, (uint16_t)len);
      else sendError(ERR_BAD_CRC, "bad framing");
    } else if (rxOverflow) {
      sendError(ERR_BAD_LENGTH, "packet too long");
    }
    rxLen = 0;
    rxOverflow = false;
  }
}

static void serviceTimers() {
  uint32_t now = millis();
  if (lampTestActive && (int32_t)(now - lampTestUntilMs) >= 0) lampTestActive = false;
  if (cfg.failsafeMs && !failsafeTripped && now - lastHostMs > cfg.failsafeMs) {
    failsafeTripped = true;
    memset(rawLevel, 0, sizeof(rawLevel));
    memset(planes, 0, sizeof(planes));
  }
}

// ---------------------------------------------------------------------------------------

void setup() {
  pinMode(ENABLE_PIN, OUTPUT);
  loadConfig();
  setEnabled(false);

  for (uint8_t p = 0; p < CLB_MAX_PORTS; p++) {
    pinMode(LATCH_PINS[p], OUTPUT);
    digitalWrite(LATCH_PINS[p], LOW);
    latchReg[p] = portOutputRegister(digitalPinToPort(LATCH_PINS[p]));
    latchMask[p] = digitalPinToBitMask(LATCH_PINS[p]);
    pinMode(RETURN_PINS[p], INPUT_PULLUP);
  }

  Serial.begin(BAUD);
  applyConfig();
  blankAll();
  setEnabled(true);

  if (cfg.flags & FLAG_LAMP_TEST_AT_BOOT) {
    lampTestLevel = quantise(255);
    lampTestUntilMs = millis() + 1000;
    lampTestActive = true;
  }
  lastHostMs = millis();
}

void loop() {
  for (uint8_t b = 0; b < bcmBits; b++) {
    uint32_t t0 = micros();
    for (uint8_t p = 0; p < cfg.portCount; p++) {
      shiftPort(p, b);
      latch(p);
    }
    uint32_t duration = (uint32_t)unitUs << b;
    do {
      serviceSerial();
      serviceTimers();
    } while (micros() - t0 < duration);
  }
}
