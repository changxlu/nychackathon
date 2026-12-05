#!/usr/bin/env bash
# Double-click in Finder to start the demo (macOS opens .command files in Terminal). Same as unity/tools/demo.sh.
exec "$(cd "$(dirname "$0")" && pwd)/demo.sh" "$@"
