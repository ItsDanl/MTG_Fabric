#!/bin/bash
# render-all.sh <scale> <samples> : every picture of the hall. Set MENU_ART first (see README.md). Scale 1 with 16 samples = final quality.
cd "$(dirname "$0")"
for x in "entrance idle" "entrance single" "commander commander" "modes idle" "modes commander" "modes overlord" "modes campaign" "entrance multi" "overlord overlord" "campaign campaign" "empty idle"; do
  python temple.py $x "$1" "$2" 2>&1 | grep "^t-\|Error"
done
