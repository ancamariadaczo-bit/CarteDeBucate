#!/bin/sh

# Runs the same backend checks as the pull request workflow:
# formatting and analyzers, a build where warnings fail, and every test. It
# also reports line coverage and warns, without failing, when it is below the
# bar. Run it from anywhere in the repository.

set -eu

# The coverage bar in percent. Below it the checks warn but do not fail.
# Raise it as tests are added, until it is 90.
MIN_LINE_COVERAGE=80

REPO_ROOT=$(git rev-parse --show-toplevel)
COVERAGE_DIR="$REPO_ROOT/TestResults/coverage"

cd "$REPO_ROOT"

echo "==> Restore"
dotnet restore

echo "==> Formatting and analyzers"
dotnet format --verify-no-changes --no-restore

echo "==> Build (warnings fail the build)"
dotnet build --no-restore -warnaserror

echo "==> Tests with coverage"
rm -rf "$COVERAGE_DIR"
dotnet test --no-build --collect:"XPlat Code Coverage" --results-directory "$COVERAGE_DIR"

echo "==> Coverage bar"
python3 "$REPO_ROOT/scripts/check-coverage.py" "$COVERAGE_DIR" "$MIN_LINE_COVERAGE"
