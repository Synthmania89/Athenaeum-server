# Used by the Athenaeum Server installer (never run by hand): reads the current settings so that the
# configuration page starts from them. Writes an INI file (UTF-16, read by NSIS).
param([string]$InstallDir = '', [Parameter(Mandatory = $true)][string]$Out)
$ErrorActionPreference = 'SilentlyContinue'

function Read-Json([string]$Path) {
    if (-not $Path -or -not (Test-Path -LiteralPath $Path)) { return $null }
    try { return (Get-Content -Raw -LiteralPath $Path | ConvertFrom-Json) } catch { return $null }
}
function Port-Of([string]$Urls) { if ($Urls -match ':(\d+)') { return $Matches[1] } else { return '' } }

$dataDir = ''; $port = ''; $base = ''; $source = 'none'
$machine = Read-Json (Join-Path $env:ProgramData 'Athenaeum Server\athenaeum.json')
if ($machine) {
    $source = 'machine'
    $dataDir = [string]$machine.Athenaeum.DataDir
    $port = Port-Of ([string]$machine.Urls)
    $base = [string]$machine.Athenaeum.BaseUrl
}
if ($InstallDir) {
    # Before 1.3 the settings were in appsettings.json next to the program.
    $legacy = Read-Json (Join-Path $InstallDir 'appsettings.json')
    if (-not $legacy) { $legacy = Read-Json (Join-Path $InstallDir 'appsettings.previous.json') }
    if ($legacy) {
        if (-not $dataDir) { $dataDir = [string]$legacy.Athenaeum.DataDir }
        if (-not $port) { $port = Port-Of ([string]$legacy.Urls) }
        if (-not $base) { $base = [string]$legacy.Athenaeum.BaseUrl }
        if ($source -eq 'none' -and ($legacy.Athenaeum.DataDir -or $legacy.Athenaeum.BaseUrl -or $legacy.Urls)) { $source = 'legacy' }
    }
}
if (-not $dataDir) { $dataDir = Join-Path $env:ProgramData 'Athenaeum' }
if (-not $port) { $port = '8100' }
$hasData = if (Test-Path -LiteralPath (Join-Path $dataDir 'athenaeum.db')) { '1' } else { '0' }

$ini = "[config]`r`nDataDir=$dataDir`r`nPort=$port`r`nBaseUrl=$base`r`nSource=$source`r`nHasData=$hasData`r`n"
[System.IO.File]::WriteAllText($Out, $ini, [System.Text.Encoding]::Unicode)
