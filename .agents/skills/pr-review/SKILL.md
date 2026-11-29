---
name: pr-review
description: Review a change in Carte de bucate (working tree, branch, commit range or pull request) against the project's own rules in .agents/rules, using the language review skills in .agents/skills for the code itself. Use for every code review in this project, by any agent, locally before push and on GitHub pull requests, and before pushing a change to run the repository's checks.
---

# Pull request review

One review for every change, whoever wrote it. It checks two things: that the code works (with the language skills already in `.agents/skills`) and that it follows our rules (with the files in `.agents/rules`). The review only reads and reports. It never edits files, pushes, approves or merges. A person still reviews every pull request.

This file is the same in every repository of the project. The original is in `CarteDeBucate`; change it there first, then copy it.

## Before you push

The author's agent runs the repository's checks before every push, and fixes what they find before asking for a review:

- **Backend change in `CarteDeBucate`:** run `./scripts/check-backend.sh`. It runs the same checks as the pull request workflow: formatting and analyzers, a build where warnings fail, all tests, and line coverage. A failure blocks the push. When it warns that line coverage is below the bar, add tests for the new code, or say in the pull request why not.
- Say in the pull request's "How it was tested" which checks ran and what they reported.

A reviewer treats a missing check run, or an unanswered coverage warning, as a finding under *Tests prove behaviour* or *A pull request is small and explains itself*.

## Workflow

1. **Scope.** Establish the exact change and its base. A base given by the caller wins: the `pre-push` hook passes one, and on GitHub the base is the pull request's base branch. Review only that change.
2. **Rules.** Read every file in `.agents/rules/`: `principles.md` always, and the area rules that exist in this repository (`web.md`, `backend.md`). Read `AGENTS.md` for the process rules that apply to a change: the work item in the title and branch, staying in scope, no secrets.
3. **Language skills.** For each kind of changed file, load the matching skill from `.agents/skills/` and follow its review priorities and checks:
   - C#, `.csproj`, Razor views, migrations, .NET tests: `dotnet-code-review`.
   - JavaScript, the Chrome extension and its manifest, Vitest tests: `javascript-code-review`.
   - When no skill matches a file type (for example TypeScript and React before a skill exists for them), review it against the rules and for plain correctness, and say so in the summary.
4. **Read and trace.** Read the full diff, then the callers, contracts, configuration and tests needed to verify behaviour. Trace a realistic execution path before raising a finding, as the language skills describe. Run focused tests or checks only when they add real confidence and are allowed.
5. **Check the rules.** Go through the changed lines with the rules open. A rule finding names the rule, points to the changed line and says what the break costs a reader or a user. Rules that need care:
   - *Build only what the ticket asks* and *Stay inside the ticket*: compare the change with the work item named in the title or branch. If you cannot read the work item, flag only changes that are plainly unrelated to the rest of the change.
   - *No new dependency unless the design names it*: any added package, npm dependency, GitHub Action or other outside code is a finding unless the pull request description or a linked design names it.
   - *Delete, do not keep just in case*: dead code, commented-out code, unused parameters left behind.
   - *Fail loudly, at the edge*: errors caught and dropped, fallbacks that hide a failure.
   - *Tests prove behaviour*: a bug fix without a test that fails before the fix; tests that check private details instead of the promised behaviour.
   - *A pull request is small and explains itself*: on a pull request, a description that does not say what changed, how it was verified and where to look hardest.
   - Area rules such as tokens, building blocks or translation keys in `web.md` are rules too: a hard-coded colour in a component is a finding, not a style preference.
6. **Rank.** Order findings by severity, then confidence. Prefer a few strong findings over many weak ones.

Do not report formatting, naming taste or refactoring preferences that no rule asks for. Do not report a rule break that the change did not introduce. If the evidence is incomplete, look further or leave the finding out.

## Severity

The same levels as the language skills:

- `P0 - Critical`: immediate security compromise, widespread data loss, or a release-blocking failure.
- `P1 - High`: a serious defect likely to affect normal use, or a broken security boundary.
- `P2 - Medium`: a real defect triggered by a realistic but narrower condition.
- `P3 - Low`: a limited-impact issue worth fixing; never for cosmetic style.

A rule break takes its level from what it costs. Most are `P2` or `P3`. It is `P1` or higher when it hides a defect, for example a swallowed error on a save or a secret in the code.

## Output

List findings first, ordered by severity. A finding from a language skill uses that skill's format. A rule finding, or a finding in a file no language skill covers, uses this format:

```text
[P2 - Medium] Concise title
Location: path/to/file:line
Rule: principles.md 10, Fail loudly, at the edge
Problem: The concrete break and the path that triggers it.
Why it matters: The cost to a reader, a user, the data or security.
Suggested fix: The smallest safe correction.
```

Leave out the `Rule:` line when no rule applies. When a language skill's finding also breaks a rule, add the `Rule:` line to it.

Keep locations tight, on changed lines where possible. Do not combine unrelated findings.

If there are no findings, say so plainly. End with one line naming the rules files and language skills used, and any limit on the review, such as tests that could not be run.

## Repeating findings

When the same finding comes up again, the rules are missing something. Add a section `Rule candidate` after the findings when either is true:

- the same kind of finding appears in two or more places in this change, and no rule covers it;
- an earlier review that you can see (for example comments on recent pull requests on GitHub) already reported the same kind of finding.

Give the pattern, where it was seen, and a proposed rule in one or two sentences, or better an automatic check (a lint rule, a test, a script) that would catch it. Do not change the rules yourself. A person decides, and the change goes in as its own small pull request.

## Who reviews

Where possible the reviewer is a different model than the one that wrote the code. Before push, the hook asks Codex. On GitHub, the Claude GitHub Action reviews. When you are asked to review a change you wrote yourself in the same session, say so at the top of the review.
