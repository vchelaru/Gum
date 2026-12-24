#!/usr/bin/env bash
# Re-runs a workflow run's failed jobs, up to 3 attempts in total, when GitHub never gave a job a runner (#6282). Such a job
# sits in the queue for about 15 minutes and is then cancelled with an empty runner name
# ("The job was not acquired by Runner of type hosted"); it is a hosted-runner outage, not a test
# result. A job that ran and failed, a run cancelled by a newer run or by a CI label change
# (fast-ci-label.yaml restarts that one itself), and the third attempt are left alone.
#
# Usage: rerun-unacquired.sh <run-id> <attempt> [--dry-run]
# Env: MIN_QUEUE_SECONDS (default 840): a job counts as unacquired only if it was cancelled without a
# runner after waiting at least this long, so cancelling a run by hand never matches.
set -uo pipefail

run="$1"; attempt="$2"; dry="${3:-}"
min="${MIN_QUEUE_SECONDS:-840}"
repo="${GITHUB_REPOSITORY:-vchelaru/Gum}"

unacquired="$(gh api "repos/$repo/actions/runs/$run/attempts/$attempt/jobs?per_page=100" --paginate \
  --jq ".jobs[] | select(.conclusion == \"cancelled\" and ((.runner_name // \"\") == \"\") and ((.completed_at | fromdate) - (.created_at | fromdate) >= $min)) | .name")" || {
  echo "Could not read the jobs of run $run attempt $attempt."; exit 1; }

if [ -z "$unacquired" ]; then echo "Run $run attempt $attempt: no unacquired jobs."; exit 0; fi
echo "Run $run attempt $attempt has jobs that never got a runner:"; echo "$unacquired" | sed 's/^/  /'

if [ "$attempt" -ge 3 ]; then echo "Already attempt $attempt; not re-running again."; exit 0; fi

# A push or a label change cancels jobs that may have queued this long too. Re-running the old commit
# would cancel the newer run, and re-running only the failed jobs would keep the old scope.
read -r pr sha started event branch workflow <<< "$(gh api "repos/$repo/actions/runs/$run/attempts/$attempt" \
  --jq '"\(.pull_requests[0].number // "none") \(.head_sha) \(.run_started_at) \(.event) \(.head_branch) \(.workflow_id)"')"
[ -n "$started" ] || { echo "Could not read run $run attempt $attempt."; exit 1; }
# Runs of one PR, and pushes to main, share a concurrency group, so re-running an older one would replace the newest.
same=""
if [ "$event" = "pull_request" ]; then same="head_sha=$sha"; elif [ "$event $branch" = "push main" ]; then same="branch=main"; fi
if [ -n "$same" ]; then
  newest="$(gh api "repos/$repo/actions/workflows/$workflow/runs?event=$event&$same&per_page=1" --jq '.workflow_runs[0].id')" || {
    echo "Could not read the newest run."; exit 1; }
  if [ "$newest" != "$run" ]; then echo "Run $newest is newer; not re-running."; exit 0; fi
fi
if [ "$pr" != "none" ]; then
  head="$(gh api "repos/$repo/pulls/$pr" --jq .head.sha)" || { echo "Could not read PR $pr."; exit 1; }
  if [ "$head" != "$sha" ]; then echo "PR $pr has a newer commit; not re-running."; exit 0; fi
  changed="$(gh api "repos/$repo/issues/$pr/events?per_page=100" --paginate --jq ".[] | select((.event == \"labeled\" or .event == \"unlabeled\") and (.label.name == \"fast-ci\" or .label.name == \"manual-ci\") and .created_at >= \"$started\") | .created_at")" || {
    echo "Could not read the label changes of PR $pr."; exit 1; }
  if [ -n "$changed" ]; then echo "A CI label of PR $pr changed during this attempt; fast-ci-label.yaml restarts it."; exit 0; fi
fi

if [ "$dry" = "--dry-run" ]; then echo "Dry run: would re-run the failed jobs."; exit 0; fi
gh run rerun "$run" --failed --repo "$repo"
