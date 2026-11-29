# CarteDeBucate

[![Tests](https://github.com/ancamariadaczo-bit/CarteDeBucate/actions/workflows/tests.yml/badge.svg?branch=main)](https://github.com/ancamariadaczo-bit/CarteDeBucate/actions/workflows/tests.yml)

A personal recipe management application built with .NET.

The project was created both as a practical way to organize recipes and as an opportunity to refresh and expand my .NET development skills.

## About the project

I had recipes saved in many different places: browser bookmarks, notes, screenshots, photos and other files. Finding a particular recipe again was often harder than it needed to be.

CarteDeBucate brings those recipes together in one personal library where they can be added, imported, searched and updated.

The web application also includes Recipe Clipper, a companion Chrome extension that extracts a recipe from the current web page so it can be reviewed, edited and printed or saved as a PDF directly from the browser.

## Current functionality

The project currently supports:

* adding recipes manually or importing them from a web address
* viewing, editing and deleting saved recipes
* storing ingredients, preparation steps, notes and the original source link
* organizing recipes by status, such as **To try**, **Tried** or **Favorite**
* searching the recipe library and browsing longer result lists page by page
* exporting recipes to a JSON backup and importing them again later
* registering and verifying email-based accounts, including safe email-address changes
* keeping each user's recipes separate when authentication is enabled
* storing application data in SQLite
* extracting, reviewing and printing recipes with the Recipe Clipper Chrome extension
* automated C# and JavaScript tests, continuous integration with GitHub Actions and deployment through Render

## Project structure

```text
CarteDeBucate.Core
    Shared recipe models, storage, importing and application logic

CarteDeBucate.Web
    ASP.NET Core MVC web application

CarteDeBucate.Tests
    Automated tests for the .NET applications

CarteDeBucate.ChromeExtension
    Recipe Clipper extension and its JavaScript tests
```

## Technologies

The project uses:

* C#
* .NET 10
* ASP.NET Core MVC
* SQLite
* JSON
* HtmlAgilityPack
* HTML / CSS / JavaScript
* Chrome Extension Manifest V3
* xUnit
* Node.js test runner and jsdom
* Git
* GitHub Actions
* Render

## Testing

The project is tested and reviewed locally before a push, then tested again on
GitHub after the code is uploaded.

### Before push

A local Git `pre-push` hook runs the backend checks, the same ones that run on
every pull request:

```bash
./scripts/check-backend.sh
```

The script checks formatting and analyzers (`dotnet format --verify-no-changes`),
builds with warnings treated as errors and runs all .NET tests with coverage.
When line coverage across the test projects is below the bar set in the script,
it shows a warning but does not fail.

It also runs the Recipe Clipper JavaScript tests:

```bash
npm test
```

After the tests pass, the hook checks whether Codex CLI is installed and logged
in. When it is available, the hook runs a quick review with the `pr-review`
skill for the commits that are about to be pushed. The skill checks the change
against the rules in `.agents/rules` and uses the C# and JavaScript review
skills for the code. The review uses the base selected from the exact local and
remote refs supplied by Git.

If Codex CLI is missing or logged out, the review is skipped and the push
continues after the tests. If the review starts but cannot be completed, the
push is cancelled. After the review succeeds, the hook displays the findings
and asks for explicit confirmation before continuing with the push.

To prevent a review from covering different code than the push, the hook accepts
one clean, checked-out branch per push. Pushes containing multiple refs, a
branch other than the current `HEAD`, uncommitted changes, or a non-fast-forward
update are rejected. The clean-state check is repeated after the tests, review,
and final confirmation.

The hook is versioned at `.githooks/pre-push`. After cloning the repository,
activate the versioned hooks once with:

```bash
./scripts/setup-git-hooks.sh
```

### GitHub Actions

After a successful push, GitHub Actions runs the backend checks and the JavaScript tests again in a clean environment. The coverage table is shown in the run summary.

Render is configured to deploy only after the CI checks pass.

Each pull request also gets an automatic review from the workflow `PR review`.
It runs the `pr-review` skill in full mode with the Claude GitHub Action (Opus,
medium effort): a fresh reviewer checks scope, placement, duplicates, the rules
and the tests, and posts a brief for the human reviewer. It runs once when the
pull request is opened or leaves draft; adding the label `review-again` runs it
again. The review never approves or merges. It needs the repository secret
`CLAUDE_CODE_OAUTH_TOKEN`, a Claude subscription token made with
`claude setup-token` and set by a person in the repository settings.

For more information, see the page [How to: test and deploy](https://app.plane.so/cartedebucate/projects/79a91058-4927-469c-a296-cf8b04f74799/pages/abdb14b3-d4ac-4b43-baa6-fe88f6360541) in Plane.

## Development workflow

Typical workflow:

```bash
git add .
git commit -m "Description of changes"
git push
```

The push automatically triggers the local tests. When Codex CLI is available and
logged in, it also runs the code review and asks for
confirmation. A failed test, an incomplete review that was started, or a
rejected confirmation cancels the push before the code is sent to GitHub.

After the code reaches GitHub:

```text
GitHub Actions
      ↓
C# tests + JavaScript tests
      ↓
Tests pass
      ↓
Render deployment
```

## Planned features

Ideas for future versions include:

* locally stored recipe images, personal result photos and attachments
* backups that also include locally stored photos
* ingredient and measurement conversion
* recipe ratings and labels
* cooking history
* nutrition calculations
* ingredient substitutions
* diet-specific suggestions
* advanced search
* shopping list generation
* meal planning

## Documentation

Product and technical documentation is in Plane, project CDB, under Pages. The working rules for people and agents are in [`AGENTS.md`](AGENTS.md).

* [How to: test and deploy](https://app.plane.so/cartedebucate/projects/79a91058-4927-469c-a296-cf8b04f74799/pages/abdb14b3-d4ac-4b43-baa6-fe88f6360541)
* [How to: release the extension](https://app.plane.so/cartedebucate/projects/79a91058-4927-469c-a296-cf8b04f74799/pages/d7e1ed0b-aa91-4473-8c61-d13f8b875b16)
* [Recipe Clipper privacy policy](docs/index.html), published through GitHub Pages from [`docs`](docs/)

## Status

The project is under active development.
