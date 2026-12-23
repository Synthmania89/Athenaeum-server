# Builds plugins into zips, ready for Administration > Plugins > "Install a .zip".
#   .\build.ps1                              every plugin of this folder
#   .\build.ps1 Athenaeum.BookOfTheDay       one of them
param([string]$Name = '*')
$ErrorActionPreference = 'Stop'
$dist = Join-Path $PSScriptRoot '..\dist'
New-Item -ItemType Directory -Force $dist | Out-Null
Get-ChildItem $PSScriptRoot -Directory | Where-Object { $_.Name -like $Name -and (Test-Path (Join-Path $_.FullName 'plugin.json')) } | ForEach-Object {
    $project = Join-Path $_.FullName "$($_.Name).csproj"
    $version = ([xml](Get-Content $project -Raw)).SelectSingleNode('//Version').InnerText
    dotnet build $project -c Release -nologo -v quiet
    if ($LASTEXITCODE) { throw "The build of $($_.Name) failed." }

    # What goes in the zip: the DLL, its list of dependencies, the logo, and plugin.json with the version.
    $stage = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid())
    New-Item -ItemType Directory $stage | Out-Null
    $out = Join-Path $_.FullName 'bin\Release\net10.0'
    Copy-Item (Join-Path $out "$($_.Name).dll"), (Join-Path $out "$($_.Name).deps.json") $stage
    Get-ChildItem $_.FullName -File -Filter 'logo.*' | Copy-Item -Destination $stage
    $info = Get-Content (Join-Path $_.FullName 'plugin.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $info | Add-Member version $version -Force
    [IO.File]::WriteAllText((Join-Path $stage 'plugin.json'), ($info | ConvertTo-Json))

    $zip = Join-Path $dist "$($_.Name)-$version.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
    Remove-Item $stage -Recurse
    Write-Host "Done: $zip"
}
