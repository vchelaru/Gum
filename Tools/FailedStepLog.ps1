# Dot-sourced by Tools/verify.ps1 and Tools/fast-test.ps1.
#
# A step can fail with no error line and no test summary, and a rerun may pass, so its command, exit code
# and whole output are kept in a log. Prints the last lines (not with -NoTail, for a caller that already
# showed why the step failed), the exit code and the log's path.
function Write-FailedStepLog {
    param([string[]]$Command, [string[]]$Output, [int]$Exit, [switch]$NoTail)
    $log = Join-Path ([System.IO.Path]::GetTempPath()) "gum-verify/$(Get-Date -Format 'yyyyMMdd-HHmmss-fff')-$PID.log"
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $log) | Out-Null
    Set-Content -LiteralPath $log -Value (@("dotnet $($Command -join ' ')", "exit code $Exit", '') + $Output)
    if (-not $NoTail) {
        Write-Host '  last lines of the output:'
        $Output | Where-Object { $_.Trim() } | Select-Object -Last 20 | ForEach-Object { Write-Host "    $_" }
    }
    Write-Host "  exit code $Exit, full log: $log"
}
