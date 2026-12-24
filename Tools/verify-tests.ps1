<#
.SYNOPSIS
Tests for which projects Tools/verify.ps1 builds for a changed file, run against this repo's real
csproj/props layout through verify.ps1 -ListOnly. Exits 1 on any failure.

.EXAMPLE
pwsh Tools/verify-tests.ps1
#>
$ErrorActionPreference = 'Stop'
$failures = 0

function Assert-Builds([string]$name, [string]$file, [string[]]$expected) {
    $errorFile = Join-Path ([System.IO.Path]::GetTempPath()) "verify-tests-$PID.err"
    $output = @(& pwsh -NoProfile -File (Join-Path $PSScriptRoot 'verify.ps1') -Files $file -ListOnly 2>$errorFile 6>&1 | ForEach-Object { "$_" })
    $errors = @(Get-Content $errorFile -ErrorAction SilentlyContinue | Where-Object { $_ })
    Remove-Item $errorFile -ErrorAction SilentlyContinue
    $output += $errors
    $actual = @($output | Where-Object { $_ -match '^build\s+' } | ForEach-Object { ($_ -replace '^build\s+', '') -replace '\\', '/' } |
        Where-Object { $_ -notlike 'Runtimes/SokolGum/*' } | Sort-Object)
    $expectedText = ($expected | Sort-Object) -join '; '
    if ($errors.Count -eq 0 -and ($actual -join '; ') -ceq $expectedText) {
        Write-Host "pass  $name"
    } else {
        Write-Host "FAIL  $name`n  expected: $expectedText`n  actual:   $($actual -join '; ')`n  output:`n    $($output -join "`n    ")"
        $script:failures++
    }
}

# A changed file in a test project runs its class; one in a library that is not a test project builds
# it. A test project is IsTestProject true or a Microsoft.NET.Test.Sdk reference, whatever its name.
function Assert-Plan([string]$name, [string]$file, [string]$expected) {
    $output = @(& pwsh -NoProfile -File (Join-Path $PSScriptRoot 'verify.ps1') -Files $file -ListOnly 6>&1 | ForEach-Object { "$_" })
    $actual = @($output | Where-Object { $_ -match '^(test|build|no test class)\s+' } | ForEach-Object { (($_ -replace '\s+', ' ').Trim()) -replace '\\', '/' })
    if (($actual -join '; ') -ceq $expected) { Write-Host "pass  $name" }
    else { Write-Host "FAIL  $name`n  expected: $expected`n  actual:   $($actual -join '; ')"; $script:failures++ }
}

Assert-Plan 'file in a test project not named *.Tests runs as a test' `
    'Tests/Gum.Layout.Benchmarks/LayoutTreeShapes.cs' 'test Tests/Gum.Layout.Benchmarks/Gum.Layout.Benchmarks.csproj FullyQualifiedName~Gum.Layout.Benchmarks.LayoutTreeShapes.|FullyQualifiedName~Gum.Layout.Benchmarks.LayoutTreeShapes+'

Assert-Plan 'Playwright test class is built, not run (it needs a served web sample)' `
    'Samples/KniGumInCode/KniGumInCode.PlaywrightTests/KniGumInCodeBrowserTests.cs' 'build Samples/KniGumInCode/KniGumInCode.PlaywrightTests/KniGumInCode.PlaywrightTests.csproj'

# The filter comes from the classes a file declares, not its name: a partial file (Class.Part.cs) or
# a file named differently from its class runs that class, and a file with no class builds only.
Assert-Plan 'partial-class file Class.Part.cs runs its class' `
    'MonoGameGum.Tests/Runtimes/LayoutRandomTreeSweepTests.ShallowLayout.cs' 'test MonoGameGum.Tests/MonoGameGum.Tests.csproj FullyQualifiedName~MonoGameGum.Tests.Runtimes.LayoutRandomTreeSweepTests.|FullyQualifiedName~MonoGameGum.Tests.Runtimes.LayoutRandomTreeSweepTests+'

Assert-Plan 'file named differently from the class it declares runs that class' `
    'MonoGameGum.Tests/Hot/PreviewAccuracy2CircularReferenceTests.cs' 'test MonoGameGum.Tests/MonoGameGum.Tests.csproj FullyQualifiedName~MonoGameGum.Tests.Hot.PreviewAccuracy2Tests.|FullyQualifiedName~MonoGameGum.Tests.Hot.PreviewAccuracy2Tests+'

Assert-Plan 'file in a test project that declares no class builds the project and says so' `
    'Tests/Gum.Bundle.Tests/AssemblyInfo.cs' 'no test class Tests/Gum.Bundle.Tests/AssemblyInfo.cs, building its project only; build Tests/Gum.Bundle.Tests/Gum.Bundle.Tests.csproj'

# Any project can link a shared test file, so only the library's own line is checked, not today's other users.
function Assert-PlanIncludes([string]$name, [string]$file, [string]$expected) {
    $output = @(& pwsh -NoProfile -File (Join-Path $PSScriptRoot 'verify.ps1') -Files $file -ListOnly 6>&1 | ForEach-Object { (("$_" -replace '\s+', ' ').Trim()) -replace '\\', '/' })
    if ($output -ccontains $expected) { Write-Host "pass  $name" }
    else { Write-Host "FAIL  $name`n  expected a line: $expected`n  output:`n    $($output -join "`n    ")"; $script:failures++ }
}

Assert-PlanIncludes 'file in a *TestsCommon library builds it' `
    'Tests/MonoGameGum.TestsCommon/StaticRegistrationScope.cs' 'build Tests/MonoGameGum.TestsCommon/MonoGameGum.TestsCommon.csproj'

Assert-Builds 'file linked by a Directory.Build.props builds the projects under that props' `
    'Runtimes/SkiaGum/CustomSetPropertyOnRenderable.cs' `
    @('Runtimes/GumShapes/KniGumShapes.csproj', 'Runtimes/GumShapes/MonoGameGumShapes.csproj', 'Runtimes/SkiaGum/SkiaGum.csproj')

# Building the head csproj alone leaves the plugins out of later Gum.slnx builds (CLAUDE.md).
Assert-Plan 'file in the Avalonia head builds Gum.slnx, not the head csproj' `
    'Tool/Gum.Avalonia/HeadOptions.cs' 'build Gum.slnx'

# CI does not build the frozen WPF head (ADR-0017): a project only in solutions that list Gum/Gum.csproj
# is skipped as unverified, while a neutral plugin under Gum/ that Gum.slnx lists still builds.
function Assert-SkippedAsWpf([string]$name, [string]$file, [string]$project) {
    $output = @(& pwsh -NoProfile -File (Join-Path $PSScriptRoot 'verify.ps1') -Files $file -ListOnly 6>&1 | ForEach-Object { "$_" -replace '\\', '/' })
    $planned = @($output | Where-Object { $_ -match '^(test|build)\s+' })
    if ($planned.Count -eq 0 -and ($output | Where-Object { $_ -like "skipped*$project*frozen WPF head*" })) { Write-Host "pass  $name" }
    else { Write-Host "FAIL  $name`n  expected: skipped $project, nothing built`n  output:`n    $($output -join "`n    ")"; $script:failures++ }
}

Assert-SkippedAsWpf 'file in the WPF head is skipped, not built' 'Gum/Services/WpfHeadStartup.cs' 'Gum/Gum.csproj'

Assert-SkippedAsWpf 'file in a WPF-only test project is skipped, not tested' `
    'Tool/Tests/GumToolUnitTests/BaseTestClass.cs' 'Tool/Tests/GumToolUnitTests/GumToolUnitTests.csproj'

Assert-Plan 'file in a neutral plugin under Gum/ that Gum.slnx lists still builds' `
    'Gum/GumFormsPlugin/MainGumFormsPlugin.cs' 'build Gum/GumFormsPlugin/GumFormsPlugin.csproj'

Assert-Builds 'file linked by a csproj and by a .props another .props imports builds every project that sees it' `
    'MonoGameGum/Input/CursorExtensions.cs' `
    @('MonoGameGum/KniGum/KniGum.csproj', 'MonoGameGum/MonoGameGum.csproj','Runtimes/BrutalGum.OGL/BrutalGum.OGL.csproj', 'Runtimes/BrutalGum.Vulkan/BrutalGum.Vulkan.csproj', 'Runtimes/KniSkiaGum/KniSkiaGum.csproj', 'Runtimes/RaylibGum/RaylibGum.csproj',
      'Runtimes/Sdl3Gum/Sdl3Gum.csproj', 'Runtimes/SilkNetGum/SilkNetGum.csproj', 'Runtimes/StrideGum/StrideGum.csproj',
      'Runtimes/UnityGum/UnityGum.csproj')

Assert-Builds 'file in a folder with two csprojs, linked by nothing, builds both and nothing else' `
    'Runtimes/GumShapes/AssemblyInfo.cs' `
    @('Runtimes/GumShapes/KniGumShapes.csproj', 'Runtimes/GumShapes/MonoGameGumShapes.csproj')

Assert-Builds 'file every linking csproj removes with Compile Remove builds only the projects that keep it' `
    'MonoGameGum/Input/KeyCombo.cs' `
    @('GumCommon/GumCommon.csproj')

# From bash, `-Files a,b` reaches pwsh -File as one string "a,b"; each path must still resolve.
Assert-Builds 'comma-joined -Files string builds the projects of each path' `
    'MonoGameGum/Input/KeyCombo.cs,Runtimes/GumShapes/AssemblyInfo.cs' `
    @('GumCommon/GumCommon.csproj', 'Runtimes/GumShapes/KniGumShapes.csproj', 'Runtimes/GumShapes/MonoGameGumShapes.csproj')

# A -Files path that does not exist fails loudly instead of resolving to nothing.
$output = @(& pwsh -NoProfile -File (Join-Path $PSScriptRoot 'verify.ps1') -Files 'MonoGameGum/Input/NoSuchFile.cs' -ListOnly 2>&1 6>&1 | ForEach-Object { "$_" })
if ($LASTEXITCODE -ne 0 -and ($output -match 'NoSuchFile\.cs')) { Write-Host 'pass  a missing -Files path exits nonzero and names the path' }
else { Write-Host "FAIL  a missing -Files path exits nonzero and names the path`n  exit: $LASTEXITCODE`n  output:`n    $($output -join "`n    ")"; $failures++ }

# fast-test.ps1 -ListOnly: a test class in a shared folder that test projects link in with
# <Compile Include> runs in every project that includes it; Project:Class picks one.
function Assert-FastTest([string]$name, [string]$request, [string[]]$expected) {
    $output = @(& pwsh -NoProfile -File (Join-Path $PSScriptRoot 'fast-test.ps1') $request -ListOnly 6>&1 | ForEach-Object { "$_" })
    $actual = @($output | Where-Object { $_ -match '^test\s+' } | ForEach-Object { (($_ -split '\s+')[1]) -replace '\\', '/' } | Sort-Object)
    if (($actual -join '; ') -ceq (($expected | Sort-Object) -join '; ')) { Write-Host "pass  $name" }
    else { Write-Host "FAIL  $name`n  expected: $(($expected | Sort-Object) -join '; ')`n  actual:   $($actual -join '; ')`n  output:`n    $($output -join "`n    ")"; $script:failures++ }
}

Assert-FastTest 'fast-test: class in a shared folder runs in every test project that links it' `
    'TestAppDataFolderTests' `
    @('Tests/Gum.Avalonia.Tests/Gum.Avalonia.Tests.csproj', 'Tests/Gum.Presentation.Tests/Gum.Presentation.Tests.csproj')

Assert-FastTest 'fast-test: Project:Class picks one project for a linked class' `
    'Gum.Presentation.Tests:TestAppDataFolderTests' `
    @('Tests/Gum.Presentation.Tests/Gum.Presentation.Tests.csproj')

# A branch is compared with the point it left Base, so files merged into Base since then are not
# treated as changed. Runs verify.ps1 in a scratch repo where Base moved after the branch point.
$scratch = Join-Path ([System.IO.Path]::GetTempPath()) "verify-tests-$PID"
try {
    New-Item -ItemType Directory -Force -Path (Join-Path $scratch 'Tools'), (Join-Path $scratch 'A'), (Join-Path $scratch 'B') | Out-Null
    Copy-Item (Join-Path $PSScriptRoot 'verify.ps1'), (Join-Path $PSScriptRoot 'Invoke-Dotnet.ps1'), (Join-Path $PSScriptRoot 'FailedStepLog.ps1'), (Join-Path $PSScriptRoot 'TestProjects.ps1'), (Join-Path $PSScriptRoot 'IncludeIndex.ps1') (Join-Path $scratch 'Tools')
    Set-Content (Join-Path $scratch 'A/A.csproj') '<Project />'
    Set-Content (Join-Path $scratch 'B/B.csproj') '<Project />'
    $git = { git -C $scratch -c user.name=t -c user.email=t@t -c core.autocrlf=false @args 2>&1 | Out-Null }
    & $git init -q -b base
    & $git add -A; & $git commit -q -m root
    & $git checkout -q -b branch
    Set-Content (Join-Path $scratch 'A/OnBranch.cs') 'class OnBranch {}'
    & $git add -A; & $git commit -q -m branch
    & $git checkout -q base
    Set-Content (Join-Path $scratch 'B/MergedToBase.cs') 'class MergedToBase {}'
    & $git add -A; & $git commit -q -m base
    & $git checkout -q branch
    $output = @(& pwsh -NoProfile -File (Join-Path $scratch 'Tools/verify.ps1') -Base base -ListOnly 6>&1 | ForEach-Object { "$_" })
    $actual = @($output | Where-Object { $_ -match '^build\s+' } | ForEach-Object { ($_ -replace '^build\s+', '') -replace '\\', '/' })
    if (($actual -join '; ') -ceq 'A/A.csproj') { Write-Host 'pass  files merged into Base after the branch point are not changed' }
    else { Write-Host "FAIL  files merged into Base after the branch point are not changed`n  expected: A/A.csproj`n  actual:   $($actual -join '; ')"; $failures++ }

    # One committed change plus an untracked file: each resolves on its own, not joined into one path.
    Set-Content (Join-Path $scratch 'B/Untracked.cs') 'class Untracked {}'
    $output = @(& pwsh -NoProfile -File (Join-Path $scratch 'Tools/verify.ps1') -Base base -ListOnly 6>&1 | ForEach-Object { "$_" })
    $actual = @($output | Where-Object { $_ -match '^(build|NOT BUILT)\s+' } | ForEach-Object { ($_ -replace '^build\s+', '') -replace '\\', '/' } | Sort-Object)
    if (($actual -join '; ') -ceq 'A/A.csproj; B/B.csproj') { Write-Host 'pass  an untracked file next to one committed change builds both projects' }
    else { Write-Host "FAIL  an untracked file next to one committed change builds both projects`n  expected: A/A.csproj; B/B.csproj`n  actual:   $($actual -join '; ')"; $failures++ }

    # A step that fails without an error line or a test summary keeps its whole output in a log. The scratch
    # copy's Invoke-Dotnet is swapped for a stub that prints 30 lines and exits 134.
    Set-Content (Join-Path $scratch 'Tools/Invoke-Dotnet.ps1') 'function Invoke-Dotnet { param([string[]]$Command, [int]$TimeoutSeconds) @{ Output = @(1..30 | ForEach-Object { "output line $_." }); Exit = 134; TimedOut = $false } }'
    $output = @(& pwsh -NoProfile -File (Join-Path $scratch 'Tools/verify.ps1') -Files 'A/OnBranch.cs' 6>&1 | ForEach-Object { "$_" })
    $exit = $LASTEXITCODE
    $log = @($output | Where-Object { $_ -match 'exit code 134, full log: (?<path>.+)$' } | ForEach-Object { [regex]::Match($_, 'full log: (.+)$').Groups[1].Value })
    $logged = if ($log.Count -eq 1 -and (Test-Path -LiteralPath $log[0])) { @(Get-Content -LiteralPath $log[0]) } else { @() }
    if ($exit -eq 1 -and ($output -match 'output line 30\.') -and $logged -contains 'output line 1.' -and $logged -contains 'output line 30.' -and $logged -contains 'exit code 134') {
        Write-Host 'pass  a failed step prints its last lines and keeps its whole output and exit code in a log'
    }
    else { Write-Host "FAIL  a failed step prints its last lines and keeps its whole output and exit code in a log`n  exit: $exit`n  log: $($log -join '; ')`n  output:`n    $($output -join "`n    ")"; $failures++ }
    $log | Remove-Item -ErrorAction SilentlyContinue
}
finally { Remove-Item -Recurse -Force $scratch -ErrorAction SilentlyContinue }

if ($failures -gt 0) { Write-Host "`n$failures failed"; exit 1 }
Write-Host "`nall passed"
# Explicit, because the last case runs a step that fails and GitHub ends the step with $LASTEXITCODE.
exit 0
