---
name: review-and-ship
description: Run this every time you finish implementing a change in Carte de bucate, without waiting to be asked, to ship it: put it in a pull request that is ready for review. Finishing the code is not the end of the work: this skill runs the checks, reviews the new commits, pushes, opens or updates the pull request and updates the work item in Plane. Use it after every implementation, bug fix or chore, after fixing review comments, and whenever the user says "ship it", "open a PR", "ready for review" or "we are done". Not for pushing a branch so work can continue elsewhere, or for a draft pull request; AGENTS.md covers those under "Pushing and shipping".
---

# Review and ship

An implementation is not done when the code is written. It is done when the checks pass, the new commits are reviewed, the branch is pushed, the pull request is ready for review and the work item says so. This skill does all of that, in order. Run it by yourself every time you finish an implementation; the user does not have to ask.

It is the only way to ship, that is, to make a pull request ready for review or add commits to one that is. Pushing a branch with no pull request or with a draft one is not shipping; `AGENTS.md` covers it under "Pushing and shipping". This skill never merges and never pushes to `main`.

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

Run the skill `pr-review` in quick mode on the commits that nobody has reviewed yet. Run `git fetch origin` first, then give the review its base:

- the branch has a pull request that is ready for review: `origin/<branch>`, since everything on it was shipped and reviewed;
- otherwise (a new branch, a branch pushed without a pull request, or a draft pull request): `git merge-base HEAD origin/main`, since commits pushed without shipping were never reviewed.

When the branch is on GitHub but `git merge-base --is-ancestor origin/<branch> HEAD` fails, its history was rewritten. Stop and tell the user; do not push.

### 4. Fix, then check again

Fix the findings and commit the fixes. When anything changed after the checks ran, go back to step 2: the code you push is always code that passed the checks and was reviewed. A finding you do not fix is named in the pull request, with the reason.

### 5. Push

`git push -u origin <branch>`. Never force push.

The branch does not need to be up to date with `main` to merge. Merge `origin/main` into it only when the pull request has a conflict with `main`. Do not rebase or amend commits that are already on GitHub: a rewritten history needs a force push, and that breaks the review comments on the pull request.

### 6. Open or update the pull request

When the branch has no pull request, open one, ready for review (not draft). When it has a draft, fill it in as below, then mark it ready with `gh pr ready`. When it has one that is ready, update what is no longer true in it.

- The title starts with the work item and a short name a person can read, for example `CDB-49 Forgot password`.
- Fill in the pull request template. Keep its checklist and tick what is true.
- Paste what the work item asks for into the block `Scope from the work item`. The automatic review cannot read Plane.
- Fill in the line `Local review ran:` with who ran it and the result, for example `Local review ran: yes, agent, 2 findings fixed`.
- Say how it was tested: the checks, and what you checked by hand.
- A change the user can see includes screenshots of the result. How you attach them depends on whether `gh pr` works where you run:
  - When it works, attach them with its `--attach` option, for example `gh pr comment <number> --attach phone-ro.png`.
  - When it does not, as in cloud sessions whose proxy blocks `gh pr`, push the PNG files to the branch `pr-screenshots` of the same repository, in a folder named for the work item, for example `cdb-163/`. That branch shares no history with `main` and is never merged. Push from a separate worktree, so the branch of the change stays untouched. Run `git fetch origin pr-screenshots` first, because a clone of one branch does not see the others. If the fetch works, run `git worktree add -B pr-screenshots ../pr-screenshots origin/pr-screenshots`. If it fails because the branch does not exist yet, run `git worktree add --detach ../pr-screenshots`, then `git switch --orphan pr-screenshots` inside it. Then show each file in the pull request description as a Markdown image, for example `![Phone, Romanian](https://github.com/<owner>/<repo>/blob/pr-screenshots/cdb-163/phone-ro.png?raw=true)`. The `?raw=true` at the end makes GitHub serve the image itself, so it shows in the description.

### 7. Update the work item in Plane

Only when you opened the pull request or marked it ready in step 6:

- Move the work item to In Review.
- Add the pull request under Links, with the title `PR #N CDB-n Short name`.
- Add the line `Pull request: <link>` at the top of the description.

When you cannot reach Plane, say so, so the user does it.

### 8. Tell the user

End the reply as `AGENTS.md` says under "Ending a step": what was done, with the link to the pull request, where the item is, and what comes next. Say what the checks and the review found and what you did about it.
