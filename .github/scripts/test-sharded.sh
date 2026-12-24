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
# CLASS_TIMES (environment, optional) is a file with "<milliseconds> <class>" lines, the times of an earlier run.
# With it the classes are dealt so the shards take about equally long; a class without a time goes where its
# name puts it. Ignored with RUN_SHARDS: those jobs could hold different files, and then run a class twice or never.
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

# Prints "<shard> <class>" for each class on stdin. The file only picks the shard, so whatever it holds, each class
# gets one. Without a time: round-robin over the sorted names, which spreads a namespace's heavy classes.
deal() {
  LC_ALL=C TIMES="$1" awk -v n="$shards" '
    BEGIN {
      if (ENVIRON["TIMES"] != "")
        while ((getline line < ENVIRON["TIMES"]) > 0)
          if (split(line, part, " ") == 2 && part[1] ~ /^[0-9]+$/) times[part[2]] = part[1] + 1
    }
    { name[NR] = $0; if ($0 in times) { sum += times[$0]; known++ } else shard[NR] = NR % n }
    END {
      if (known) for (i = 1; i <= NR; i++) if (i in shard) load[shard[i]] += sum / known
      # Longest class first, each to the shard with the least to do so far.
      for (; known > 0; known--) {
        next_class = 0
        for (i = 1; i <= NR; i++)
          if (!(i in shard) && (!next_class || times[name[i]] > times[name[next_class]])) next_class = i
        least = 0
        for (k = 1; k < n; k++) if (load[k] + 0 < load[least] + 0) least = k
        shard[next_class] = least; load[least] += times[name[next_class]]
      }
      for (i = 1; i <= NR; i++) print shard[i], name[i]
    }'
}
class_times="${CLASS_TIMES:-}"
if [ -n "${RUN_SHARDS:-}" ] || [ ! -f "$class_times" ]; then class_times=""; fi
[ -n "$class_times" ] && echo "Dealing the classes by the times in $class_times."
dealt="$(echo "$classes" | deal "$class_times")" || { echo "Could not deal the classes."; exit 1; }

results="TestResults"
mkdir -p "$results"
pids=(); logs=()

for i in $run_shards; do
  # The trailing dot makes each term match exactly one class, nested ("Outer+Inner.") included.
  filter="$(echo "$dealt" | awk -v k="$i" '$1 == k { sub(/^[^ ]* /, ""); printf "%sFullyQualifiedName~%s.", (c++ ? "|" : ""), $0 }')"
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
