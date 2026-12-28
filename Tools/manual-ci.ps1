<#
.SYNOPSIS
Runs on this computer the tests CI would run for the projects a PR affects, and prints the PR comment
the `manual-ci` label needs (CLAUDE.md "Building and Testing"). Same command on Windows and macOS.

.DESCRIPTION
Affected projects are the ones a changed file belongs to or is included by, plus every project that
references them. Their tests run as CI runs them: Release build, whole projects, this OS's list in
.github/scripts (windows-test-groups.txt, macos-test-groups.txt) through test-concurrent.sh,
Gum.Avalonia.Tests through test-sharded.sh, and Tools/project-sweep.ps1 when gumcli is affected. On Windows
also CI's jobs Build-Generated-Code and, with the C++ tools of Visual Studio, Native-AOT-Smoke.
An affected test project or CI job that does not run here is named in the output and the comment.

Differences from CI: it tests the PR's commit, not the merge with its base, and the GPU projects draw
on this computer's own GPU, not Mesa's software renderer. Pixel results can therefore differ from CI.
On Windows it runs fewer processes at once than on macOS and doubles CI's time limits (Get-RunSize).

It needs a clean working tree at the PR's head commit. It runs whole test projects on purpose;
use verify.ps1 or fast-test.ps1 while working. Logs go to TestResults/.

.PARAMETER Base
Git ref to diff against. Default: the PR's base branch on origin.

.PARAMETER Files
With -ListOnly: treat these repo-relative files as the changed set.

.PARAMETER All
Run everything on this OS's list at the current commit, whatever changed. Needs no PR and no origin/main.

.PARAMETER ListOnly
Print the plan without building or testing. Needs neither a clean tree nor a PR.

.PARAMETER ListOs
With -ListOnly: plan for 'windows' or 'macos' instead of this computer.

.PARAMETER PullRequest
The PR's number, to run in the checkout the current folder is in instead of the script's own. For a detached
checkout, or a PR whose commit doesn't have this script.

.EXAMPLE
pwsh Tools/manual-ci.ps1

.EXAMPLE
cd <the PR's checkout>; pwsh <another checkout>/Tools/manual-ci.ps1 -PullRequest 1234
#>
[CmdletBinding()]
param(
    [string]$Base,
    [string[]]$Files,
    [switch]$All,
    [switch]$ListOnly,
    [ValidateSet('windows', 'macos')][string]$ListOs,
    [int]$PullRequest
)

$ErrorActionPreference = 'Stop'
$repo = if ($PullRequest) { git rev-parse --show-toplevel } else { Split-Path -Parent $PSScriptRoot }
if (-not $repo) { throw 'The current folder is not in a git checkout.' }
Set-Location $repo
. (Join-Path $PSScriptRoot 'IncludeIndex.ps1')
. (Join-Path $PSScriptRoot 'TestProjects.ps1')
. (Join-Path $PSScriptRoot 'manual-ci-lib.ps1')

if (($Files -or $ListOs) -and -not $ListOnly) { throw '-Files and -ListOs only work with -ListOnly.' }
$os = if ($ListOs) { $ListOs } elseif ($IsWindows) { 'windows' } elseif ($IsMacOS) { 'macos' } else { throw 'CI has a test list for Windows and macOS only.' }

# --- Which commit, against what ---

