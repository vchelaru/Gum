#!/usr/bin/env python3
"""Evaluate the Changes job's path filters against a pull request's changed files.

Replaces dorny/paths-filter in the Changes job so the PR-files API is read once and a
"diff temporarily unavailable" answer (code not_available) is retried (#8687). Any other
API failure fails the step.

Matching follows dorny/paths-filter v3: picomatch globs with dot files included, a renamed
file counts as both its old and new path, and a filter is 'true' when any changed file
matches it. A file matches when ANY pattern matches, or ALL patterns for a filter named in
EVERY (where '!pattern' means "does not match pattern").

Inputs (environment):
  FILTERS  filter blocks in the same YAML shape dorny takes:  name:  /  - 'glob'
  EVERY    space-separated filter names evaluated with every-pattern semantics
  REPO, PR the pull request to read (GH_TOKEN for gh)
Writes name=true|false per filter to $GITHUB_OUTPUT.

--files-from <path> reads the file list from a file instead of the API (local checks only).
"""
import os
import re
import subprocess
import sys
import time

ATTEMPTS = 5
RETRY_DELAY_SECONDS = 20


UNSUPPORTED_GLOB_CHARACTERS = set("{}[]()!+@")


def glob_to_regex(glob):
    # Only *, ** and ? are translated; braces, classes and extglobs would silently never match.
    unsupported = UNSUPPORTED_GLOB_CHARACTERS.intersection(glob)
    if unsupported:
        sys.exit(f"Unsupported glob syntax {''.join(sorted(unsupported))} in '{glob}'; "
                 "only *, ** and ? (and a leading !) are supported.")
    i, out = 0, ""
    while i < len(glob):
        if glob.startswith("**/", i):
            out += "(?:.*/)?"
            i += 3
        elif glob.startswith("/**", i) and i + 3 == len(glob):
            out += "(?:/.*)?"
            i += 3
        elif glob.startswith("**", i):
            out += ".*"
            i += 2
        elif glob[i] == "*":
            out += "[^/]*"
            i += 1
        elif glob[i] == "?":
            out += "[^/]"
            i += 1
        else:
            out += re.escape(glob[i])
            i += 1
    return re.compile(out + r"\Z")


def make_predicate(pattern):
    if pattern.startswith("!"):
        regex = glob_to_regex(pattern[1:])
        return lambda f: regex.match(f) is None
    regex = glob_to_regex(pattern)
    return lambda f: regex.match(f) is not None


def parse_filters(text):
    filters, current = {}, None
    for raw in text.splitlines():
        line = raw.strip()
        if not line or line.startswith("#"):
            continue
        if line.startswith("- "):
            if current is None:
                sys.exit(f"Pattern before any filter name: {raw}")
            filters[current].append(line[2:].strip().strip("'\""))
        elif line.endswith(":"):
            current = line[:-1].strip()
            filters[current] = []
        else:
            sys.exit(f"Unrecognized filter line: {raw}")
    return filters


def fetch_changed_files(repo, pr):
    # Renamed files count as their new and old path, as dorny does.
    jq = '.[] | .filename, (select(.status == "renamed") | .previous_filename)'
    cmd = ["gh", "api", "--paginate", f"repos/{repo}/pulls/{pr}/files?per_page=100", "--jq", jq]
    for attempt in range(1, ATTEMPTS + 1):
        result = subprocess.run(cmd, capture_output=True, text=True)
        if result.returncode == 0:
            return [line for line in result.stdout.splitlines() if line]
        sys.stderr.write(result.stderr)
        # gh prints the error message to stderr and the error body to stdout.
        answer = result.stderr + result.stdout
        if "not_available" not in answer and "diff is temporarily unavailable" not in answer:
            sys.exit(f"Reading the PR's changed files failed (exit {result.returncode}); not retrying.")
        if attempt == ATTEMPTS:
            sys.exit(f"GitHub's diff was still unavailable after {ATTEMPTS} attempts.")
        print(f"::warning::GitHub's diff is temporarily unavailable (attempt {attempt}/{ATTEMPTS}); retrying in {RETRY_DELAY_SECONDS}s.")
        time.sleep(RETRY_DELAY_SECONDS)


def main():
    filters = parse_filters(os.environ["FILTERS"])
    every = set(os.environ.get("EVERY", "").split())
    unknown = every - filters.keys()
    if unknown:
        sys.exit(f"EVERY names unknown filters: {' '.join(sorted(unknown))}")

    if len(sys.argv) == 3 and sys.argv[1] == "--files-from":
        with open(sys.argv[2], encoding="utf-8") as f:
            files = [line.strip() for line in f if line.strip()]
    else:
        files = fetch_changed_files(os.environ["REPO"], os.environ["PR"])
    print(f"{len(files)} changed paths")

    lines = []
    for name, patterns in filters.items():
        predicates = [make_predicate(p) for p in patterns]
        quantifier = all if name in every else any
        matched = [f for f in files if quantifier(p(f) for p in predicates)]
        lines.append(f"{name}={'true' if matched else 'false'}")
        print(f"{name}: {'true' if matched else 'false'} ({len(matched)} matching)")

    output = os.environ.get("GITHUB_OUTPUT")
    if output:
        with open(output, "a", encoding="utf-8") as f:
            f.write("\n".join(lines) + "\n")


if __name__ == "__main__":
    main()
