#!/usr/bin/env bash
# Files or updates the open issue carrying LABEL when a scheduled run's jobs fail (#8164). Every
# scheduled workflow calls this through .github/workflows/report-nightly-failure.yaml, so a broken
# nightly shows up in the issue list the next morning. One open issue per label: a later failure
# comments on it instead of opening another. Closing it is left to a person. A cancelled job counts
# as a failure, since a leg that never got a runner tested nothing.
#
# Env: LABEL, TITLE, LABEL_DESCRIPTION; JOB_NAME limits the report to one job (default: every job in
# the run). DRY_RUN=1 prints the issue body and posts nothing. GH_TOKEN (issues: write, actions: read),
# GITHUB_REPOSITORY, GITHUB_RUN_ID, GITHUB_RUN_ATTEMPT, GITHUB_SERVER_URL, GITHUB_API_URL, GITHUB_SHA
# (all set by Actions).
set -euo pipefail

: "${LABEL:?}" "${TITLE:?}"
export GH_REPO="$GITHUB_REPOSITORY"
run_url="$GITHUB_SERVER_URL/$GITHUB_REPOSITORY/actions/runs/$GITHUB_RUN_ID"

# One tab-separated line per failed job: name, conclusion, id, URL, failed steps.
jobs="$(gh api "repos/$GITHUB_REPOSITORY/actions/runs/$GITHUB_RUN_ID/attempts/$GITHUB_RUN_ATTEMPT/jobs?per_page=100" --jq '.jobs[]
    | select((env.JOB_NAME // "") == "" or .name == env.JOB_NAME)
    | select(.conclusion == "failure" or .conclusion == "timed_out" or .conclusion == "cancelled")
    | [.name, .conclusion, .id, .html_url, ([.steps[]? | select(.conclusion == "failure") | .name] | join(", "))] | @tsv')"
if [ -z "$jobs" ]; then
  echo "No job in run $GITHUB_RUN_ID${JOB_NAME:+ named '$JOB_NAME'} failed; nothing to report."
  exit 0
fi

body="$(mktemp)"
first=1
while IFS=$'\t' read -r name conclusion job_id job_url steps; do
  # dotnet test prints "  Failed Namespace.Class.Method [12 ms]" for each failed test.
  tests="$(curl -sSL -H "Authorization: Bearer $GH_TOKEN" "$GITHUB_API_URL/repos/$GITHUB_REPOSITORY/actions/jobs/$job_id/logs" \
    | grep -aoE ' Failed [A-Za-z_][A-Za-z0-9_.]+' | sed 's/^ Failed //' | sort -u | head -40 || true)"
  {
    [ "$first" = 1 ] || echo
    first=0
    echo "The nightly \`$name\` leg ended \`$conclusion\` on $(date -u +%Y-%m-%d) at ${GITHUB_SHA:0:9}."
    echo
    echo "- Run: $run_url"
    echo "- Job: $job_url"
    echo "- Failed step(s): ${steps:-none reported}"
    if [ -n "$tests" ]; then
      echo "- Failed tests:"
      sed 's/^/  - `/; s/$/`/' <<<"$tests"
    fi
  } >> "$body"
done <<<"$jobs"

if [ "${DRY_RUN:-}" = 1 ]; then
  echo "Dry run: would file or comment on the open '$LABEL' issue ('$TITLE') with:"
  cat "$body"
  exit 0
fi

gh label create "$LABEL" --color D93F0B --description "${LABEL_DESCRIPTION:-Scheduled workflow failure}" 2>/dev/null || true
existing="$(gh issue list --label "$LABEL" --state open --limit 1 --json number --jq '.[0].number // empty')"
if [ -n "$existing" ]; then
  gh issue comment "$existing" --body-file "$body"
  echo "Commented on #$existing."
else
  gh issue create --title "$TITLE" --label "$LABEL" --body-file "$body"
fi
