#!/usr/bin/env bash
# Type-check every script under unity/Assets/Scripts (Core, Runtime, Overlay) against the installed Unity
# editor's own assemblies, with dotnet, without opening Unity.
#
#   ./typecheck.sh                 player-like compile (defines and engine modules as in a standalone build)
#   ./typecheck.sh --editor        also define UNITY_EDITOR and reference UnityEditor (what Play mode compiles)
#   ./typecheck.sh --all-modules   reference every engine module, not only those enabled in Packages/manifest.json
#   ./typecheck.sh --warnings      print compiler warnings too
#   ./typecheck.sh --help
#
# Editor location: env UNITY_APP, default /Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app
# Needs: dotnet SDK on PATH (or env DOTNET), python3.
#
# Output: one line per compiler error, as  Assets/Scripts/<file>:<line>:<col>: error CSxxxx: <message>
# Exit code: 0 no errors, 1 compiler errors in our scripts, 2 the harness itself could not run.
set -u
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec python3 "$HERE/UnityTypecheck/typecheck.py" "$@"
