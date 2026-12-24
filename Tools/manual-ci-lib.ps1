# Functions of manual-ci.ps1 that manual-ci-tests.ps1 calls directly: reading test results, and ending a step.

# A running test process still has its log open for writing, so a plain read can be refused.
function Read-LogLines([string]$Path) {
    $stream = [System.IO.FileStream]::new($Path, 'Open', 'Read', 'ReadWrite, Delete')
    $reader = [System.IO.StreamReader]::new($stream)
    try { return $reader.ReadToEnd() -split '\r?\n' }
    finally { $reader.Dispose() }
}

# The line `dotnet test` prints per test at normal verbosity: "  Failed Ns.Class.Method(args) [1 m 2 s]".
$testLine = [regex]'^  (?<Outcome>Passed|Failed|Skipped) (?<Name>.+) \[(< )?\d+ (ms|s|m|h)( \d+ (ms|s|m|h))*\]$'

# How many test processes run at once besides the GPU streams and the sweep, and by how much CI's time limits grow,
# for a computer with this many threads. On Windows more processes hardly finish sooner but slow every test, so slow
# projects hit their limit. The limits are for hangs, so they leave room.
function Get-RunSize([string]$Os, [int]$Threads) {
    $third = [Math]::Max(3, [int][Math]::Floor($Threads / 3))
    if ($Os -eq 'windows') {
        $shards = [Math]::Min(5, $third)
        return [pscustomobject]@{ Streams = $shards - 1; Shards = $shards; LimitFactor = 2 }
    }
    return [pscustomobject]@{ Streams = $third; Shards = $third; LimitFactor = 1 }
}

# The time limit and extra arguments of a test group line, with the logger that prints $testLine for every test.
function Get-GroupArguments([string]$Rest, [int]$LimitFactor = 1) {
    $minutes, $arguments = if ($Rest -match '^(\d+)\s*(.*)$') { [int]$Matches[1], $Matches[2] } else { 10, $Rest }
    if ($arguments -notmatch 'console;verbosity=') { $arguments = "--logger `"console;verbosity=normal`" $arguments" }
    return "$($minutes * $LimitFactor) $arguments".TrimEnd()
}

function Get-TestLogs([string]$Results) {
    Get-ChildItem $Results -File | Where-Object { $_.Name -like 'stream-*.log' -or $_.Name -like 'shard-*.log' } | Sort-Object Name
}

# Writes the time of each test class in the trx files as "<milliseconds> <class>" lines, for test-sharded.sh.
# A failure is only a warning: the times make the next run faster and say nothing about this one.
function Save-ClassTimes([string]$Results, [string]$Filter, [string]$File) {
    $new = "$File.$PID"
    try {
        $times = @{}
        foreach ($trx in Get-ChildItem $Results -Filter $Filter) {
            foreach ($m in [regex]::Matches((Get-Content -Raw -LiteralPath $trx.FullName), '<UnitTestResult [^>]*>')) {
                if ($m.Value -notmatch ' testName="([^"(]+)\.[^".(]+[("]') { continue }
                $class = [System.Net.WebUtility]::HtmlDecode($Matches[1])
                # A skipped test can have no duration.
                $times[$class] += if ($m.Value -match ' duration="([^"]+)"') { [timespan]::Parse($Matches[1], [cultureinfo]::InvariantCulture).TotalMilliseconds } else { 0 }
            }
        }
        $lines = foreach ($class in $times.Keys | Sort-Object) { "$([long]$times[$class]) $class`n" }
        # Moved into place whole, because a run in another worktree can read or save it at the same time. Not with
        # Move-Item -Force, which deletes the old file first on macOS and fails when two runs do that together.
        Set-Content $new ($lines -join '') -NoNewline -ErrorAction Stop
        [System.IO.File]::Move($new, $File, $true)
    }
    catch {
        Write-Host "WARNING      The class times were not saved: $($_.Exception.Message)"
        Remove-Item $new -ErrorAction Ignore
    }
}

