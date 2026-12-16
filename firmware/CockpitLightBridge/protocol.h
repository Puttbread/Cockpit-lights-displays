// Board protocol helpers: COBS framing and CRC-16/CCITT-FALSE. See docs/protocol.md.
#pragma once
#include <stdint.h>
#ifdef __AVR__
#include <avr/pgmspace.h>
#define CLB_TABLE PROGMEM
#define CLB_READ_TABLE(t, i) pgm_read_word(&(t)[i])
#else
#define CLB_TABLE
#define CLB_READ_TABLE(t, i) ((t)[i])
#endif

namespace clb {

enum : uint8_t {
  MSG_HELLO = 0x01,
  MSG_CONFIG = 0x02,
  MSG_SET_OUTPUTS = 0x10,
  MSG_KEEPALIVE = 0x11,
  MSG_CHAIN_CHECK = 0x12,
  MSG_LAMP_TEST = 0x13,
  MSG_INFO = 0x81,
  MSG_CHAIN_STATUS = 0x82,
  MSG_ERROR = 0x83,
  MSG_TEXT = 0x84,
};

enum : uint8_t {
  ERR_BAD_CRC = 1,
  ERR_UNKNOWN_TYPE = 2,
  ERR_BAD_LENGTH = 3,
  ERR_BAD_CONFIG = 4,
};

// Nibble-table CRC: 4x faster than bit-by-bit, and the table is only 32 bytes.
static const uint16_t CRC16_NIBBLE[16] CLB_TABLE = {
  0x0000, 0x1021, 0x2042, 0x3063, 0x4084, 0x50A5, 0x60C6, 0x70E7,
  0x8108, 0x9129, 0xA14A, 0xB16B, 0xC18C, 0xD1AD, 0xE1CE, 0xF1EF,
};

inline uint16_t crc16Update(uint16_t crc, uint8_t b) {
  crc = (uint16_t)(crc << 4) ^ CLB_READ_TABLE(CRC16_NIBBLE, (uint8_t)((crc >> 12) ^ (b >> 4)));
  crc = (uint16_t)(crc << 4) ^ CLB_READ_TABLE(CRC16_NIBBLE, (uint8_t)((crc >> 12) ^ (b & 0x0F)));
  return crc;
}

inline uint16_t crc16(const uint8_t* data, uint16_t len) {
  uint16_t crc = 0xFFFF;
  for (uint16_t i = 0; i < len; i++) crc = crc16Update(crc, data[i]);
  return crc;
}

// Decodes a COBS block in place. Returns the decoded length, or -1 if malformed.
inline int16_t cobsDecodeInPlace(uint8_t* buf, uint16_t len) {
  uint16_t read = 0, write = 0;
  while (read < len) {
    uint8_t code = buf[read++];
    if (code == 0) return -1;
    for (uint8_t i = 1; i < code; i++) {
      if (read >= len) return -1;
      buf[write++] = buf[read++];
    }
    if (code != 0xFF && read < len) buf[write++] = 0;
  }
  return (int16_t)write;
}

// COBS-encodes src into dst (dst must hold len + len/254 + 1 bytes). Returns encoded length.
inline uint16_t cobsEncode(const uint8_t* src, uint16_t len, uint8_t* dst) {
  uint16_t codeIndex = 0, write = 1;
  uint8_t code = 1;
  for (uint16_t i = 0; i < len; i++) {
    if (src[i] == 0) {
      dst[codeIndex] = code;
      codeIndex = write++;
      code = 1;
    } else {
      dst[write++] = src[i];
      if (++code == 0xFF) {
        dst[codeIndex] = code;
        codeIndex = write++;
        code = 1;
      }
    }
  }
  dst[codeIndex] = code;
  return write;
}

}  // namespace clb
