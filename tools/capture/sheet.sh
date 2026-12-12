#!/bin/bash
# sheet.sh <name> <first-frame> <count> <step> [cols] [scale-width] -> ~/cap/<name>-<first>.png  (frames from /tmp/frames/<name>)
N=$1; F=$2; C=$3; S=$4; COLS=${5:-6}; W=${6:-533}
ffmpeg -loglevel error -y -start_number $F -i /tmp/frames/$N/f%06d.png -vf "select='not(mod(n\,$S))',scale=$W:-1,drawtext=text='%{eif\:n*$S+$F\:d}':x=5:y=5:fontsize=18:fontcolor=yellow:box=1:boxcolor=black" -frames:v $C -vsync 0 /tmp/sh_%03d.png
ROWS=$(( (C + COLS - 1) / COLS ))
ffmpeg -loglevel error -y -i /tmp/sh_%03d.png -vf "tile=${COLS}x${ROWS}" -frames:v 1 ~/cap/$N-$F.png; rm -f /tmp/sh_*.png
echo ~/cap/$N-$F.png
