#!/bin/bash
# Usage: showcase.sh <name> <seconds> [board-file|game] [my-deck] [ai-deck]   (paths without spaces)
# Starts Forge (Linux Java) + the game (Wine, autopilot) and records the screen to ~/cap/<name>.mp4
NAME=$1; SECS=${2:-90}; BOARD=${3:-game}
R="$HOME/rel/full/MTG Fabric"
MY=${4:-$R/engine/bridge/test-decks/green-omnath.txt}; AI=${5:-$R/engine/bridge/test-decks/eldrazi-kozilek.txt}
pkill -f "MTG Fabric.exe"; pkill -f HumanGameServer; sleep 1
PORT=$((20000 + RANDOM % 20000))
B=null; WB=game
if [ "$BOARD" != game ]; then B="\"$BOARD\""; WB="Z:${BOARD//\//\\\\}"; fi
cat > /tmp/sc-game.json <<J
{"mode":"Commander","turns":"normal","dev":true,"board":$B,
 "seats":[{"deck":"$MY","human":true,"team":0,"emblems":[],"battlefield":[]},
          {"deck":"$AI","human":false,"team":0,"name":"Test opponent","emblems":[],"battlefield":[]}]}
J
cd "$R/engine"
/usr/lib/jvm/java-21-openjdk-amd64/bin/java -Xmx3g -Dfile.encoding=UTF-8 -cp bridge/target/mtg-bridge.jar \
  mtgbridge.human.HumanGameServer "$R/engine/build/forge-gui" --port $PORT --config /tmp/sc-game.json > /tmp/forge.log 2>&1 &
for i in $(seq 1 120); do grep -q READY /tmp/forge.log && break; sleep 1; done
grep -q READY /tmp/forge.log || { echo "Forge did not start"; tail /tmp/forge.log; exit 1; }
FR=/tmp/frames/$NAME; rm -rf $FR; mkdir -p $FR ~/cap
EXTRA_ENV="MTGFABRIC_CAPTURE=Z:\\tmp\\frames\\$NAME MTGFABRIC_SHOWCASE=$WB MTGFABRIC_SERVER_PORT=$PORT ${THINK:+MTGFABRIC_THINK=$THINK}" ~/tools/run-game.sh > /tmp/game.log 2>&1 &
(sleep 20; DISPLAY=:99 xdotool mousemove 1250 40) &
sleep $SECS
pkill -f "MTG Fabric.exe"; pkill -f HumanGameServer
ffmpeg -loglevel error -y -framerate 30 -i $FR/f%06d.png -c:v libx264 -preset fast -crf 20 -pix_fmt yuv420p ~/cap/$NAME.mp4
echo "recorded ~/cap/$NAME.mp4 ($(ls $FR | wc -l) frames)"
