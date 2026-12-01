#!/usr/bin/env node
// Make small edits to a Plane project page without moving its body through the agent.
// Reads the page, applies find/replace edits, re-checks updated_at, writes it back,
// then reads it again to verify. Prints a short result, never the body.
// Node built-ins only. The token comes from PLANE_API_KEY.
//
// Usage: node plane-page-edit.mjs <page_id> <edits.json> [--dry-run] [--save <file>]
// edits.json is a list of {"find": "...", "replace": "..."} or {"find": "...", "insert_after": "..."}.

import { readFileSync, writeFileSync } from "node:fs";

const API = "https://api.plane.so/api/v1";
const WORKSPACE = "cartedebucate";
const PROJECT = "79a91058-4927-469c-a296-cf8b04f74799";
// Plane answers 413 to a write body over about 100 KB (measured 1 December 2026: 99,492 bytes passed, 104,492 failed).
const MAX_BODY_BYTES = 99_000;

const TOO_LARGE =
  "page is too large for the Plane API, even after compacting. Nothing was written. " +
  "Propose to the person that the page be split into smaller pages, then edit the part you need";

function fail(message) {
  console.error(`ERROR: ${message}`);
  process.exit(1);
}

class ReadError extends Error {}

async function call(method, pageId, token, body) {
  const url = `${API}/workspaces/${WORKSPACE}/projects/${PROJECT}/pages/${pageId}/`;
  const response = await fetch(url, {
    method,
    headers: { "X-API-Key": token, "Content-Type": "application/json" },
    body,
  });
  if (!response.ok) {
    const message = `${method} ${response.status}: ${(await response.text()).slice(0, 500)}`;
    if (method === "GET") throw new ReadError(message);
    if (response.status === 413) fail(TOO_LARGE);
    fail(message);
  }
  return response.json();
}

async function readPage(pageId, token) {
  const page = await call("GET", pageId, token);
  for (const field of ["description_html", "updated_at"]) {
    if (!(field in page)) throw new ReadError(`GET did not return ${field}; fields returned: ${Object.keys(page).sort()}`);
  }
  return page;
}

// A tag runs to the first ">" outside quotes; Plane's class values can contain ">".
const TAG = /<[a-zA-Z/](?:[^>"]|"[^"]*")*>/g;
const stripTags = (html) => html.replace(TAG, " ");
// Plane re-encodes characters when it stores HTML, so compare decoded text.
const decodeEntities = (value) =>
  value
    .replace(/&nbsp;/g, " ")
    .replace(/&lt;/g, "<")
    .replace(/&gt;/g, ">")
    .replace(/&quot;/g, '"')
    .replace(/&#39;|&apos;/g, "'")
    .replace(/&#(\d+);/g, (_, code) => String.fromCodePoint(Number(code)))
    .replace(/&#x([0-9a-f]+);/gi, (_, code) => String.fromCodePoint(parseInt(code, 16)))
    .replace(/&amp;/g, "&");
const text = (html) => decodeEntities(stripTags(html)).replace(/\s+/g, " ").trim();
const headings = (html) =>
  [...html.matchAll(/<h[1-6][^>]*>([\s\S]*?)<\/h[1-6]>/g)].map((m) => text(m[1]));
const missingFrom = (expected, actual) => expected.filter((h) => !actual.includes(h));

// Plane's own editor attributes make up most of a page's HTML. Plane adds them back when it
// stores the page, so dropping them keeps large pages under the size limit. colwidth is kept.
// Only attributes inside tags are touched, never page text.
const compactTag = (tag) =>
  tag
    .replace(/ class="[^"]*"/g, "")
    .replace(/ data-spacing-group="[a-z]+"/g, "")
    .replace(/ spellcheck="false"/g, "")
    .replace(/ data-id="[^"]*"/g, "")
    .replace(/ style=""/g, "")
    .replace(/ colspan="1"/g, "")
    .replace(/ rowspan="1"/g, "");
const compact = (html) => html.replace(TAG, compactTag);

function applyEdits(html, edits) {
  edits.forEach((edit, index) => {
    const number = index + 1;
    const count = html.split(edit.find).length - 1;
    if (count !== 1) {
      fail(`edit ${number}: find string matches ${count} times, must match once: ${JSON.stringify(edit.find.slice(0, 80))}`);
    }
    if ("replace" in edit) html = html.replace(edit.find, () => edit.replace);
    else if ("insert_after" in edit) html = html.replace(edit.find, () => edit.find + edit.insert_after);
    else fail(`edit ${number}: needs "replace" or "insert_after"`);
  });
  return html;
}

function parseArgs(argv) {
  const positional = [];
  const options = { dryRun: false, save: null };
  for (let i = 0; i < argv.length; i++) {
    if (argv[i] === "--dry-run") options.dryRun = true;
    else if (argv[i] === "--save") options.save = argv[++i];
    else positional.push(argv[i]);
  }
  if (positional.length !== 2) fail("usage: node plane-page-edit.mjs <page_id> <edits.json> [--dry-run] [--save <file>]");
  return { pageId: positional[0], editsFile: positional[1], ...options };
}

const args = parseArgs(process.argv.slice(2));
const token = process.env.PLANE_API_KEY;
if (!token) fail("PLANE_API_KEY is not set. Create your own Plane personal access token and export it (see SKILL.md).");
const edits = JSON.parse(readFileSync(args.editsFile, "utf8"));

const failOnRead = (error) => fail(error.message);
const before = await readPage(args.pageId, token).catch(failOnRead);
if (before.is_locked || before.archived_at) fail("page is locked or archived");
if (args.save) writeFileSync(args.save, before.description_html);

const newHtml = applyEdits(before.description_html, edits);
const removed = missingFrom(headings(before.description_html), headings(newHtml));
if (removed.length) fail(`edits would remove headings: ${JSON.stringify(removed)}`);
const compactHtml = compact(newHtml);
if (text(compactHtml) !== text(newHtml)) fail("compacting would change the page text; nothing was written");
const body = JSON.stringify({ description_html: compactHtml });
const bodyBytes = Buffer.byteLength(body);
if (bodyBytes > MAX_BODY_BYTES) {
  fail(`${TOO_LARGE} (${bodyBytes} bytes to send, limit about ${MAX_BODY_BYTES})`);
}
if (args.dryRun) {
  console.log(`OK dry run: ${edits.length} edit(s) apply cleanly to '${before.name}' (${bodyBytes} bytes to send)`);
  process.exit(0);
}

if ((await readPage(args.pageId, token).catch(failOnRead)).updated_at !== before.updated_at) {
  fail("page changed since it was read; run again");
}
await call("PUT", args.pageId, token, body);

// From here on the page has changed, so every failure must say so.
let after;
try {
  after = await readPage(args.pageId, token);
} catch (error) {
  fail(`the edit WAS written, but reading it back failed (${error.message}); check the page in Plane`);
}
if (text(after.description_html) !== text(newHtml)) {
  fail("page text after the write differs from what was sent; check the page in Plane");
}
const missing = missingFrom(headings(newHtml), headings(after.description_html));
if (missing.length) fail(`headings missing after the write: ${JSON.stringify(missing)}`);
console.log(`OK: ${edits.length} edit(s) written to '${after.name}', updated_at ${after.updated_at}`);
