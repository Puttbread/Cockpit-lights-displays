#!/usr/bin/env bash
# Compiles the firmware for the Nano and the Leonardo with avr-gcc against the Arduino AVR
# core, without the Arduino IDE (used for automated checks; normal users just open the
# sketch in the Arduino IDE and press Upload).
#
#   firmware/tools/build_avr.sh <path to ArduinoCore-avr checkout> <output dir>
set -euo pipefail
CORE_ROOT=$(realpath "$1")
OUT=$(realpath -m "$2")
SKETCH_DIR=$(realpath "$(dirname "$0")/../CockpitLightBridge")
mkdir -p "$OUT"

build() {
  local board=$1 mcu=$2 variant=$3; shift 3
  local defs=("-DF_CPU=16000000L" "-DARDUINO=10819" "-DARDUINO_ARCH_AVR" "$@")
  local dir="$OUT/$board"
  rm -rf "$dir"; mkdir -p "$dir/core"
  local inc=(-I"$CORE_ROOT/cores/arduino" -I"$CORE_ROOT/variants/$variant" -I"$SKETCH_DIR")
  local cflags=(-mmcu="$mcu" -Os -g -ffunction-sections -fdata-sections -MMD "${defs[@]}" "${inc[@]}")
  for f in "$CORE_ROOT"/cores/arduino/*.c; do
    avr-gcc -c -std=gnu11 "${cflags[@]}" "$f" -o "$dir/core/$(basename "$f").o"
  done
  for f in "$CORE_ROOT"/cores/arduino/*.cpp; do
    avr-g++ -c -std=gnu++11 -fno-exceptions -fno-threadsafe-statics "${cflags[@]}" "$f" -o "$dir/core/$(basename "$f").o"
  done
  avr-gcc -c -x assembler-with-cpp "${cflags[@]}" "$CORE_ROOT/cores/arduino/wiring_pulse.S" -o "$dir/core/wiring_pulse.S.o"
  avr-g++ -c -std=gnu++11 -fno-exceptions -fno-threadsafe-statics -Wall -Wextra "${cflags[@]}" -x c++ \
    "$SKETCH_DIR/CockpitLightBridge.ino" -o "$dir/sketch.o"
  avr-gcc -mmcu="$mcu" -Os -Wl,--gc-sections -o "$dir/CockpitLightBridge.elf" "$dir/sketch.o" "$dir"/core/*.o -lm
  avr-objcopy -O ihex -R .eeprom "$dir/CockpitLightBridge.elf" "$dir/CockpitLightBridge.hex"
  echo "== $board"
  avr-size -C --mcu="$mcu" "$dir/CockpitLightBridge.elf" | grep -E "Program|Data"
}

build nano atmega328p standard -DARDUINO_AVR_NANO
build leonardo atmega32u4 leonardo -DARDUINO_AVR_LEONARDO -DUSB_VID=0x2341 -DUSB_PID=0x8036 \
  '-DUSB_MANUFACTURER="Unknown"' '-DUSB_PRODUCT="Arduino Leonardo"'
