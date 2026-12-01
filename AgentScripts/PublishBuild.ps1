<#
.SYNOPSIS
Publishes the Windows build to itch.io with butler and announces it in the playtest Discord's #builds (Docs/PlaytestDiscord.md).
.DESCRIPTION
1. butler push Build/Windows to the itch project's "windows" channel. Only what changed is uploaded, and testers using the itch app
   update by themselves. The "BackUpThisFolder" debug folder stays out.
2. Posts in #builds through the webhook: the version, the download page, and the build's patch notes for testers: a short summary
   at the top, details below (the user, 2026-11-29: the commits' first sentences told a tester nothing). The notes are a Markdown file,
   by default Docs/PatchNotes/<today>.md; a long one goes out as several messages (Discord holds 2,000 characters each). Without a
   notes file it refuses, unless -CommitList asks for the old list of commit sentences.

Reads AgentScripts/discord.local.json (kept out of git):
    "builds"    the #builds webhook (made by Tools/Discord/setup_server.py)
    "itch"      the butler target, "user/project" (for example "ander/safe-haven")
    "itch_page" the page testers download from (for example "https://ander.itch.io/safe-haven")
Remembers the last published commit there too ("published").
.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File AgentScripts/PublishBuild.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File AgentScripts/PublishBuild.ps1 -Note "Test the new horse quest"
powershell -NoProfile -ExecutionPolicy Bypass -File AgentScripts/PublishBuild.ps1 -NoPost
#>
param(
    [string]$Note = '',
    [string]$NotesFile = '',
    [switch]$CommitList,
    [switch]$NoPost,
    [string]$Project = 'D:/Safe Haven/Safe Haven'
)

$ErrorActionPreference = 'Stop'
$configPath = Join-Path $Project 'AgentScripts/discord.local.json'
$config = Get-Content $configPath -Raw | ConvertFrom-Json
foreach ($key in 'itch', 'itch_page') {
    if (-not $config.$key) { throw "Put `"$key`" in $configPath (see this script's notes)." }
}

$butler = (Get-Command butler -ErrorAction SilentlyContinue).Source
if (-not $butler) { $butler = Join-Path $env:LOCALAPPDATA 'butler/butler.exe' }
if (-not (Test-Path $butler)) { throw 'butler is not installed (see Docs/PlaytestDiscord.md).' }

if (-not $NotesFile) { $NotesFile = Join-Path $Project "Docs/PatchNotes/$(Get-Date -Format 'yyyy-MM-dd').md" }
if (-not $NoPost -and -not $CommitList -and -not (Test-Path $NotesFile)) {
    throw "No patch notes at ${NotesFile}: write them (summary first, details below), or pass -CommitList for the commit sentences."
}

$build = Join-Path $Project 'Build/Windows'
if (-not (Test-Path (Join-Path $build 'Safe Haven.exe'))) { throw "No build in ${build}: run BuildWindows.ps1 first." }

Push-Location $Project
$commit = (git rev-parse --short HEAD).Trim()
$since = if ($config.published) { "$($config.published)..HEAD" } else { 'HEAD~10..HEAD' }
$subjects = @(git log --format=%s $since)
Pop-Location
$version = "$(Get-Date -Format 'yyyy-MM-dd')-$commit"

# The game's "Send my reports" posts straight to #playtest-logs with this (PlaytestReportWindow.UploadAddress). It goes only into the
# build that is shipped, never into the project.
if ($config.logs) {
    $streaming = Join-Path $build 'Safe Haven_Data/StreamingAssets'
    New-Item -ItemType Directory -Force $streaming | Out-Null
    Set-Content -Path (Join-Path $streaming 'playtest-upload.txt') -Value $config.logs -NoNewline -Encoding ASCII
    Write-Output '[Publish] The build sends reports to #playtest-logs.'
}

# The game's own version, and where to ask for the newest (BuildUpdate: the main menu says when a newer one is out, the user 2026-12-01:
# a friend started an old build from the itch app and nothing told him). Three lines: version, butler target, download page.
$streamingAssets = Join-Path $build 'Safe Haven_Data/StreamingAssets'
New-Item -ItemType Directory -Force $streamingAssets | Out-Null
Set-Content -Path (Join-Path $streamingAssets 'build-version.txt') -Value "$version`n$($config.itch)`n$($config.itch_page)" -NoNewline -Encoding ASCII

Write-Output "[Publish] butler push $build -> $($config.itch):windows ($version)"
& $butler push $build "$($config.itch):windows" --userversion $version --ignore 'Safe Haven_BackUpThisFolder_ButDontShipItWithYourGame'
if ($LASTEXITCODE -ne 0) { throw "butler push failed ($LASTEXITCODE)." }

$message = "**New build: $version**`nDownload: $($config.itch_page) (the itch app updates it by itself)`n"
if ($Note) { $message += "`n**What to test:** $Note`n" }
if (Test-Path $NotesFile) {
    $message += "`n" + (Get-Content $NotesFile -Raw -Encoding UTF8).Trim()
}
elseif ($CommitList) {
    # The old list: each commit's first sentence, newest first.
    $lines = foreach ($subject in $subjects) {
        $first = ($subject -split '(?<=[.:;])\s')[0]
        if ($first.Length -gt 160) { $first = $first.Substring(0, 157) + '...' }
        "- $first"
    }
    if ($lines) { $message += "`n**What changed**`n" + ($lines -join "`n") }
}

# Discord holds 2,000 characters a message: cut at line ends (a blank line first, so a section stays whole where it can).
function Split-Message([string]$text, [int]$most = 2000) {
    $parts = @()
    $rest = $text.Replace("`r`n", "`n")
    while ($rest.Length -gt $most) {
        $cut = $rest.LastIndexOf("`n`n", $most)
        if ($cut -lt $most / 2) { $cut = $rest.LastIndexOf("`n", $most) }
        if ($cut -le 0) { $cut = $most }
        $parts += $rest.Substring(0, $cut).TrimEnd()
        $rest = $rest.Substring($cut).TrimStart("`n")
    }
    if ($rest.Trim()) { $parts += $rest.TrimEnd() }
    return $parts
}

# The notes should fit one message (the user, 2026-11-29: under 2,000, the small changes left out); a longer one still goes, split.
if ($message.Length -gt 2000) { Write-Warning "[Publish] The patch notes run to $($message.Length) characters: shorten them to one message (2,000)." }
$parts = Split-Message $message
if ($NoPost -or -not $config.builds) {
    Write-Output "[Publish] Not posted. The message would be $($parts.Count) part(s):"
    $parts | ForEach-Object { Write-Output "----- ($($_.Length) chars)"; Write-Output $_ }
}
else {
    foreach ($part in $parts) {
        $body = @{ content = $part; allowed_mentions = @{ parse = @() } } | ConvertTo-Json -Depth 4
        Invoke-RestMethod -Uri $config.builds -Method Post -ContentType 'application/json; charset=utf-8' -Body ([System.Text.Encoding]::UTF8.GetBytes($body)) | Out-Null
        Start-Sleep -Milliseconds 600 # in order, under the webhook's rate limit
    }
    Write-Output "[Publish] Posted in #builds ($($parts.Count) message(s))."
}

$config | Add-Member -NotePropertyName published -NotePropertyValue $commit -Force
$config | ConvertTo-Json | Set-Content $configPath -Encoding UTF8
Write-Output "[Publish] Done: $version"
