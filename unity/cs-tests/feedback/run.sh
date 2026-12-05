#!/usr/bin/env bash
# Tests for the contact-feedback pure code (unity/Assets/Scripts/Runtime/Feedback/Core), design in unity/docs/feedback.md.
# Builds FeedbackTests.csproj and runs it under a comma-decimal culture. No Unity, no test framework, no network.
#
#   unity/cs-tests/feedback/run.sh
#
# Output: "ok   name" / "FAIL name" per check, then the summary line "passed=N failed=M" (printed again at the end).
# Exit code: the test program's (0 all passed, 1 a check failed), or dotnet's if the build failed.
# dotnet: env DOTNET, else dotnet on PATH, else /opt/homebrew/bin/dotnet.
set -u
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
DOTNET="${DOTNET:-$(command -v dotnet || echo /opt/homebrew/bin/dotnet)}"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
mkdir -p "$HERE/obj"
LOG="$HERE/obj/run.log"
"$DOTNET" run --project "$HERE/FeedbackTests.csproj" "$@" 2>&1 | tee "$LOG"
CODE=${PIPESTATUS[0]}
echo
if grep -q '^passed=' "$LOG"; then grep '^passed=' "$LOG" | tail -n 1; else tail -n 1 "$LOG"; echo "FEEDBACK TESTS DID NOT RUN (build failed? full output: $LOG)"; fi
exit "$CODE"