function Get-Dirty { git status --porcelain | Where-Object { $_ } }
$sha = git rev-parse HEAD
$pr = $null
if (-not $ListOnly) {
    $dirty = @(Get-Dirty)
    if ($dirty.Count -gt 0) { Write-Host "Refused: the working tree has changes that are not in the commit.`n$($dirty -join "`n")"; exit 1 }
}
if (-not $ListOnly -and -not $All) {
    $pr = gh pr view @(if ($PullRequest) { $PullRequest }) --json number,url,headRefOid,baseRefName,state 2>$null | ConvertFrom-Json
    if (-not $pr -or $pr.state -ne 'OPEN') { Write-Host 'Refused: no open PR for this branch or number.'; exit 1 }
    if ($pr.headRefOid -ne $sha) { Write-Host "Refused: this is $sha, but the PR's head is $($pr.headRefOid). Push or pull first."; exit 1 }
    if (-not $Base) {
        git fetch --quiet origin $pr.baseRefName
        if ($LASTEXITCODE -ne 0) { Write-Host "Refused: could not fetch origin/$($pr.baseRefName)."; exit 1 }
        $Base = "origin/$($pr.baseRefName)"
    }
}
if (-not $Base) { $Base = 'origin/main' }

if ($All) { $changed = @() }
elseif ($Files) {
    $changed = @($Files | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() -replace '\\', '/' } | Where-Object { $_ })
    $missingFiles = @($changed | Where-Object { -not (Test-Path -LiteralPath (Join-Path $repo $_)) })
    if ($missingFiles.Count -gt 0) { Write-Host "-Files path not found: $($missingFiles -join ', ')"; exit 1 }
}
else {
    $mergeBase = git merge-base HEAD $Base
    if (-not $mergeBase) { Write-Host "No common commit with $Base."; exit 1 }
    # --no-renames lists the old path too, so the project a file moved out of counts as changed.
    $changed = @(git -c core.quotepath=off diff --name-only --no-renames $mergeBase HEAD | Where-Object { $_ })
}
# The same files CI treats as docs (the non-docs filter in build-and-test.yaml).
$changed = @($changed | Where-Object { $_ -notlike 'docs/*' -and $_ -notlike '.gitbook/*' -and $_ -notlike '*.md' })

# --- Affected projects ---

# Lines of a test group file: Stream, Folder, and Rest (time limit and extra dotnet test arguments).
function Read-Groups([string]$name) {
    foreach ($line in Get-Content (Join-Path $repo ".github/scripts/$name-test-groups.txt")) {
        if ($line -match '^\s*(#|$)') { continue }
        $stream, $folder, $rest = $line.Trim() -split '\s+', 3
        [pscustomobject]@{ Stream = $stream; Folder = $folder; Rest = $rest }
    }
}

$projects = @(git ls-files --cached --others --exclude-standard -- '*.csproj' | Where-Object { $_ -and (Test-Path -LiteralPath (Join-Path $repo $_)) })
$projectText = @{}
foreach ($project in $projects) { $projectText[$project] = Get-Content -Raw -LiteralPath (Join-Path $repo $project) }

function Get-Relative([string]$fullPath) { [System.IO.Path]::GetRelativePath($repo, $fullPath) -replace '\\', '/' }
function Get-Folder([string]$path) { (Split-Path -Parent $path) -replace '\\', '/' }

$referencedBy = @{}          # project -> projects that reference it
$referencesNothing = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
$itemOwners = [System.Collections.Generic.List[object]]::new()   # items other than Compile, linked from another folder
foreach ($project in $projects) {
    $dir = Split-Path -Parent (Join-Path $repo $project)
    $references = @([regex]::Matches($projectText[$project], '<ProjectReference\s+Include="(?<p>[^"]+)"') |
        ForEach-Object { Resolve-MsBuildPath $_.Groups['p'].Value $dir } | Where-Object { $_ } | ForEach-Object { Get-Relative $_ })
    if ($references.Count -eq 0) { [void]$referencesNothing.Add($project) }
    foreach ($reference in $references) { Add-ToIndex $referencedBy $reference.ToLowerInvariant() $project }
    foreach ($m in [regex]::Matches($projectText[$project], '<(?!Compile\b|ProjectReference\b|PackageReference\b)\w+\s+Include="(?<p>[^"]*\.\.[^"]*)"')) {
        $target = Resolve-MsBuildPath $m.Groups['p'].Value $dir
        if ($target) { $itemOwners.Add(@{ Regex = (ConvertTo-KeyRegex (Get-RepoKey $target)); Project = $project }) }
    }
}

# Build files in the repo root reach every project.
function Test-ReachesEverything([string]$file) { $file -match '^[^/]+\.(props|targets|slnx?)$' -or $file -in 'global.json', 'NuGet.config' }

# Projects a changed file belongs to or is included by.
function Get-OwnProjects([string]$file) {
    if ($file -match '\.(props|targets)$') {
        $folder = "$(Get-Folder $file)/"
        $leaf = Split-Path -Leaf $file
        return $projects | Where-Object { $_.StartsWith($folder, [System.StringComparison]::OrdinalIgnoreCase) -or $projectText[$_].Contains($leaf) }
    }
    $key = Get-Key $file
    $found = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
    # Every csproj in the nearest folder above the file, minus those that <Compile Remove> it.
    $dir = Get-Folder $file
    while ($dir) {
        $here = @($projects | Where-Object { (Get-Folder $_) -eq $dir })
        foreach ($project in $here) { if ($file -notlike '*.cs' -or -not (Test-Removed (Join-Path $repo $project) $key)) { [void]$found.Add($project) } }
        if ($here.Count -gt 0) { break }
        $dir = Get-Folder $dir
    }
    if ($file -like '*.cs' -or $file -like '*.projitems') { foreach ($project in (Find-IndirectProjects $file).Keys) { [void]$found.Add((Get-Relative $project)) } }
    foreach ($owner in $itemOwners) { if ($owner.Regex.IsMatch($key)) { [void]$found.Add($owner.Project) } }
    return $found
}

$noProject = [System.Collections.Generic.List[string]]::new()
$pending = [System.Collections.Generic.Queue[string]]::new()
$everythingBecause = @($changed | Where-Object { Test-ReachesEverything $_ })
if ($All -or $everythingBecause.Count -gt 0) { foreach ($project in $projects) { $pending.Enqueue($project) } }
foreach ($file in $changed | Where-Object { $everythingBecause -notcontains $_ }) {
    $own = @(Get-OwnProjects $file)
    if ($own.Count -eq 0) { $noProject.Add($file) }
    foreach ($project in $own) { $pending.Enqueue($project) }
}
# A CI test project with no project reference reads the repo's files itself (Gum.RepoHygiene.Tests), so
# references can't tell whether a change affects it.
$ciFolders = @((Read-Groups 'windows').Folder) + @((Read-Groups 'macos').Folder)
if ($changed.Count -gt 0) { foreach ($project in $referencesNothing) { if ($ciFolders -contains (Get-Folder $project)) { $pending.Enqueue($project) } } }
$affected = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
while ($pending.Count -gt 0) {
    $project = $pending.Dequeue()
    if (-not $affected.Add($project)) { continue }
    foreach ($user in $referencedBy[$project.ToLowerInvariant()]) { if ($user) { $pending.Enqueue($user) } }
}

# --- What runs here ---

$avalonia = 'Tests/Gum.Avalonia.Tests'
$otherOs, $otherOsName = if ($os -eq 'windows') { 'macos', 'macOS' } else { 'windows', 'Windows' }
$otherFolders = @((Read-Groups $otherOs).Folder)
$testProjects = @($projects | Where-Object {
    $name = [System.IO.Path]::GetFileNameWithoutExtension($_)
    $name -ne 'SokolGum.Tests' -and $frozenTestProjects -notcontains $name -and (Test-IsTestProject (Join-Path $repo $_))
})
# A listed folder without a test project would otherwise be left out without a word.
$testFolders = @($testProjects | ForEach-Object { Get-Folder $_ })
$missing = @(@((Read-Groups $os).Folder) + $avalonia | Where-Object { $testFolders -notcontains $_ } | Select-Object -Unique)
if ($missing.Count -gt 0) { Write-Host "Refused: CI runs these on $os, but they have no test project: $($missing -join ', ')"; exit 1 }
$affectedTests = @($testProjects | Where-Object { $affected.Contains($_) } | Sort-Object)
$affectedFolders = @($affectedTests | ForEach-Object { Get-Folder $_ })
$groups = @(Read-Groups $os | Where-Object { $affectedFolders -contains $_.Folder })
$groupFolders = @($groups | ForEach-Object Folder)
$runAvalonia = $affectedFolders -contains $avalonia
$runSweep = $affected.Contains('Tools/Gum.Cli/Gum.Cli.csproj')

# CI jobs that are not test projects. CI runs them on Windows only.
$generatedAffected = $runSweep -or @($affected | Where-Object { $_ -like 'Tests/CodeGen_*' }).Count -gt 0
$runGenerated = $generatedAffected -and $os -eq 'windows'
$aot = 'Tests/NativeAotSmoke.Harness/NativeAotSmoke.Harness.csproj'
$runAot = $affected.Contains($aot) -and $os -eq 'windows' -and (Test-NativeLinker)

$notRun = [System.Collections.Generic.List[string]]::new()
foreach ($folder in $affectedFolders) {
    if ($folder -eq $avalonia -or $groupFolders -contains $folder) { continue }
    $notRun.Add("$folder ($(if ($otherFolders -contains $folder) { "only on CI's $otherOsName list" } else { 'on no CI list' }))")
}
if ($affected.Contains($aot) -and -not $runAot) { $notRun.Add("CI job Native-AOT-Smoke ($(if ($os -eq 'windows') { 'needs the C++ tools of Visual Studio, which are not on this computer' } else { 'only on Windows' }))") }
if ($generatedAffected -and -not $runGenerated) { $notRun.Add('CI job Build-Generated-Code (only on Windows)') }
if ($All -or ($changed | Where-Object { $_ -like 'Samples/*' })) { $notRun.Add('CI workflow Samples') }

$warnings = [System.Collections.Generic.List[string]]::new()
$outOfScope = @($changed | Where-Object { $_ -like '.github/*' -or $_ -like 'Tool/Gum.Avalonia/Packaging/*' })
if ($outOfScope.Count -gt 0) { $warnings.Add("Workflows or packaging changed, which ``manual-ci`` is not for: $($outOfScope -join ', ')") }
$untested = @($noProject | Where-Object { $outOfScope -notcontains $_ })
if ($untested.Count -gt 0) { $warnings.Add("In no project, so nothing here tests them: $($untested -join ', ')") }

# The CI lists are balanced for 3 or 4 cores. A Mesa stream keeps its projects one after another but is
# renamed, because test-concurrent.sh forces software rendering on streams named "mesa*". The others are
# dealt over as many streams as fit this computer. So is the part of Gum.Cli.Tests that CI runs after
# MonoGameGum.IntegrationTests: here that would be the longest stream by far. The long projects are dealt first.
$size = Get-RunSize $os ([Environment]::ProcessorCount)
$dealt = 0
$isDealt = { $_.Stream -notlike 'mesa*' -or ($_.Stream -eq 'mesa-1' -and $_.Folder -eq 'Tests/Gum.Cli.Tests') }
$dealtGroups = @($groups | Where-Object $isDealt | Sort-Object { $_.Stream -notlike 'mesa*' } -Stable)
$manifest = @(foreach ($group in $dealtGroups + @($groups | Where-Object { -not (& $isDealt) })) {
    $stream = if ($dealtGroups -notcontains $group) { $group.Stream -replace '^mesa', 'gpu' } else { "tests-$(($dealt++ % $size.Streams) + 1)" }
    "$stream $($group.Folder) $(Get-GroupArguments $group.Rest $size.LimitFactor)"
})

Write-Host $(if ($All) { "Commit $sha, everything on the $os list." } else { "Commit $sha, $($changed.Count) changed files against $Base, $($affected.Count) affected projects." })
if ($everythingBecause.Count -gt 0) { Write-Host "Every project counts as affected, because of $($everythingBecause -join ', ')." }
foreach ($line in $manifest) { $stream, $folder, $rest = $line -split ' ', 3; Write-Host "test         $folder  [$stream] $rest".TrimEnd() }
if ($runAvalonia) { Write-Host "test         $avalonia  [$($size.Shards) shards]" }
if ($runSweep) { Write-Host 'sweep        Tools/project-sweep.ps1' }
if ($runGenerated) { Write-Host 'generated    Tools/build-generated-code.ps1' }
if ($runAot) { Write-Host "aot          $aot" }
foreach ($entry in $notRun) { Write-Host "NOT RUN      $entry" }
foreach ($entry in $warnings) { Write-Host "WARNING      $entry" }
if ($ListOnly) { exit 0 }

# --- Run ---

$results = Join-Path $repo 'TestResults'
$work = Join-Path $results 'manual-ci'
if (Test-Path $results) { Remove-Item -Recurse -Force $results }
New-Item -ItemType Directory -Force $work | Out-Null

# Starts a program with its output going to TestResults/manual-ci/<name>.log.
function Start-Step([string]$Name, [int]$Minutes, [string]$Program, [string[]]$Arguments) {
    $psi = [System.Diagnostics.ProcessStartInfo]::new($Program)
    foreach ($argument in $Arguments) { $psi.ArgumentList.Add($argument) }
    $psi.WorkingDirectory = $repo
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    Set-StepEnvironment $psi
    # Not for builds: ending the step would also end the compiler server that other builds on this computer share.
    $process, $job = if ($Program -eq $bash) { Start-StepProcess $psi } else { [System.Diagnostics.Process]::Start($psi), [IntPtr]::Zero }
    return [pscustomobject]@{
        Name = $Name; Minutes = $Minutes; Process = $process; Job = $job; Clock = [System.Diagnostics.Stopwatch]::StartNew()
        Out = $process.StandardOutput.ReadToEndAsync(); Err = $process.StandardError.ReadToEndAsync()
        Status = $null; Seconds = 0; Log = (Join-Path $work "$($Name -replace '[^\w.-]+', '-').log")
    }
}

# Names each failed test during the run, so a run that is already lost can be stopped.
$reportedFailures = [System.Collections.Generic.HashSet[string]]::new()
function Write-NewFailures {
    $new = @(Get-NewFailures $results $reportedFailures)
    foreach ($test in $new | Select-Object -First 20) { Write-Host "  failed: $test" }
    if ($new.Count -gt 20) { Write-Host "  failed: $($new.Count - 20) more, see the logs" }
}

function Wait-Steps([object[]]$Steps) {
    $sinceReport = [System.Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        $running = @($Steps | Where-Object { -not $_.Status })
        if ($running.Count -eq 0) { return }
        foreach ($step in $running) {
            if ($step.Process.HasExited) { $step.Status = if ($step.Process.ExitCode -eq 0) { 'ok' } else { 'FAILED' } }
            elseif ($step.Clock.Elapsed.TotalMinutes -gt $step.Minutes) {
                Stop-StepProcess $step.Process $step.Job
                $step.Status = "TIMED OUT after $($step.Minutes) min"
            }
            else { continue }
            $step.Seconds = [int]$step.Clock.Elapsed.TotalSeconds
            # A leftover child process can hold the pipe open after the step has ended; don't wait on it forever.
            [void][System.Threading.Tasks.Task]::WaitAll([System.Threading.Tasks.Task[]]@($step.Out, $step.Err), 20000)
            Set-Content $step.Log ((@($step.Out, $step.Err) | ForEach-Object { if ($_.IsCompleted) { $_.Result } else { '(output lost: a child process still holds the pipe)' } }) -join "`n")
            Write-Host ("{0,-8} {1,5} s  {2}" -f $step.Status, $step.Seconds, $step.Name)
        }
        if ($sinceReport.Elapsed.TotalSeconds -gt 60) {
            $names = @($Steps | Where-Object { -not $_.Status } | ForEach-Object { "$($_.Name) $([int]$_.Clock.Elapsed.TotalSeconds) s" })
            if ($names.Count -gt 0) { Write-Host "  running: $($names -join ', ')" }
            Write-NewFailures
            $sinceReport.Restart()
        }
        Start-Sleep -Milliseconds 500
    }
}

