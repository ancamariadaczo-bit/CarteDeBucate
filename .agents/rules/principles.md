# Engineering principles

How we write code in Carte de bucate. Agents write the code and people review every change, so these rules exist to make a change easy to review and hard to get wrong. Read them before writing code.

This file is the same in every repository of the project. The original is in `CarteDeBucate`; change it there first, then copy it.

## How we write code

1. **Build only what the ticket asks (YAGNI).** No options, settings or hooks for a future that may not come. Unused flexibility is code someone must still read and maintain.
2. **Choose the simplest thing that works (KISS).** If two designs do the job, take the one a newcomer understands faster. Clever code costs more in review than it saves in typing.
3. **Repeat twice, extract on the third.** A shared helper made too early guesses wrong about what is really common. Three real uses show the true shape.
4. **Hide a lot behind a small door.** Each feature exposes a few functions and keeps the rest private. Others can then change the inside without breaking anything.
5. **Reuse what is there, and follow its structure.** Before writing anything, search for what already exists, whatever it is: a component, hook, helper, type, package, script, skill, token or check. Reuse it instead of writing something similar. If it almost fits, extend it rather than copy it. Rule 3 still holds: when the thing is not a shared piece yet, a second copy is fine, and the third is extracted. Put new code where similar code already lives, and name it the same way. A consistent codebase is one you can navigate by guessing.
6. **Names say what, comments say why.** If a name needs a comment to be understood, fix the name. A comment must tell the reader something the code cannot show.
   - Allowed: a reason. A trap or a known limit. A security or platform constraint. A link to the source of a choice that is not obvious. A header on a workflow or script, saying what it is for and what it needs. A label inside a long data list. A note on temporary code that names the work item which removes it.
   - Not allowed: a comment that restates the code or the configuration. Plans, and every other mention of a work item. The history of a change, which belongs in the commit message. A doc comment that repeats the signature, unless the build requires one, as in a published library; elsewhere a public member needs one only when it adds a fact. Text left over from a template. Commented-out code (rule 8).
   - How it reads: plain prose in full sentences, written so that a reader who does not know the code understands it. No compressed shorthand: no arrows, no dropped words, no abbreviations only the author knows.
7. **No new dependency unless the design names it.** Every package is code we did not review and must keep updated. The DTD is where that choice is made, by a person.
8. **Delete, do not keep just in case.** Dead code and commented-out code mislead readers. Git remembers everything.
9. **Stay inside the ticket.** Do not tidy or fix nearby code in the same pull request. Report what you noticed, so the reviewer reads one change, not three.
10. **Fail loudly, at the edge.** Check input where it enters the system, then trust it inside. Never swallow an error silently, because a hidden failure is found by a user.
11. **Tests prove behaviour, not lines.** Test what the code promises, through its door, so tests survive a rewrite of the inside. Every bug fix starts with a test that fails.
12. **A pull request is small and explains itself.** One sub-item, one pull request. It says, briefly, what changed and how it was verified, so a person can read it before the review.

## How the rules change

When the same review comment comes up twice, the agent proposes a new rule or, better, an automatic check, as a small pull request. A person approves it. Agents never change the rules on their own.
