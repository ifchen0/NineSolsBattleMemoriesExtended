# Shared helpers for install.ps1 / uninstall.ps1 (Windows PowerShell 5.1 compatible).

$ErrorActionPreference = 'Stop'

$NineSolsAppId = '1809540'
$PluginFolder = 'BepInEx\plugins\NineSolsMemoryPractice'
# BepInEx loader files at the game root, as shipped in the package
$LoaderFiles = @('winhttp.dll', 'doorstop_config.ini', '.doorstop_version', 'changelog.txt')

function Write-Info([string]$zh, [string]$en) {
    Write-Host $zh
    Write-Host "  $en" -ForegroundColor DarkGray
}

function Write-Fail([string]$zh, [string]$en) {
    Write-Host $zh -ForegroundColor Red
    Write-Host "  $en" -ForegroundColor DarkGray
}

function Test-GameDir([string]$dir) {
    return $dir -and (Test-Path -LiteralPath (Join-Path $dir 'NineSols.exe'))
}

# Steam library roots: the Steam install folder plus every "path" in libraryfolders.vdf
function Get-SteamLibraries {
    $roots = New-Object System.Collections.Generic.List[string]
    $keys = @(
        @{ Path = 'HKCU:\Software\Valve\Steam'; Name = 'SteamPath' },
        @{ Path = 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam'; Name = 'InstallPath' },
        @{ Path = 'HKLM:\SOFTWARE\Valve\Steam'; Name = 'InstallPath' }
    )
    foreach ($k in $keys) {
        try {
            $v = (Get-ItemProperty -LiteralPath $k.Path -Name $k.Name -ErrorAction Stop).($k.Name)
            if ($v) { $roots.Add(($v -replace '/', '\')) }
        } catch { }
    }
    $libraries = New-Object System.Collections.Generic.List[string]
    foreach ($root in $roots) {
        $libraries.Add($root)
        $vdf = Join-Path $root 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $vdf) {
            foreach ($m in [regex]::Matches((Get-Content -LiteralPath $vdf -Raw), '"path"\s+"([^"]+)"')) {
                $libraries.Add(($m.Groups[1].Value -replace '\\\\', '\'))
            }
        }
    }
    return $libraries | Select-Object -Unique
}

function Find-GameDir {
    foreach ($lib in Get-SteamLibraries) {
        $manifest = Join-Path $lib "steamapps\appmanifest_$NineSolsAppId.acf"
        $installDir = 'Nine Sols'
        if (Test-Path -LiteralPath $manifest) {
            $m = [regex]::Match((Get-Content -LiteralPath $manifest -Raw), '"installdir"\s+"([^"]+)"')
            if ($m.Success) { $installDir = $m.Groups[1].Value }
        }
        $dir = Join-Path $lib "steamapps\common\$installDir"
        if (Test-GameDir $dir) { return $dir }
    }
    return $null
}

# Ask for the folder when it cannot be found; accepts the folder or NineSols.exe dragged into the window
function Read-GameDir {
    while ($true) {
        Write-Info '找不到 Nine Sols 的遊戲資料夾。請把遊戲資料夾（或 NineSols.exe）拖進這個視窗，再按 Enter。直接按 Enter 則取消。' `
                   'Could not find the Nine Sols folder. Drag the game folder (or NineSols.exe) into this window and press Enter. Press Enter alone to cancel.'
        $answer = (Read-Host '>').Trim().Trim('"')
        if (-not $answer) { return $null }
        if ($answer -like '*.exe') { $answer = Split-Path -Parent $answer }
        if (Test-GameDir $answer) { return $answer }
        Write-Fail "這個資料夾裡沒有 NineSols.exe：$answer" "NineSols.exe is not in this folder: $answer"
    }
}

function Resolve-GameDir([string]$given) {
    if ($given) {
        if (Test-GameDir $given) { return $given }
        Write-Fail "這個資料夾裡沒有 NineSols.exe：$given" "NineSols.exe is not in this folder: $given"
        return $null
    }
    $dir = Find-GameDir
    if ($dir) { return $dir }
    return Read-GameDir
}

# Returns $false when the game is still running and -NoWait is given (testing without a console)
function Wait-GameClosed([switch]$NoWait) {
    while (Get-Process -Name 'NineSols' -ErrorAction SilentlyContinue) {
        if ($NoWait) {
            Write-Fail '遊戲正在執行，請先關閉遊戲。' 'The game is running. Close it first.'
            return $false
        }
        Write-Info '遊戲正在執行，請先關閉遊戲，再按 Enter 繼續。' 'The game is running. Close it, then press Enter to continue.'
        [void](Read-Host)
    }
    return $true
}

function Exit-Script([int]$code) {
    Write-Host ''
    Write-Host '按 Enter 關閉視窗 / Press Enter to close' -ForegroundColor DarkGray
    [void](Read-Host)
    exit $code
}
