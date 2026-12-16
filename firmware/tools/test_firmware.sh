#!/usr/bin/env bash
# Builds the firmware and the simavr test harness, then runs the firmware tests: the real
# Nano firmware running in the simavr AVR simulator, driven by the app's C# protocol code.
#
# Needs (Debian/Ubuntu): gcc, make, git, gcc-avr, avr-libc, binutils-avr, libelf-dev, pkg-config, .NET 8 SDK
#   firmware/tools/test_firmware.sh [work dir]
set -euo pipefail
ROOT=$(realpath "$(dirname "$0")/../..")
WORK=$(realpath -m "${1:-$ROOT/artifacts/firmware-test}")
SIMAVR_COMMIT=13d4ed32433ad7a37bb757b7e0f7dbb5373396c0   # simavr 1.6 has fixed 100 us SPI timing; newer is accurate
ARDUINO_CORE_COMMIT=11b9130371e8447920edb65a75706a6c951e51fc
mkdir -p "$WORK"

fetch() {  # fetch <url> <dir> <commit>
  if [ ! -d "$2/.git" ]; then git clone -q "$1" "$2"; fi
  git -C "$2" fetch -q --depth 1 origin "$3" 2>/dev/null || true
  git -C "$2" checkout -q "$3"
}
fetch https://github.com/arduino/ArduinoCore-avr.git "$WORK/ArduinoCore-avr" "$ARDUINO_CORE_COMMIT"
fetch https://github.com/buserror/simavr.git "$WORK/simavr" "$SIMAVR_COMMIT"
git -C "$WORK/simavr" tag -f v1.7-pinned >/dev/null  # simavr's makefile needs a tag for its version string

"$ROOT/firmware/tools/build_avr.sh" "$WORK/ArduinoCore-avr" "$WORK/build"

make -s -C "$WORK/simavr/simavr" libsimavr RELEASE=1 >/dev/null
OBJ=$(ls -d "$WORK"/simavr/simavr/obj-*)
gcc -O2 -Wall "$ROOT/firmware/test/simavr_harness.c" -I"$WORK/simavr/simavr/sim" -I"$OBJ" \
  "$OBJ/libsimavr.a" -lelf -o "$WORK/simavr_harness"

export CLB_SIMAVR_HARNESS="$WORK/simavr_harness"
export CLB_FIRMWARE_ELF="$WORK/build/nano/CockpitLightBridge.elf"
dotnet test "$ROOT/tests/CockpitLightBridge.Firmware.Tests"
