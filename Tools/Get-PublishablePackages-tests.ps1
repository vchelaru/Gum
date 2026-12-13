<#
.SYNOPSIS
Tests which .nupkg files Tools/Get-PublishablePackages.ps1 lists in a scratch folder, and in what order. Exits 1 on any failure.

.EXAMPLE
pwsh Tools/Get-PublishablePackages-tests.ps1
#>
$ErrorActionPreference = 'Stop'
$scratch = Join-Path ([System.IO.Path]::GetTempPath()) "publishable-tests-$PID"
try {
    New-Item -ItemType Directory -Force -Path $scratch | Out-Null
    $files = @(
        'Gum.KniSkia.2026.11.4.1.nupkg',                            # held: stable
        'Gum.KniSkia.2026.11.4.1-preview.1.nupkg',                  # listed: preview
        'Gum.KniSkia.2026.11.4.1.snupkg',                           # never listed: not a .nupkg
        'Gum.Themes.Default.Skia.2026.11.4.1.nupkg',                # listed: the Skia themes serve stable hosts
        'Gum.KniSkiaFoo.2026.11.4.1.nupkg',                         # listed: a different package
        'GumCli.2026.11.4.1.nupkg',                                 # listed last: the tool's pointer package
        'GumCli.any.2026.11.4.1.nupkg',                             # listed
        'GumCli.win-x64.2026.11.4.1.nupkg',                         # listed
        'MonoGameGum.2026.11.4.1.nupkg',                            # listed
        'MonoGameGum.2026.11.4.1-preview.1.nupkg')                  # listed
    foreach ($f in $files) { New-Item -ItemType File -Path (Join-Path $scratch $f) | Out-Null }

    $expected = @(
        'Gum.KniSkia.2026.11.4.1-preview.1.nupkg',
        'Gum.KniSkiaFoo.2026.11.4.1.nupkg',
        'Gum.Themes.Default.Skia.2026.11.4.1.nupkg',
        'GumCli.any.2026.11.4.1.nupkg',
        'GumCli.win-x64.2026.11.4.1.nupkg',
        'MonoGameGum.2026.11.4.1-preview.1.nupkg',
        'MonoGameGum.2026.11.4.1.nupkg',
        'GumCli.2026.11.4.1.nupkg')
    $actual = @(& (Join-Path $PSScriptRoot 'Get-PublishablePackages.ps1') -PackageDirectory $scratch | ForEach-Object { $_.Name })

    if (($actual -join "`n") -ceq ($expected -join "`n")) { Write-Host 'all passed'; exit 0 }
    Write-Host "FAIL`n  expected:`n    $($expected -join "`n    ")`n  actual:`n    $($actual -join "`n    ")"
    exit 1
}
finally { Remove-Item -Recurse -Force $scratch -ErrorAction SilentlyContinue }
