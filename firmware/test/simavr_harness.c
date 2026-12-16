// Runs the real firmware (.elf for the ATmega328P / Nano) in the simavr AVR simulator, with a
// model of DM13A chains on each of the 4 ports, so the firmware can be tested without hardware.
//
// Controlled by line commands on stdin; replies on stdout, each command ending with "ok":
//   chain <port> <chips>       physical number of DM13A chips on a port (0-16)
//   return <port> <0|1>        is the port's chain-check return line wired? (default 0)
//   send <hex>                 queue bytes into the board's serial input
//   run <ms>                   simulate this many milliseconds
//   reset_stats                start a new brightness measurement
//   duty <port>                "duty <port> f0 f1 ...": fraction of time each output was on
//   latches <port>             "latches <port> n": latch pulses since reset_stats
//   enabled                    "enabled 0|1": is EN currently enabling the outputs
//   quit
// Bytes the board sends back are reported as "uart <hex>" before "ok".
//
// Build: gcc -O2 simavr_harness.c -I/usr/include/simavr -lsimavr -lelf -o simavr_harness

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>

#include "sim_avr.h"
#include "sim_elf.h"
#include "sim_irq.h"
#include "sim_cycle_timers.h"
#include "avr_uart.h"
#include "avr_spi.h"
#include "avr_ioport.h"

#define PORTS 4
#define MAX_BITS (16 * 16)

typedef struct {
  int chips;              // physical chain length
  int returnWired;
  uint8_t reg[MAX_BITS];  // shift register: reg[0] = first stage (DAI side)
  uint8_t out[MAX_BITS];  // latched outputs, index = chip * 16 + output
  double onCycles[MAX_BITS];
  long latches;
} Port;

static avr_t* avr;
static Port ports[PORTS];
static uint8_t txQueue[1 << 16];
static int txHead, txTail;
static int uartXon = 1;
static uint8_t rxBytes[1 << 16];
static int rxCount;
static int enPin = 1;         // PB1 level; firmware default is active-low
static int mosiPin, sckPin;
static avr_cycle_count_t lastAccount, statsStart;
static avr_irq_t* returnIrq[PORTS];

// Latch pins: port 1 D10 = PB2, port 2 D8 = PB0, port 3 D7 = PD7, port 4 D6 = PD6.
static const char latchPortLetter[PORTS] = { 'B', 'B', 'D', 'D' };
static const int latchBit[PORTS] = { 2, 0, 7, 6 };

static int outputsEnabled(void) { return enPin == 0; }

// Adds on-time for every lit output since the last change.
static void account(void) {
  avr_cycle_count_t now = avr->cycle;
  double dt = (double)(now - lastAccount);
  if (outputsEnabled()) {
    for (int p = 0; p < PORTS; p++)
      for (int i = 0; i < ports[p].chips * 16; i++)
        if (ports[p].out[i]) ports[p].onCycles[i] += dt;
  }
  lastAccount = now;
}

static void updateReturn(int p) {
  Port* port = &ports[p];
  int v = 1;  // INPUT_PULLUP when unwired
  if (port->returnWired) v = port->chips > 0 ? port->reg[port->chips * 16 - 1] : mosiPin;
  avr_raise_irq(returnIrq[p], v);
}

static void shiftBit(int bit) {
  for (int p = 0; p < PORTS; p++) {
    Port* port = &ports[p];
    int n = port->chips * 16;
    for (int i = n - 1; i > 0; i--) port->reg[i] = port->reg[i - 1];
    if (n > 0) port->reg[0] = (uint8_t)bit;
    updateReturn(p);
  }
}

static void spiOut(struct avr_irq_t* irq, uint32_t value, void* param) {
  (void)irq; (void)param;
  for (int b = 7; b >= 0; b--) shiftBit((value >> b) & 1);
}

