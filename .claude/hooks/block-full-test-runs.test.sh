#!/bin/bash
# Tests for block-full-test-runs.sh. Pipes Bash-tool hook payloads into the hook and checks
# the exit code (0 = allowed, 2 = blocked). Run: bash .claude/hooks/block-full-test-runs.test.sh
# Payloads are JSON as Claude Code sends them, so \n and \" are JSON escapes.
hook="$(dirname "$0")/block-full-test-runs.sh"
failures=0

check() {
  expected=$1
  name=$2
  command_json=$3
  printf '{"session_id":"s","hook_event_name":"PreToolUse","tool_name":"Bash","tool_input":{"command":"%s","description":"d"}}' "$command_json" \
    | bash "$hook" 2>/dev/null
  actual=$?
  if [ "$actual" -eq "$expected" ]; then
    echo "PASS  $name"
  else
    echo "FAIL  $name (expected $expected, got $actual)"
    failures=$((failures + 1))
  fi
}

allowed=0
blocked=2

check $blocked "plain unfiltered run" 'dotnet test Tests/Foo/Foo.csproj'
check $allowed "--filter" 'dotnet test Tests/Foo/Foo.csproj --filter \"FooTests\"'
check $allowed "--filter=value" 'dotnet test Tests/Foo/Foo.csproj --filter=FooTests'
check $allowed "verify.ps1" 'pwsh Tools/verify.ps1'
check $allowed "manual-ci.ps1" 'pwsh Tools/manual-ci.ps1'
check $blocked "full run after manual-ci.ps1" 'pwsh Tools/manual-ci.ps1 && dotnet test Tests/Foo/Foo.csproj'
check $allowed "dotnet build" 'dotnet build Gum.slnx'
check $allowed "GUM_ALLOW_FULL_TESTS=1 prefix" 'GUM_ALLOW_FULL_TESTS=1 dotnet test Tests/Foo/Foo.csproj'
check $blocked "other env prefix" 'FOO=1 dotnet test Tests/Foo/Foo.csproj'
check $blocked "after cd &&" 'cd x && dotnet test Tests/Foo/Foo.csproj'
check $blocked "after ;" 'echo hi; dotnet test'
check $blocked "after ||" 'false || dotnet test'
check $blocked "after newline" 'echo hi\ndotnet test'
check $blocked "allow flag on a different command" 'GUM_ALLOW_FULL_TESTS=1 echo hi && dotnet test'
check $blocked "filter on a different command" 'dotnet test && dotnet test x --filter Y'
check $allowed "double-quoted string" 'git commit -m \"blocks dotnet test without filter\"'
check $allowed "single-quoted string" "echo 'run dotnet test here'"
check $allowed "multi-line quoted string" 'git commit -m \"line one\ndotnet test\nline three\"'
check $allowed "heredoc body" 'cat > f.md <<'"'"'EOF'"'"'\nUse dotnet test with a filter.\ndotnet test\nEOF'
check $blocked "command after heredoc" 'cat > f.md <<EOF\nnotes\nEOF\ndotnet test'
check $allowed "dotnet test-like word" 'dotnet testx'
check $blocked "namespace filter, two namespaces" 'dotnet test Tests/Foo/Foo.csproj --filter \"MonoGameGum.Tests.Runtimes|MonoGameGum.Tests.Forms\"'
check $blocked "namespace filter with property prefix" 'dotnet test Tests/Foo/Foo.csproj --filter \"FullyQualifiedName~MonoGameGum.Tests.Forms\"'
check $blocked "namespace filter, unquoted --filter=" 'dotnet test Tests/Foo/Foo.csproj --filter=Gum.Tests.Forms'
check $blocked "namespace filter, single-quoted" "dotnet test Tests/Foo/Foo.csproj --filter 'Gum.Tests.Forms'"
check $blocked "one class and one namespace" 'dotnet test Tests/Foo/Foo.csproj --filter \"ButtonTests|Gum.Tests.Forms\"'
check $allowed "namespace filter with GUM_ALLOW_FULL_TESTS=1" 'GUM_ALLOW_FULL_TESTS=1 dotnet test Tests/Foo/Foo.csproj --filter \"Gum.Tests.Forms\"'
check $allowed "qualified class" 'dotnet test Tests/Foo/Foo.csproj --filter \"FullyQualifiedName~Gum.Forms.ButtonTests\"'
check $allowed "qualified class with trailing dot" 'dotnet test Tests/Foo/Foo.csproj --filter \"FullyQualifiedName~Gum.Forms.ButtonTests.\"'
check $allowed "qualified method" 'dotnet test Tests/Foo/Foo.csproj --filter \"FullyQualifiedName~Gum.Forms.ButtonTests.Click_Raises\"'
check $allowed "bare classes" 'dotnet test Tests/Foo/Foo.csproj --filter \"ButtonTests|ListBoxTests\"'
check $allowed "method name filter" 'dotnet test Tests/Foo/Foo.csproj --filter \"Name~Click_Raises\"'
check $blocked "bare word" 'dotnet test Tests/Foo/Foo.csproj --filter \"Runtimes\"'
check $blocked "bare word with property prefix" 'dotnet test Tests/Foo/Foo.csproj --filter \"FullyQualifiedName~Layout\"'
check $blocked "class and a bare word" 'dotnet test Tests/Foo/Foo.csproj --filter \"ButtonTests|Forms\"'
check $allowed "trait filter" 'dotnet test Tests/Foo/Foo.csproj --filter \"Category=Slow\"'
check $allowed "class in parentheses" 'dotnet test Tests/Foo/Foo.csproj --filter \"(FullyQualifiedName~Ns.ButtonTests.|FullyQualifiedName~Ns.ButtonTests+)\"'

if [ "$failures" -ne 0 ]; then
  echo "$failures failure(s)"
  exit 1
fi
echo "All passed"
