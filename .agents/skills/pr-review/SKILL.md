---
name: pr-review
description: Review a change in Carte de bucate against the project's own rules in .agents/rules, with the language review skills in .agents/skills. Use for every code review in this project, by any agent. Quick mode before every push asks "is this code correct?"; full mode on a GitHub pull request asks "is this the right change, and is it ready to merge?".
---

# Pull request review

Every change gets two reviews, and each asks its own question. Quick mode runs before every push and asks: is this code correct? Full mode runs on the pull request and asks: is this the right change, and is it ready to merge? The review only reads and reports. It never edits files, pushes, approves or merges. A person still reviews every pull request.

Formatting, the build, tests and coverage belong to the automatic checks, not to either review. Do not report what a check already reports.

This file is the same in every repository of the project. The original is in `CarteDeBucate`; change it there first, then copy it.

The caller names the mode. When it does not, use quick mode before a push and full mode on a pull request.

## Quick mode: before every push

- **Question:** is this code correct?
- **Reviewer:** the author's own agent. For a person, the `pre-push` hook runs it through Codex when Codex is installed and logged in. An agent without the hook runs it itself before it pushes.
- **Scope:** only the commits being pushed. A base given by the caller wins; the hook passes one.
- **Written for:** the author, who fixes the findings at once.

Steps:

1. **Run the checks**, unless the caller says they already ran: the `pre-push` hook runs them before it starts the review, so skip this step there. A backend change in `CarteDeBucate`: run `./scripts/check-backend.sh` (formatting and analyzers, a build where warnings fail, all tests, line coverage). A failure blocks the push. When it warns that line coverage is below the bar, add tests for the new code, or say in the pull request why not.
2. **Load the language skills.** For each kind of changed file, load the matching skill from `.agents/skills/` and follow its review priorities and checks:
   - C#, `.csproj`, Razor views, migrations, .NET tests: `dotnet-code-review`.
   - JavaScript, the Chrome extension and its manifest, Vitest tests: `javascript-code-review`.
   - When no skill matches a file type (for example TypeScript and React before a skill exists for them), review it for plain correctness and say so.
3. **Hunt for defects.** Read the new commits, then the callers, contracts, configuration and tests needed to verify behaviour. Look for bugs, security holes, and behaviour the change promises that no test proves. Trace a realistic execution path before raising a finding, as the language skills describe.
4. **Fix.** Fix the findings, or say in the pull request why one stays.
5. **Leave one line.** Quick mode leaves no other record. Fill in the line `Local review ran:` in the pull request template, with who ran it (agent, or the Codex hook) and the result in a few words, for example `Local review ran: yes, Codex hook, 2 findings fixed`.

## Full mode: on the pull request

- **Question:** is this the right change, and is it ready to merge?
- **Reviewer:** a fresh reviewer that did not write the code: the Claude GitHub Action, once per pull request and again when a person adds the label `review-again`.
- **Scope:** the whole pull request, against the work item named in the title and the description, the rules, and the rest of the repository.
- **Written for:** Attila and Anca, who review next. The output is a reviewer brief, not notes for the author.

Steps:

1. **Read the context.** The pull request's title, description and diff, and its `Scope from the work item` block: that is the ground truth for scope, because the reviewer cannot read Plane. Every file in `.agents/rules/`: `principles.md` always, and the area rules that exist here (`web.md`, `backend.md`). `AGENTS.md` for the process rules: the work item in the title and branch, staying in scope, no secrets.
2. **Check that it is the right change.** Hunt for:
   - *Scope creep*: changes the work item does not ask for (*Build only what the ticket asks*, *Stay inside the ticket*). Judge against the `Scope from the work item` block. When it is empty, judge against the description, flag only plainly unrelated changes, and add a `description` finding that the block is missing.
   - *Wrong placement*: new code where similar code does not live (*Follow the structure that is there*), or a feature's inside used from outside its door (*Hide a lot behind a small door*).
   - *Duplicates*: a new helper, type or component when one already exists in the repository. Search before you report.
   - *Rule breaks*: any rule in `.agents/rules`, including area rules such as tokens, building blocks or translation keys in `web.md`. A new package, npm dependency, GitHub Action or other outside code is a finding unless the description or a linked design names it. Dead or commented-out code, errors caught and dropped.
   - *Weak tests*: see the test audit below.
   - *Unclear description*: one that does not say what changed, how it was verified and where to look hardest.
3. **Bug pass only when needed.** Do not redo the line-by-line bug hunt of quick mode. Do one, with the language skills as in quick mode, only when the description does not say `Local review ran: yes`, because agents in the cloud push without the hook. A bug you notice in passing is always reported, whether or not the bug pass ran.
4. **Audit the tests.** For each behaviour the pull request promises, say whether a test really proves it: a test that would fail if the behaviour broke, through the feature's door, not through private details. Name what is promised and not proven. A bug fix needs a test that fails before the fix. A coverage warning from the checks with neither new tests nor a reason in the description is a finding. The people who review do not read unit tests, so this audit is how they know.
5. **Compare with the earlier run.** When this pull request already has a brief from an earlier run (a comment that contains `## PR review brief`; on GitHub it sits below a line that says the current review is running), read it and its line comments, then sort every finding into fixed, still open, or new. Do not post a still open finding on its line again; list it in the brief.
6. **Look for repeats.** Read the review comments on the last few merged pull requests. A finding that repeats one of them, or that appears in two or more places in this change with no rule covering it, gets a rule candidate line (see Output).

## Severity

The same levels as the language skills:

- `P0 - Critical`: immediate security compromise, widespread data loss, or a release-blocking failure.
- `P1 - High`: a serious defect likely to affect normal use, or a broken security boundary.
- `P2 - Medium`: a real defect triggered by a realistic but narrower condition.
- `P3 - Low`: a limited-impact issue worth fixing; never for cosmetic style.

