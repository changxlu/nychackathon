#!/bin/sh
# Cross-layer check, optional for core-only development; same merged package path normally supplies both.
set -eu
HERE=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
if [ $# -gt 0 ]; then P=$1; elif [ -d "$HERE/../../Runtime/Core" ];then P="$HERE/../.."; else P="$HERE/../package"; fi
if [ $# -gt 1 ];then A=$2; elif [ -d "$P/Runtime/Kernel" ];then A=$P;else A="$HERE/../../unity-adapter/package";fi
P=$(CDPATH= cd -- "$P" && pwd); A=$(CDPATH= cd -- "$A" && pwd)
T=$(mktemp -d); trap 'rm -rf "$T"' EXIT HUP INT TERM
cp "$HERE"/land-check/* "$T/";printf '%s\n' '<configuration><packageSources><clear/></packageSources></configuration>' > "$T/NuGet.Config"
D=${DOTNET:-dotnet}; export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
"$D" build "$T/TubeLands.csproj" --configfile "$T/NuGet.Config" -c Release --nologo -v:q -p:CoreDir="$P/Runtime/Core" -p:KernelDir="$A/Runtime/Kernel"
"$D" "$T/bin/Release/net8.0/TubeLands.dll"