# The failed tests in the logs that are not in $Seen yet; adds them to it.
function Get-NewFailures([string]$Results, [System.Collections.Generic.HashSet[string]]$Seen) {
    foreach ($log in Get-TestLogs $Results) {
        foreach ($line in Read-LogLines $log.FullName) {
            if (-not $line.StartsWith('  Failed ')) { continue }
            $m = $testLine.Match($line)
            if ($m.Success -and $Seen.Add($m.Groups['Name'].Value)) { $m.Groups['Name'].Value }
        }
    }
}

# One row per project folder, from the logs and trx files in $Results. $Expected: how many `dotnet test` runs of
# test-concurrent.sh each folder has; 0 when the caller judges the project by its step's exit code. A process that
# was killed wrote no trx, so its tests are counted from its log, and its project never passes. Neither does one
# where a `dotnet test` run found no test, such as a part of a split project whose filter matches nothing.
function Read-TestResults([string]$Results, [System.Collections.Specialized.OrderedDictionary]$Expected) {
    $rows = [ordered]@{}
    foreach ($folder in $Expected.Keys) {
        $rows[$folder] = [pscustomobject]@{
            Result = ''; Passed = 0; Failed = 0; Skipped = 0; Seconds = 0; Bad = $null; Counted = $false; Empty = $false
            Ended = 0; FromLog = $false; FailedTests = [System.Collections.Generic.List[string]]::new()
        }
    }
    $findRow = {
        param([string]$assembly)
        $assembly = $assembly -replace '\\', '/'
        $folder = $rows.Keys | Where-Object { $assembly -like "*/$_/bin/*" } | Select-Object -First 1
        if ($folder) { $rows[$folder] }
    }

    foreach ($log in Get-TestLogs $Results) {
        $runs = [System.Collections.Generic.List[object]]::new()
        $run = $null
        foreach ($line in Read-LogLines $log.FullName) {
            if ($line.StartsWith('  ')) {
                if (-not $run) { continue }
                $m = $testLine.Match($line)
                if (-not $m.Success) { continue }
                switch ($m.Groups['Outcome'].Value) {
                    'Passed' { $run.Passed++ }
                    'Skipped' { $run.Skipped++ }
                    'Failed' { $run.FailedTests.Add($m.Groups['Name'].Value) }
                }
            }
            elseif ($line -match '^Test run for (.+\.dll)') {
                $run = [pscustomobject]@{ Row = (& $findRow $Matches[1]); Trx = $null; Passed = 0; Skipped = 0; FailedTests = [System.Collections.Generic.List[string]]::new() }
                $runs.Add($run)
            }
            elseif ($line -match '^=== (.+) finished in (\d+) s, exit (\d+) ===') {
                $row = $rows[$Matches[1]]
                $run = $null
                if (-not $row) { continue }
                $row.Ended++
                $row.Seconds += [int]$Matches[2]
                # 124 is what `timeout` exits with.
                if ($Matches[3] -ne '0') { $row.Bad = if ($Matches[3] -eq '124') { 'TIMED OUT' } else { 'FAILED' } }
            }
            elseif ($run -and $run.Row -and $line -match '^No test (matches|is available)') { $run.Row.Empty = $true }
            elseif ($run -and $line -match '^Results File: .*?([^\\/]+\.trx)$') { $run.Trx = Join-Path $Results $Matches[1] }
        }
        foreach ($run in $runs) {
            if (-not $run.Row -or ($run.Trx -and (Test-Path -LiteralPath $run.Trx))) { continue }
            $run.Row.FromLog = $true
            $run.Row.Passed += $run.Passed; $run.Row.Skipped += $run.Skipped; $run.Row.Failed += $run.FailedTests.Count
            $run.Row.FailedTests.AddRange($run.FailedTests)
        }
    }

    foreach ($trx in @(Get-ChildItem $Results -Filter '*.trx')) {
        $text = Get-Content -Raw -LiteralPath $trx.FullName
        if ($text -notmatch ' storage="(?<p>[^"]+)"') { continue }
        $row = & $findRow $Matches['p']
        if (-not $row -or $text -notmatch '<Counters total="(\d+)" executed="(\d+)" passed="(\d+)"') { continue }
        $row.Counted = $true
        if ($Matches[1] -eq '0') { $row.Empty = $true }
        $row.Passed += [int]$Matches[3]; $row.Failed += [int]$Matches[2] - [int]$Matches[3]; $row.Skipped += [int]$Matches[1] - [int]$Matches[2]
        foreach ($m in [regex]::Matches($text, '<UnitTestResult [^>]*>')) {
            if ($m.Value -match 'outcome="Failed"' -and $m.Value -match 'testName="([^"]+)"') { $row.FailedTests.Add([System.Net.WebUtility]::HtmlDecode($Matches[1])) }
        }
    }

    foreach ($folder in $rows.Keys) {
        $row = $rows[$folder]
        $row.Result = if ($row.Bad) { $row.Bad }
        elseif ($row.Failed -gt 0) { 'FAILED' }
        elseif ($row.Empty) { 'RAN NO TESTS' }
        elseif ($row.FromLog -or $row.Ended -lt $Expected[$folder]) { 'NOT FINISHED' }
        elseif (-not $row.Counted) { 'NO RESULT' }
        else { 'passed' }
    }
    return $rows
}

