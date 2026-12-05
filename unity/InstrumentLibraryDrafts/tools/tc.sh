#!/usr/bin/env bash
# Private offline compile check for one agent. Usage: tc.sh <unique-name> [your .cs files...]
# Copies the instrument-library working copy's Assets/Scripts WITHOUT other agents' in-progress
# InstrumentLibrary files (only InstrumentLibrary/Base is kept), adds the files you pass, and runs the
# Unity typecheck harness in a private folder. At most 4 compiles run at once machine-wide (queued).
set -uo pipefail
NAME="$1"; shift
SRC=/Users/williamshiu/Projects/nychackathon-lane3/instr/unity
ROOT=/private/tmp/claude-501/s/355113107511/scratchpad/tc
W=$ROOT/$NAME
rm -rf "$W"; mkdir -p "$W/cs-tests" "$W/Library" "$W/Assets/Scripts"
rsync -a --exclude bin --exclude obj "$SRC/cs-tests/UnityTypecheck" "$W/cs-tests/"
cp "$SRC/cs-tests/typecheck.sh" "$W/cs-tests/"
cp -R "$SRC/Packages" "$W/Packages"
ln -s "$SRC/Library/ScriptAssemblies" "$W/Library/ScriptAssemblies"
rsync -a --include '*/' --include '*.cs' --exclude '*' --exclude 'InstrumentLibrary/' "$SRC/Assets/Scripts/" "$W/Assets/Scripts/"
mkdir -p "$W/Assets/Scripts/InstrumentLibrary"
rsync -a --include '*/' --include '*.cs' --exclude '*' "$SRC/Assets/Scripts/InstrumentLibrary/Base" "$W/Assets/Scripts/InstrumentLibrary/"
mkdir -p "$W/Assets/Scripts/_agent"
for f in "$@"; do
  [ -f "$f" ] || { echo "tc.sh: no such file: $f"; exit 2; }
  cp "$f" "$W/Assets/Scripts/_agent/"
done
SLOT=$(( $(printf '%s' "$NAME" | cksum | cut -d' ' -f1) % 4 ))
mkdir -p "$ROOT/.locks"
out=$(/usr/bin/lockf -k -t 900 "$ROOT/.locks/slot$SLOT" "$W/cs-tests/typecheck.sh" --warnings 2>&1); rc=$?
printf '%s\n' "$out" | grep -v "^engine modules\|^mode:\|^package assemblies\|^UnityEngine.UI:\|^Unity 6000" | sed "s#Assets/Scripts/_agent/#YOURFILE:#"
echo "tc.sh exit $rc (0 = no errors in the whole project with your files added)"
exit $rc
