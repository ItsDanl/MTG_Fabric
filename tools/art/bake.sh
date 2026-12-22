#!/bin/bash
# bake.sh [beauty]: renders the sculpted combat marks with Edge, off screen and with a throwaway profile, into out/.
# Without "beauty" it bakes the two texture passes per mark into unity/.../Resources/Fx (raw PNG bytes).
D="$(cd "$(dirname "$0")" && pwd -W)"; P="$(cygpath -m "$TEMP")/mtgfabric-mock-profile"; R="$D/../../unity/Assets/MTGFabric/Resources/Fx"; mkdir -p "$D/out"
for o in attack block; do for p in ${1:-a b}; do
"/c/Program Files (x86)/Microsoft/Edge/Application/msedge.exe" --headless=new --use-angle=swiftshader --enable-unsafe-swiftshader --mute-audio --no-first-run --user-data-dir="$P" --force-color-profile=srgb --hide-scrollbars --window-size=1024,448 --force-device-scale-factor=1 --virtual-time-budget=20000 --screenshot="$D/out/$o-$p.png" "file:///$D/combat-marks.html#$o,$p" >/dev/null 2>&1
[ "$p" = beauty ] || cp "$D/out/$o-$p.png" "$R/mark-$o-$p.bytes"
done; done; ls -la "$D/out"
