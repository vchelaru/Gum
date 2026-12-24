<#
.SYNOPSIS
Focused pre-push check: runs only the test classes this branch added or changed (which also builds
the projects they depend on), builds any changed source project no changed test covers (a changed .cs
or .projitems also builds every csproj that links or imports it, directly or through a .props), runs the
guard tests that read the changed files' source (Architecture folder of a test project), and prints
per-step status, errors, test summaries, the log path and last lines of a failed step, and warnings on lines this branch changed (only projects
that actually recompiled report warnings; an up-to-date project is skipped by MSBuild). CI runs the
full matrix; this is the fast loop, not a copy of CI.

.PARAMETER Base
Git ref to diff against. Default origin/main.

.PARAMETER Files
Treat these repo-relative files as the changed set (every line changed) instead of diffing against Base.
Comma-joined paths are split; a path that does not exist exits 1.

.PARAMETER ListOnly
Print the test, guard and build steps the changed files resolve to, then exit without running them.

.EXAMPLE
pwsh Tools/verify.ps1
#>
[CmdletBinding()]
param(
    [string]$Base = 'origin/main',
    [string[]]$Files,
    [switch]$ListOnly
)

$ErrorActionPreference = 'Continue'
$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo

. (Join-Path $PSScriptRoot 'IncludeIndex.ps1')

