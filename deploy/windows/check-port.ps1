# Used by the Athenaeum Server installer (never run by hand).
# Exit 0: the port can be used. 3: Windows reserves it (Hyper-V / Docker / WSL), prints the range.
# 4: another program listens on it, prints its name.
param([int]$Port)
$ErrorActionPreference = 'SilentlyContinue'
$range = netsh int ipv4 show excludedportrange protocol=tcp | ForEach-Object {
    if ($_ -match '^\s*(\d+)\s+(\d+)') { [pscustomobject]@{ Start = [int]$Matches[1]; End = [int]$Matches[2] } }
} | Where-Object { $Port -ge $_.Start -and $Port -le $_.End } | Select-Object -First 1
if ($range) { Write-Output "$($range.Start)-$($range.End)"; exit 3 }
$listen = Get-NetTCPConnection -LocalPort $Port -State Listen | Select-Object -First 1
if ($listen) {
    $proc = Get-Process -Id $listen.OwningProcess
    if ($proc -and $proc.ProcessName -ne 'AthenaeumServer') { Write-Output $proc.ProcessName; exit 4 }
}
exit 0
