#!/usr/bin/env bash
# Runs hardware/generator/build.py with KiCad 9's Python.
#   - If kicad-cli 9 is installed (or in the kicad/kicad:9.0 container), runs directly.
#   - Otherwise set KICAD9_ROOT to an unpacked kicad/kicad:9.0 image (root needed for chroot).
set -euo pipefail
HW=$(realpath "$(dirname "$0")/..")
if [ -z "${KICAD9_ROOT:-}" ]; then
  exec python3 "$HW/generator/build.py" "$@"
fi
W="$KICAD9_ROOT/work/hardware"
mkdir -p "$W"
for d in generator library boards build fab; do
  mkdir -p "$HW/$d"; rm -rf "${W:?}/$d"; cp -a "$HW/$d" "$W/$d"
done
set +e
env -i PATH=/usr/sbin:/usr/bin:/sbin:/bin HOME=/root LANG=C.UTF-8 chroot "$KICAD9_ROOT" \
  python3 /work/hardware/generator/build.py "$@"
rc=$?
set -e
for d in library boards build fab; do rm -rf "${HW:?}/$d"; cp -a "$W/$d" "$HW/$d"; done
find "$HW/generator" -name __pycache__ -prune -exec rm -rf {} + 2>/dev/null || true
exit $rc
