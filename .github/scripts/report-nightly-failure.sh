#!/usr/bin/env bash
# Files or updates the open issue carrying LABEL when a scheduled run's jobs fail (#8164). Every
# scheduled workflow calls this through .github/workflows/report-nightly-failure.yaml, so a broken
# nightly shows up in the issue list the next morning. One open issue per label: a later failure
# comments on it instead of opening another. Closing it is left to a person. A cancelled job counts
# as a failure, since a leg that never got a runner tested nothing. A job that never got a runner
# (cancelled with an empty runner name after about 15 minutes queued, #6282) is reported as such, and
# not at all when UNACQUIRED_RETRIED=true and the run is below attempt 3, because
# rerun-unacquired.yaml re-runs it (#9108). A cancelled or timed-out job that ran names the step that
# was running when it stopped.
#
# Env: LABEL, TITLE, LABEL_DESCRIPTION; JOB_NAME limits the report to one job (default: every job in
# the run). UNACQUIRED_RETRIED=true when rerun-unacquired.yaml covers the calling workflow.
# MIN_QUEUE_SECONDS (default 840, as in rerun-unacquired.sh). DRY_RUN=1 prints the issue body and
# posts nothing; JOBS_JSON=<file> reads the attempt's jobs from a saved API response instead of the
# API and skips the log download (local testing). GH_TOKEN (issues: write, actions: read),
# GITHUB_REPOSITORY, GITHUB_RUN_ID, GITHUB_RUN_ATTEMPT, GITHUB_SERVER_URL, GITHUB_API_URL, GITHUB_SHA
# (all set by Actions).
set -euo pipefail

: "${LABEL:?}" "${TITLE:?}"
export GH_REPO="$GITHUB_REPOSITORY"
run_url="$GITHUB_SERVER_URL/$GITHUB_REPOSITORY/actions/runs/$GITHUB_RUN_ID"

min="${MIN_QUEUE_SECONDS:-840}"
if [ -n "${JOBS_JSON:-}" ]; then
  jobs_json="$(cat "$JOBS_JSON")"
else
  jobs_json="$(gh api "repos/$GITHUB_REPOSITORY/actions/runs/$GITHUB_RUN_ID/attempts/$GITHUB_RUN_ATTEMPT/jobs?per_page=100")"
fi

# One line per failed job, fields split by the unit separator (read collapses empty tab-separated
# fields): name, conclusion, id, URL, minutes queued if it never got a runner (else empty), failed
# steps, the step running at cancel or timeout.
jobs="$(jq -r --argjson min "$min" '.jobs[]
    | select((env.JOB_NAME // "") == "" or .name == env.JOB_NAME)
    | select(.conclusion == "failure" or .conclusion == "timed_out" or .conclusion == "cancelled")
    | ((.completed_at | fromdate) - (.created_at | fromdate)) as $waited
    | [.name, .conclusion, (.id | tostring), .html_url,
       (if .conclusion == "cancelled" and (.runner_name // "") == "" and $waited >= $min then ($waited / 60 | floor | tostring) else "" end),
       ([.steps[]? | select(.conclusion == "failure") | .name] | join(", ")),
       ([.steps[]? | select(.conclusion == "cancelled" or .status == "in_progress") | .name] | join(", "))] | join("\u001f")' <<<"$jobs_json")"
if [ -z "$jobs" ]; then
  echo "No job in run $GITHUB_RUN_ID${JOB_NAME:+ named '$JOB_NAME'} failed; nothing to report."
  exit 0
fi

body="$(mktemp)"
first=1
while IFS=$'\x1f' read -r name conclusion job_id job_url queued steps running; do
  if [ -n "$queued" ] && [ "${UNACQUIRED_RETRIED:-}" = true ] && [ "$GITHUB_RUN_ATTEMPT" -lt 3 ]; then
    echo "'$name' never got a runner on attempt $GITHUB_RUN_ATTEMPT; rerun-unacquired.yaml re-runs it, so not reporting."
    continue
  fi
  tests=""
  [ -n "$queued" ] || [ -n "${JOBS_JSON:-}" ] || tests="$(curl -sSL -H "Authorization: Bearer $GH_TOKEN" "$GITHUB_API_URL/repos/$GITHUB_REPOSITORY/actions/jobs/$job_id/logs" \
    | grep -aoE ' Failed [A-Za-z_][A-Za-z0-9_.]+' | sed 's/^ Failed //' | sort -u | head -40 || true)"
  {
    [ "$first" = 1 ] || echo
    first=0
    echo "The nightly \`$name\` leg ended \`$conclusion\` on $(date -u +%Y-%m-%d) at ${GITHUB_SHA:0:9}."
    echo
    echo "- Run: $run_url"
    echo "- Job: $job_url"
    if [ -n "$queued" ]; then
      echo "- Never got a runner: cancelled after $queued minutes in the queue with no runner assigned (hosted-runner outage, run attempt $GITHUB_RUN_ATTEMPT). No step ran."
    else
      echo "- Failed step(s): ${steps:-none reported}"
      [ -z "$running" ] || echo "- Running when $conclusion: $running"
    fi
    if [ -n "$tests" ]; then
      echo "- Failed tests:"
      sed 's/^/  - `/; s/$/`/' <<<"$tests"
    fi
  } >> "$body"
done <<<"$jobs"

if [ ! -s "$body" ]; then
  echo "Nothing left to report."
  exit 0
fi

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
