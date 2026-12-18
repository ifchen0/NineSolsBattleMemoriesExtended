# Nine Sols - Memory Practice

[English](#english) | [繁體中文](#繁體中文)

An unofficial mod for Nine Sols that turns **Battle Memories** into a practice mode for the whole game.

![Teleport map in Battle Memories with save points and a boss challenge (red icon)](docs/teleport_map.png)

## English

### Features

- In Battle Memories, the save point menu gets the regular teleport map, so every save point can be reached for practice.
- Battle Memories boss challenges are shown on the same map as red icons. Picking one starts the boss fight and returns you to the start afterwards.
- The original boss challenge entry is hidden in Battle Memories, since it is merged into the teleport map.
- Only active in Battle Memories, which uses its own save slot. Regular saves are never touched.

### Install

1. Download the latest zip from [Releases](https://github.com/ifchen0/NineSolsMemoryPractice/releases).
2. In Steam, right-click Nine Sols > Manage > Browse local files to open the game folder (the one containing `NineSols.exe`).
3. Extract every file in the zip into that folder, overwriting when asked.
4. Start the game normally and choose Battle Memories from the main menu.

The zip already includes BepInEx 5.4.23.6; no mod manager is needed.

**Already using BepInEx for other mods?** Copy only `BepInEx\plugins\NineSolsMemoryPractice`, and make sure `BepInEx\config\BepInEx.cfg` has `HideManagerGameObject = true`. The mod does not run without it.

### Uninstall

- Delete the `BepInEx\plugins\NineSolsMemoryPractice` folder.
- To remove BepInEx too, also delete `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`, `changelog.txt` and the `BepInEx` folder.

### Notes

- A game update may break the mod.
- This mod is not affiliated with or endorsed by Red Candle Games.

### License

All rights reserved. You may download and use this mod for personal play. Re-uploading, redistributing, selling, or publishing modified versions is not allowed without permission. Please share the link to this page instead. See [LICENSE](LICENSE).

## 繁體中文

### 功能

- 「交戰回憶」模式中，存檔點選單會出現「神遊」，可以傳送到所有存檔點，用來練習任何區域。
- 交戰回憶的 boss 挑戰點合併到神遊地圖上，以紅色圖示標示。選了就直接進入 boss 戰，打完回到起點。
- 原本的「交戰」入口在交戰回憶模式中隱藏，功能已併入神遊。
- 只在交戰回憶模式生效，使用遊戲本身的交戰回憶存檔，不會動到一般存檔。

### 安裝

1. 從 [Releases](https://github.com/ifchen0/NineSolsMemoryPractice/releases) 下載最新的 zip。
2. 在 Steam 對 Nine Sols 按右鍵 > 管理 > 瀏覽本機檔案，打開遊戲資料夾（有 `NineSols.exe` 的那一層）。
3. 把 zip 裡的所有檔案解壓縮到該資料夾，遇到相同檔案選擇覆蓋。
4. 正常啟動遊戲，從主選單進入「交戰回憶」。

zip 已內含 BepInEx 5.4.23.6，不需要另外安裝 mod 管理器。

**已經用 BepInEx 裝了其他 mod？** 只要複製 `BepInEx\plugins\NineSolsMemoryPractice`，並確認 `BepInEx\config\BepInEx.cfg` 裡 `HideManagerGameObject = true`，否則 mod 不會運作。

### 移除

- 刪除 `BepInEx\plugins\NineSolsMemoryPractice` 資料夾即可。
- 要連 BepInEx 一起移除：再刪除 `winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`、`changelog.txt` 與 `BepInEx` 資料夾。

### 注意

- 遊戲更新後 mod 可能失效。
- 這是非官方 mod，與赤燭遊戲（Red Candle Games）無關。

### 授權

保留所有權利。可以下載並在個人遊玩中使用；未經同意，禁止重新上傳、轉載、販售，或發布修改版本。想分享請貼這個頁面的連結。詳見 [LICENSE](LICENSE)。
