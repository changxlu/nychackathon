#!/usr/bin/env bash
# Run the SurgSim.Config tests (task files, site profiles) on .NET, without Unity.
#   ./config-tests.sh
# Temp folders: env SURGSIM_TEST_TMP if set, else the system temp folder. Ends with CONFIG TESTS PASS or FAIL.
set -u
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$HERE" && exec dotnet run --project ConfigTests
