---
name: pr-review
description: Review a change in Carte de bucate against the project's own rules in .agents/rules, with the language review skills in .agents/skills. Use for every code review in this project, by any agent. Quick mode before shipping asks "is this code correct?"; full mode on a GitHub pull request asks "is this the right change, and is it ready to merge?".
---

# Pull request review

Every change gets two reviews, and each asks its own question. Quick mode runs before shipping, that is, before a pull request becomes ready for review or gets new commits while it is, and asks: is this code correct? Full mode runs on the pull request and asks: is this the right change, and is it ready to merge? The review only reads and reports. It never edits files, pushes, approves or merges. A person still reviews every pull request.

Formatting, the build, tests and coverage belong to the automatic checks, which the skill `run-checks` runs, not to either review. Do not report what a check already reports.

This file is the same in every repository of the project. The original is in `CarteDeBucate`; change it there first, then copy it.

The caller names the mode. When it does not, use quick mode before shipping and full mode on a pull request.

## Quick mode: before shipping

- **Question:** is this code correct?
- **Reviewer:** the author's own agent, as a step of the skill `review-and-ship`, which runs the checks first and pushes afterwards.
- **Scope:** only the commits being shipped that nobody has reviewed yet. A base given by the caller wins; `review-and-ship` passes one.
- **Written for:** the author, who fixes the findings at once.

Steps:

1. **Load the language skills.** For each kind of changed file, load the matching skill from `.agents/skills/` and follow its review priorities and checks:
   - C#, `.csproj`, Razor views, migrations, .NET tests: `dotnet-code-review`.
   - JavaScript, the Chrome extension and its manifest, Vitest tests: `javascript-code-review`.
   - When no skill matches a file type (for example TypeScript and React before a skill exists for them), review it for plain correctness and say so.
2. **Hunt for defects.** Read the new commits, then the callers, contracts, configuration and tests needed to verify behaviour. Look for bugs, security holes, and behaviour the change promises that no test proves. Trace a realistic execution path before raising a finding, as the language skills describe. Also look for anything not needed, too complex, rebuilt instead of reused, or in a hard-to-read folder structure (see full mode step 2); fix it before shipping, or, when a design asks for it, keep it and name it in the pull request with why it looks wrong.
3. **Fix.** Fix the findings, or say in the pull request why one stays.
4. **Leave one line.** Quick mode leaves no other record. Fill in the line `Local review ran:` in the pull request template, with who ran it and the result in a few words, for example `Local review ran: yes, agent, 2 findings fixed`.

## Full mode: on the pull request

- **Question:** is this the right change, and is it ready to merge?
- **Reviewer:** a fresh reviewer that did not write the code: the Claude GitHub Action, once per pull request and again when a person adds the label `review-again`.
- **Scope:** the whole pull request, against the work item named in the title and the description, the rules, and the rest of the repository.
- **Written for:** Attila and Anca, who review next. The output is a reviewer brief, not notes for the author.

Steps:

