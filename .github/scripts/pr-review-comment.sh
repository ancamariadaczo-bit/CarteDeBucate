#!/usr/bin/env bash
# Keeps the one review comment of a pull request up to date for the PR review
# workflow: `start` marks it as running, `finish` puts in the new brief or says
# why there is none. The earlier brief stays in the comment until a new one
# replaces it, so the review can compare with it.
#
# Needs GH_TOKEN, REPO, PR, RUN_URL and HEAD_SHA. `finish` also reads
# STARTED_AT (seconds since 1970, from `start`), OUTCOME (the review step's
# outcome) and STRUCTURED_OUTPUT (the review's JSON result with a `brief` field).

set -euo pipefail

MARKER='<!-- pr-review-brief -->'
BRIEF_MARKER='<!-- brief -->'
COMMIT="${HEAD_SHA:0:7}"
RUN_LINK="[View the run]($RUN_URL)"

find_comment_id() {
  gh api "repos/$REPO/issues/$PR/comments" --paginate \
    --jq ".[] | select(.user.login == \"github-actions[bot]\" and (.body | contains(\"$MARKER\"))) | .id" \
    | sed -n 1p
}

# Everything after the brief marker of the existing comment, or nothing.
earlier_brief() {
  local id="$1"
  [ -n "$id" ] || return 0
  gh api "repos/$REPO/issues/comments/$id" --jq '.body' \
    | awk -v m="$BRIEF_MARKER" 'found { print } $0 == m { found = 1 }'
}

# write_comment <id or empty> <status line> <brief>
write_comment() {
  local id="$1" status="$2" brief="$3" body
  body="$MARKER"$'\n'"$status"$'\n\n'"$BRIEF_MARKER"$'\n'"$brief"
  if [ -n "$id" ]; then
    jq -n --arg body "$body" '{body: $body}' \
      | gh api -X PATCH "repos/$REPO/issues/comments/$id" --input - --silent
  else
    jq -n --arg body "$body" '{body: $body}' \
      | gh api -X POST "repos/$REPO/issues/$PR/comments" --input - --silent
  fi
}

duration_since() {
  local seconds=$(( $(date +%s) - $1 ))
  if [ "$seconds" -ge 60 ]; then
    echo "$(( seconds / 60 ))m $(( seconds % 60 ))s"
  else
    echo "${seconds}s"
  fi
}

start() {
  local id brief status
  id="$(find_comment_id)"
  brief="$(earlier_brief "$id")"
  status="> ⏳ **Review running** on \`$COMMIT\`. $RUN_LINK"
  if [ -n "$brief" ]; then
    status+=$'\n'"> The brief below is from the previous review. It is replaced when this one finishes."
  else
    status+=$'\n'"> The brief appears here when it finishes, usually within a few minutes."
  fi
  write_comment "$id" "$status" "$brief"
  if [ -n "${GITHUB_OUTPUT:-}" ]; then
    echo "started_at=$(date +%s)" >> "$GITHUB_OUTPUT"
  fi
}

finish() {
  local id brief new_brief took status
  id="$(find_comment_id)"
  brief="$(earlier_brief "$id")"
  new_brief="$(jq -r '.brief // empty' <<< "${STRUCTURED_OUTPUT:-}" 2>/dev/null || true)"
  took="$(duration_since "${STARTED_AT:-$(date +%s)}")"

  if [ "${OUTCOME:-}" = "success" ] && [ -n "$new_brief" ]; then
    write_comment "$id" "> ✅ **Review finished** on \`$COMMIT\` in $took. $RUN_LINK" "$new_brief"
    return
  fi

  case "${OUTCOME:-}" in
    success) status="> ⚠️ **Review ended without a brief** on \`$COMMIT\` after $took. $RUN_LINK"$'\n'"> The run log says why. A pull request that changes the review workflow itself is not reviewed until the change is on \`main\`." ;;
    cancelled) status="> ⏹️ **Review stopped** on \`$COMMIT\` after $took, because it was cancelled or ran out of time. $RUN_LINK"$'\n'"> Add the label \`review-again\` to try again." ;;
    *) status="> ❌ **Review failed** on \`$COMMIT\` after $took. $RUN_LINK"$'\n'"> Add the label \`review-again\` to try again." ;;
  esac
  if [ -n "$brief" ]; then
    status+=" The brief below is from the previous review."
  fi
  write_comment "$id" "$status" "$brief"
}

case "${1:-}" in
  start) start ;;
  finish) finish ;;
  *) echo "Usage: $0 start|finish" >&2; exit 2 ;;
esac
