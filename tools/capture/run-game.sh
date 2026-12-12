#!/bin/bash
# Starts the released game (with our freshly compiled DLL if present) under Wine on Xvfb :99.
pgrep Xvfb >/dev/null || (Xvfb :99 -screen 0 1600x900x24 >/tmp/xvfb.log 2>&1 &) ; sleep 1
cd "$HOME/rel/full/MTG Fabric"
exec env -i HOME=$HOME PATH=/usr/bin:/bin DISPLAY=:99 WINEDEBUG=-all $EXTRA_ENV wine "MTG Fabric.exe" -screen-width ${W:-1280} -screen-height ${H:-720} -screen-fullscreen 0 "$@"
