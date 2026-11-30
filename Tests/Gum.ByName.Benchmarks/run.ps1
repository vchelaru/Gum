# Builds both variants and runs the alternating by-name build benchmark (#8638).
#   pwsh Tests/Gum.ByName.Benchmarks/run.ps1 -Target desktop     about 25 s
#   pwsh Tests/Gum.ByName.Benchmarks/run.ps1 -Target web         about 60 s (headless Chrome)
# A is Release (FULL_DIAGNOSTICS on), B is Release_No_Diagnostics (off), unless -A/-B name other configurations.
param(
    [ValidateSet('desktop', 'web')][string]$Target = 'desktop',
    [string]$A = 'Release',
    [string]$B = 'Release_No_Diagnostics',
    [int]$Pairs = 6,
    [string]$Query = '?batches=8&builds=300&warmup=3'
)
$ErrorActionPreference = 'Stop'
$bench = $PSScriptRoot
$wasm = Join-Path $bench '../Gum.ByName.Benchmarks.Wasm'
$out = Join-Path ([System.IO.Path]::GetTempPath()) 'gum-byname-bench'

foreach ($configuration in @($A, $B)) {
    dotnet build $bench -c $configuration -v q -nologo | Out-Host
    if ($LASTEXITCODE) { throw "build $configuration failed" }
}
$runner = Join-Path $bench "bin/$A/net10.0/Gum.ByName.Benchmarks"

if ($Target -eq 'desktop') {
    & $runner desktop (Join-Path $bench "bin/$A/net10.0") (Join-Path $bench "bin/$B/net10.0") $Pairs
}
else {
    foreach ($configuration in @($A, $B)) {
        $folder = Join-Path $out $configuration
        if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
        dotnet publish $wasm -c $configuration -o $folder -v q -nologo | Out-Host
        if ($LASTEXITCODE) { throw "publish $configuration failed" }
    }
    & $runner web (Join-Path $out "$A/wwwroot") (Join-Path $out "$B/wwwroot") $Pairs $Query
}
