# Installs Athenaeum Server on a real Windows, uses it, updates it and removes it. For the machine of the "Build" workflow: it changes the computer it runs on.
#   windows.ps1 -Setup AthenaeumServer-x-setup.exe [-Before AthenaeumServer-older-setup.exe]
param([Parameter(Mandatory)][string]$Setup, [string]$Before = '', [string]$Data = "$env:ProgramData\Athenaeum")
$ErrorActionPreference = 'Stop'; $ProgressPreference = 'SilentlyContinue'
$url = 'http://localhost:8100'; $script:bad = 0
function Ok($what, $good, $more = '') { if ($good) { "ok    $what" } else { $script:bad++; "FAIL  $what  $more" } }
function Answers { foreach ($i in 1..60) { try { $h = Invoke-RestMethod "$url/api/health" -TimeoutSec 3; if ($h.status -ne 'updating') { return $h } } catch { }; Start-Sleep 1 }; return $null }
function Setup($file) { $p = Start-Process $file -ArgumentList '/S', "/DATADIR=$Data", '/NOTRAY' -Wait -PassThru; return $p.ExitCode }
function Json($method, $path, $body, $session) {
    try { Invoke-RestMethod "$url/$path" -Method $method -Body ($body | ConvertTo-Json) -ContentType 'application/json' -WebSession $session } catch { "ERR $($_.Exception.Message)" }
}
# The accounts of this computer that are not administrators: users, signed-in accounts, everyone, those at the keyboard.
function Others($path) { @((Get-Acl $path).Access | Where-Object { $_.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value -in 'S-1-5-32-545', 'S-1-5-11', 'S-1-1-0', 'S-1-5-4' }) }

$me = New-Object Microsoft.PowerShell.Commands.WebRequestSession
$account = @{ username = 'Ann'; password = 'ann-pass-1'; name = 'Test'; language = 'en' }
if ($Before) {
    Ok 'the older version installs' ((Setup $Before) -eq 0)
    $old = Answers; Ok "it answers: $($old.version)" ($null -ne $old)
    $null = Json POST 'api/auth/setup' $account $me
    New-Item "$Data\plugins\left-by-somebody" -ItemType Directory -Force | Out-Null
}
Ok 'it installs' ((Setup $Setup) -eq 0)
$now = Answers; Ok "it answers: $($now.version)" ($null -ne $now)
if (-not $Before) { $null = Json POST 'api/auth/setup' $account $me }
$state = Invoke-RestMethod "$url/api/auth/state" -WebSession $me
Ok 'the administrator is signed in, also after an update' ($state.signedIn -and $state.user.isAdmin) ($state | ConvertTo-Json -Compress)
# The database of a version before 3.0.1 has to change: a copy is made first, which is not for the other accounts either.
if ($Before -and [version]$old.version -lt [version]'3.0.1') {
    $copy = @(Get-ChildItem "$Data\backups\athenaeum-before-*.db" -ErrorAction SilentlyContinue)
    Ok 'the database was copied before it changed' ($copy.Count -eq 1 -and $copy[0].Length -gt 0) ($copy | Out-String)
    if ($copy) { Ok 'and the copy is closed to the other accounts' ((Others $copy[0].FullName).Count -eq 0) }
}
Ok 'the service is there and runs' ((Get-Service AthenaeumServer).Status -eq 'Running')

foreach ($p in $Data, "$Data\plugins", "$Data\token-secret.txt", "$Data\athenaeum.db", "$env:ProgramData\Athenaeum Server", "$env:ProgramData\Athenaeum Server\athenaeum.json") {
    if (Test-Path $p) { $o = Others $p; Ok "closed to the other accounts: $p" ($o.Count -eq 0) ($o | Out-String) } else { Ok "there: $p" $false }
}
if (Test-Path "$Data\plugins\left-by-somebody") { Ok 'also what was in it before' ((Others "$Data\plugins\left-by-somebody").Count -eq 0) }

# A library, a plugin and a restart: the service can still do its work.
$books = "$env:SystemDrive\Test books"; New-Item "$books\One" -ItemType Directory -Force | Out-Null
Add-Type -AssemblyName System.Drawing; $b = New-Object Drawing.Bitmap 300, 450; $b.Save("$books\One\1.jpg", [Drawing.Imaging.ImageFormat]::Jpeg)
Compress-Archive "$books\One\1.jpg" "$books\One\One 001.zip" -Force; Move-Item "$books\One\One 001.zip" "$books\One\One 001.cbz" -Force; Remove-Item "$books\One\1.jpg"
$r = Json POST 'api/admin/libraries' @{ name = 'Comics'; kind = 'comic'; paths = @($books); adult = $false; fetchMetadata = $false; visible = $true } $me
Ok 'a library is made' ($r.id -gt 0) $r
Start-Sleep 8
$series = Invoke-RestMethod "$url/api/libraries/$($r.id)/series?limit=0" -WebSession $me
Ok 'and read' ($series.items.Count -eq 1) ($series | ConvertTo-Json -Compress -Depth 4)
$zip = Get-ChildItem "$PSScriptRoot\..\..\dist\Athenaeum.Collections-*.zip" -ErrorAction SilentlyContinue | Select-Object -First 1
if ($zip) {
    $form = @{ file = $zip }; $r = Invoke-RestMethod "$url/api/admin/plugins/upload" -Method Post -Form $form -WebSession $me
    Ok 'a plugin goes in' ($r.restartRequired) $r
    $null = Json POST 'api/admin/system/restart' @{} $me; Start-Sleep 12; $null = Answers
    $list = (Invoke-RestMethod "$url/api/admin/plugins/installed" -WebSession $me).plugins
    Ok 'and runs after a restart' (@($list | Where-Object { $_.name -eq 'Athenaeum Collections' -and $_.loaded }).Count -eq 1) ($list | ConvertTo-Json -Compress)
}
Ok 'it installs over itself' ((Setup $Setup) -eq 0)
$null = Answers; Ok 'nothing was lost' (@(Invoke-RestMethod "$url/api/libraries" -WebSession $me).Count -eq 1)

$un = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -like 'Athenaeum Server*' } | Select-Object -First 1)
$exe = ($un.UninstallString -replace '"', ''); Start-Process $exe -ArgumentList '/S' -Wait; Start-Sleep 8
Ok 'it is removed' ($null -eq (Get-Service AthenaeumServer -ErrorAction SilentlyContinue))
Ok 'the data stays' (Test-Path "$Data\athenaeum.db")
if ($script:bad) { "$($script:bad) problem(s)"; Get-ChildItem "$Data\logs" -ErrorAction SilentlyContinue | Select-Object -Last 1 | Get-Content -Tail 40; exit 1 }