# Windows' own bash.exe is WSL; CI's scripts need the one that comes with Git.
$bash = 'bash'
if ($IsWindows) {
    $bash = [System.IO.Path]::GetFullPath((Join-Path (git --exec-path) '../../../bin/bash.exe'))
    if (-not (Test-Path $bash)) { throw "Git Bash not found at $bash." }
}

# How long each Gum.Avalonia.Tests class took in the last run, so test-sharded.sh can deal them evenly. In the git
# folder that all worktrees of this clone share: untracked, and still there when a worktree is cleaned or removed.
$classTimes = "$(git rev-parse --path-format=absolute --git-common-dir)/manual-ci-avalonia-class-times.txt"

$total = [System.Diagnostics.Stopwatch]::StartNew()
$allSteps = [System.Collections.Generic.List[object]]::new()
$quiet = @('--configuration', 'Release', '--verbosity', 'quiet', '-p:WarningLevel=0')
# Builds run one after another because they share project output; each one builds its projects in parallel.
function Invoke-Build([string]$Name, [int]$Minutes, [string[]]$Arguments, [string]$Program = 'dotnet') {
    $step = Start-Step $Name $Minutes $Program $Arguments
    $allSteps.Add($step)
    Wait-Steps @($step)
    if ($step.Status -eq 'ok') { return $true }
    Select-String -Path $step.Log -Pattern ': error |^::error::' | ForEach-Object Line | Sort-Object -Unique | Select-Object -First 20 | Out-Host
    return $false
}

