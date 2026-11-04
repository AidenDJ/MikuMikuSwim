# auto_deploy_watcher.ps1
# Watches for Subnautica to exit, then deploys the newest build of
# PlayerModelReplacer.dll into the game's BepInEx folder.
# Registered as scheduled task "MMS AutoDeploy" (starts at logon, single instance).
# Log: <workspace>\tools\auto_deploy.log
$ErrorActionPreference = 'SilentlyContinue'

$root   = Split-Path $PSScriptRoot -Parent
$build  = Join-Path $root 'build\plugin\PlayerModelReplacer.dll'
$deploy = 'D:\Program Files\Steam\steamapps\common\Subnautica\BepInEx\plugins\PlayerModelReplacer\PlayerModelReplacer.dll'
$log    = Join-Path $PSScriptRoot 'auto_deploy.log'
$game   = 'Subnautica'

# Single-instance guard: hold an exclusive lock on the log for our lifetime.
try {
    $lock = [System.IO.File]::Open("$log.lock",
        [System.IO.FileMode]::OpenOrCreate,
        [System.IO.FileAccess]::ReadWrite,
        [System.IO.FileShare]::None)
} catch { exit }

function Log($msg) {
    Add-Content -Path $log -Encoding utf8 -Value ("{0}  {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $msg)
}

Log "watcher started (pid $PID)"
while ($true) {
    $proc = Get-Process -Name $game
    if ($proc) {
        # Game is running: the DLL is locked, wait for exit.
        Start-Sleep -Seconds 3
        continue
    }
    if (-not (Test-Path $build)) { Start-Sleep -Seconds 3; continue }
    if ((Test-Path $deploy) -and
        ((Get-Item $build).LastWriteTime -le (Get-Item $deploy).LastWriteTime)) {
        Start-Sleep -Seconds 3
        continue
    }
    try {
        Copy-Item $build $deploy -Force -ErrorAction Stop
        Log ("deployed {0} bytes (built {1:yyyy-MM-dd HH:mm:ss})" -f
            (Get-Item $build).Length, (Get-Item $build).LastWriteTime)
    } catch {
        Log ("copy failed: {0}" -f $_.Exception.Message)
    }
    Start-Sleep -Seconds 3
}
