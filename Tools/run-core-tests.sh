#!/usr/bin/env bash
# Офлайн-прогон тестов ядра (физика, правила) через .NET SDK, встроенный в Unity.
# Не требует открытого редактора. Аргумент — необязательный фильтр по имени теста.
set -euo pipefail
cd "$(dirname "$0")/CoreTests"

UNITY_VERSION=$(sed -n 's/^m_EditorVersion: //p' ../../ProjectSettings/ProjectVersion.txt)
DOTNET="/Applications/Unity/Hub/Editor/${UNITY_VERSION}/Unity.app/Contents/Resources/Scripting/DotNetSdk/dotnet"
if [[ ! -x "$DOTNET" ]]; then DOTNET=$(command -v dotnet || true); fi
if [[ -z "$DOTNET" ]]; then echo "dotnet не найден" >&2; exit 2; fi

export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
"$DOTNET" build -c Release -v quiet -nologo 2>&1 | grep -E "error|warning CS" || true
"$DOTNET" bin/Release/net8.0/CoreTests.dll "$@"