static void latchChanged(struct avr_irq_t* irq, uint32_t value, void* param) {
  int p = (int)(intptr_t)param;
  if (value && !irq->value) {  // rising edge
    account();
    Port* port = &ports[p];
    memcpy(port->out, port->reg, sizeof(port->out));
    port->latches++;
  }
}

static void enChanged(struct avr_irq_t* irq, uint32_t value, void* param) {
  (void)irq; (void)param;
  account();
  enPin = value ? 1 : 0;
}

static void mosiChanged(struct avr_irq_t* irq, uint32_t value, void* param) {
  (void)irq; (void)param;
  mosiPin = value ? 1 : 0;
}

// Bit-banged clock (chain check): SPI hardware doesn't toggle the pin in simavr.
static void sckChanged(struct avr_irq_t* irq, uint32_t value, void* param) {
  (void)param;
  if (value && !irq->value && !sckPin) shiftBit(mosiPin);
  sckPin = value ? 1 : 0;
}

static void uartOut(struct avr_irq_t* irq, uint32_t value, void* param) {
  (void)irq; (void)param;
  if (rxCount < (int)sizeof(rxBytes)) rxBytes[rxCount++] = (uint8_t)value;
}

static void uartXonCb(struct avr_irq_t* irq, uint32_t value, void* param) { (void)irq; (void)value; (void)param; uartXon = 1; }
static void uartXoffCb(struct avr_irq_t* irq, uint32_t value, void* param) { (void)irq; (void)value; (void)param; uartXon = 0; }

// Feeds one queued byte at a time, at roughly the 250 kbaud byte rate.
static avr_cycle_count_t feedUart(struct avr_t* a, avr_cycle_count_t when, void* param) {
  (void)param;
  if (uartXon && txHead != txTail) {
    avr_raise_irq(avr_io_getirq(a, AVR_IOCTL_UART_GETIRQ('0'), UART_IRQ_INPUT), txQueue[txTail]);
    txTail = (txTail + 1) % (int)sizeof(txQueue);
  }
  return when + 640;  // 40 us at 16 MHz
}

static void runMs(double ms) {
  avr_cycle_count_t target = avr->cycle + (avr_cycle_count_t)(ms * 16000.0);
  while (avr->cycle < target) {
    int state = avr_run(avr);
    if (state == cpu_Done || state == cpu_Crashed) {
      printf("error cpu stopped (state %d)\n", state);
      return;
    }
  }
}

static void flushUart(void) {
  if (rxCount == 0) return;
  printf("uart ");
  for (int i = 0; i < rxCount; i++) printf("%02x", rxBytes[i]);
  printf("\n");
  rxCount = 0;
}

