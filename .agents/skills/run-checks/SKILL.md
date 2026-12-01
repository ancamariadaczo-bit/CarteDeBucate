---
name: run-checks
description: Run the automatic checks of this repository (formatting, analyzers, build, all tests, coverage) and act on the result. Use before every push, as a step of review-and-ship, and whenever you need to know that the code is sound: after an implementation, after a fix, or when the user says "run the checks" or "run the tests".
---

# Run the checks

The automatic checks say whether the code is sound: formatting, analyzers, the build, every test and coverage. They run here before a push and again on GitHub for every pull request. This skill runs them, or skips them when only Markdown files changed, and says what to do with the result. `review-and-ship` calls it; you can also run it alone.

This file is different in each repository of the project, because each one has its own checks.

## Skip when only Markdown files changed

The checks prove nothing for a change that touches no code. Before you run them, list the files the change touches, against `main`:

```bash
git fetch origin main
git diff --name-only --no-renames $(git merge-base HEAD origin/main)
git status --porcelain --no-renames
```

`--no-renames` lists a renamed file under both its old and its new name, so a code file renamed to `.md` still counts as code.

When every file in both lists ends in `.md`, do not run the checks. Report `Checks skipped: only Markdown files changed` and go on.

One file of any other kind means the checks run: a script, a workflow, a configuration file, a file with no extension. Decide by the list, not by whether the change feels like code. GitHub Actions still runs the checks on the pull request.

## Run

```bash
./scripts/check.sh
```

It runs, in this order:

1. `./scripts/check-backend.sh`: formatting and analyzers (`dotnet format --verify-no-changes`), a build where warnings fail, all .NET tests with coverage, and the line coverage bar.
2. `npm test` in `CarteDeBucate.ChromeExtension`: the Recipe Clipper tests.

The pull request workflow (`.github/workflows/tests.yml`) runs the same script, so a pass here means a pass there.

## Act on the result

- **A check fails:** fix the cause and run the script again. The work is not done until it passes. A formatting failure is fixed with `dotnet format`.
- **Line coverage is below the bar:** the script warns and does not fail. Add tests for the new code until the warning is gone, then run the script again. Do not skip this.
- **Never weaken a check to make it pass.** Do not skip, delete or loosen a test, lower the coverage bar, or silence a warning or an analyzer. If a check looks wrong, stop and ask the user.
- **The JavaScript tests fail to load a module** (`ERR_REQUIRE_ESM`, `ERR_MODULE_NOT_FOUND`): the cause is the setup, not the code. Use the Node version of the pull request workflow, Node 22, and run `npm ci` in `CarteDeBucate.ChromeExtension`.
- **The script cannot start** (a missing SDK, packages or `node_modules`): run `./scripts/dev-setup.sh`, then try again. When that stops with something a person must do, ask the person.

Report the result in one line: passed, or what failed and what you did about it.

## When the checks change

When a change adds a new kind of check (a linter, a new test project, a new test suite), add it to `scripts/check.sh` and update this skill in the same pull request, so there is still one command that runs everything.
