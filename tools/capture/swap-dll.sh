#!/bin/bash
# Puts our freshly compiled game code into the released build (keeps the original once as .orig).
M="$HOME/rel/full/MTG Fabric/MTG Fabric_Data/Managed"
[ -f "$M/MTGFabric.Runtime.dll.orig" ] || cp "$M/MTGFabric.Runtime.dll" "$M/MTGFabric.Runtime.dll.orig"
~/tools/compile.sh "$M/MTGFabric.Runtime.dll"
