<#
.SYNOPSIS
Tests which projects Tools/manual-ci.ps1 picks for a changed file, run against this repo's real projects
and CI test lists through manual-ci.ps1 -ListOnly. Exits 1 on any failure.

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

if ($failures -gt 0) { Write-Host "`n$failures failed"; exit 1 }
Write-Host "`nall passed"
