#!/bin/sh
# Run from anywhere. Uses only the installed .NET 8 SDK, reads production sources in place.
# No NuGet/network feeds or generated files inside the package or QA source folders.
set -eu
HERE=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
if [ $# -gt 0 ]; then PACKAGE=$1
elif [ -d "$HERE/../package/Runtime/Core" ]; then PACKAGE="$HERE/../package"
elif [ -d "$HERE/../../Runtime/Core" ]; then PACKAGE="$HERE/../.."
else echo 'usage: sh run.sh /path/to/package [/path/to/UpstreamReference] [output-directory]' >&2; exit 2; fi
PACKAGE=$(CDPATH= cd -- "$PACKAGE" && pwd)
ORACLE=${2:-"$PACKAGE/Tests~/UpstreamReference"}
if [ "$#" -lt 2 ] && [ ! -f "$ORACLE/distance_vectors.csv" ] && [ -d "$HERE/../../upstream/package/Tests~/UpstreamReference" ]; then ORACLE="$HERE/../../upstream/package/Tests~/UpstreamReference"; fi
OUT=${3:-}; if [ -n "$OUT" ]; then mkdir -p "$OUT"; OUT=$(CDPATH= cd -- "$OUT" && pwd); fi
T=$(mktemp -d); trap 'rm -rf "$T"' EXIT HUP INT TERM
mkdir -p "$T/qa/buildlib"; cp "$HERE"/*.cs "$HERE"/*.csproj "$T/qa/"; cp "$HERE"/buildlib/*.csproj "$T/qa/buildlib/"
printf '%s\n' '<configuration><packageSources><clear/></packageSources></configuration>' > "$T/NuGet.Config"
DOTNET=${DOTNET:-dotnet}; export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
"$DOTNET" build "$T/qa/CoreQA.csproj" --nologo -v:q -c Release -p:CoreDir="$PACKAGE/Runtime/Core" --configfile "$T/NuGet.Config"
"$DOTNET" "$T/qa/bin/Release/net8.0/Nych.Tissue.CoreQA.dll" "$ORACLE" "$OUT"
