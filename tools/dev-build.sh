#!/usr/bin/env bash
# Builds the Forge engine + our bridge WITHOUT Maven, using libraries from the
# system package manager. Used in Claude's cloud workspace (Maven Central is blocked there).
# On a normal PC, use Maven instead (see README).
#
# Usage (from the project root):  bash tools/dev-build.sh          # build bridge only
#                                 bash tools/dev-build.sh --engine # rebuild Forge engine too
set -euo pipefail
cd "$(dirname "$0")/.."

LIBS="/usr/share/java/guava.jar:/usr/share/java/commons-lang3.jar:/usr/share/java/commons-text.jar:/usr/share/java/commons-math3.jar:/usr/share/java/jgrapht-core.jar:/usr/share/java/gson.jar"
echo "$LIBS" > build/classpath.txt 2>/dev/null || { mkdir -p build; echo "$LIBS" > build/classpath.txt; }

if [[ "${1:-}" == "--engine" || ! -d build/engine-classes ]]; then
  echo "Compiling Forge engine (about 10-20 seconds)..."
  rm -rf build/engine-classes && mkdir -p build/engine-classes
  find tools/dev-stubs vendor/forge/forge-core/src/main/java vendor/forge/forge-game/src/main/java vendor/forge/forge-ai/src/main/java -name "*.java" \
    | grep -v -e "forge/util/RSSReader.java" -e "forge-ai/src/main/java/forge/ai/ComputerUtilCost.java" > build/sources.txt
  javac -nowarn -encoding UTF-8 --release 17 -proc:none -J-Xmx3g -cp "$LIBS" -d build/engine-classes @build/sources.txt
fi

echo "Compiling bridge..."
rm -rf build/bridge-classes && mkdir -p build/bridge-classes
javac -encoding UTF-8 --release 17 -cp "$LIBS:build/engine-classes" -d build/bridge-classes bridge/src/mtgbridge/*.java bridge/src/mtgbridge/experiments/*.java
echo "Build OK. Run with:  java -cp \"$LIBS:build/engine-classes:build/bridge-classes\" mtgbridge.<ClassName> ..."
