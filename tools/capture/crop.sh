#!/bin/bash
# crop.sh <name> <first> <count> <step> <x> <y> <w> <h> [cols] -> sheet of cropped frames
N=$1; F=$2; C=$3; S=$4; X=$5; Y=$6; CW=$7; CH=$8; COLS=${9:-6}
ffmpeg -loglevel error -y -start_number $F -i /tmp/frames/$N/f%06d.png -vf "select='not(mod(n\,$S))',crop=$CW:$CH:$X:$Y,drawtext=text='%{eif\:n*$S+$F\:d}':x=5:y=5:fontsize=18:fontcolor=yellow:box=1:boxcolor=black" -frames:v $C -vsync 0 /tmp/sh_%03d.png
ROWS=$(( (C + COLS - 1) / COLS ))
ffmpeg -loglevel error -y -i /tmp/sh_%03d.png -vf "tile=${COLS}x${ROWS}" -frames:v 1 ~/cap/$N-c$F.png; rm -f /tmp/sh_*.png
echo ~/cap/$N-c$F.png
