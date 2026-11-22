#!/usr/bin/env bash
# Compile check of all project scripts against the DLLs of the installed Unity version (no editor).
set -uo pipefail
cd "$(dirname "$0")/UnityCompileCheck"
UNITY_VERSION=$(sed -n 's/^m_EditorVersion: //p' ../../ProjectSettings/ProjectVersion.txt)
export UNITY_CONTENTS="/Applications/Unity/Hub/Editor/${UNITY_VERSION}/Unity.app/Contents"
DOTNET="$UNITY_CONTENTS/Resources/Scripting/DotNetSdk/dotnet"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
OUT=$("$DOTNET" build -v quiet -nologo 2>&1)
STATUS=$?
ERRORS=$(echo "$OUT" | grep -E ": error " | sed 's|.*/Assets/|Assets/|; s| \[.*||' | sort -u)
if [[ $STATUS -ne 0 || -n "$ERRORS" ]]; then
  echo "${ERRORS:-$OUT}"
  exit 1
fi
echo "compile ok"
