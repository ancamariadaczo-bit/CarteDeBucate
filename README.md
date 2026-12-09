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
* resetting a forgotten password through a link sent by email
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

## Running locally

Set up a checkout or worktree and initialize its local recovery files once:

```bash
./scripts/dev-setup.sh
./scripts/dev-run.sh -- --bootstrap-account-identity
./scripts/dev-run.sh
```

`dev-setup.sh` is safe to run again. It checks the .NET 10 SDK and the Node
version CI uses (22), restores the packages, sets `Jwt:Key` in user secrets to
a random value if it is missing, installs the Recipe Clipper dependencies and checks the HTTPS development certificate. Last, it
picks the ports.

The bootstrap command exits after enrolling the configured SQLite database and
photo root. Run it with the app stopped. Each checkout uses its own database,
`account-recovery/` directory, photo root and backups. On subsequent runs,
start the app with `./scripts/dev-run.sh`. The hidden
`.account-recovery-installation.json` file next to SQLite shows `"state":"enrolled"`
after bootstrap succeeds. Keep the recovery files if you replace SQLite from a backup.

`dev-run.sh` starts the web app in Development and prints its URL. The main
checkout runs on `https://localhost:7080` and `http://localhost:5080`, the
ports the Chrome extension expects. Every other worktree gets its own pair,
written by the setup script to the git-ignored file `.dev-ports`
(`CDB_HTTP_PORT`, `CDB_HTTPS_PORT`). The script then also points the account
email links and the development import origins at those ports, so several
worktrees can run at the same time. Work on the Chrome extension in the main
checkout.

Locally the app sends no real email. Account emails, such as email
verification, email change and password reset, stay in memory, and in
Development each one is also written to the console: recipient, subject and plain-text body, with the
link to open. To send real emails, set `Resend:Enabled` to `true`, `Resend:ApiToken`
in user secrets and `Resend:FromAddress` to a sender on a domain verified in
Resend.

To try the password reset locally, open Log in, choose "Forgot your
password?" and enter the address of an account in your local database. The
reset email, with its link, appears in the console. Open the link to choose a new password. The link works
for one hour and only once, and saving the new password signs the account out
everywhere.

Some steps need a person, and the setup script stops and says so:

* installing the .NET 10 SDK, on macOS with `brew install dotnet@10`;
* on macOS, trusting the development certificate once with
  `dotnet dev-certs https --trust`, which asks for your password (on other
  systems the script only warns that the certificate is not trusted).

The Codex app reads its Local environment from
`.codex/environments/environment.toml`. Every new worktree thread moves to the
latest `main` from GitHub, whatever branch the checkout is on, then runs the
setup script. Ask the agent to switch branch when a thread should work on
another one. The action "Run backend" in the thread's header runs
`./scripts/dev-run.sh`, and the cleanup script stops that worktree's backend
before the worktree is deleted. Change the environment in the app's settings,
not by hand, and commit the file the app writes.

## Testing

The project is tested and reviewed locally before a push, then tested again on
GitHub after the code is uploaded.

### Before push

The agent that wrote the change runs the skill
`review-and-ship` every time an implementation is done, and that skill is the
only way a change is pushed. It does these steps in order:

1. Checks that everything is committed.
2. Runs the automatic checks with the skill `run-checks`.
3. Runs the quick review with the skill `pr-review` on the new commits.
4. Fixes the findings, and runs the checks again when the code changed.
5. Pushes, opens or updates the pull request, and updates the work item in
   Plane.

The checks are one script, the same one that runs on every pull request:

```bash
./scripts/check.sh
```

It runs the backend checks (`./scripts/check-backend.sh`): formatting and
analyzers (`dotnet format --verify-no-changes`), a build with warnings treated
as errors, and all .NET tests with coverage. When line coverage across the test
projects is below the bar set in the script, it shows a warning but does not
fail; the agent then adds tests for the new code. After the backend checks it
runs the Recipe Clipper JavaScript tests (`npm test`).

A person who pushes by hand runs `./scripts/check.sh` first.

When a change touches only Markdown files, `run-checks` skips the checks.
GitHub Actions still runs them on the pull request.

### GitHub Actions

After a push, GitHub Actions runs the same script, `./scripts/check.sh`, again in a clean environment. The coverage table is shown in the run summary.

Render is configured to deploy only after the CI checks pass.

For a disposable Render demo, set `AccountRecovery__BootstrapEmptyStorage=true`
on that service. The start command then initializes recovery before serving when
SQLite, its sidecar files, the photo root and the recovery files are all absent.
For storage that survives deploys, use the explicit bootstrap command once with
the app offline. A missing register for an existing database keeps startup closed.

