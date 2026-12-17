<#
  Builds a release of WonderScout: Setup.exe (installer) + update packages, with Velopack.

  First time only:   dotnet tool install -g vpk
  Build locally:     .\build\release.ps1 -Version 0.9.0
  Build + publish:   .\build\release.ps1 -Version 0.9.1 -Publish
                     (needs a GitHub token with "Contents: Read and write" on the repo, in $env:GITHUB_TOKEN
                      or in %USERPROFILE%\.wonderscout\github-token.txt, and GitHubRepo set in
                      src\FM27YouthRadar.App\Services\AppInfo.cs)

  Patch notes: write a "## <Version> – <date>" section in CHANGELOG.md first; it becomes the release text.
               Translate it into changelog\<code>.md too (the app shows the notes in its own language).

  Output: .\Releases\  ->  WonderScout-win-Setup.exe  (what people download)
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
$packId = 'WonderScout'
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

# Patch notes: the "## <Version>" section of CHANGELOG.md becomes the release notes (GitHub release text)
$notesFile = Join-Path $root "Releases\notes-$Version.md"
$changelog = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'CHANGELOG.md')
$m = [regex]::Match($changelog, "(?ms)^## $([regex]::Escape($Version))\b[^\n]*\n(.*?)(?=^## |\z)")
if (-not $m.Success) { throw "CHANGELOG.md has no '## $Version' section. Write the patch notes first." }
New-Item -ItemType Directory -Force (Join-Path $root 'Releases') | Out-Null
Set-Content -Encoding UTF8 -Path $notesFile -Value $m.Groups[1].Value.Trim()
# The app shows the notes in its own language (changelog\<code>.md); a missing one falls back to English
foreach ($f in Get-ChildItem (Join-Path $root 'changelog') -Filter *.md) {
    if (-not (Select-String -Path $f.FullName -Pattern "^## $([regex]::Escape($Version))\b" -Quiet)) {
        Write-Warning "changelog\$($f.Name) has no '## $Version' section: those users get the English notes."
    }
}

Write-Host '== Packing installer + update files'
vpk pack --packId $packId --packVersion $Version --packDir publish --mainExe 'WonderScout.exe' `
    --packTitle 'WonderScout' --icon 'src\FM27YouthRadar.App\Assets\app.ico' --releaseNotes $notesFile -o Releases
if ($LASTEXITCODE -ne 0) { throw 'vpk pack failed' }

if ($Publish) {
    if (-not $repoUrl) { throw 'Set GitHubRepo in AppInfo.cs first.' }
    # The token: $env:GITHUB_TOKEN, or the file %USERPROFILE%\.wonderscout\github-token.txt (outside the repo, never in git)
    $tokenFile = Join-Path $env:USERPROFILE '.wonderscout\github-token.txt'
    if (-not $env:GITHUB_TOKEN -and (Test-Path $tokenFile)) { $env:GITHUB_TOKEN = (Get-Content -Raw $tokenFile).Trim() }
    if (-not $env:GITHUB_TOKEN) { throw "No GitHub token: set `$env:GITHUB_TOKEN or save it in $tokenFile" }
    Write-Host "== Publishing GitHub Release v$Version"
    vpk upload github --repoUrl $repoUrl --token $env:GITHUB_TOKEN --publish `
        --releaseName "WonderScout $Version" --tag "v$Version" -o Releases
    if ($LASTEXITCODE -ne 0) { throw 'vpk upload failed' }
}

Write-Host "`nDone. Installer: $(Join-Path $root 'Releases')\$packId-win-Setup.exe"
