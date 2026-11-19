<#
  Builds a release of FM27 Youth Radar: Setup.exe (installer) + update packages, with Velopack.

  First time only:   dotnet tool install -g vpk
  Build locally:     .\build\release.ps1 -Version 0.9.0
  Build + publish:   .\build\release.ps1 -Version 0.9.1 -Publish
                     (needs $env:GITHUB_TOKEN = a GitHub token with "repo" access, and GitHubRepo set in
                      src\FM27YouthRadar.App\Services\AppInfo.cs)

  Output: .\Releases\  ->  FM27YouthRadar-win-Setup.exe  (what people download)
                           plus the .nupkg / releases.*.json files the auto-updater reads.
  With -Publish everything is uploaded as a GitHub Release "v<Version>"; installed apps pick it up by themselves.
#>
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [switch]$Publish
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$env:PATH += ";$env:USERPROFILE\.dotnet\tools"

# The installed app lives in %LOCALAPPDATA%\<packId>. Keep it different from "FM27YouthRadar",
# which is the app's own cache folder (picture index, downloaded offsets).
$packId = 'FM27YouthRadarApp'
$repo = (Select-String -Path 'src\FM27YouthRadar.App\Services\AppInfo.cs' -Pattern 'GitHubRepo = "([^"]*)"').Matches[0].Groups[1].Value
$repoUrl = if ($repo) { "https://github.com/$repo" } else { $null }

Write-Host "== Building version $Version (self-contained, no .NET needed on the user's PC)"
Remove-Item -Recurse -Force publish -ErrorAction SilentlyContinue
dotnet publish src\FM27YouthRadar.App -c Release -r win-x64 --self-contained true -p:Platform=x64 `
    -p:Version=$Version -p:DebugType=none -o publish
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

if ($repoUrl) {
    Write-Host '== Fetching the previous release (so updates can be small "delta" downloads)'
    vpk download github --repoUrl $repoUrl -o Releases 2>$null
}

Write-Host '== Packing installer + update files'
vpk pack --packId $packId --packVersion $Version --packDir publish --mainExe 'FM27 Youth Radar.exe' `
    --packTitle 'FM27 Youth Radar' --icon 'src\FM27YouthRadar.App\Assets\app.ico' -o Releases
if ($LASTEXITCODE -ne 0) { throw 'vpk pack failed' }

if ($Publish) {
    if (-not $repoUrl) { throw 'Set GitHubRepo in AppInfo.cs first.' }
    if (-not $env:GITHUB_TOKEN) { throw 'Set $env:GITHUB_TOKEN first.' }
    Write-Host "== Publishing GitHub Release v$Version"
    vpk upload github --repoUrl $repoUrl --token $env:GITHUB_TOKEN --publish `
        --releaseName "FM27 Youth Radar $Version" --tag "v$Version" -o Releases
    if ($LASTEXITCODE -ne 0) { throw 'vpk upload failed' }
}

Write-Host "`nDone. Installer: $(Join-Path $root 'Releases')\$packId-win-Setup.exe"