See [Code review](#code-review) for the review that runs on each pull request.

For more information, see the page [How to: test and deploy](https://app.plane.so/cartedebucate/projects/79a91058-4927-469c-a296-cf8b04f74799/pages/abdb14b3-d4ac-4b43-baa6-fe88f6360541) in Plane.

## Code review

Every change gets two reviews, each with its own question. Both use the
`pr-review` skill in `.agents/skills/pr-review`, which checks a change against
the rules in `.agents/rules`. Neither review approves or merges: a person
reviews every pull request. Formatting, the build, tests and coverage belong to
the automatic checks, not to the reviews.

| | Quick mode, before push | Full mode, on the pull request |
| --- | --- | --- |
| Question | Is this code correct? | Is this the right change, and is it ready to merge? |
| Who runs it | The author's agent, as a step of `review-and-ship` | The Claude GitHub Action (Opus, medium effort), a reviewer that did not write the code |
| Looks at | Only the new commits | The whole pull request, the work item, the rules and the rest of the repository |
| Hunts for | Bugs, security holes, behaviour no test proves | Scope creep, wrong placement, duplicated helpers, rule breaks, weak tests, an unclear description |
| Leaves | The line `Local review ran:` in the pull request description | Comments on the lines and a short brief for the human reviewer: verdict, what changed, what tests do not prove, findings, and a table of what is worth a look. The full detail is folded away for agents |

The brief starts with a verdict, `Ready to merge: yes`, `yes, with notes`
or `no`. The reviewer cannot read Plane, so it checks scope against the block
`Scope from the work item` in the pull request description, which the author
fills in from the work item.

Every finding has a priority (P0 to P3), a category (bug, security, scope,
placement, duplicate, rule, test, description) and a confidence (high or
medium). A finding that repeats gets a line starting with `Rule candidate:`, so
a person can decide whether it becomes a new rule or check.

The brief and the line comments are short for people: one line per finding and
nothing about checks that found nothing. The full detail, every finding with
its problem, reason and fix, the whole test audit and the limits, sits in a
folded block `Details for agents`, for the agent that fixes the findings.

### When the GitHub review runs

- Once, when a pull request is opened, reopened or leaves draft. Drafts and
  pull requests from forks are skipped.
- Again when a person adds the label `review-again`. This reviews the pull
  request as it is now, including new commits, and sorts the findings into
  fixed, still open and new. The run takes the label off when it ends, so
  adding it again starts the next review. The label is created once per
  repository under Issues, Labels, New label.
- New pushes alone do not start a review, to save usage. "Re-run jobs" in the
  Actions tab is no substitute: it reviews the commit of the first run again.
- Two runs on one pull request wait for each other. A run stops after 15
  minutes.

### The review comment

Each pull request has one review comment, posted by `github-actions`, that the
workflow keeps up to date:

- When a review starts, the top line says `Review running`, on which commit,
  with a link to the run. The brief of the previous review stays below it
  until the new one is ready, so the reviewer can compare with it.
- When the review finishes, the top line says `Review finished`, with the
  commit and how long it took, and the new brief replaces the old one.
- When the review fails, is stopped or ends without a brief, the top line says
  so and the previous brief stays. Adding the label `review-again` tries again.

The comment keeps its place in the conversation, so after a later review it
is found higher up, not at the bottom. The script that writes it is
`.github/scripts/pr-review-comment.sh`. The findings on lines are posted by
`claude` during the review.

### Fixing the comments

The `pr-fix` skill in `.agents/skills/pr-fix` handles the comments on a pull
request: the brief and the line comments of the GitHub review, and the comments
from people. Ask the agent to "fix the comments" on the pull request, or call
the skill by name.

1. The agent reads every open comment, checks it against the code and shows a
   short table in the chat: priority, what the comment says, a proposed status
   and what the fix implies.
2. The person accepts the table or changes rows. Nothing is changed before
   that.
3. The agent fixes what was agreed, runs the quick review and pushes.
4. The agent posts a comment `PR fix round N` on the pull request with a table
   of what was fixed, rejected or deferred, and why, and leaves a short reply
   on each line thread. It does not resolve threads, approve or merge.

When an agent has already fixed comments without asking, for example through
Claude Code's Auto-fix, it runs `pr-fix` right after on its own. It fixes only
the rows that are clearly `FIX`, posts the `PR fix round N` comment with every
other row marked `Open`, and asks the person about those.

| Status | Meaning |
| --- | --- |
| `FIX` | Right, and worth fixing in this pull request |
| `SKIP` | Right, but a nit or a rare edge case that is not worth it |
| `DEFER` | Right, but outside the work item; becomes a new work item |
| `NOT VALID` | Wrong, or the code already handles it |
| `ASK` | The agent cannot decide without a person |

### Setting up the GitHub review

The workflow is `.github/workflows/pr-review.yml`. It needs the repository
secret `CLAUDE_CODE_OAUTH_TOKEN`, a Claude subscription token:

1. On your computer, run `claude setup-token` and sign in with the Claude
   account whose subscription pays (Pro or Max).
2. Copy the token as one line. The terminal wraps it, and copying across the
   wrap adds a space or line break that breaks the token. Paste it into a
   text editor and join it if needed.
3. In GitHub, open the repository's Settings, then Secrets and variables,
   **Actions** (not Agents), and add a new repository secret named
   `CLAUDE_CODE_OAUTH_TOKEN`. Never write the token anywhere else.

The Action skips its run while the workflow file on a pull request differs from
the one on `main`, so a change to the workflow is tested only after it is
merged.

### What it costs

- Claude: each review draws from the subscription's usage limits, like a short
  Claude Code session. Nothing is billed separately.
- GitHub: standard runners are free for public repositories. For a private
  repository, the owner's plan includes a monthly amount of runner time (about
  2,000 Linux minutes on GitHub Free). Usage is shown under the owner's
  Settings, Billing and licensing.

## Development workflow

Typical workflow: the agent commits the change, then runs the skill
`review-and-ship`, which checks, reviews and pushes it and opens the pull
request. See [Before push](#before-push).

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
