---
name: plane-page-edit
description: Change part of an existing Plane page in Carte de bucate (mark a page Ready, fix a line, add a paragraph or an index row) in seconds, without reading or writing the whole page through the agent. Use for every edit of an existing Plane page by any agent. Not for creating a page or rewriting a whole page; use the Plane MCP for those. Not for work items; the Plane MCP is already fast for them.
---

# Plane page edit

This skill is the same in every repository of the project. The original is in `CarteDeBucate`; change it there first, then copy it.

The Plane MCP returns a page body three times and only accepts the whole body back, so a one-line edit through it takes minutes. This skill's script talks to the Plane REST API directly: you give it only the change, and it reads, checks, writes and verifies on its own. It prints one line, never the body.

## Setup, once per person

The token is personal. Never share one, and never put it in a repository, a work item, a pull request or a page.

1. In Plane: Profile Settings → Personal Access Tokens → Add personal access token. If it asks for scopes, give it read and write access to project pages.
2. Add it to your shell profile (for example `~/.zshrc`), then restart your terminal or agent app:

   ```bash
   export PLANE_API_KEY="your-token"
   ```

The script needs only Node, with no packages. If `PLANE_API_KEY` is missing, it stops and says so.

## How to edit a page

1. Get the page id from its URL (the last part after `/pages/`).
2. Write the edits to a JSON file in your scratch folder. Each edit is one of:
   - `{"find": "exact text", "replace": "new text"}`
   - `{"find": "exact text", "insert_after": "<p>new HTML</p>"}`

   The find string is matched against the page's HTML, so it must not cross a tag boundary. Short, unique sentences work best. To find the right string, run the script with `--dry-run --save <file>` and search that file.
3. Check the edits without writing:

   ```bash
   node .agents/skills/plane-page-edit/plane-page-edit.mjs <page_id> <edits.json> --dry-run
   ```

4. Write them:

   ```bash
   node .agents/skills/plane-page-edit/plane-page-edit.mjs <page_id> <edits.json>
   ```

Before you edit a page the person may have open, tell them: close the page in your browser while an agent edits it. An open page saves itself again and can undo the agent's change or blank the page name. The script's `updated_at` check cannot catch this, because the browser can save after the write.

## What the script guarantees

- Each find string matches exactly once, or nothing is written.
- No edit removes a heading.
- It reads the page again just before writing, and stops if `updated_at` changed since the first read. A very short gap before the write remains; that is accepted.
- After writing, it reads the page back and checks that the text equals what it sent and that every heading is still there.
- It refuses locked or archived pages.
- Renaming a heading counts as removing it and is refused. Rename headings through the Plane MCP or in Plane.

If it prints `ERROR`, nothing was written, unless the message says the edit was written ("WAS written", "after the write"). In that case, open the page in Plane and tell the user.

## Notes

- One edit is three GETs and one PUT. Plane allows 60 requests per minute per token.
- Plane rejects a write over about 100 KB. Before writing, the script drops the attributes Plane's editor adds by itself (classes, spacing, block ids, empty styles); Plane adds them back. A page still too large after that is refused, and nothing is written. Do not fall back to the Plane MCP (it is untested at that size): propose to the person that the page be split into smaller pages. Block ids are new after an edit, so a link or comment that points at one block may stop pointing at it.
- The workspace and project are fixed in the script (`cartedebucate`, project CDB).
