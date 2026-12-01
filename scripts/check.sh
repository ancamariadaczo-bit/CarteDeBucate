#!/bin/sh

# Runs every automatic check of this repository, the same ones the pull request
# workflow runs: the backend checks, then the Recipe Clipper JavaScript tests.
# Run it from anywhere in the repository. The skill run-checks calls it.

set -eu

REPO_ROOT=$(git rev-parse --show-toplevel)

"$REPO_ROOT/scripts/check-backend.sh"

echo "==> JavaScript tests"
(cd "$REPO_ROOT/CarteDeBucate.ChromeExtension" && npm test)

echo "==> All checks passed"
