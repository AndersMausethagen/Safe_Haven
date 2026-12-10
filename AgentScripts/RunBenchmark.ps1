# One FrameBenchmark run of a development build (AgentScripts/BuildBenchmark.cs), its outputs gathered into one folder.
#   powershell -NoProfile -ExecutionPolicy Bypass -File AgentScripts\RunBenchmark.ps1 -Mode trees -Api dx12 -Camera topdown -Scgi on -Journey <save .json>
# Refuses while the PC is busy (another game running, the GPU working: the numbers would be worthless; the user, 2026-12-10),
# unless -Force. The player writes benchmark-<mode>-<api>-<camera>[-rt][-ds][-tag].txt (+ .raw captures and shots) into the
# persistent data folder; they are moved, with the run's own Player log, into a folder of the run's own under -Out (default
# Build\BenchResults), never over an earlier run, and the txt is printed.
param(
    [Parameter(Mandatory = $true)][string]$Mode,
    [ValidateSet('dx11', 'dx12')][string]$Api = 'dx11',
    [ValidateSet('topdown', 'action')][string]$Camera = 'topdown',
    [ValidateSet('on', 'off')][string]$Scgi = 'off',
    [string]$Journey = '',
    [string]$Tag = '',
    [string]$Build = 'D:\Safe Haven\Safe Haven\Build\WindowsDev',
    [string]$Out = '',
    [int]$TimeoutMinutes = 40,
    [switch]$ProfileOff,
    [switch]$ReadMetrics,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$exe = Join-Path $Build 'Safe Haven.exe'
if (-not (Test-Path $exe)) { Write-Output "[Bench] No build at $exe"; exit 2 }
$data = "$env:USERPROFILE\AppData\LocalLow\DefaultCompany\Safe Haven"
if ($Out -eq '') { $Out = Join-Path (Split-Path $Build -Parent) 'BenchResults' }
# DirectStorage is the build's (boot.config, read as the player starts), named as the player names its files.
$boot = Join-Path $Build 'Safe Haven_Data\boot.config'
$ds = if ((Test-Path $boot) -and (Select-String -Path $boot -Pattern '^enable-directstorage=(True|1)\s*$' -Quiet)) { '-ds' } else { '' }

# Quiet PC: no other game, no GPU job (LocalSpawn pauses its own when asked), no other benchmark.
function Get-Busy {
    $why = @()
    $games = 'javaw', 'Minecraft*', 'MinecraftLauncher', 'RobloxPlayerBeta', 'FortniteClient*', 'EpicGamesLauncher'
    foreach ($p in Get-Process) {
        foreach ($g in $games) { if ($p.ProcessName -like $g) { $why += "game: $($p.ProcessName)"; break } }
        try { $path = $p.Path } catch { $path = $null }
        if ($path -and ($path -match '\\steamapps\\common\\|\\Epic Games\\|\\XboxGames\\')) { $why += "game: $path" }
        if ($p.ProcessName -eq 'Safe Haven') { $why += "another Safe Haven player is running (pid $($p.Id))" }
    }
    $gpu = & nvidia-smi --query-gpu=utilization.gpu --format=csv,noheader,nounits 2>$null
    if ($gpu -and [int]($gpu | Select-Object -First 1).Trim() -gt 15) { $why += "GPU busy: $gpu %" }
    return $why
}
if (-not $Force) {
    $busy = Get-Busy
    if ($busy.Count) { Write-Output "[Bench] Not measuring, the PC is busy:"; $busy | Sort-Object -Unique | ForEach-Object { "  $_" }; exit 3 }
}

$label = "$Mode-$Api-$Camera" + $(if ($Scgi -eq 'on') { '-rt' } else { '' }) + $ds + $(if ($Tag) { "-$Tag" } else { '' })
$runDir = Join-Path $Out ($label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
if (Test-Path $runDir) { Write-Output "[Bench] $runDir exists already: not overwriting it."; exit 2 }
New-Item -ItemType Directory -Force $runDir | Out-Null
$log = Join-Path $runDir "$label.log"
$arguments = @('-sh-benchmark', $Mode, '-sh-camera', $Camera, '-sh-scgi', $Scgi, '-logFile', "`"$log`"")
if ($Api -eq 'dx12') { $arguments += '-force-d3d12' } else { $arguments += '-force-d3d11' }
if ($Journey) { $arguments += @('-sh-journey', "`"$Journey`"") }
if ($Tag) { $arguments += @('-sh-tag', $Tag) }
if ($ProfileOff) { $arguments += @('-sh-profile', 'off') }
if ($ReadMetrics) { $arguments += '-enable-file-read-metrics' }
$started = Get-Date
Write-Output "[Bench] $label : $exe $($arguments -join ' ')"
$player = Start-Process -FilePath $exe -ArgumentList $arguments -PassThru
# DirectStorage's core loads only when it starts (dstorage.dll is imported always and proves nothing).
$directStorage = 'not seen'
$deadline = $started.AddMinutes($TimeoutMinutes)
while (-not $player.HasExited -and (Get-Date) -lt $deadline) {
    Start-Sleep -Seconds 5
    if ($directStorage -eq 'not seen' -and ((Get-Date) - $started).TotalSeconds -gt 15) {
        try {
            $player.Refresh()
            if ($player.Modules | Where-Object { $_.ModuleName -ieq 'dstoragecore.dll' }) { $directStorage = 'dstoragecore.dll loaded' }
            else { $directStorage = 'dstoragecore.dll not loaded' }
        } catch { }
    }
}
if (-not $player.HasExited) {
    Write-Output "[Bench] Timed out after $TimeoutMinutes min: killing it."
    Stop-Process -Id $player.Id -Force
}
$minutes = [math]::Round(((Get-Date) - $started).TotalMinutes, 1)

# Gather everything this run wrote (named with its tag) into the run folder.
$moved = @()
Get-ChildItem $data -File | Where-Object { $_.LastWriteTime -ge $started -and $_.Name -like 'benchmark-*' } | ForEach-Object {
    Move-Item $_.FullName (Join-Path $runDir $_.Name)
    $moved += $_.Name
}
Write-Output "[Bench] $label done in $minutes min; $directStorage; in $runDir : $($moved -join ', ')"
$txt = $moved | Where-Object { $_ -like '*.txt' } | Select-Object -First 1
if ($txt) { Get-Content (Join-Path $runDir $txt) } else { Write-Output "[Bench] No result file: see $log"; exit 1 }
