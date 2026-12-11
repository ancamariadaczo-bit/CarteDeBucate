# Repository instructions

## Rules and skills

The rules and skills for every agent live in `.agents/`. If your tool does not load them by itself, open the files listed here.

Rules. Read these before writing code:

| File | What it holds |
| --- | --- |
| `.agents/rules/principles.md` | The engineering principles: how we write code. The same file in every repository of the project. |
| `.agents/rules/backend.md` | The backend rules: where .NET code goes, errors, security and tests, as the backend is built today. |

Skills. Load the `SKILL.md` when its case comes up:

| Skill | When to use it | Path |
| --- | --- | --- |
| `pr-review` | Every code review: checks a change against `.agents/rules` and loads the language skills below | `.agents/skills/pr-review/SKILL.md` |
| `review-and-ship` | Every time an implementation is done, without being asked: runs the checks, reviews the new commits, pushes, opens or updates the pull request and updates the work item. The only way to ship (see Pushing and shipping) | `.agents/skills/review-and-ship/SKILL.md` |
| `run-checks` | Running the automatic checks of this repository and acting on the result. A step of `review-and-ship`, also usable alone | `.agents/skills/run-checks/SKILL.md` |
| `pr-fix` | Handling the comments on a pull request: judges each one, agrees with the user what to fix, fixes it and records the decisions. Also when the user only says "fix the comments" | `.agents/skills/pr-fix/SKILL.md` |
| `plane-page-edit` | Every change to part of an existing Plane page, such as marking it Ready or fixing a line. A script makes the edit in seconds; the Plane MCP stays for new pages and whole-page rewrites | `.agents/skills/plane-page-edit/SKILL.md` |
| `dotnet-code-review` | Reviewing C# and .NET changes | `.agents/skills/dotnet-code-review/SKILL.md` |
| `javascript-code-review` | Reviewing JavaScript and Chrome Extension changes | `.agents/skills/javascript-code-review/SKILL.md` |

- `.claude/skills` is a symbolic link to `.agents/skills`, because Claude Code looks for skills only there. Add a skill in `.agents/skills`, never through the link, and add a row to the table above.
- When a skill or rules file is added, moved or removed, update these tables in the same pull request.

## Run locally

- In a new checkout or worktree, run `./scripts/dev-setup.sh` first. It is safe to run again. When it stops, it prints what a person must do, such as installing the .NET 10 SDK or trusting the HTTPS certificate; ask the person, do not work around it.
- Start the backend with `./scripts/dev-run.sh`. It prints the URL. The main checkout runs on https://localhost:7080; any other worktree gets its own ports in `.dev-ports`, so several worktrees can run at once.
- In Claude Code, the launch configuration `backend` in `.claude/launch.json` runs the same script, but its port is fixed at 7080, so it covers only the main checkout. In another worktree, run the script and open the URL it prints.
- The Chrome extension talks only to port 7080, so work on the extension in the main checkout.

## Code reviews

- Use `$review-and-ship` every time an implementation is done. It runs the automatic checks with `$run-checks` (`./scripts/check.sh`), then the quick review, then pushes, opens or updates the pull request and updates the work item.
- Use `$pr-review` for every code review in this repository. Quick mode runs before shipping, as a step of `$review-and-ship`, and asks whether the code is correct: the author's agent hunts for defects in the new commits, then fills in the line `Local review ran:` in the pull request. Full mode runs on the pull request and asks whether it is the right change and ready to merge: a fresh reviewer checks scope, placement, what is not needed, too complex or not reused, rules and tests, and writes a brief for the human reviewer. It loads `$dotnet-code-review` for C# and .NET and `$javascript-code-review` for JavaScript and the Chrome Extension.
- Follow the workflow, severity levels and output format of the skills.
- On GitHub, the workflow `PR review` runs full mode on each pull request with the Claude GitHub Action (Opus, medium effort). It posts its findings on their lines, and keeps one review comment per pull request that shows a review is running and then holds the brief. It runs once when a pull request is opened or leaves draft; adding the label `review-again` runs it again. It needs the repository secret `CLAUDE_CODE_OAUTH_TOKEN`, set by a person.
- Use `$pr-fix` to handle the comments on a pull request, from the automatic review and from people. It shows a table with a proposed status for each comment (`FIX`, `SKIP`, `DEFER`, `NOT VALID`, `ASK`) and changes nothing else until the user has answered, except obvious fixes: a fix that is clearly right in only one sensible way, small, inside the work item, and that changes no behaviour, look or design a person decided. The agent makes those without asking and lists them in the record, so the user can still undo them. After the fixes it posts a comment on the pull request with what was fixed, rejected or deferred, and why. When an agent has addressed comments without asking first, for example through Auto-fix, it runs `$pr-fix` right after on its own: it fixes only the clear `FIX` rows, leaves every other row open for the user, and records the round the same way.
- The review never approves or merges. A person reviews every pull request.

