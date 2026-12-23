#!/bin/bash
# render-all.sh <scale> <samples> : every picture of the hall, packed into the game. Set MENU_ART first (see README.md).
# Scale 1 with 24 samples = final quality (half an hour to an hour).
cd "$(dirname "$0")"; export SHAPE=1; out=../../../unity/Assets/MTGFabric/Resources/Menu
for x in "entrance idle" "modes idle" "entrance single" "entrance multi" "modes commander" "modes overlord" "modes campaign" "commander commander" "overlord overlord" "campaign campaign" "empty idle"; do
  set -- $x "${@: -2}"; python temple.py $1 $2 "$3" "$4" 2>&1 | grep "^t-\|Error"
  case $1 in
    entrance|modes) [ $2 = idle ] && python pack_shape.py "$MENU_ART/shape/t-$1-idle.npz" $out/$1-idle || python pack_shape.py "$MENU_ART/shape/t-$1-$2-way.npz" $out/$1-$2-way;;
    *) python pack_shape.py "$MENU_ART/shape/t-$1-$2.npz" $out/gate-$1;;
  esac
done
