# Run from a PowerShell window. No change to execution policy or the original Unity project.
[CmdletBinding()]
param(
    [string]$Unity,
    [string]$Python,
    [string]$OutputRoot,
    [switch]$Extended,
    [switch]$Clean,
    [switch]$Rehash,
    [switch]$Separate,
    [ValidateRange(0, 3)][int]$EnvironmentRetries = 1
)
$ErrorActionPreference = 'Stop'
if (-not $Python) {
    $local = Join-Path $HOME '.cache\codex-runtimes\codex-primary-runtime\dependencies\python\python.exe'
    if (Test-Path -LiteralPath $local -PathType Leaf) { $Python = $local }
    else { $Python = (Get-Command python.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source }
}
$params = @('-B', (Join-Path $PSScriptRoot 'run_gain_stage5.py'))
$params += @('--environment-retries', "$EnvironmentRetries")
if ($Extended) { $params += '--extended' }
if ($Clean) { $params += '--clean' }
if ($Rehash) { $params += '--rehash' }
if ($Separate) { $params += '--separate' }
if ($Unity) { $params += @('--unity', $Unity) }
if ($OutputRoot) { $params += @('--out', $OutputRoot) }
& $Python @params
exit $LASTEXITCODE
