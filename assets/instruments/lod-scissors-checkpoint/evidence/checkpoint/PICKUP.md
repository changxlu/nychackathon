# Replay from a checkout or extracted handoff

Use a disposable checkout of this checkpoint commit or unzip its complete branch-shaped handoff. From that directory (the one containing `assets/`), test integrity, hard-failure disposition, and full source reproduction separately:

```sh
P=assets/instruments/lod-scissors-checkpoint
python -B "$P/evidence/checkpoint/replay.py"  # offline integrity, not runtime acceptance
python -B "$P/evidence/checkpoint/replay.py" --require-runtime-acceptance  # MUST exit 3
python -m pip install -r "$P/evidence/lod/build/requirements.txt" -r assets/instruments/scissors/source/requirements.txt
WORK=$(mktemp -d)
python -B "$P/evidence/checkpoint/replay.py" --replay --work "$WORK" --jobs 4
python -B "$P/assemble_companion.py" . "$WORK/scissors-companion.zip"
```

Use the Python, Node and zlib versions in the [locked LOD replay receipt](../lod/reports/replay_receipt.json). Source replay fetches pinned GitHub objects with HTTPS GET and installs integrity-locked npm dependencies in temporary workspace. It never writes to GitHub. The LOD reducer and proof inputs are in [evidence/lod](../lod/README.md), the finite-section sweeps in [evidence/cases](../cases/CASE_REPORT.md). Check the [scissors rebuild procedure](../../../scissors/REBUILD.md) for the separate numeric replay and optional render stack. See the [checkpoint manifest](../../MANIFEST.json) for the physical ZIP path and target path for each raw stream. The independently hashed case results never override the fitted-plane failure. Use the [case outcomes](review-disposition.json); do not call this Unity-ready.
