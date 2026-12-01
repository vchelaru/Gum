# Shared by fast-test.ps1 and verify.ps1: which csprojs are test projects.

# True when the csproj is a test project: IsTestProject true, or a Microsoft.NET.Test.Sdk reference
# (which sets IsTestProject). The name says nothing: MonoGameGum.TestsCommon and SkiaHost.TestsCommon
# are libraries, Gum.Layout.Benchmarks and KniGumInCode.PlaywrightTests are test projects.
function Test-IsTestProject([string]$csproj) {
    $text = Get-Content -Raw -LiteralPath $csproj -ErrorAction SilentlyContinue
    if (-not $text) { return $false }
    return $text -match '<IsTestProject>\s*true\s*</IsTestProject>' -or $text -match 'Include="Microsoft\.NET\.Test\.Sdk"'
}

# The frozen WPF head's tests (CLAUDE.md, ADR-0017): CI does not run them, so they run only when
# named, never because a class name also appears in them.
$frozenTestProjects = @('GumToolUnitTests')

# The classes a .cs file declares, with the file's namespace. verify.ps1 filters on these rather than
# the file name, so a partial file (Class.Part.cs) or a file named differently from its class still
# runs that class.
function Get-DeclaredClasses([string]$file) {
    $text = Get-Content -Raw -LiteralPath $file -ErrorAction SilentlyContinue
    if (-not $text) { return @() }
    $namespace = if ($text -match '(?m)^\s*namespace\s+([\w.]+)') { $Matches[1] } else { '' }
    $names = [regex]::Matches($text, '(?m)^[ \t]*(?:\w+[ \t]+)*class[ \t]+(?<name>\w+)') | ForEach-Object { $_.Groups['name'].Value }
    @($names | Sort-Object -Unique | ForEach-Object { [pscustomobject]@{ Namespace = $namespace; Class = $_ } })
}

# dotnet test filter terms for every test in a class and its nested classes, and none in a class whose
# name only contains it (ButtonTests must not run ToggleButtonTests).
function Get-ClassFilterTerms([string]$namespace, [string]$class) {
    $qualified = if ($namespace) { "$namespace.$class" } else { $class }
    @("FullyQualifiedName~$qualified.", "FullyQualifiedName~$qualified+")
}