## Where the documentation lives

- Product and technical documentation is in Plane, project CDB, under Pages. Pages are flat, because the free plan has no nesting and no labels: find a page from its work item, or type its tag or area in the page search.
- The page `Architecture` describes the system as it is today.
- The new web app has two pages of its own: `Architecture: Frontend` (how it is built): https://app.plane.so/cartedebucate/projects/79a91058-4927-469c-a296-cf8b04f74799/pages/005efa3a-b738-4d9d-96de-bf9698fac86c and `Roadmap: Web UI` (its stages and work items, including the backend sub-items under CDB-12): https://app.plane.so/cartedebucate/projects/79a91058-4927-469c-a296-cf8b04f74799/pages/cd66405b-4c13-429f-9341-45bfaa85eca4
- Only these pages are kept up to date: `Architecture`, `Architecture: Frontend`, `Roadmap: Web UI`, `How to: test and deploy` (https://app.plane.so/cartedebucate/projects/79a91058-4927-469c-a296-cf8b04f74799/pages/abdb14b3-d4ac-4b43-baa6-fe88f6360541) and `How to: release the extension` (https://app.plane.so/cartedebucate/projects/79a91058-4927-469c-a296-cf8b04f74799/pages/d7e1ed0b-aa91-4473-8c61-d13f8b875b16). Every other page describes one change as it was planned.
- Every page is copied nightly to the private repository `attl8d/cartedebucate-docs-backup`.
- The code is the source of truth. When a page and the code disagree, trust the code and say so.

## How a change is made

These rules apply to every person and every agent, whatever tool or model is used.

A feature is a change to the product. A change that alters behaviour goes through four steps, in this order. Each step is marked Ready by a person before the next one starts.

1. PRD: how the change must behave for the user. No technology.
2. HLD: high-level design. Which parts of the system change and how they work together.
3. DTD: detailed technical design. Everything needed to implement it.
4. Task breakdown: sub-items under the work item in Plane. Each one is small and complete enough to be implemented on its own.

- The PRD, HLD and DTD are pages in Plane, named `[TYPE] YYYY-MM-DD Area: Change (CDB-N)`. Each starts with a status line that is either Draft or Ready.
- Write work-item documents, including briefs, PRDs, HLDs and DTDs, in English. Quote user-facing copy in the languages supported by the feature.
- An idea that comes before a PRD can have a `[BRIEF]` page with the same naming and status line (see Ideas below).
- Each page follows its template, in this order of sections:
  - BRIEF: status and link to the work item. Problem or opportunity. Why it matters. What we already know. Options, with a recommendation. Open questions. Why not now, and what would trigger it. Links.
  - PRD: status. Problem and goal. Who it is for. Behaviour, step by step. Rules and limits. Texts the user sees. Out of scope. Open questions. Acceptance criteria.
  - HLD: status and link to the PRD. Overview. Parts that change. Flow. Data. Security. Alternatives rejected. Risks and open points.
  - DTD: status and links to the PRD and HLD. Constants. Change list by file. Contracts and signatures. Behaviour of each part. Data and migration. Edge cases. Test plan. Task breakdown.
- Explain the choices of a change in its HLD, under Alternatives rejected.
- A statement about the code in a page is checked against `origin/main` and names the commit it was checked against.
- Do not rewrite the pages of a change that is already built. If the behaviour changes later, that is a new change with its own pages, linking back to the old ones.
- When a change adds, removes or rewires a part of the system, update `Architecture`. When it alters how the project is tested, deployed or released, update the matching how-to page.
- Do not implement from a page whose status is Draft.
- A new PRD, HLD or DTD is drafted first in the session that writes it, so it can be changed quickly while a person reviews it. In Claude, draft it as a Claude Doc. In another tool, such as Codex or ChatGPT, use that tool's own equivalent if it has one, such as ChatGPT canvas. Otherwise use a Markdown file in the repository's `.drafts/` folder, which git ignores. When the person has settled the open points, the agent uploads it to Plane in one write, still marked Draft, and links it from the work item. From then on the Plane page is the only copy: later changes are made there, and the draft is not updated again (a draft file is deleted). At a handoff before the upload, the handoff prompt names the draft (its link or file path), and a `.drafts/` file in a worktree is uploaded to Plane as Draft first.
- Each PRD, HLD and DTD is written in its own thread or session that a person starts, one document at a time, and a person reviews it before the next one starts. Agents may create work items and modules, but never start one of these documents on their own.
- Small changes such as bug fixes and chores skip the four steps. They need only a work item with enough detail.
- Technical work that a user never sees, such as a new package, an API used only by our own apps, a migration or the switch-over, has no PRD. It goes HLD, DTD, sub-items. When an API serves a screen, the HLD of that screen designs the endpoints together with the screen, and the API item gets only a DTD and sub-items, after that HLD is Ready.
- If you find that a page and the code disagree, or that a page is missing something you need, stop and say so. Do not fill the gap with a guess.
- A design is not a stone tablet. When a work item, brief, PRD, HLD or DTD asks for something that looks unneeded, too complex, or already built elsewhere, say so, with the reason and what dropping it would cost. Do it when you write the next document from it, and again before you build that part. A person decides.

## Ideas

An idea is something nobody has committed to yet. When someone says "I have an idea", or suggests something for later:

1. Search Plane for a work item or page that already covers it. If one exists, add to it instead.
2. Create a work item in Backlog with the label `Idea`, named `Idea: <short name>`. Its description says the idea in a few lines, why it is not for now, and links.
3. If the idea carries real thinking (research, options, a recommendation), write a `[BRIEF]` page with its template (see How a change is made) and link it from the work item (a link at the top of the description and one under Links; the free plan does not show attached pages). A small idea stays as the work item alone.
4. Write it as a suggestion: the reason, the alternatives and the open questions. Do not specify behaviour; that is the PRD's job later.
5. Leave it in Backlog. Do not groom it, and do not start work on it.

When a person and an agent talk through an idea, the agent asks on its own whether to write a `[BRIEF]` page for it. The person does not have to ask.

A person moves an idea to To Do once Attila and Anca agree it will be done. If it has a brief, the brief is Ready by then and is the starting point for the PRD. A dropped idea goes to Won't Do with the reason.

## Ending a step

The agent stays one step ahead. When it finishes an implementation, it runs `$review-and-ship` before it reports. Whenever it finishes a piece of work (a push, a pull request opened or merged, a page written, a decision applied), it ends that reply with:

1. **Done:** what the work produced, with links.
2. **Where we are:** the item's path with arrows and the current step in bold, for example `Idea ✓ → Brief ✓ → **To Do** → PRD → HLD → DTD → Sub-items → Build → Review → Done`.
3. **Next:** the next step, who it waits on, and one recommendation, asked as a question.

A reply that only answers a question does not need it.

The agent does not start a step that needs a person's yes, such as moving an item to To Do or marking a page Ready. It asks. Moving an item to Ready for dev is not such a step: once its documents are Ready and its sub-items exist, the agent that created the sub-items moves the item and its sub-items to Ready for dev without asking.

At a handoff (a PRD, HLD or DTD becomes Ready, or a sub-item is merged and the next one starts), or when its conversation has grown long, the agent recommends continuing in a new chat. Before that it saves everything: pages written, the work item updated, and decisions from the conversation written into the page or the work item, never left only in the chat. Then it gives a short handoff prompt any agent can start from: the work item, "read AGENTS.md", links to the Ready pages, the next step and any open question.

## The board

Work items are in Plane, project CDB. They move through the columns from left to right.

| Column | Meaning | Who moves an item here |
| --- | --- | --- |
| Backlog | An idea or a need nobody has agreed to yet. Ideas carry the label `Idea` and may have a `[BRIEF]` page. | Anyone |
| To Do | Agreed to be done. Not specified yet. | A person, once Attila and Anca agree |
| Grooming | Someone is writing the specification right now: PRD, HLD, DTD, sub-items. | The person or agent writing it |
| Ready for dev | Fully specified. Work may start. | The agent that created the sub-items, right after creating them, without asking; or a person |
| In Progress | Someone is implementing it. | The person or agent who starts |
| In Review | A pull request is ready for review. | The person or agent who made it ready for review |
| Done | The pull request is merged. | The person or agent who merged it |
| Won't Do | Dropped, with the reason in a comment. Also for dropped ideas. | A person only |

- An item enters Ready for dev only when its documents are Ready and its sub-items exist. Its documents are the PRD, HLD and DTD; for technical work the HLD and DTD; for an API item designed in its screen's HLD, that HLD and its own DTD. For a small change, the work item itself has enough detail instead.
- Start only on items in Ready for dev. Never start on an item in Backlog, To Do or Grooming, even if it looks simple.
- When you start, move the item to In Progress and assign it. One item, one owner.
- Work on one sub-item at a time. One sub-item is one pull request.
- Do not skip columns and do not move an item backwards without saying why in a comment.

## Pull requests

- Every code change goes through a pull request. Do not push to `main`.
- An implementation is done only when `$review-and-ship` has run. Run it yourself every time you finish an implementation, a bug fix, a chore or a round of review fixes, without being asked. Never ship any other way (see Pushing and shipping).
- Name the work item in the branch and in the pull request title. The title starts with the work item and continues with a short name a person can read, for example `CDB-49 Forgot password`. The branch follows the same idea, for example `cdb-49-forgot-password`.
- Fill in the pull request template. Do not delete its checklist.
- A pull request that changes what the user sees includes screenshots of the result. Attach them with `gh` where `gh pr` works. Where it does not, as in cloud sessions, push them to the branch `pr-screenshots`, which is never merged, and show them as images in the description. `$review-and-ship` says how.
- When the pull request is ready for review, move the work item to In Review. When it is merged, move it to Done.
- When the pull request is ready for review, link it on the work item in two places: in the Links section, with the title `PR #N CDB-n Short name`, and as a line at the top of the description, `Pull request: <link>`. Plane on the free plan has no GitHub integration, so nothing links it for you.
- An agent merges a pull request only when a person tells it to merge that pull request. Never enable auto-merge.
- A pull request can merge once its required check is green and it has no conflict with `main`. It does not need to be up to date with `main`: merge `origin/main` into it only to resolve a conflict. After the merge, watch the Tests run on `main`, and when it fails, fix `main` at once with a small pull request. A green pull request can still break `main` together with another change. Users are safe from that because Render deploys only after the checks pass on `main` (Auto-Deploy "After CI Checks Pass"); keep it that way.
- Do not change code outside the scope of the work item. Report what you noticed instead.

## Pushing and shipping

Pushing a branch and shipping it are different steps. Only shipping asks a person or the automatic review to look at the work, so only shipping needs the checks and the quick review first.

| Step | What it is | What runs first | Work item |
| --- | --- | --- | --- |
| Push | `git push -u origin <branch>` with no pull request, or into a draft one. To continue on another machine, or to keep a backup. | Nothing | Unchanged |
| Draft pull request | A push, then a pull request opened as draft. CI runs on it; the automatic review skips drafts. | Nothing | Unchanged |
| Ship | A pull request ready for review: opened ready, a draft marked ready, or new commits on one that is ready. | `$review-and-ship`, which ships | In Review |

- Push or open a draft only when a person asks for it. Never choose them yourself to skip the checks: when an implementation is done, ship it.
- Whatever the step, never push to `main` and never force push.
- Every push to a branch whose pull request is ready for review is shipping. When a person wants to push unfinished work to it, ask whether to turn it back into a draft first (`gh pr ready --undo`); marking it ready again runs the automatic review again. If they say no, ship it with `$review-and-ship`.
- "Push", "push the branch" or "so I can continue elsewhere" mean push. "Open a draft" means a draft pull request. "Ship it", "open a PR", "ready for review" and "we are done" mean ship. When the words do not settle it, ask.

## Secrets

- Never write secret values into code, documentation, work items or pull requests. Name the setting and say where it is set.
