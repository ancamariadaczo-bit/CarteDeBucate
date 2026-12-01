---
name: review-and-ship
description: Run this every time you finish implementing a change in Carte de bucate, before you push or open a pull request, without waiting to be asked. Finishing the code is not the end of the work: this skill runs the checks, reviews the new commits, pushes, opens or updates the pull request and updates the work item in Plane. Use it after every implementation, bug fix or chore, after fixing review comments, and whenever the user says "ship it", "push", "open a PR" or "we are done". Never push or open a pull request any other way.
---

# Review and ship

An implementation is not done when the code is written. It is done when the checks pass, the new commits are reviewed, the branch is pushed, the pull request is open and the work item says so. This skill does all of that, in order. Run it by yourself every time you finish an implementation; the user does not have to ask.

It is the only way code leaves your machine. Never run `git push` or open a pull request outside it. It never merges and never pushes to `main`.

This file is the same in every repository of the project. The original is in `CarteDeBucate`; change it there first, then copy it.

## Steps

Do the steps in order. When a step fails and you cannot fix it, stop and tell the user what failed. Do not push.

### 1. Commit everything

- You are on a branch named for the work item, for example `cdb-49-forgot-password`, never on `main`.
- Commit everything that belongs to the change. `git status --porcelain` must print nothing, so the checks and the review see exactly what will be pushed.
- A file that does not belong to the change is not committed and not deleted: tell the user and stop.

### 2. Run the checks

Run the skill `run-checks` and follow what it says about failures and coverage. Go on only when the checks pass, or when `run-checks` skipped them because only Markdown files changed.

### 3. Review the new commits

Run the skill `pr-review` in quick mode on the commits that are not on GitHub yet. Run `git fetch origin` first, then give the review its base:

- the branch is already on GitHub: `origin/<branch>`;
- the branch is new: `git merge-base HEAD origin/main`.

When the branch is on GitHub but `git merge-base --is-ancestor origin/<branch> HEAD` fails, its history was rewritten. Stop and tell the user; do not push.

### 4. Fix, then check again

Fix the findings and commit the fixes. When anything changed after the checks ran, go back to step 2: the code you push is always code that passed the checks and was reviewed. A finding you do not fix is named in the pull request, with the reason.

### 5. Push

`git push -u origin <branch>`. Never force push.

To bring the branch up to date with `main`, merge `origin/main` into it. Do not rebase or amend commits that are already on GitHub: a rewritten history needs a force push, and that breaks the review comments on the pull request.

### 6. Open or update the pull request

When the branch has no pull request, open one. When it has one, update what is no longer true in it.

- The title starts with the work item and a short name a person can read, for example `CDB-49 Forgot password`.
- Fill in the pull request template. Keep its checklist and tick what is true.
- Paste what the work item asks for into the block `Scope from the work item`. The automatic review cannot read Plane.
- Fill in the line `Local review ran:` with who ran it and the result, for example `Local review ran: yes, agent, 2 findings fixed`.
- Say how it was tested: the checks, and what you checked by hand.
- A change the user can see includes screenshots of the result.

### 7. Update the work item in Plane

Only when you opened the pull request in step 6:

- Move the work item to In Review.
- Add the pull request under Links, with the title `PR #N CDB-n Short name`.
- Add the line `Pull request: <link>` at the top of the description.

When you cannot reach Plane, say so, so the user does it.

### 8. Tell the user

End the reply as `AGENTS.md` says under "Ending a step": what was done, with the link to the pull request, where the item is, and what comes next. Say what the checks and the review found and what you did about it.