# On Windows, Process.Kill($true) misses some of what Git Bash started, because the parent links are gone. A job
# object holds every process started after the assignment, so the type is compiled here and not when it is needed.
if ($IsWindows -and -not ('ManualCi.Job' -as [type])) {
    Add-Type -Namespace ManualCi -Name Job -MemberDefinition @'
[DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr CreateJobObject(IntPtr attributes, string name);
[DllImport("kernel32.dll")] public static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
[DllImport("kernel32.dll")] public static extern bool TerminateJobObject(IntPtr job, uint exitCode);

public static System.Diagnostics.Process Start(System.Diagnostics.ProcessStartInfo info, out IntPtr job)
{
    job = CreateJobObject(IntPtr.Zero, null);
    System.Diagnostics.Process process = System.Diagnostics.Process.Start(info);
    AssignProcessToJobObject(job, process.Handle);
    return process;
}
'@
}

function Set-StepEnvironment([System.Diagnostics.ProcessStartInfo]$Info) {
    $Info.Environment['MSBUILDTERMINALLOGGER'] = 'off'
    # Read-TestResults reads the English output.
    $Info.Environment['DOTNET_CLI_UI_LANGUAGE'] = 'en'
    # MSBuild nodes that stay alive would keep the output pipe open.
    $Info.Environment['MSBUILDDISABLENODEREUSE'] = '1'
    # As in CI: a GL test that finds no context fails instead of skipping, and allocation tests explain themselves.
    $Info.Environment['GUM_REQUIRE_GL'] = '1'
    $Info.Environment['GUM_ALLOCATION_EVENTS'] = '1'
    foreach ($variable in 'GALLIUM_DRIVER', 'LIBGL_ALWAYS_SOFTWARE') { [void]$Info.Environment.Remove($variable) }
}

# Native AOT links with the C++ tools of Visual Studio, which the .NET SDK does not bring.
function Test-NativeLinker {
    if (-not $IsWindows) { return $false }
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    return (Test-Path $vswhere) -and [bool](& $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath)
}

# Starts a process whose descendants Stop-StepProcess can end. Job is zero on other systems, where killing the
# process tree is enough.
function Start-StepProcess([System.Diagnostics.ProcessStartInfo]$Info) {
    $job = [IntPtr]::Zero
    $process = if ($IsWindows) { [ManualCi.Job]::Start($Info, [ref]$job) } else { [System.Diagnostics.Process]::Start($Info) }
    return $process, $job
}

function Stop-StepProcess([System.Diagnostics.Process]$Process, [IntPtr]$Job) {
    if ($Job -ne [IntPtr]::Zero) { [void][ManualCi.Job]::TerminateJobObject($Job, 1) }
    if (-not $Process.HasExited) { $Process.Kill($true) }
    $Process.WaitForExit()
}
