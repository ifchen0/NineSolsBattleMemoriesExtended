# Install Battle Memories Extended (and BepInEx when missing) into the Nine Sols game folder.
# Run through Install.bat. -GameDir skips the search; -NoPause is for testing.
param([string]$GameDir, [switch]$NoPause)

. (Join-Path $PSScriptRoot 'common.ps1')

$Payload = Join-Path (Split-Path -Parent $PSScriptRoot) 'files'
$UTF8NoBom = New-Object System.Text.UTF8Encoding $false

function Finish([int]$code) {
    if ($NoPause) { exit $code }
    Exit-Script $code
}

# The game destroys the BepInEx manager object unless it is hidden; the plugin does not run without this
function Enable-HideManager([string]$cfgPath) {
    $text = [System.IO.File]::ReadAllText($cfgPath)
    if ($text -match '(?m)^HideManagerGameObject\s*=\s*true') { return }
    if ($text -match '(?m)^HideManagerGameObject\s*=.*$') {
        $text = $text -replace '(?m)^HideManagerGameObject\s*=.*$', 'HideManagerGameObject = true'
    } elseif ($text -match '(?m)^\[Chainloader\]\s*$') {
        $text = $text -replace '(?m)^\[Chainloader\]\s*$', "[Chainloader]`r`n`r`nHideManagerGameObject = true"
    } else {
        $text += "`r`n[Chainloader]`r`n`r`nHideManagerGameObject = true`r`n"
    }
    [System.IO.File]::WriteAllText($cfgPath, $text, $UTF8NoBom)
    Write-Info '已在 BepInEx.cfg 開啟 HideManagerGameObject。' 'Enabled HideManagerGameObject in BepInEx.cfg.'
}

try {
    Write-Host '=== Nine Sols - Battle Memories Extended 安裝 / Install ===' -ForegroundColor Cyan
    if (-not (Test-Path -LiteralPath $Payload)) {
        Write-Fail '找不到 files 資料夾。請先把整個 zip 解壓縮，再執行 Install.bat。' `
                   'The files folder is missing. Extract the whole zip first, then run Install.bat.'
        Finish 1
    }

    $game = Resolve-GameDir $GameDir
    if (-not $game) {
        Write-Fail '已取消，沒有安裝任何東西。' 'Cancelled; nothing was installed.'
        Finish 1
    }
    Write-Info "遊戲資料夾：$game" "Game folder: $game"
    if (-not (Wait-GameClosed -NoWait:$NoPause)) { Finish 1 }

    $bepinexCore = Join-Path $game 'BepInEx\core'
    if (Test-Path -LiteralPath (Join-Path $bepinexCore 'BepInEx.Preloader.dll')) {
        # BepInEx 5 already installed (possibly with other mods): keep it and its settings, add the plugin only
        Write-Info '偵測到已安裝的 BepInEx，保留原本的設定，只加入這個 mod。' 'BepInEx is already installed; keeping it and its settings, adding this mod only.'
        $cfg = Join-Path $game 'BepInEx\config\BepInEx.cfg'
        if (Test-Path -LiteralPath $cfg) {
            Enable-HideManager $cfg
        } else {
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $cfg) | Out-Null
            Copy-Item -LiteralPath (Join-Path $Payload 'BepInEx\config\BepInEx.cfg') -Destination $cfg
        }
    } elseif (Test-Path -LiteralPath $bepinexCore) {
        Write-Fail '遊戲資料夾裡已有其他版本的 BepInEx（不是 5.x），為避免弄壞，請改用 README 的手動安裝。' `
                   'Another BepInEx version (not 5.x) is installed. To avoid breaking it, install manually as described in the README.'
        Finish 1
    } else {
        foreach ($name in $LoaderFiles) {
            Copy-Item -LiteralPath (Join-Path $Payload $name) -Destination (Join-Path $game $name) -Force
        }
        Copy-Item -LiteralPath (Join-Path $Payload 'BepInEx') -Destination $game -Recurse -Force
        Write-Info '已安裝 BepInEx 5.4.23.6。' 'Installed BepInEx 5.4.23.6.'
    }

    $pluginTarget = Join-Path $game $PluginFolder
    New-Item -ItemType Directory -Force -Path $pluginTarget | Out-Null
    Copy-Item -Path (Join-Path (Join-Path $Payload $PluginFolder) '*') -Destination $pluginTarget -Force

    Write-Host ''
    Write-Host '安裝完成！正常啟動遊戲，從主選單進入「交戰回憶」即可使用。' -ForegroundColor Green
    Write-Host '  Done! Start the game normally and choose Battle Memories from the main menu.' -ForegroundColor DarkGray
    Finish 0
} catch {
    Write-Fail "安裝失敗：$($_.Exception.Message)" "Install failed: $($_.Exception.Message)"
    Finish 1
}
