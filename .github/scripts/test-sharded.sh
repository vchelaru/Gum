#!/usr/bin/env bash
# Runs one xunit test project as N concurrent `dotnet test` processes, each over a share of the test
# classes. The Avalonia head tests set DisableTestParallelization (one headless Application and one
# graphics device per process), so a single process runs them one at a time and leaves the runner's
# other cores idle. Separate processes share no statics, so this is safe; each shard gets its own
# temp folder so the few fixed-name temp files (saved frames, screenshots) cannot collide either.
#
# Usage: test-sharded.sh <csproj> <shards> <trx-name-prefix> [extra dotnet test args...]
#
# RUN_SHARDS (environment, optional) lists the shard numbers to run here, e.g. "0 1 2" of 6. The jobs
# that split a project pass the same <shards> and cover every number between them. Default: all.
#
# TEST_FILTER (environment, optional) is a `dotnet test` filter that narrows the tests first, e.g. "Category=Display".
#
# Every class the build lists lands in exactly one shard, so a new class needs no edit here.
# Expects the project already built in Release (it passes --no-build).
set -uo pipefail

project="$1"; shards="$2"; trx_prefix="$3"; shift 3

narrow=(); [ -n "${TEST_FILTER:-}" ] && narrow=(--filter "$TEST_FILTER")
list="$(dotnet test "$project" --configuration Release --no-build --list-tests ${narrow[@]+"${narrow[@]}"})" || {
  echo "$list"; echo "Could not list tests."; exit 1; }

# Listed tests are indented lines "Ns.Class.Method" or "Ns.Class.Method(args)"; keep the class part.
# LC_ALL=C on the sort only: jobs that split the shards must number the classes the same way.
classes="$(echo "$list" | grep -E '^    [A-Za-z_]' | sed -E 's/^ +//; s/\(.*$//; s/\.[^.]+$//' | LC_ALL=C sort -u)"
count="$(echo "$classes" | grep -c . || true)"
if [ "$count" -eq 0 ]; then echo "No test classes were listed."; exit 1; fi
run_shards="${RUN_SHARDS:-$(seq -s ' ' 0 $((shards - 1)))}"
echo "Sharding $count test classes across $shards shards; running $run_shards."

results="TestResults"
mkdir -p "$results"
pids=(); logs=()

for i in $run_shards; do
  # Round-robin over the sorted names spreads a namespace's heavy classes across the shards.
  # The trailing dot makes each term match exactly one class, nested ("Outer+Inner.") included.
  filter="$(echo "$classes" | awk -v n="$shards" -v k="$i" 'NR % n == k { printf "%sFullyQualifiedName~%s.", (c++ ? "|" : ""), $0 }')"
  [ -z "$filter" ] && continue
  [ -n "${TEST_FILTER:-}" ] && filter="($TEST_FILTER)&($filter)"

  tmp="$(mktemp -d)"
  if command -v cygpath >/dev/null 2>&1; then tmp="$(cygpath -w "$tmp")"; fi
  log="$results/shard-$trx_prefix-$i.log"
  logs+=("$log")
  TMPDIR="$tmp" TMP="$tmp" TEMP="$tmp" dotnet test "$project" --configuration Release --no-build \
    --logger "trx;LogFileName=$trx_prefix-$i.trx" --results-directory "$results" \
    --filter "$filter" "$@" > "$log" 2>&1 &
  pids+=($!)
done

# An interrupt or cancel sends SIGINT/SIGTERM; show what each shard printed so far, since the logs are
# otherwise only printed after the shards finish. This may not fire when the runner kills the step on
# its timeout; the uploaded shard-*.log artifact is the reliable record.
dump_logs() {
  for log in "${logs[@]}"; do
    echo "::group::Shard log on interrupt: $log"
    cat "$log"
    echo "::endgroup::"
  done
}
trap 'dump_logs; exit 143' INT TERM

failed=0
for idx in "${!pids[@]}"; do
  wait "${pids[$idx]}" || failed=1
  echo "::group::${logs[$idx]}"
  cat "${logs[$idx]}"
  echo "::endgroup::"
done

exit $failed
