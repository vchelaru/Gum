<#
.SYNOPSIS
Tests which projects Tools/manual-ci.ps1 picks for a changed file, run against this repo's real projects
and CI test lists through manual-ci.ps1 -ListOnly, how it counts results and ends a step, and how
test-sharded.sh deals the classes. Exits 1 on any failure.

.EXAMPLE
pwsh Tools/manual-ci-tests.ps1
#>
$ErrorActionPreference = 'Stop'
$failures = 0

# $Has: lines the plan must contain, as wildcard patterns. $HasNot: patterns no line may match.
function Assert-Plan([string]$Name, [string]$Os, [string]$File, [string[]]$Has, [string[]]$HasNot = @()) {
    $output = @(& pwsh -NoProfile -File (Join-Path $PSScriptRoot 'manual-ci.ps1') -ListOnly -ListOs $Os -Files $File 2>&1 6>&1 | ForEach-Object { "$_" -replace '\s+', ' ' })
    $problems = @(
        if ($LASTEXITCODE -ne 0) { "exit code $LASTEXITCODE" }
        foreach ($pattern in $Has) { if (-not ($output -like $pattern)) { "missing: $pattern" } }
        foreach ($pattern in $HasNot) { if ($output -like $pattern) { "unexpected: $pattern" } }
    )
    if ($problems.Count -eq 0) { Write-Host "pass  $Name" }
    else { Write-Host "FAIL  $Name`n  $($problems -join "`n  ")`n  output:`n    $($output -join "`n    ")"; $script:failures++ }
}

Assert-Plan 'a tool change runs the tool tests and not the runtime tests' macos 'Tool/Gum.Avalonia/HeadOptions.cs' `
    @('test Tests/Gum.Avalonia.Tests *') @('test MonoGameGum.Tests *', 'test Tests/SkiaGum.Tests *', 'sweep *', 'NOT RUN *')

Assert-Plan 'a core change reaches the projects that reference it only through others' macos 'GumCommon/GumCommon.csproj' `
    @('test MonoGameGum.Tests *', 'test Tests/Gum.Cli.Tests *', 'test Tests/SilkNetGum.Tests *', 'test Tests/Gum.Avalonia.Tests *', 'sweep *')

Assert-Plan 'an affected project on the other OS list is named' macos 'Runtimes/RaylibGum/RaylibGum.csproj' `
    @("NOT RUN Tests/RaylibGum.Tests (only on CI's Windows list)") @('test Tests/RaylibGum.Tests *')

Assert-Plan 'an affected project on no CI list is named' macos 'Tests/Gum.Layout.Benchmarks/LayoutBenchmarkRunner.cs' `
    @('NOT RUN Tests/Gum.Layout.Benchmarks (on no CI list)')

