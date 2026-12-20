# Remove Battle Memories Extended from the Nine Sols game folder; also offers to remove BepInEx when no other mod uses it.
# Run through Uninstall.bat. -GameDir skips the search; -RemoveBepInEx answers the question; -NoPause is for testing.
param([string]$GameDir, [ValidateSet('', 'yes', 'no')][string]$RemoveBepInEx = '', [switch]$NoPause)

. (Join-Path $PSScriptRoot 'common.ps1')

function Finish([int]$code) {
    if ($NoPause) { exit $code }
    Exit-Script $code
}

try {
    Write-Host '=== Nine Sols - Battle Memories Extended 移除 / Uninstall ===' -ForegroundColor Cyan
    $game = Resolve-GameDir $GameDir
    if (-not $game) {
        Write-Fail '已取消，沒有刪除任何東西。' 'Cancelled; nothing was removed.'
        Finish 1
    }
    Write-Info "遊戲資料夾：$game" "Game folder: $game"
    if (-not (Wait-GameClosed -NoWait:$NoPause)) { Finish 1 }

    $pluginDir = Join-Path $game $PluginFolder
    if (Test-Path -LiteralPath $pluginDir) {
        Remove-Item -LiteralPath $pluginDir -Recurse -Force
        Write-Info '已移除 Battle Memories Extended。' 'Removed Battle Memories Extended.'
    } else {
        Write-Info '沒有找到 Battle Memories Extended，可能已經移除過了。' 'Battle Memories Extended was not found; it may already be removed.'
    }

    $pluginsRoot = Join-Path $game 'BepInEx\plugins'
    $otherMods = @()
    if (Test-Path -LiteralPath $pluginsRoot) {
        $otherMods = @(Get-ChildItem -LiteralPath $pluginsRoot -Force)
    }
    if (-not (Test-Path -LiteralPath (Join-Path $game 'BepInEx'))) {
        Finish 0
    }
    if ($otherMods.Count -gt 0) {
        Write-Info 'BepInEx 裡還有其他 mod，所以保留 BepInEx。' 'Other mods still use BepInEx, so it is kept.'
        Finish 0
    }

    $answer = $RemoveBepInEx
    if (-not $answer) {
        Write-Info '要一併移除 BepInEx（mod 載入器）嗎？沒有其他 mod 在用它。(Y/N)' 'Also remove BepInEx (the mod loader)? No other mod uses it. (Y/N)'
        $answer = if ((Read-Host '>').Trim() -match '^[Yy]') { 'yes' } else { 'no' }
    }
    if ($answer -eq 'yes') {
        foreach ($name in $LoaderFiles) {
            $p = Join-Path $game $name
            if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force }
        }
        Remove-Item -LiteralPath (Join-Path $game 'BepInEx') -Recurse -Force
        Write-Info '已移除 BepInEx，遊戲回到未安裝 mod 的狀態。' 'Removed BepInEx; the game is back to its unmodded state.'
    }

    Write-Host ''
    Write-Host '移除完成。' -ForegroundColor Green
    Write-Host '  Done.' -ForegroundColor DarkGray
    Finish 0
} catch {
    Write-Fail "移除失敗：$($_.Exception.Message)" "Uninstall failed: $($_.Exception.Message)"
    Finish 1
}
