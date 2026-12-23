#!/bin/bash
# Runs Blender with a hard memory cap and low priority, one at a time (four at once ran a 16 GB laptop out of memory).
exec flock /tmp/dct-blender.lock systemd-run --user --scope -q -p MemoryMax=3500M -p MemorySwapMax=0 nice -n 10 blender-5.3 -b -t 6 "$@"
