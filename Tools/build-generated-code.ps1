<#
.SYNOPSIS
The steps of CI's Build-Generated-Code job, which manual-ci.ps1 runs too: regenerates the checked-in
Tests/CodeGen_* projects and fails if they change, builds them, and generates and builds the theme and platform
projects. Works on the checkout whose root is the current folder.

.PARAMETER Cli
Path to a built gumcli executable.
#>
param([Parameter(Mandatory)][string]$Cli)

# A program that doesn't start leaves $LASTEXITCODE as it was, so that has to stop the script.
$ErrorActionPreference = 'Stop'

function Invoke-Checked([string]$Name, [scriptblock]$Command, [int]$Allowed = 0) {
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    & $Command
    $exit = $LASTEXITCODE
    Write-Host "=== $Name finished in $([int]$clock.Elapsed.TotalSeconds) s, exit $exit ==="
    # A crash on Windows gives a negative exit code.
    if ($exit -lt 0 -or $exit -gt $Allowed) { Write-Host "::error::$Name failed with exit code $exit."; exit 1 }
}

# Stale generated code fails, so a codegen change ships with its regenerated output, which the build below then
# proves still compiles. gumcli exits with 1 when it skips elements with errors, which several of these projects
# contain on purpose (e.g. DemoScreenGum's deleted component reference), and with 2 or more when a project doesn't load.
$projects = @(git ls-files 'Tests/CodeGen_*' | Where-Object { $_ -like '*.gumx' })
if ($projects.Count -eq 0) { Write-Host '::error::No Tests/CodeGen_* project found.'; exit 1 }
foreach ($project in $projects) { Invoke-Checked "codegen $project" { & $Cli codegen $project } 1 }
$stale = @(git status --porcelain -- 'Tests/CodeGen_*')
if ($stale.Count -gt 0) {
    Write-Host "::error::Checked-in generated code is stale. Run 'gumcli codegen' on each Tests/CodeGen_* project (or Tests/GenerateAllCodeGenProjects.bat) and commit the result."
    Write-Host ($stale -join "`n")
    git --no-pager diff -- 'Tests/CodeGen_*'
    exit 1
}

# One restore and one parallel build over all harnesses, so the shared runtime projects build once. GeneratedCodeOnly
# is a global property that only CodeGen_Maui_FullCodegen reads: it compiles just that project's generated code. (A
# -p:TargetFrameworks override would reach GumCommon and break the reference chain.)
$solution = 'Tests/CodeGen_Harnesses.slnx'
Invoke-Checked 'restore the generated code' { dotnet restore $solution --verbosity quiet -p:GeneratedCodeOnly=true }
Invoke-Checked 'build the generated code' { dotnet build $solution --configuration Debug --no-restore -m --verbosity quiet -p:WarningLevel=0 -p:GeneratedCodeOnly=true }

# Every bundled Forms theme, created and generated through gumcli (new --theme, codegen) and compiled against this
# checkout. The checked-in projects above only cover what their own components contain; the themes set variables
# those never do. KNI Skia has no output library of its own; its projects generate with Gum Forms like every runtime.
$themes = 'Tools/build-theme-projects.ps1'
Invoke-Checked 'theme projects' { pwsh -NoProfile $themes -Cli $Cli }
Invoke-Checked 'theme projects, KNI Skia' { pwsh -NoProfile $themes -Cli $Cli -Platform kniskia }

# Every `gumcli new --platform` host, as a user gets it (Standard theme, default code settings), so a platform
# template that does not compile fails the PR that broke it (#8136). Source-linked: main's templates target this
# checkout's runtimes, not the last release on NuGet.
Invoke-Checked 'platform projects' { pwsh -NoProfile $themes -Cli $Cli -Theme Standard -Platform 'monogame,kni,kniweb,kniskia,raylib,stride,silknet,brutal' -DefaultCodegenSettings }