$buildsOk = $true
if ($runAvalonia) {
    # The steps of .github/actions/build-avalonia-head.
    $buildsOk = (Invoke-Build 'build Gum.slnx' 15 (@('build', 'Gum.slnx') + $quiet)) -and
        (Invoke-Build 'publish gumcli for Gum.Avalonia.Tests' 10 (@('publish', 'Tools/Gum.Cli/Gum.Cli.csproj', '--self-contained', 'false', '-o', "$avalonia/bin/Release/net10.0/GumCli") + $quiet))
}
if ($buildsOk -and ($groups.Count -gt 0 -or $runSweep -or $runGenerated)) {
    # One solution filter, so projects that share references build them once.
    $toBuild = @($affectedTests | Where-Object { $groupFolders -contains (Get-Folder $_) })
    if ($runSweep -or $runGenerated) { $toBuild += 'Tools/Gum.Cli/Gum.Cli.csproj' }
    $filter = Join-Path $work 'manual-ci.slnf'
    @{ solution = @{ path = '..\..\AllLibraries.sln'; projects = @($toBuild | ForEach-Object { $_ -replace '/', '\' }) } } | ConvertTo-Json -Depth 4 | Set-Content $filter
    $buildsOk = Invoke-Build 'build test projects' 20 (@('build', $filter) + $quiet)
}

$testSteps = @()
if ($buildsOk) {
    $testSteps = @(
        if ($groups.Count -gt 0) {
            $manifestFile = 'TestResults/manual-ci/groups.txt'
            Set-Content (Join-Path $repo $manifestFile) $manifest
            Start-Step 'test projects' (35 * $size.LimitFactor) $bash @('.github/scripts/test-concurrent.sh', $manifestFile, '-')
        }
        if ($runAvalonia) {
            $env:CLASS_TIMES = $classTimes
            Start-Step 'Gum.Avalonia.Tests' (25 * $size.LimitFactor) $bash @('.github/scripts/test-sharded.sh', "$avalonia/Gum.Avalonia.Tests.csproj", "$($size.Shards)", 'avalonia-head', '--blame', '--blame-hang-timeout', '8m', '--blame-hang-dump-type', 'mini', '--logger', 'console;verbosity=normal')
        }
        if ($runSweep) {
            Start-Step 'project sweep' (15 * $size.LimitFactor) 'pwsh' @('-NoProfile', '-File', 'Tools/project-sweep.ps1', '-Gumcli', (Join-Path $repo 'Tools/Gum.Cli/bin/Release/net10.0/gumcli.dll'), '-WorkRoot', (Join-Path ([System.IO.Path]::GetTempPath()) "gum-manual-ci-$PID"))
        }
    )
    foreach ($step in $testSteps) { $allSteps.Add($step) }
    if ($testSteps.Count -gt 0) { Wait-Steps $testSteps }
}

# After the tests, one after another: they build projects the running tests use.
if ($buildsOk) {
    if ($runGenerated) {
        $gumcli = Join-Path $repo "Tools/Gum.Cli/bin/Release/net10.0/GumCli$(if ($IsWindows) { '.exe' })"
        [void](Invoke-Build 'Build-Generated-Code' (20 * $size.LimitFactor) @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'build-generated-code.ps1'), '-Cli', $gumcli) 'pwsh')
    }
    # As in CI, the harness's exit code is the assertion.
    if ($runAot) {
        $publish = @('publish', $aot, '--configuration', 'Release', '-r', 'win-x64', '--self-contained')
        foreach ($framework in 'net8.0', 'net10.0') {
            if (Invoke-Build "publish Native-AOT-Smoke $framework" (10 * $size.LimitFactor) ($publish + @('-f', $framework))) {
                [void](Invoke-Build "Native-AOT-Smoke $framework" 10 @() (Join-Path $repo "$(Get-Folder $aot)/bin/Release/$framework/win-x64/publish/NativeAotSmoke.Harness.exe"))
            }
        }
        $trimmed = "$(Get-Folder $aot)/bin/trimmed"
        if (Invoke-Build 'publish trimmed harness' (10 * $size.LimitFactor) ($publish + @('-f', 'net10.0', '-p:TrimOnly=true', '-o', $trimmed))) {
            [void](Invoke-Build 'trimmed harness on a .gumx project' 10 @('gumx') (Join-Path $repo "$trimmed/NativeAotSmoke.Harness.exe"))
        }
    }
}

# --- Report ---

$expected = [ordered]@{}
foreach ($folder in $groupFolders) { $expected[$folder] = 1 + [int]$expected[$folder] }
if ($runAvalonia) { $expected[$avalonia] = 0 }
$rows = Read-TestResults $results $expected
$avaloniaStep = $testSteps | Where-Object Name -eq 'Gum.Avalonia.Tests'
if ($avaloniaStep) { $rows[$avalonia].Seconds = $avaloniaStep.Seconds; if ($avaloniaStep.Status -ne 'ok') { $rows[$avalonia].Result = $avaloniaStep.Status } }
if ($avaloniaStep.Status -eq 'ok') { Save-ClassTimes $results 'avalonia-head-*.trx' $classTimes }
$failedTests = @($rows.Values | ForEach-Object { $_.FailedTests })

$moved = (git rev-parse HEAD) -ne $sha -or @(Get-Dirty).Count -gt 0
$ok = -not $moved -and @($allSteps | Where-Object Status -ne 'ok').Count -eq 0 -and @($rows.Values | Where-Object { $_.Result -ne 'passed' }).Count -eq 0
# The computer's model, not its name: PR comments are public.
$computer = if ($IsWindows) { "Windows $([Environment]::OSVersion.Version), $((Get-CimInstance Win32_Processor | Select-Object -First 1).Name.Trim()), $((Get-CimInstance Win32_VideoController | Select-Object -First 1).Name)" }
            else { "macOS $(sw_vers -productVersion), $(sysctl -n machdep.cpu.brand_string)" }
$behind = if (-not $All) { [int](git rev-list --count "HEAD..$Base") }

$comment = @(
    "**manual-ci: $(if ($ok) { 'passed' } else { 'FAILED' })** at $sha"
    ''
    "$computer, $([Environment]::ProcessorCount) cores, $([int]$total.Elapsed.TotalMinutes) min. $(if ($All) { "Everything on the $os list." } else { "Compared with $Base$(if ($behind) { ", which has $behind newer commits" })." })"
    ''
    if ($rows.Count -gt 0) {
        '| Project | Result | Passed | Failed | Skipped | Time |'
        '|---|---|---|---|---|---|'
        foreach ($project in $rows.Keys) { $row = $rows[$project]; "| $project | $($row.Result) | $($row.Passed) | $($row.Failed) | $($row.Skipped) | $($row.Seconds) s |" }
    }
    else { 'No test project that CI runs on this OS is affected.' }
    ''
    foreach ($step in $allSteps | Where-Object { $_.Status -ne 'ok' -or $_.Name -in 'project sweep', 'Build-Generated-Code', 'Native-AOT-Smoke' }) { "- $($step.Name): $($step.Status), $($step.Seconds) s" }
    foreach ($project in $rows.Keys) { if ($rows[$project].FromLog) { "- $project was stopped before it finished; its counts include only the tests that had run." } }
    foreach ($test in $failedTests | Sort-Object -Unique) { "- Failed: ``$test``" }
    if ($moved) { '- The commit or the working tree changed during the run, so it does not count.' }
    foreach ($entry in $warnings) { "- $entry" }
    if ($notRun.Count -gt 0) { ''; '**Affected, but not run here**'; foreach ($entry in $notRun) { "- $entry" } }
) -join "`n"
Set-Content (Join-Path $work 'comment.md') $comment

$buildSeconds = ($allSteps | Where-Object { $testSteps -notcontains $_ } | Measure-Object Seconds -Sum).Sum
Write-Host "`nBuilds took $buildSeconds s of $([int]$total.Elapsed.TotalSeconds) s. Logs: $results"
Write-Host $(if ($pr) { "To post the comment below: gh pr comment $($pr.number) --body-file TestResults/manual-ci/comment.md`n" } else { "Not for a PR: this ran everything at $sha.`n" })
Write-Host $comment
if (-not $ok) { exit 1 }
