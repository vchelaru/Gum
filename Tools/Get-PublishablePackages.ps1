<#
.SYNOPSIS
    Lists the .nupkg files a publish step may push, leaving out the ones held back.

.DESCRIPTION
    Gum.KniSkia still builds, packs and tests every day. Its
    stable versions are not pushed until it ships; a prerelease version (a '-' label such as
    2026.4.23.1-preview.1) is pushed so the package can be tested. Both publish steps in
    dotnet-nuget.yaml take their list from here.
    Remove the hold in December 2026 when Gum.KniSkia ships (#6380).

    GumCli is a pointer package plus one GumCli.<rid> package per RID (#9190). The pointer is listed
    last: a user who installs it before its RID packages exist on the feed gets a failed install.
#>
param([string]$PackageDirectory = './nupkgs')

# A stable version is digits and dots only, so a '-' label after the id makes it a prerelease and unheld.
$held = @('^Gum\.KniSkia\.[\d.]+\.nupkg$')
# The pointer's version follows the id directly; a RID package has a RID (GumCli.win-x64.) in between.
$toolPointer = '^GumCli\.\d'
Get-ChildItem -Path $PackageDirectory -Filter '*.nupkg' | Where-Object {
    $name = $_.Name
    -not ($held | Where-Object { $name -match $_ })
} | Sort-Object { $_.Name -match $toolPointer }, Name
