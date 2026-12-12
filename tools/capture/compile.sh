#!/bin/bash
# Compiles MTGFabric.Runtime.dll with Unity's own Roslyn against the released player's assemblies.
set -e
M="$HOME/rel/full/MTG Fabric/MTG Fabric_Data/Managed"
SRC=/home/user/MTG_Fabric/unity/Assets/MTGFabric/Scripts/Runtime
OUT=${1:-$HOME/build/MTGFabric.Runtime.dll}
mkdir -p "$(dirname "$OUT")"
refs=()
for f in "$M"/*.dll; do b=$(basename "$f"); [[ $b == MTGFabric.Runtime.dll || $b == MCPForUnity* ]] && continue; refs+=("-r:$f"); done
find "$SRC" -name '*.cs' > /tmp/srcs.txt
DOTNET_ROOT=$HOME/unityc/NetCoreRuntime $HOME/unityc/NetCoreRuntime/dotnet $HOME/unityc/DotNetSdkRoslyn/csc.dll \
  -nologo -nostdlib -noconfig -target:library -langversion:9.0 -optimize+ -deterministic -nowarn:0169,0649,0414,0618,0067 \
  -define:UNITY_STANDALONE_WIN\;UNITY_STANDALONE\;UNITY_6000_3_OR_NEWER\;ENABLE_MONO\;NET_4_6\;NET_STANDARD_2_0 \
  -out:"$OUT" "${refs[@]}" @/tmp/srcs.txt
echo "OK $OUT"
