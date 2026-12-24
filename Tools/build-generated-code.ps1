<#
.SYNOPSIS
What CI's Build-Generated-Code job does: regenerates the checked-in Tests/CodeGen_* projects and fails if they
change, builds them, and generates and builds the theme and platform projects. Works on the checkout whose root is
the current folder, because manual-ci.ps1 -PullRequest runs from another one.

.PARAMETER Cli
Path to a built gumcli executable.
#>
param([Parameter(Mandatory)][string]$Cli)

function Invoke-Checked([string]$Name, [scriptblock]$Command, [int]$Allowed = 0) {
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    & $Command
    $exit = $LASTEXITCODE
    Write-Host "=== $Name finished in $([int]$clock.Elapsed.TotalSeconds) s, exit $exit ==="
    if ($exit -gt $Allowed) { exit 1 }
}

$projects = @(git ls-files 'Tests/CodeGen_*' | Where-Object { $_ -like '*.gumx' })
if ($projects.Count -eq 0) { Write-Host 'error: no Tests/CodeGen_* project found.'; exit 1 }
# gumcli exits with 1 for the deliberately broken elements in these projects, and with more when a project doesn't load.
foreach ($project in $projects) { Invoke-Checked "codegen $project" { & $Cli codegen $project } 1 }
$stale = @(git status --porcelain -- 'Tests/CodeGen_*')
if ($stale.Count -gt 0) {
    Write-Host "error: the checked-in generated code is stale. Commit what gumcli codegen changed:`n$($stale -join "`n")"
    exit 1
}

$solution = 'Tests/CodeGen_Harnesses.slnx'
Invoke-Checked 'build the generated code' { dotnet build $solution --configuration Debug --verbosity quiet -p:WarningLevel=0 -p:GeneratedCodeOnly=true }
$themes = 'Tools/build-theme-projects.ps1'
Invoke-Checked 'theme projects' { pwsh -NoProfile $themes -Cli $Cli }
Invoke-Checked 'theme projects, KNI Skia' { pwsh -NoProfile $themes -Cli $Cli -Platform kniskia }
Invoke-Checked 'platform projects' { pwsh -NoProfile $themes -Cli $Cli -Theme Standard -Platform 'monogame,kni,kniskia,raylib,stride,silknet,brutal' -DefaultCodegenSettings }