int main(int argc, char** argv) {
  if (argc < 2) {
    fprintf(stderr, "usage: %s firmware.elf\n", argv[0]);
    return 2;
  }
  elf_firmware_t fw;
  memset(&fw, 0, sizeof(fw));
  if (elf_read_firmware(argv[1], &fw) != 0) {
    fprintf(stderr, "cannot read %s\n", argv[1]);
    return 2;
  }
  avr = avr_make_mcu_by_name("atmega328p");
  if (!avr) return 2;
  avr_init(avr);
  avr->frequency = 16000000;
  avr->log = 0;
  avr_load_firmware(avr, &fw);

  uint32_t flags = 0;
  avr_ioctl(avr, AVR_IOCTL_UART_GET_FLAGS('0'), &flags);
  flags &= ~AVR_UART_FLAG_STDIO;
  avr_ioctl(avr, AVR_IOCTL_UART_SET_FLAGS('0'), &flags);
  avr_irq_register_notify(avr_io_getirq(avr, AVR_IOCTL_UART_GETIRQ('0'), UART_IRQ_OUTPUT), uartOut, NULL);
  avr_irq_register_notify(avr_io_getirq(avr, AVR_IOCTL_UART_GETIRQ('0'), UART_IRQ_OUT_XON), uartXonCb, NULL);
  avr_irq_register_notify(avr_io_getirq(avr, AVR_IOCTL_UART_GETIRQ('0'), UART_IRQ_OUT_XOFF), uartXoffCb, NULL);
  avr_cycle_timer_register(avr, 320, feedUart, NULL);

  avr_irq_register_notify(avr_io_getirq(avr, AVR_IOCTL_SPI_GETIRQ(0), SPI_IRQ_OUTPUT), spiOut, NULL);
  for (int p = 0; p < PORTS; p++) {
    avr_irq_register_notify(avr_io_getirq(avr, AVR_IOCTL_IOPORT_GETIRQ(latchPortLetter[p]), latchBit[p]),
                            latchChanged, (void*)(intptr_t)p);
    returnIrq[p] = avr_io_getirq(avr, AVR_IOCTL_IOPORT_GETIRQ('C'), p);  // A0-A3 = PC0-PC3
  }
  avr_irq_register_notify(avr_io_getirq(avr, AVR_IOCTL_IOPORT_GETIRQ('B'), 1), enChanged, NULL);   // EN  D9  = PB1
  avr_irq_register_notify(avr_io_getirq(avr, AVR_IOCTL_IOPORT_GETIRQ('B'), 3), mosiChanged, NULL); // DAI D11 = PB3
  avr_irq_register_notify(avr_io_getirq(avr, AVR_IOCTL_IOPORT_GETIRQ('B'), 5), sckChanged, NULL);  // DCK D13 = PB5
  for (int p = 0; p < PORTS; p++) updateReturn(p);

  char line[1 << 17];
  while (fgets(line, sizeof(line), stdin)) {
    char cmd[32] = { 0 };
    int a = 0, b = 0;
    double ms = 0;
    if (sscanf(line, "%31s", cmd) != 1) continue;

    if (!strcmp(cmd, "quit")) {
      break;
    } else if (!strcmp(cmd, "chain") && sscanf(line, "%*s %d %d", &a, &b) == 2 && a >= 0 && a < PORTS) {
      ports[a].chips = b < 0 ? 0 : b > 16 ? 16 : b;
      updateReturn(a);
    } else if (!strcmp(cmd, "return") && sscanf(line, "%*s %d %d", &a, &b) == 2 && a >= 0 && a < PORTS) {
      ports[a].returnWired = b;
      updateReturn(a);
    } else if (!strcmp(cmd, "send")) {
      const char* hex = line + 4;
      while (*hex == ' ') hex++;
      unsigned v;
      while (sscanf(hex, "%2x", &v) == 1) {
        txQueue[txHead] = (uint8_t)v;
        txHead = (txHead + 1) % (int)sizeof(txQueue);
        hex += 2;
      }
    } else if (!strcmp(cmd, "run") && sscanf(line, "%*s %lf", &ms) == 1) {
      runMs(ms);
    } else if (!strcmp(cmd, "reset_stats")) {
      account();
      statsStart = avr->cycle;
      for (int p = 0; p < PORTS; p++) {
        memset(ports[p].onCycles, 0, sizeof(ports[p].onCycles));
        ports[p].latches = 0;
      }
    } else if (!strcmp(cmd, "duty") && sscanf(line, "%*s %d", &a) == 1 && a >= 0 && a < PORTS) {
      account();
      double total = (double)(avr->cycle - statsStart);
      printf("duty %d", a);
      for (int i = 0; i < ports[a].chips * 16; i++) printf(" %.4f", total > 0 ? ports[a].onCycles[i] / total : 0.0);
      printf("\n");
    } else if (!strcmp(cmd, "latches") && sscanf(line, "%*s %d", &a) == 1 && a >= 0 && a < PORTS) {
      printf("latches %d %ld\n", a, ports[a].latches);
    } else if (!strcmp(cmd, "enabled")) {
      printf("enabled %d\n", outputsEnabled());
    } else {
      printf("error unknown command: %s", line);
    }
    flushUart();
    printf("ok\n");
    fflush(stdout);
  }
  return 0;
}
