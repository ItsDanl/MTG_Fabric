#!/usr/bin/env bash
# Compiles the Unity runtime scripts (unity/Assets/MTGFabric/Scripts/Runtime) with Unity's bundled C# compiler,
# against Unity's assemblies, without opening the project. Works while the Unity Editor has the project open.
# Usage (Git Bash, from the repo root): bash tools/check-compile.sh
set -euo pipefail
cd "$(dirname "$0")/.."
U="${UNITY_DATA:-/d/Unity/6000.3.2f1/Editor/Data}"
LIB=unity/Library
NEWTONSOFT=$(find "$LIB/PackageCache" -path "*newtonsoft-json*/Runtime/AOT/Newtonsoft.Json.dll" | head -1)
OUT=$(mktemp -d)

refs=("$U/NetStandard/ref/2.1.0/netstandard.dll" "$NEWTONSOFT"
      "$LIB/ScriptAssemblies/UnityEngine.UI.dll" "$LIB/ScriptAssemblies/Unity.TextMeshPro.dll")
for f in "$U"/Managed/UnityEngine/UnityEngine*.dll; do refs+=("$f"); done

args=(-nologo -noconfig -target:library -langversion:9.0 -nowarn:1701,1702 -out:"$OUT/check.dll")
for r in "${refs[@]}"; do args+=(-r:"$r"); done
mapfile -t sources < <(find unity/Assets/MTGFabric/Scripts/Runtime -name "*.cs")

"$U/NetCoreRuntime/dotnet.exe" "$U/DotNetSdkRoslyn/csc.dll" "${args[@]}" "${sources[@]}" | grep -E "error|warning CS0(16[2-9]|219)" || true
rm -rf "$OUT"
echo "compile check done"
