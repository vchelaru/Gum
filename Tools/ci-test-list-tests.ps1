<#
.SYNOPSIS
Fails when a test project is run by no CI job: not in .github/scripts/*-test-groups.txt, not named by a
`dotnet test` or test-sharded.sh line in a workflow, and not left out on purpose below. Exits 1 on any failure.

.EXAMPLE
pwsh Tools/ci-test-list-tests.ps1
#>
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'TestProjects.ps1')

# Test projects CI leaves out on purpose, and why.
$leftOut = [ordered]@{
    'Tool/Tests/GumToolUnitTests'                                    = 'tests the frozen WPF head (ADR-0017)'
    'Tool/Tests/AutomatedTests'                                      = 'drives the WPF head through Appium, with paths from one computer'
    'Tests/FlatRedBall.GumRendering.Tests'                           = 'needs a FlatRedBall checkout beside the repo'
    'Tests/Gum.Layout.Benchmarks'                                    = 'measures layout time and checks no behavior'
    'Tests/SokolGum.Tests'                                           = 'tests an unmaintained runtime'
    'spikes/AvaloniaCanvasSpike/AvaloniaCanvasSpike.Kni.Tests'       = 'throwaway spike'
    'spikes/AvaloniaCanvasSpike/AvaloniaCanvasSpike.MonoGame.Tests'  = 'throwaway spike'
}

function Get-Folder([string]$path) { (Split-Path -Parent $path) -replace '\\', '/' }

$testFolders = @(git -C $repo ls-files --cached --others --exclude-standard -- '*.csproj' |
    Where-Object { Test-IsTestProject (Join-Path $repo $_) } | ForEach-Object { Get-Folder $_ })

$listed = @(
    Get-Content (Join-Path $repo '.github/scripts/*-test-groups.txt') | Where-Object { $_ -notmatch '^\s*(#|$)' } |
        ForEach-Object { ($_.Trim() -split '\s+')[1] }
    Get-Content (Join-Path $repo '.github/workflows/*') | Where-Object { $_ -notmatch '^\s*#' -and $_ -match 'dotnet test|test-sharded\.sh' } |
        ForEach-Object { [regex]::Matches($_, '[\w./-]+\.csproj') } | ForEach-Object { Get-Folder $_.Value }
)

function Get-Unlisted([string[]]$listedFolders) { @($testFolders | Where-Object { $_ -notin $listedFolders -and -not $leftOut.Contains($_) }) }

$failures = 0
function Assert-Empty([string]$name, [string[]]$problems, [string]$fix) {
    if (-not $problems) { Write-Host "pass  $name" }
    else { Write-Host "FAIL  $name`n  $($problems -join "`n  ")`n  $fix"; $script:failures++ }
}

Assert-Empty 'every test project is on a CI list or left out on purpose' (Get-Unlisted $listed) `
    'Add it to .github/scripts/windows-test-groups.txt and macos-test-groups.txt and Tests/CiTestProjects.slnf, or to $leftOut in this script with the reason.'

Assert-Empty 'every project left out on purpose exists and is on no CI list' `
    @($leftOut.Keys | Where-Object { $_ -notin $testFolders -or $_ -in $listed }) 'Remove it from $leftOut in this script.'

# The check itself: a project taken off the lists is reported.
$found = Get-Unlisted @($listed | Where-Object { $_ -ne 'Tests/GumExpressions.Tests' })
if ($found -contains 'Tests/GumExpressions.Tests') { Write-Host 'pass  a test project on no list is reported' }
else { Write-Host "FAIL  a test project on no list is reported`n  reported: $($found -join '; ')"; $failures++ }

if ($failures -gt 0) { Write-Host "`n$failures failed"; exit 1 }
Write-Host "`nall passed"
exit 0