Assert-Plan 'GPU projects never get a stream name that forces software rendering' windows 'Runtimes/RaylibGum/RaylibGum.csproj' `
    @('test Tests/RaylibGum.Tests `[gpu-2`] *') @('*`[mesa*')

Assert-Plan 'the Cli tests do not wait for the integration tests' windows 'GumCommon/GumCommon.csproj' `
    @('test Tests/Gum.Cli.Tests `[tests-1`] *!~*', 'test Tests/Gum.Cli.Tests `[gpu-2`] *', 'test MonoGameGum.Tests `[tests-2`] *', 'test Tests/MonoGameGum.IntegrationTests `[gpu-1`] 30 *')

Assert-Plan 'the CI jobs that are not test projects run or are named' windows 'GumCommon/GumCommon.csproj' `
    @('generated Tools/build-generated-code.ps1', '*Native*Aot*Smoke*') @('NOT RUN CI job Build-Generated-Code*')

Assert-Plan 'macOS names the CI jobs that only run on Windows' macos 'GumCommon/GumCommon.csproj' `
    @('NOT RUN CI job Build-Generated-Code (only on Windows)', 'NOT RUN CI job Native-AOT-Smoke (only on Windows)') @('generated *', 'aot *')

Assert-Plan 'both halves of a split project run, with their filters' windows 'MonoGameGum.Tests/BaseTestClass.cs' `
    @('test MonoGameGum.Tests *--filter "FullyQualifiedName~*', 'test MonoGameGum.Tests *--filter "FullyQualifiedName!~*') @('test Tests/Gum.Cli.Tests *')

Assert-Plan 'a file linked from another folder affects the project that links it' windows 'Gum/Content/Shaders/Outline.slang' `
    @('test Tests/RaylibGum.Tests *')

Assert-Plan 'a build file in the repo root affects every project' macos 'global.json' `
    @('Every project counts as affected*', 'test Tests/Gum.ImageDiff.Tests*', 'test Tests/Gum.Analyzers.Tests*')

Assert-Plan 'tests that read the repo without references run for any change, and a file in no project is named' macos 'Tools/verify.ps1' `
    @('test Tests/Gum.RepoHygiene.Tests *', 'WARNING In no project*Tools/verify.ps1') @('test MonoGameGum.Tests *')

Assert-Plan 'a workflow change is flagged' macos '.github/workflows/build-and-test.yaml' @('WARNING Workflows or packaging changed*')

Assert-Plan 'a docs-only change runs nothing' macos 'docs/README.md' @('Commit * 0 affected projects.') @('test *', 'NOT RUN *')

# -All in a small repo of its own, which has no origin/main. $List: the lines of the macOS list.
function Assert-All([string]$Name, [string[]]$List, [int]$ExitCode, [string]$Has) {
    $repo = Join-Path ([System.IO.Path]::GetTempPath()) "manual-ci-tests-$([guid]::NewGuid().ToString('N'))"
    $files = @{
        '.github/scripts/macos-test-groups.txt' = $List; '.github/scripts/windows-test-groups.txt' = ''
        'Tests/Gum.Avalonia.Tests/Gum.Avalonia.Tests.csproj' = '<Project><PackageReference Include="Microsoft.NET.Test.Sdk" /></Project>'
        'Tests/Real.Tests/Real.Tests.csproj' = '<Project><PackageReference Include="Microsoft.NET.Test.Sdk" /></Project>'
        'Tests/Library/Library.csproj' = '<Project />'
    }
    foreach ($file in $files.Keys) { New-Item -ItemType File -Force (Join-Path $repo $file) -Value ($files[$file] -join "`n") | Out-Null }
    Copy-Item $PSScriptRoot (Join-Path $repo 'Tools') -Filter '*.ps1' -Recurse
    git -C $repo init --quiet
    git -C $repo -c user.name=test -c user.email=test@example.com commit --quiet --allow-empty -m test
    $output = @(& pwsh -NoProfile -File (Join-Path $repo 'Tools/manual-ci.ps1') -All -ListOnly -ListOs macos 2>&1 6>&1 | ForEach-Object { "$_" -replace '\s+', ' ' })
    $exit = $LASTEXITCODE
    Remove-Item -Recurse -Force $repo
    if ($exit -eq $ExitCode -and $output -like $Has) { Write-Host "pass  $Name" }
    else { Write-Host "FAIL  $Name`n  exit code $exit, output:`n    $($output -join "`n    ")"; $script:failures++ }
}

Assert-All '-All plans the whole list without origin/main' 'macos-1 Tests/Real.Tests' 0 'test Tests/Real.Tests *'
Assert-All 'a listed folder that does not exist stops the run' 'macos-1 Tests/Real.Tests', 'macos-1 Tests/Gone' 1 'Refused: * Tests/Gone'
Assert-All 'a listed project that is no test project stops the run' 'macos-1 Tests/Real.Tests', 'macos-1 Tests/Library' 1 'Refused: * Tests/Library'

# build-generated-code.ps1 in a repo with one project and a gumcli that only exits with $CliExit; none if it is empty.
function Assert-GeneratedCode([string]$Name, [string]$CliExit, [string]$Has, [string]$HasNot) {
    $repo = Join-Path ([System.IO.Path]::GetTempPath()) "manual-ci-tests-$([guid]::NewGuid().ToString('N'))"
    New-Item -ItemType File -Force (Join-Path $repo 'Tests/CodeGen_One/One.gumx') | Out-Null
    if ($CliExit) { Set-Content (Join-Path $repo 'gumcli.ps1') "exit $CliExit" }
    git -C $repo init --quiet
    git -C $repo add .
    git -C $repo -c user.name=test -c user.email=test@example.com commit --quiet -m test
    Push-Location $repo
    $output = @(& pwsh -NoProfile -File (Join-Path $PSScriptRoot 'build-generated-code.ps1') -Cli ./gumcli.ps1 2>&1 | ForEach-Object { "$_" })
    $exit = $LASTEXITCODE
    Pop-Location
    Remove-Item -Recurse -Force $repo
    if ($exit -eq 1 -and $output -like $Has -and -not ($output -like $HasNot)) { Write-Host "pass  $Name" }
    else { Write-Host "FAIL  $Name`n  exit code $exit, output:`n    $($output -join "`n    ")"; $script:failures++ }
}

# The small repo has no solution, so a script that gets past gumcli fails at the restore.
Assert-GeneratedCode 'a gumcli that crashes stops the generated code check' '-1073741819' '::error::codegen * exit code -1073741819.' '*restore the generated code*'
Assert-GeneratedCode 'a gumcli that is missing stops the generated code check' '' '*gumcli.ps1*' '*finished in*'
Assert-GeneratedCode 'a gumcli that skips broken elements does not stop the generated code check' '1' '::error::restore the generated code *' '::error::codegen *'

. (Join-Path $PSScriptRoot 'manual-ci-lib.ps1')

function Assert-Equal([string]$Name, $Actual, $Expected) {
    if ("$Actual" -ceq "$Expected") { Write-Host "pass  $Name" }
    else { Write-Host "FAIL  $Name`n  expected: $Expected`n  actual:   $Actual"; $script:failures++ }
}

# Writes the files of a TestResults folder and returns its path.
function New-Results([hashtable]$Files) {
    $folder = Join-Path ([System.IO.Path]::GetTempPath()) "manual-ci-tests-$([guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory $folder | Out-Null
    foreach ($name in $Files.Keys) { Set-Content (Join-Path $folder $name) $Files[$name] }
    $folder
}

function Get-Summary($Row) { "$($Row.Result) $($Row.Passed)/$($Row.Failed)/$($Row.Skipped) $($Row.Seconds) s [$($Row.FailedTests -join ', ')]" }

$avalonia = 'Tests/Gum.Avalonia.Tests'
$shardStart = "Test run for C:\repo\Tests\Gum.Avalonia.Tests\bin\Release\net10.0\Gum.Avalonia.Tests.dll (.NETCoreApp,Version=v10.0)"
$trx = @'
<TestRun><Results><UnitTestResult testName="A.Tests.Works" outcome="Passed" />
<UnitTestResult testName="A.Tests.Breaks(text: &quot;x&quot;)" outcome="Failed" /></Results>
<TestDefinitions><UnitTest storage="c:\repo\tests\gum.avalonia.tests\bin\release\net10.0\gum.avalonia.tests.dll" /></TestDefinitions>
<ResultSummary><Counters total="3" executed="2" passed="1" failed="1" /></ResultSummary></TestRun>
'@

# One process finished and wrote a trx, the other was killed in the middle of a line.
$killedShard = @(
    $shardStart
    '[xUnit.net 00:10:50.64]     B.Tests.Drags(isFirst: True) [FAIL]'
    '  Passed B.Tests.Quick [< 1 ms]'
    '  Failed B.Tests.Drags(isFirst: True) [1 m 2 s]'
    '  Error Message:'
    '   Shouldly.ShouldAssertException : value should be 50f but was 40f'
    '  Standard Output Messages:'
    '   Failed B.Tests.NotAResultLine [3 ms]'
    '  Skipped B.Tests.Mac [1 ms]'
    '  Failed B.Tests.Resizes [629 ms]'
    '  Passed B.Tests.Cut'
)
$folder = New-Results @{
    'shard-avalonia-head-0.log' = @($shardStart, '  Failed A.Tests.Breaks(text: "x") [5 ms]', '  Passed A.Tests.Works [5 ms]', 'Results File: C:\repo\TestResults\avalonia-head-0.trx')
    'shard-avalonia-head-1.log' = $killedShard
    'avalonia-head-0.trx' = $trx
}
$row = (Read-TestResults $folder ([ordered]@{ $avalonia = 0 }))[$avalonia]
Assert-Equal 'a killed process is counted from its log, a finished one from its trx only' (Get-Summary $row) `
    'FAILED 2/3/2 0 s [B.Tests.Drags(isFirst: True), B.Tests.Resizes, A.Tests.Breaks(text: "x")]'

$seen = [System.Collections.Generic.HashSet[string]]::new()
$open = [System.IO.FileStream]::new((Join-Path $folder 'shard-avalonia-head-1.log'), 'Open', 'Write', 'Read')
Assert-Equal 'failures are named while a process still writes its log' (@(Get-NewFailures $folder $seen) -join ', ') `
    'A.Tests.Breaks(text: "x"), B.Tests.Drags(isFirst: True), B.Tests.Resizes'
$open.Dispose()
Add-Content (Join-Path $folder 'shard-avalonia-head-1.log') "`n  Failed B.Tests.Later [2 s]"
Assert-Equal 'a failure is named once' (@(Get-NewFailures $folder $seen) -join ', ') 'B.Tests.Later'
Remove-Item -Recurse $folder

$services = 'Tests/Gum.ProjectServices.Tests'
$bundle = 'Tests/Gum.Bundle.Tests'
$cli = 'Tests/Gum.Cli.Tests'
$folder = New-Results @{
    'stream-tests-3.log' = @(
        "=== $services (stream tests-3, limit 10 min) ==="
        'Test run for C:\repo\Tests\Gum.ProjectServices.Tests\bin\Release\net10.0\Gum.ProjectServices.Tests.dll (.NETCoreApp,Version=v10.0)'
        '  Passed C.Tests.One [4 s]'
        '  Skipped C.Tests.Two [1 ms]'
        'The active test run was aborted. Reason: Test host process crashed : Project file not found'
        "=== $services finished in 601 s, exit 124 ==="
        "=== $bundle (stream tests-3, limit 10 min) ==="
        'Test run for C:\repo\Tests\Gum.Bundle.Tests\bin\Release\net10.0\Gum.Bundle.Tests.dll (.NETCoreApp,Version=v10.0)'
        '  Passed D.Tests.One [4 s]')
    'stream-gpu-1.log' = @("=== $cli (stream gpu-1, limit 10 min) ===", 'Results File: C:\repo\TestResults\cli.trx', "=== $cli finished in 270 s, exit 0 ===")
    'cli.trx' = $trx -replace 'gum.avalonia.tests', 'gum.cli.tests' -replace 'total="3" executed="2"', 'total="1" executed="1"' -replace '<UnitTestResult[^>]*Failed[^>]*>', ''
}
$rows = Read-TestResults $folder ([ordered]@{ $services = 1; $bundle = 1; $cli = 2 })
Assert-Equal 'a project killed at its time limit keeps its counts' (Get-Summary $rows[$services]) 'TIMED OUT 1/0/1 601 s []'
Assert-Equal 'a project still running when its step was killed does not pass' (Get-Summary $rows[$bundle]) 'NOT FINISHED 1/0/0 0 s []'
Assert-Equal 'a split project with a part that never ran does not pass' (Get-Summary $rows[$cli]) 'NOT FINISHED 1/0/0 270 s []'
$rows = Read-TestResults $folder ([ordered]@{ $cli = 1 })
Assert-Equal 'a finished project passes' (Get-Summary $rows[$cli]) 'passed 1/0/0 270 s []'
Remove-Item -Recurse $folder

# A filter that matches nothing leaves exit code 0, and a trx with no tests or none at all.
$folder = New-Results @{
    'stream-tests-1.log' = @(
        "=== $cli (stream tests-1, limit 10 min) ===", 'Results File: C:\repo\TestResults\cli.trx', "=== $cli finished in 270 s, exit 0 ==="
        "=== $cli (stream tests-1, limit 10 min) ===", 'Results File: C:\repo\TestResults\cli-empty.trx', "=== $cli finished in 3 s, exit 0 ==="
        "=== $bundle (stream tests-1, limit 10 min) ==="
        'Test run for C:\repo\Tests\Gum.Bundle.Tests\bin\Release\net10.0\Gum.Bundle.Tests.dll (.NETCoreApp,Version=v10.0)'
        'No test matches the given testcase filter `FullyQualifiedName~Gone` in C:\repo\Tests\Gum.Bundle.Tests\bin\Release\net10.0\Gum.Bundle.Tests.dll'
        "=== $bundle finished in 3 s, exit 0 ===")
    'cli.trx' = $trx -replace 'gum.avalonia.tests', 'gum.cli.tests' -replace 'total="3" executed="2"', 'total="1" executed="1"' -replace '<UnitTestResult[^>]*Failed[^>]*>', ''
    'cli-empty.trx' = $trx -replace 'gum.avalonia.tests', 'gum.cli.tests' -replace 'total="3" executed="2" passed="\d+"', 'total="0" executed="0" passed="0"' -replace '<UnitTestResult[^>]*>', ''
}
$rows = Read-TestResults $folder ([ordered]@{ $cli = 2; $bundle = 1 })
Assert-Equal 'a split project with a part that found no test does not pass' (Get-Summary $rows[$cli]) 'RAN NO TESTS 1/0/0 273 s []'
Assert-Equal 'a filter that matches nothing does not pass without a trx either' (Get-Summary $rows[$bundle]) 'RAN NO TESTS 0/0/0 3 s []'
Remove-Item -Recurse $folder

function Get-SizeText([string]$Os, [int]$Threads) { $size = Get-RunSize $Os $Threads; "$($size.Streams) streams, $($size.Shards) shards, limits x$($size.LimitFactor)" }
Assert-Equal 'a big Windows computer runs no more processes than help' (Get-SizeText windows 22) '4 streams, 5 shards, limits x2'
Assert-Equal 'a small Windows computer runs fewer' (Get-SizeText windows 8) '2 streams, 3 shards, limits x2'
Assert-Equal 'macOS uses a third of its cores and the limits of CI' (Get-SizeText macos 18) '6 streams, 6 shards, limits x1'

Assert-Equal 'a group without options gets the default limit and prints every test' (Get-GroupArguments '') '10 --logger "console;verbosity=normal"'
Assert-Equal 'a group keeps its own limit, logger and filter' (Get-GroupArguments '15 --logger "console;verbosity=detailed" --filter "A|B"') '15 --logger "console;verbosity=detailed" --filter "A|B"'

Assert-Equal 'a time limit grows, with and without its own number' "$((Get-GroupArguments '15 --x' 2) -split ' ' | Select-Object -First 1) $((Get-GroupArguments '' 2) -split ' ' | Select-Object -First 1)" '30 20'

# Runs the real test-sharded.sh with a stand-in for dotnet that lists $Classes and writes down each process's filter.
# Returns the classes of each process, as "A B | C". $Times: the lines of the times file, or $null for no file.
$bash = if ($IsWindows) { [System.IO.Path]::GetFullPath((Join-Path (git --exec-path) '../../../bin/bash.exe')) } else { 'bash' }
function Get-Deal([string[]]$Classes, $Times, [int]$Shards = 3, [string]$RunShards = '') {
    $folder = New-Results @{
        'list.txt' = @('The following Tests are available:') + @($Classes | ForEach-Object { "    N.$_.One"; "    N.$_.Two(x: 1.5)" })
        'dotnet' = @('#!/usr/bin/env bash', 'case "$*" in *--list-tests*) cat list.txt; exit;; esac'
            'while [ $# -gt 0 ]; do case "$1" in --logger) name="$2";; --filter) filter="$2";; esac; shift; done'
            'echo "$filter" > "${name##*=}.filter"') -join "`n"
    }
    if ($null -ne $Times) { Set-Content (Join-Path $folder 'times.txt') ($Times -join "`n") -NoNewline }
    Push-Location $folder
    $env:CLASS_TIMES = 'times.txt'; $env:RUN_SHARDS = $RunShards
    $output = & $bash -c 'chmod +x dotnet; PATH="$PWD:$PATH" bash "$0" x.csproj "$1" t' ("$PSScriptRoot/../.github/scripts/test-sharded.sh" -replace '\\', '/') $Shards 2>&1
    $exit = $LASTEXITCODE
    $env:CLASS_TIMES = $null; $env:RUN_SHARDS = $null
    Pop-Location
    $deal = foreach ($i in 0..($Shards - 1)) {
        $file = Join-Path $folder "t-$i.trx.filter"
        if (Test-Path $file) { ((Get-Content $file) -replace 'FullyQualifiedName~N\.' -replace '\.(?=\||$)' -replace '\|', ' ').Trim() } else { '-' }
    }
    Remove-Item -Recurse $folder
    if ($exit -eq 0) { $deal -join ' | ' } else { "exit code ${exit}: $output" }
}

$classes = 'A', 'B', 'C', 'D', 'E', 'F', 'G'
$byName = 'C F | A D G | B E'
Assert-Equal 'without times the classes are dealt by name' (Get-Deal $classes $null) $byName
Assert-Equal 'with times every process gets about the same time' `
    (Get-Deal $classes @('900 N.A', '100 N.B', '100 N.C', '500 N.D', '300 N.E', '400 N.F', '400 N.G')) 'A | B D E | C F G'
Assert-Equal 'a class without a time goes where its name puts it, the others around it' `
    (Get-Deal $classes @('900 N.A', '100 N.B', '100 N.C', '500 N.D', '300 N.E', '400 N.F')) 'A | B F G | C D E'
Assert-Equal 'jobs that split the processes ignore their times' (Get-Deal $classes @('900 N.A', '1 N.B', '1 N.C') -RunShards '0 1') 'C F | A D G | -'

# Whatever the file holds, every class runs once.
$badTimes = [ordered]@{
    'empty' = @(''); 'only classes that are gone' = '5 N.Gone', '7 N.Old'; 'all zero' = @($classes | ForEach-Object { "0 N.$_" })
    'a class twice' = '900 N.A', '5 N.A', '5 N.B'; 'half a line at the end' = '900 N.A', '40 N.'
    'no numbers' = 'x N.A', '-5 N.B', 'nan N.C', '1e9 N.D', '5', 'N.E', '5 N.F more'; 'Windows line ends' = "900 N.A`r", "5 N.B`r"
    'huge numbers' = "$('9' * 400) N.A", "$('9' * 400) N.B", '5 N.C'; 'bytes that are no text' = "$([char]0)$([char]0xFFFD)$([char]27) N.A", '5 N.B'
}
foreach ($case in $badTimes.Keys) {
    $deal = Get-Deal $classes $badTimes[$case]
    Assert-Equal "every class runs once with a times file that is wrong: $case" (($deal -split ' ' | Where-Object { $_ -notin '|', '-' } | Sort-Object) -join ' ') ($classes -join ' ')
}

$folder = New-Results @{
    'head-0.trx' = '<UnitTestResult testName="N.A.One" duration="00:00:01.2500000" /><UnitTestResult testName="N.A.Two(x: 1.5, s: &quot;a.b(&quot;)" duration="00:01:00.0000000" />'
    'head-1.trx' = '<UnitTestResult testName="N.Outer+Inner.One" duration="00:00:00.0020000" /><UnitTestResult testName="N.B.Skipped" outcome="NotExecuted" />'
    'other.trx' = '<UnitTestResult testName="N.C.One" duration="00:00:01" />'
}
$timesFile = Join-Path $folder 'times.txt'
Set-Content $timesFile 'old'
Save-ClassTimes $folder 'head-*.trx' $timesFile
Assert-Equal 'the times of a run are added up per class' ((Get-Content -Raw $timesFile) -replace "`n", ';') '61250 N.A;0 N.B;2 N.Outer+Inner;'
foreach ($case in @{ 'the file cannot be written' = 'gone/times.txt'; 'the file cannot be replaced' = 'taken' }.GetEnumerator()) {
    New-Item -ItemType Directory -Force (Join-Path $folder 'taken') | Out-Null
    $output = try { Save-ClassTimes $folder 'head-*.trx' (Join-Path $folder $case.Value) 6>&1 } catch { "threw: $_" }
    $left = @(Get-ChildItem $folder -Recurse -Filter "*$PID*").Count
    Assert-Equal "times that are not saved are a warning: $($case.Key)" "$("$output" -replace ':.*'), $left left" 'WARNING      The class times were not saved, 0 left'
}
Remove-Item -Recurse $folder

$language = $env:DOTNET_CLI_UI_LANGUAGE
$env:DOTNET_CLI_UI_LANGUAGE = 'de'
$info = [System.Diagnostics.ProcessStartInfo]::new('dotnet')
Set-StepEnvironment $info
$env:DOTNET_CLI_UI_LANGUAGE = $language
Assert-Equal 'dotnet writes the English output that the counting reads' $info.Environment['DOTNET_CLI_UI_LANGUAGE'] 'en'

if ($IsWindows) {
    # Both ways test-concurrent.sh and test-sharded.sh start a process: from a function in the background, and directly.
    $count = 100 + $PID
    $info = [System.Diagnostics.ProcessStartInfo]::new($bash)
    $info.CreateNoWindow = $true
    foreach ($argument in '-c', "f() { timeout 60 ping -n $count 127.0.0.1 > /dev/null; }; f & ping -n $count 127.0.0.1 > /dev/null & wait") { $info.ArgumentList.Add($argument) }
    $process, $job = Start-StepProcess $info
    $getPings = { @(Get-CimInstance Win32_Process -Filter "Name='PING.EXE'" | Where-Object CommandLine -match "-n $count ") }
    for ($i = 0; $i -lt 50 -and (& $getPings).Count -lt 2; $i++) { Start-Sleep -Milliseconds 200 }
    $before = (& $getPings).Count
    Stop-StepProcess $process $job
    Start-Sleep -Milliseconds 500
    $left = & $getPings
    Assert-Equal 'stopping a Git Bash step ends everything it started' "$before started, $($left.Count) left" '2 started, 0 left'
    $left | ForEach-Object { Stop-Process -Id $_.ProcessId }
}

if ($failures -gt 0) { Write-Host "`n$failures failed"; exit 1 }
Write-Host "`nall passed"
exit 0
