// Pin assignments. Same Arduino pin numbers on the Nano/Uno (ATmega328P) and the
// Leonardo/Micro/Pro Micro (ATmega32U4), except the shared clock and data lines, which are
// the hardware SPI pins:
//   Nano:     DCK (clock) = D13, DAI (data) = D11
//   Leonardo: DCK (clock) = ICSP pin 3 (SCK), DAI (data) = ICSP pin 4 (MOSI)
//             (on a Micro / Pro Micro these are labelled SCK / MO(SI): 15 and 16)
#pragma once
#include <Arduino.h>

#if defined(__AVR_ATmega328P__) || defined(__AVR_ATmega328__) || defined(__AVR_ATmega168__)
  #define CLB_MCU_ID 1
#elif defined(__AVR_ATmega32U4__)
  #define CLB_MCU_ID 2
#else
  #define CLB_MCU_ID 0
#endif

#define CLB_MAX_PORTS 4

// LAT (latch) for ports 1-4.
static const uint8_t LATCH_PINS[CLB_MAX_PORTS] = { 10, 8, 7, 6 };

// Optional chain-check return line for ports 1-4: wire the last chip's DAO back here.
static const uint8_t RETURN_PINS[CLB_MAX_PORTS] = { A0, A1, A2, A3 };

// EN (output enable), shared by all ports.
static const uint8_t ENABLE_PIN = 9;