# Changed line ranges per file (lower-cased, backslash-relative path -> list of [start, end]).
# A warning counts as "new" when it sits on a line this branch added or changed; a file with
# hundreds of pre-existing nullable warnings would otherwise drown the one you introduced.
# The diff starts where this branch left Base, so commits merged into Base since then are not
# treated as this branch's changes.
$changedLines = @{}
# From bash, `-Files a,b` arrives as the one string "a,b", so split it; a path that does not exist
# would otherwise resolve to nothing and the run would check nothing.
if ($Files) {
    $Files = @($Files | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $missingFiles = @($Files | Where-Object { -not (Test-Path -LiteralPath (Join-Path $repo $_)) })
    if ($missingFiles.Count -gt 0) {
        Write-Error "-Files path not found (repo-relative, comma separated): $($missingFiles -join ', ')" -ErrorAction Continue
        exit 1
    }
}
$diffBase = git merge-base HEAD $Base 2>$null
if (-not $diffBase) { $diffBase = $Base }
# The outer @() keeps a one-file list an array: an if statement unrolls its output, and a lone string
# would later concatenate with the untracked files instead of appending them.
$changedFiles = @(if ($Files) { $Files | ForEach-Object { $_ -replace '\\', '/' } } else { git diff --name-only $diffBase 2>$null | Where-Object { $_ } })
foreach ($file in $changedFiles) {
    if ($Files) { $changedLines[(Get-Key $file)] = @(, @(1, [int]::MaxValue)); continue }
    $ranges = @()
    # Group names avoid 'count': on the $Matches hashtable that resolves to Hashtable.Count.
    foreach ($hunk in @(git diff -U0 $diffBase -- $file 2>$null | Where-Object { $_ -match '^@@ .* \+(?<first>\d+)(,(?<len>\d+))? @@' })) {
        [void]($hunk -match '^@@ .* \+(?<first>\d+)(,(?<len>\d+))? @@')
        [int]$first = $Matches['first']
        [int]$len = if ($Matches.ContainsKey('len')) { $Matches['len'] } else { 1 }
        if ($len -gt 0) { $ranges += , @($first, ($first + $len - 1)) }
    }
    $changedLines[(Get-Key $file)] = $ranges
}
$untracked = @(if (-not $Files) { git ls-files --others --exclude-standard | Where-Object { $_ } })
foreach ($file in $untracked) {
    $changedLines[(Get-Key $file)] = @(, @(1, [int]::MaxValue))
}
$changedFiles += $untracked

# Every csproj in the nearest folder above the file: a folder can hold several (Runtimes/GumShapes has
# a MonoGame and a KNI project), and each compiles the file through its default glob.
function Find-Projects([string]$file) {
    $dir = Split-Path -Parent (Join-Path $repo $file)
    while ($dir -and $dir.Length -ge $repo.Length) {
        $csprojs = @(Get-ChildItem -Path $dir -Filter *.csproj -File -ErrorAction SilentlyContinue | ForEach-Object FullName)
        if ($csprojs.Count -gt 0) { return $csprojs }
        $dir = Split-Path -Parent $dir
    }
    return @()
}

# First ProjectReference/Import (followed through ProjectReferences) missing on this machine, such as
# the ../FlatRedBall sibling or the fna submodule, else $null. A project that cannot build here is
# reported as unverified instead of failing.
function Find-MissingDependency([string]$csproj, [System.Collections.Generic.HashSet[string]]$seen) {
    if (-not $seen.Add($csproj)) { return $null }
    $dir = Split-Path -Parent $csproj
    foreach ($m in [regex]::Matches((Get-Content -Raw $csproj), '<(?:ProjectReference\s+Include|Import\s+Project)="(?<p>[^"]+)"')) {
        $path = Resolve-MsBuildPath $m.Groups['p'].Value $dir
        if (-not $path) { continue }
        if (-not (Test-Path $path)) { return [System.IO.Path]::GetRelativePath($repo, $path) }
        $missing = if ($path -like '*.csproj') { Find-MissingDependency $path $seen }
        if ($missing) { return $missing }
    }
    return $null
}

. (Join-Path $PSScriptRoot 'TestProjects.ps1')

# Changed test classes (the classes each changed file declares) grouped by test project, and
# changed source projects. Every changed .cs and .projitems is also resolved through the include
# index, so a file linked into other projects builds those too.
$testFilters = @{}
$sourceProjects = [System.Collections.Generic.HashSet[string]]::new()
$indirectProjects = [ordered]@{}
$unbuilt = [System.Collections.Generic.List[string]]::new()
foreach ($file in ($changedFiles | Where-Object { $_ -like '*.cs' -or $_ -like '*.projitems' })) {
    $projects = if ($file -like '*.cs') { @(Find-Projects $file | Where-Object { -not (Test-Removed $_ (Get-Key $file)) }) } else { @() }
    $via = Find-IndirectProjects $file
    if ($projects.Count -eq 0 -and $via.Count -eq 0) { $unbuilt.Add("$file (no project directory and no csproj, .projitems or .props includes it)"); continue }
    foreach ($indirect in $via.Keys | Where-Object { $projects -notcontains $_ }) {
        if (-not $indirectProjects.Contains($indirect)) { $indirectProjects[$indirect] = [System.Collections.Generic.List[string]]::new() }
        $indirectProjects[$indirect].Add("$file ($($via[$indirect]))")
    }
    $classes = @(Get-DeclaredClasses $file)
    foreach ($project in $projects) {
        if ((Test-IsTestProject $project) -and $classes.Count -eq 0) {
            # No class to filter on (AssemblyInfo.cs, global usings, a deleted file): build the project.
            Write-Host "no test class  $file, building its project only"
            [void]$sourceProjects.Add($project)
        }
        elseif (Test-IsTestProject $project) {
            if (-not $testFilters.ContainsKey($project)) { $testFilters[$project] = @() }
            $testFilters[$project] += @($classes | ForEach-Object { Get-ClassFilterTerms $_.Namespace $_.Class })
        }
        else {
            [void]$sourceProjects.Add($project)
        }
    }
}

# SokolGum projects compile against a Sokol.NET clone that is not a submodule and that most checkouts
# lack (see Runtimes/SokolGum/README.md), so without it their build always fails. Skip them then.
$hasSokolCheckout = Test-Path (Join-Path $repo 'Sokol.NET/src/sokol')
function Test-NeedsSokolCheckout([string]$relativeProject) {
    ($relativeProject -replace '\\', '/') -match '^(Runtimes/Sokol|Runtimes/SokolGum|Tests/SokolGum\.Tests|Samples/SokolGum[^/]*)/'
}
function Skip-WithoutSokol([string]$name, [string]$relativeProject) {
    if ($hasSokolCheckout -or -not (Test-NeedsSokolCheckout $relativeProject)) { return $false }
    Write-Host ("skipped      $name`: needs the Sokol.NET clone (Runtimes/SokolGum/README.md), unverified")
    return $true
}

# The frozen WPF head (ADR-0017) is not built by CI, and its restore fails on shared tool changes
# (NU1605), so its projects are skipped. A project is WPF-only when every solution that lists it also
# lists the WPF head (Gum/Gum.csproj), so a new WPF solution or project needs no edit here.
function Get-SolutionProjects([string]$solution) {
    $dir = Split-Path -Parent $solution
    $pattern = if ($solution -like '*.slnx') { 'Path="(?<p>[^"]+\.csproj)"' } else { '(?m)^Project\([^)]*\)\s*=\s*"[^"]*",\s*"(?<p>[^"]+\.csproj)"' }
    foreach ($m in [regex]::Matches((Get-Content -Raw $solution), $pattern)) {
        Get-Key ([System.IO.Path]::GetFullPath((Join-Path $dir ($m.Groups['p'].Value -replace '\\', '/'))))
    }
}
$wpfHeadKey = Get-Key (Join-Path $repo 'Gum/Gum.csproj')
$inWpfSolution = [System.Collections.Generic.HashSet[string]]::new()
$inOtherSolution = [System.Collections.Generic.HashSet[string]]::new()
foreach ($solution in @(git ls-files '*.sln' '*.slnx' 2>$null | Where-Object { $_ })) {
    $members = @(Get-SolutionProjects (Join-Path $repo $solution))
    $isWpfSolution = $members -contains $wpfHeadKey
    foreach ($member in $members) {
        if ($isWpfSolution) { [void]$inWpfSolution.Add($member) } else { [void]$inOtherSolution.Add($member) }
    }
}
function Test-IsWpfOnly([string]$project) {
    $key = Get-Key $project
    $inWpfSolution.Contains($key) -and -not $inOtherSolution.Contains($key)
}

$failed = $false
$warningsOnChangedLines = [System.Collections.Generic.HashSet[string]]::new()

. (Join-Path $PSScriptRoot 'Invoke-Dotnet.ps1')

function Invoke-Step {
    param([string]$Name, [string[]]$Command, [int]$TimeoutSeconds = 600)
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $result = Invoke-Dotnet -Command $Command -TimeoutSeconds $TimeoutSeconds
    $output = $result.Output
    $exit = $result.Exit
    $sw.Stop()
    $status = if ($result.TimedOut) { 'TIMEDOUT' } elseif ($exit -eq 0) { 'ok' } else { 'FAILED' }
    Write-Host ("{0,-7} {1,6:N0}s  {2}" -f $status, $sw.Elapsed.TotalSeconds, $Name)

    if ($result.TimedOut) { Write-Host "  killed after ${TimeoutSeconds}s with no result: a hung test host or build, not a failing test. Check the process list for a spinning dotnet." }
    $output | Where-Object { $_ -match ': error ' } | Sort-Object -Unique | ForEach-Object { Write-Host "  $_" }
    for ($i = 0; $i -lt $output.Count; $i++) {
        $line = $output[$i]
        if ($line -match '^(Passed|Failed)!' -or $line -match '^\s+Failed ') { Write-Host "  $($line.Trim())" }
        if ($line -match '^\s+Error Message:') {
            # The assertion text follows on the next lines; show enough to know what failed.
            $output[($i + 1)..[Math]::Min($i + 3, $output.Count - 1)] | ForEach-Object { Write-Host "    $($_.Trim())" }
        }
    }

    foreach ($line in $output) {
        if ($line -notmatch '^\s*(?<file>.+?)\((?<line>\d+),\d+\): warning ') { continue }
        $file = Get-Key $Matches.file
        $lineNumber = [int]$Matches.line
        $relative = if ($file.StartsWith($repo.ToLowerInvariant() + '\')) { $file.Substring($repo.Length + 1) } else { $file }
        if (-not $changedLines.ContainsKey($relative)) { continue }
        foreach ($range in $changedLines[$relative]) {
            if ($lineNumber -ge $range[0] -and $lineNumber -le $range[1]) {
                [void]$warningsOnChangedLines.Add(($line.Trim() -replace '\s*\[.*\]$', ''))
                break
            }
        }
    }

    if ($exit -ne 0) {
        $script:failed = $true
        # A step can fail with no error line and no test summary, and a rerun may pass, so its output is kept.
        $log = Join-Path ([System.IO.Path]::GetTempPath()) "gum-verify/$(Get-Date -Format 'yyyyMMdd-HHmmss-fff')-$PID.log"
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $log) | Out-Null
        Set-Content -LiteralPath $log -Value (@("dotnet $($Command -join ' ')", "exit code $exit", '') + $output)
        Write-Host '  last lines of the output:'
        $output | Where-Object { $_.Trim() } | Select-Object -Last 20 | ForEach-Object { Write-Host "    $_" }
        Write-Host "  exit code $exit, full log: $log"
    }
}

if ($testFilters.Count -eq 0 -and $sourceProjects.Count -eq 0 -and $indirectProjects.Count -eq 0 -and $unbuilt.Count -eq 0) {
    Write-Host "No changed .cs or .projitems files vs $Base"
}

# Files with no project directory build whatever includes them. A project that cannot build on this
# machine (missing FlatRedBall sibling or fna submodule) is listed as unverified, not failed.
$unverified = [System.Collections.Generic.List[string]]::new()
foreach ($project in @(@($sourceProjects) + @($indirectProjects.Keys) + @($testFilters.Keys) | Where-Object { Test-IsWpfOnly $_ } | Sort-Object -Unique)) {
    $relativeProject = $project.Substring($repo.Length + 1)
    Write-Host ("skipped      $relativeProject`: frozen WPF head (ADR-0017), CI does not build it, unverified")
    $unverified.Add("$relativeProject (frozen WPF head)")
    [void]$sourceProjects.Remove($project)
    $indirectProjects.Remove($project)
    $testFilters.Remove($project)
}
# Playwright tests drive a published web sample that must already be served (the nightly workflow
# publishes and serves it), so their tests are skipped and the project is only built.
foreach ($project in @($testFilters.Keys | Where-Object { (Get-Content -Raw $_) -match 'Include="Microsoft\.Playwright"' })) {
    $relativeProject = $project.Substring($repo.Length + 1)
    Write-Host ("skipped      test $relativeProject`: needs a served web sample (nightly e2e workflow), built only, unverified")
    $unverified.Add("$relativeProject tests (need a served web sample)")
    $testFilters.Remove($project)
    [void]$sourceProjects.Add($project)
}
foreach ($project in @($sourceProjects)) {
    # A folder's second csproj can be a variant that needs a missing dependency (SkiaInGum.FNA needs fna).
    $missing = Find-MissingDependency $project ([System.Collections.Generic.HashSet[string]]::new())
    if (-not $missing) { continue }
    $relativeProject = $project.Substring($repo.Length + 1)
    Write-Host ("skipped      build $relativeProject`: needs $missing, which is missing here, unverified")
    $unverified.Add("$relativeProject (needs $missing)")
    [void]$sourceProjects.Remove($project)
}
foreach ($project in $indirectProjects.Keys) {
    $relativeProject = $project.Substring($repo.Length + 1)
    $reasons = ($indirectProjects[$project] | Select-Object -First 3) -join '; '
    if ($indirectProjects[$project].Count -gt 3) { $reasons += "; and $($indirectProjects[$project].Count - 3) more" }
    $missing = Find-MissingDependency $project ([System.Collections.Generic.HashSet[string]]::new())
    if ($missing) {
        Write-Host ("skipped      build $relativeProject`: needs $missing, which is missing here, unverified")
        $unverified.Add("$relativeProject (needs $missing) for $reasons")
    }
    elseif (-not $sourceProjects.Contains($project)) {
        Write-Host "indirect     $relativeProject <- $reasons"
        [void]$sourceProjects.Add($project)
    }
}

# The Avalonia head builds through Gum.slnx: built by its csproj alone, its plugins stay missing from
# later Gum.slnx builds until a --no-incremental rebuild (CLAUDE.md "Building and Testing").
$headProject = Join-Path $repo 'Tool/Gum.Avalonia/Gum.Avalonia.csproj'
function Get-BuildTarget([string]$project) {
    if ((Get-Key $project) -eq (Get-Key $headProject)) { return Join-Path $repo 'Gum.slnx' }
    return $project
}
$buildTargets = @($sourceProjects | ForEach-Object { Get-BuildTarget $_ } | Sort-Object -Unique)

# Guard tests read source files instead of calling them, so a change can break one without touching its
# class. They live in the Architecture folder of a test project. Which folders a guard reads comes from
# the guard's own text: every string literal that starts with a top-level folder, or that is a folder
# under Tests/ (which then narrows "Tests"). The solution-name line is left out because it only finds
# the repo root. A guard that names no folder of this repo (a computed path) reads everything.
$topFolders = @(git ls-tree -d --name-only HEAD)
$testFolders = @(git ls-tree -d --name-only HEAD Tests/ | ForEach-Object { $_ -replace '^Tests/', '' })
function Get-GuardFolders([string]$guard) {
    $code = (Get-Content -LiteralPath $guard | Where-Object { $_ -notmatch '^\s*(//|/?\*)' -and $_ -notmatch '\.slnx?"' }) -join "`n"
    $names = @([regex]::Matches($code, '"(?<n>[\w.]+)(/[^"]*)?"') | ForEach-Object { $_.Groups['n'].Value } | Sort-Object -Unique)
    $inTests = @($names | Where-Object { $testFolders -ccontains $_ })
    $names | Where-Object { $topFolders -ccontains $_ -and -not ($_ -ceq 'Tests' -and $inTests.Count -gt 0) }
    $inTests | ForEach-Object { "Tests/$_" }
}
function Test-GuardReads([string[]]$folders, [string]$file) {
    if (-not $folders) { return $true }
    return $file -match '\.(cs|csproj)$' -and [bool]($folders | Where-Object { $file.StartsWith("$_/") } | Select-Object -First 1)
}

# True when a project references Gum.Presentation, the shared tool logic, directly or through another.
function Test-UsesToolLogic([string]$csproj, [System.Collections.Generic.HashSet[string]]$seen) {
    if ((Split-Path -Leaf $csproj) -eq 'Gum.Presentation.csproj') { return $true }
    if (-not (Test-Path -LiteralPath $csproj) -or -not $seen.Add($csproj)) { return $false }
    foreach ($m in [regex]::Matches((Get-Content -Raw -LiteralPath $csproj), '<ProjectReference\s+Include="(?<p>[^"]+)"')) {
        $reference = Resolve-MsBuildPath $m.Groups['p'].Value (Split-Path -Parent $csproj)
        if ($reference -and (Test-UsesToolLogic $reference $seen)) { return $true }
    }
    return $false
}

# A first build of a test project takes about a minute. The tool's test project is built for its guards
# regardless; a runtime test project only when this run builds it anyway or it was built here before.
function Test-SkipGuards([string]$project) {
    if ($testFilters.ContainsKey($project) -or $sourceProjects.Contains($project)) { return $false }
    $bin = Join-Path (Split-Path -Parent $project) 'bin'
    $assembly = [System.IO.Path]::GetFileNameWithoutExtension($project) + '.dll'
    if (Get-ChildItem -Path $bin -Filter $assembly -Recurse -Depth 3 -File -ErrorAction SilentlyContinue | Select-Object -First 1) { return $false }
    return -not (Test-UsesToolLogic $project ([System.Collections.Generic.HashSet[string]]::new()))
}

$guardFilters = @{}
foreach ($guard in @(git ls-files --cached --others --exclude-standard -- '*/Architecture/*Tests.cs' | Where-Object { $_ -and (Test-Path -LiteralPath (Join-Path $repo $_)) })) {
    $guardPath = Join-Path $repo $guard
    $folders = @(Get-GuardFolders $guardPath)
    if (-not ($changedFiles | Where-Object { Test-GuardReads $folders $_ } | Select-Object -First 1)) { continue }
    $classes = @(Get-DeclaredClasses $guardPath)
    foreach ($project in Find-Projects $guard | Where-Object { (Test-IsTestProject $_) -and -not (Test-IsWpfOnly $_) }) {
        if (Test-SkipGuards $project) {
            $names = ($classes | ForEach-Object { "$([System.IO.Path]::GetFileNameWithoutExtension($project)):$($_.Class)" }) -join ','
            Write-Host "skipped      guard $guard`: its project was never built here, unverified. Run it with: pwsh Tools/fast-test.ps1 $names"
            $unverified.Add("$guard (project not built)")
            continue
        }
        if (-not $guardFilters.ContainsKey($project)) { $guardFilters[$project] = @() }
        $guardFilters[$project] += @($classes | ForEach-Object { Get-ClassFilterTerms $_.Namespace $_.Class })
    }
}

if ($ListOnly) {
    foreach ($project in $testFilters.Keys | Sort-Object) { Write-Host "test         $($project.Substring($repo.Length + 1))  $(($testFilters[$project] | Sort-Object -Unique) -join '|')" }
    foreach ($project in $guardFilters.Keys | Sort-Object) { Write-Host "guard        $($project.Substring($repo.Length + 1))  $(($guardFilters[$project] | Sort-Object -Unique) -join '|')" }
    foreach ($project in $buildTargets) { Write-Host "build        $($project.Substring($repo.Length + 1))" }
    foreach ($entry in $unbuilt) { Write-Host "NOT BUILT    $entry" }
    exit 0
}

# One test run per project: its guards join its changed classes.
foreach ($project in $guardFilters.Keys) { $testFilters[$project] = @($testFilters[$project] | Where-Object { $_ }) + $guardFilters[$project] }

foreach ($project in $testFilters.Keys | Sort-Object) {
    $relativeProject = $project.Substring($repo.Length + 1)
    $filter = ($testFilters[$project] | Sort-Object -Unique) -join '|'
    $command = @('test', $project, '-nologo', '-v:m', '--filter', $filter)
    if (Skip-WithoutSokol "test $relativeProject ($filter)" $relativeProject) { continue }
    Invoke-Step -Name "test $relativeProject ($filter)" -Command $command -TimeoutSeconds 300
}

foreach ($project in $buildTargets) {
    $relativeProject = $project.Substring($repo.Length + 1)
    if (Skip-WithoutSokol "build $relativeProject" $relativeProject) { continue }
    # Same $(SolutionDir) post-build copy as above: the frozen WPF head's plugin projects need it
    # whenever they are built by csproj, not only through the test project.
    $command = @('build', $project, '-nologo', '-v:q', "-p:SolutionDir=$repo\")
    # Only the .gumj Preview window needs the GumPreview variants a Debug Gum.slnx build publishes.
    if ($project -like '*.slnx') { $command += '-p:SkipPreviewVariantPublish=true' }
    Invoke-Step -Name "build $relativeProject" -Command $command
}

foreach ($entry in $unbuilt) { Write-Host "NOT BUILT    $entry" }

if ($warningsOnChangedLines.Count -gt 0) {
    Write-Host "`nWarnings on lines changed vs ${Base}:"
    $warningsOnChangedLines | Sort-Object | ForEach-Object { Write-Host "  $_" }
}
else {
    Write-Host "`nNo warnings on lines changed vs $Base"
}

if ($failed) { Write-Host "`nVERIFY FAILED"; exit 1 }
$notCovered = $unbuilt.Count + $unverified.Count
if ($notCovered -gt 0) { Write-Host "`nVERIFY OK, but $notCovered changed file(s)/project(s) were not built (see NOT BUILT and skipped above)"; exit 0 }
Write-Host "`nVERIFY OK"
