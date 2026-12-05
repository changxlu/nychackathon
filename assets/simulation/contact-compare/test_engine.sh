#!/usr/bin/env bash
# Requires .NET SDK 8; does not install packages, touch Unity, or edit a shared project.
set -eu -o pipefail
cd "$(dirname "$0")"
DOTNET="${DOTNET:-dotnet}"
TMP=$(mktemp -d); trap 'rm -rf "$TMP"' EXIT
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
"$DOTNET" build Tests/RuntimeCheck.csproj -c Release --artifacts-path "$TMP/check" -v:q
"$DOTNET" build Tests/Micro.csproj -c Release --artifacts-path "$TMP/micro" -v:q
"$DOTNET" "$TMP/micro/bin/Micro/release/Micro.dll"
