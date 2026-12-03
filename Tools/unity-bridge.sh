#!/usr/bin/env bash
# Send a command to the open Unity editor through DevBridge and wait for the reply.
# Example: ./Tools/unity-bridge.sh refresh   |   ./Tools/unity-bridge.sh tests
set -euo pipefail
cd "$(dirname "$0")/.."
DIR=Temp/DevBridge
TIMEOUT=${BRIDGE_TIMEOUT:-120}
mkdir -p "$DIR"
ID=$(date +%s)$RANDOM
echo "$ID $*" > "$DIR/cmd"
for ((i = 0; i < TIMEOUT * 2; i++)); do
  if [[ -f "$DIR/result-$ID.txt" ]]; then
    cat "$DIR/result-$ID.txt"
    rm -f "$DIR/result-$ID.txt"
    exit 0
  fi
  sleep 0.5
done
echo "timeout: the editor did not reply in ${TIMEOUT}s (is Unity open? compiling?)" >&2
exit 1