1. **Read the context.** The pull request's title, description and diff, and its `Scope from the work item` block: that is the ground truth for scope, because the reviewer cannot read Plane. Every file in `.agents/rules/`: `principles.md` always, and the area rules that exist here (`web.md`, `backend.md`). `AGENTS.md` for the process rules: the work item in the title and branch, staying in scope, no secrets.
2. **Check that it is the right change.** Hunt for:
   - *Scope creep*: changes the work item does not ask for (*Build only what the ticket asks*, *Stay inside the ticket*). Judge against the `Scope from the work item` block. When it is empty, judge against the description, flag only plainly unrelated changes, and add a `description` finding that the block is missing.
   - *Not needed* (*Build only what the ticket asks (YAGNI)*): anything the change works without, such as an export, file, type, option, parameter, branch, setting or test that nothing uses or that adds nothing. Examples: an export with no caller, a branch that no real input reaches, a file or folder wrapping a few lines for one caller, a setting left at its default, a test that proves nothing new. Report it even when the work item or a design asks for it: say what the design asks, why it looks unneeded, and what removing it would cost. A person decides, but the reviewer flags it, so the person does not have to spot it.
   - *Too complex* (*Choose the simplest thing that works (KISS)*): a design that takes a newcomer longer to understand than the job needs, when a plainer way does the same. For example an abstraction, option or generic helper with a single user, or indirection that only passes a call along.
   - *Not reused* (*Reuse what is there, and follow its structure*): new code that rebuilds something the repository already has (a component, hook, helper, type, script, token or check), or something close enough to extend. Search before you report, and name the existing thing by its path; without a path, do not report it.
   - *Wrong placement or hard-to-read structure*: new code where similar code does not live (*Reuse what is there, and follow its structure*), a feature's inside used from outside its door (*Hide a lot behind a small door*), or a folder layout that makes the code harder to find: files that belong together spread across folders, a folder mixing unrelated things, a name that does not say what is inside, or nesting deeper than the code needs. Judge it against the area rules and the neighbouring folders, and only for folders the change adds or changes.
   - *Rule breaks*: any rule in `.agents/rules`, including area rules such as tokens, building blocks or translation keys in `web.md`. A new package, npm dependency, GitHub Action or other outside code is a finding unless the description or a linked design names it. Dead or commented-out code, comments that principle 6 does not allow, errors caught and dropped.
   - *Weak tests*: see the test audit below.
   - *Unclear description*: one that does not say what changed and how it was verified.
3. **Bug pass only when needed.** Do not redo the line-by-line bug hunt of quick mode. Do one, with the language skills as in quick mode, only when the description does not say `Local review ran: yes`, because then nobody hunted for bugs before the push. A bug you notice in passing is always reported, whether or not the bug pass ran.
4. **Audit the tests.** For each behaviour the pull request promises, say whether a test really proves it: a test that would fail if the behaviour broke, through the feature's door, not through private details. Name what is promised and not proven. A bug fix needs a test that fails before the fix. A coverage warning from the checks with no new tests for the new code is a finding. The people who review do not read unit tests, so this audit is how they know.
5. **Compare with the earlier run.** When this pull request already has a brief from an earlier run (a comment that contains `## PR review brief`; on GitHub it sits below a line that says the current review is running), read it and its line comments, then sort every finding into fixed, still open, or new. Do not post a still open finding on its line again; list it in the brief.
6. **Look for repeats.** Read the review comments on the last few merged pull requests. A finding that repeats one of them, or that appears in two or more places in this change with no rule covering it, gets a rule candidate line (see Output).

## Severity

The same levels as the language skills:

- `P0 - Critical`: immediate security compromise, widespread data loss, or a release-blocking failure.
- `P1 - High`: a serious defect likely to affect normal use, or a broken security boundary.
- `P2 - Medium`: a real defect triggered by a realistic but narrower condition.
- `P3 - Low`: a limited-impact issue worth fixing; never for cosmetic style.

A rule break takes its level from what it costs. Most are `P2` or `P3`. It is `P1` or higher when it hides a defect, for example a swallowed error on a save or a secret in the code.

An `unneeded` or `complexity` finding is usually `P3`, and `P2` when other code will build on the extra part, such as an export, an option or a public type.

Do not report formatting, naming taste or refactoring preferences that no rule asks for. Do not report a rule break that the change did not introduce. If the evidence is incomplete, look further or leave the finding out. Prefer a few strong findings over many weak ones. This does not apply to `unneeded`, `complexity` and `duplicate` findings: report each one, also when a design asks for the thing.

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

- `Category:` exactly one of `bug`, `security`, `scope`, `placement`, `duplicate`, `unneeded`, `complexity`, `rule`, `test`, `description`. Pick the one that best names what is wrong; a rule break that is also a bug is `bug` with a `Rule:` line. Not reused is `duplicate`; a hard-to-read folder structure is `placement`.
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
   - `### Checks with nothing found`: scope, not needed, too complex, not reused and placement, in a line each, saying what was compared.
   - `### Limits`: the rules files and skills used, whether the bug pass ran and why, and anything that could not be checked.

The short part never says anything the folded part contradicts. A person who reads only the short part must still know whether the pull request is ready and where to look.

Do not change the rules yourself. A person decides on a rule candidate, and the change goes in as its own small pull request.

When you are asked to review a change you wrote yourself in the same session, say so at the top of the review.
