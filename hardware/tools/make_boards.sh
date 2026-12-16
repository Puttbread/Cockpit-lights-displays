#!/usr/bin/env bash
# Regenerates boards from hardware/generator: schematic → placement → autorouting
# (Freerouting) → ground pours → ERC/DRC → fabrication files.
#   hardware/tools/make_boards.sh [board ...]       (default: all boards)
# Needs KiCad 9 (see kicad.sh) and Java 25 + freerouting.jar (FREEROUTING_JAR, JAVA).
set -euo pipefail
HW=$(realpath "$(dirname "$0")/..")
K="$HW/tools/kicad.sh"
JAVA=${JAVA:-java}
JAR=${FREEROUTING_JAR:-/opt/freerouting/freerouting.jar}
BOARDS=("$@")
[ ${#BOARDS[@]} -eq 0 ] && BOARDS=(clb-led16-dip clb-led16-soic clb-carrier-nano)
for b in "${BOARDS[@]}"; do
  "$K" schematic "$b"
  "$K" place "$b"
  echo "== route $b (Freerouting)"
  "$JAVA" -jar "$JAR" -de "$HW/build/$b/$b.dsn" -do "$HW/build/$b/$b.ses" -mp ${ROUTE_PASSES:-100} \
    > "$HW/build/$b/freerouting.log" 2>&1 || { tail -20 "$HW/build/$b/freerouting.log"; exit 1; }
  grep -E "INFO.*(completed|unrouted|Auto-routing|optimiz)" "$HW/build/$b/freerouting.log" | tail -3 || true
  "$K" finish "$b"
  "$K" check "$b"
  "$K" fab "$b"
done
"$K" blocks