A rule break takes its level from what it costs. Most are `P2` or `P3`. It is `P1` or higher when it hides a defect, for example a swallowed error on a save or a secret in the code.

Do not report formatting, naming taste or refactoring preferences that no rule asks for. Do not report a rule break that the change did not introduce. If the evidence is incomplete, look further or leave the finding out. Prefer a few strong findings over many weak ones.

## Output

### Findings, both modes

List findings ordered by severity. A finding from a language skill uses that skill's format. Any other finding uses this format:

```text
[P2 - Medium] Concise title
Category: rule
Confidence: high
Location: path/to/file:line
Rule: principles.md 10, Fail loudly, at the edge
Problem: The concrete break and the path that triggers it.
Why it matters: The cost to a reader, a user, the data or security.
Suggested fix: The smallest safe correction.
```

Every finding, also one in a language skill's format, carries the `Category:` and `Confidence:` lines right under its title, so findings can be filtered and counted across pull requests:

- `Category:` exactly one of `bug`, `security`, `scope`, `placement`, `duplicate`, `rule`, `test`, `description`. Pick the one that best names what is wrong; a rule break that is also a bug is `bug` with a `Rule:` line.
- `Confidence:` `high` when you traced the path that triggers it, `medium` when the evidence is strong but one step rests on an assumption, which you name in `Problem:`. Do not report anything below medium.

Leave out the `Rule:` line when no rule applies. When a language skill's finding also breaks a rule, add the `Rule:` line to it. Keep locations tight, on changed lines where possible. Do not combine unrelated findings. If there are no findings, say so plainly. This is the full format: quick mode uses it as it is, and full mode wraps it as described below.

### Full mode on GitHub: short for people, complete for agents

Attila and Anca skim the review; an agent that fixes the findings reads all of it. So every full-mode output has a short part a person reads, and a folded part with the full detail. Fold with a GitHub `<details>` block, with a blank line after `<summary>` and before `</details>` so the Markdown inside renders. Keep the labels below exactly as written, because other skills parse them.

In the short part: plain sentences, one line per item, no section that has nothing to say. Speak to the one person reading as "you", and ask simply ("Do you agree?"). Do not write "you both" or ask for someone else's agreement by name. Leave out "No scope creep", "No rule candidates", the usual limits and every proven behaviour. Those go in the folded part.

#### Line comments

Each new finding goes on its line, in this form:

```text
**[P2 - Medium] Concise title**
One or two sentences: what is wrong and when it happens. Fix: the smallest safe correction.

<details><summary>Details for agents</summary>

[P2 - Medium] Concise title
Category: rule
Confidence: high
Location: path/to/file:line
Rule: principles.md 10, Fail loudly, at the edge
Problem: ...
Why it matters: ...
Suggested fix: ...

</details>
```

A finding on a line the pull request did not change (for example an existing helper that the new code duplicates) cannot be posted on its line: it goes in the brief instead.

#### The brief

The brief is one summary. On GitHub the review returns it as its result, and the workflow puts it into one comment per pull request, which shows that a review is running and is replaced by the new brief when it finishes. It starts with the heading `## PR review brief`, so a later run can find it, and has these parts in this order. The short part should fit on one screen.

1. **Verdict and summary:** first `**Ready to merge: yes.**`, `**Ready to merge: yes, with notes.**` or `**Ready to merge: no.**`, then one plain sentence on what changed, for someone who has not read the code. Put any further facts (numbers, what did not change, what the last run found) as short bullets under it, one fact per bullet, never as more sentences in the same paragraph. `yes` means a person can merge it as it is after their own look; `yes, with notes` means it can be merged, but the notes deserve a look first; `no` means at least one `P0` or `P1` finding, or a change that is not what the work item asks. The review still never merges.
2. **Not proven by tests:** one line listing the promised behaviours that no test proves, or `Every promised behaviour has a test.`
3. **Findings:** one bullet per finding, `[P2 - Medium] Concise title. See path:line`, or `No findings.` On a later run, three short lists under `Fixed`, `Still open` and `New`; leave out an empty list.
4. **Rule candidates:** only when there is one, one line each, in exactly this form, so they can be searched across pull requests:
   `Rule candidate: <the pattern> | seen in: <this PR's places and earlier PR numbers> | proposal: <a rule in one sentence, or better an automatic check>`
5. **Worth a look:** the last part a person reads. The one to three places where a person must decide, because the review cannot, as a table under the bold heading `**Worth a look**`:

   ```text
   | Where | Question | Why it matters |
   | --- | --- | --- |
   | `path:line` | The question, in a few words | The cost if it is decided wrong, in a few words |
   ```

   One row per place, short cells, no line breaks inside a cell. Leave out the section when nothing needs a person's judgement.
6. **Details for agents:** one folded block, `<details><summary>Details for agents</summary>`, holding everything an agent needs to fix the findings without asking:
   - `### Findings in full`: every finding, also those posted on lines, in the full format above with all its lines. On a later run, mark each `Status: fixed`, `Status: still open` or `Status: new` on the line under its title.
   - `### Test audit`: each promised behaviour, whether a test proves it, and which test.
   - `### Checks with nothing found`: scope, placement and duplicates, in a line each, saying what was compared.
   - `### Limits`: the rules files and skills used, whether the bug pass ran and why, and anything that could not be checked.

The short part never says anything the folded part contradicts. A person who reads only the short part must still know whether the pull request is ready and where to look.

Do not change the rules yourself. A person decides on a rule candidate, and the change goes in as its own small pull request.

When you are asked to review a change you wrote yourself in the same session, say so at the top of the review.
