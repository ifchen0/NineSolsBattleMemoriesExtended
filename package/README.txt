Nine Sols - Memory Practice {VERSION}
================================

[繁體中文]

功能
- 「交戰回憶」模式中，存檔點選單會出現「神遊」，可以傳送到所有存檔點，用來練習任何區域。
- 交戰回憶的 boss 挑戰點合併到神遊地圖上（紅色圖示），選了就直接進入 boss 戰，打完回到起點。
- 原本的「交戰」入口在交戰回憶模式中隱藏，功能已併入神遊。
- 只在交戰回憶模式生效，使用遊戲本身的交戰回憶存檔，不會動到一般存檔。

安裝
1. 先關閉遊戲。
2. 把整個壓縮檔解壓縮到任意位置（例如桌面）。不要直接在壓縮檔裡執行。
3. 雙擊「Install.bat」。會自動找到 Steam 裡的遊戲資料夾並安裝；找不到時，
   照畫面指示把遊戲資料夾拖進視窗即可。
4. 正常啟動遊戲，從主選單進入「交戰回憶」。
- 如果 Windows 跳出「Windows 已保護您的電腦」，按「其他資訊」>「仍要執行」。
- 已經用 BepInEx 裝了其他 mod 也沒關係，安裝程式會保留原本的設定，只加入這個 mod。

手動安裝（Install.bat 無法使用時）
1. 在 Steam 對 Nine Sols 按右鍵 > 管理 > 瀏覽本機檔案，打開遊戲資料夾
   （有 NineSols.exe 的那一層）。
2. 把 files 資料夾「裡面」的所有東西複製到遊戲資料夾，遇到相同檔案選擇覆蓋。
- 已經裝過 BepInEx 的話，只複製 files\BepInEx\plugins\NineSolsMemoryPractice，
  並確認 BepInEx\config\BepInEx.cfg 裡 HideManagerGameObject = true，否則 mod 不會運作。

移除
- 雙擊「Uninstall.bat」。如果沒有其他 mod 在用 BepInEx，會問你要不要一起移除。
- 手動移除：刪除遊戲資料夾裡的 BepInEx\plugins\NineSolsMemoryPractice。要連 BepInEx
  一起移除，再刪除 winhttp.dll、doorstop_config.ini、.doorstop_version、changelog.txt
  與 BepInEx 資料夾。

注意
- 遊戲更新後 mod 可能失效。
- 內含 BepInEx 5.4.23.6（LGPL-2.1，https://github.com/BepInEx/BepInEx）。
- 這是非官方 mod，與赤燭遊戲（Red Candle Games）無關。

授權
- 保留所有權利。可以下載並在個人遊玩中使用；未經同意，禁止重新上傳、轉載、販售，
  或發布修改版本。想分享請貼原始連結：
  https://github.com/ifchen0/NineSolsMemoryPractice
  https://ifchen0.itch.io/nine-sols-memory-practice
- 詳見 LICENSE.txt。


[English]

Features
- In Battle Memories, the save point menu gets the regular teleport map, so every
  save point can be reached for practice.
- Battle Memories boss challenges are shown on the same map (red icons); picking one
  starts the boss fight and returns you to the start afterwards.
- The original boss challenge entry is hidden in Battle Memories, as it is merged
  into the teleport map.
- Only active in Battle Memories, which uses its own save slot; regular saves are
  never touched.

Install
1. Close the game.
2. Extract the whole archive anywhere (e.g. the desktop). Do not run it from inside
   the archive.
3. Double-click "Install.bat". It finds the game folder in Steam and installs
   the mod; if it cannot, drag the game folder into the window when asked.
4. Start the game normally and choose Battle Memories from the main menu.
- If Windows shows "Windows protected your PC", click "More info" > "Run anyway".
- Other BepInEx mods are fine: the installer keeps their settings and only adds
  this mod.

Manual install (if Install.bat does not work)
1. In Steam, right-click Nine Sols > Manage > Browse local files to open the game
   folder (the one containing NineSols.exe).
2. Copy everything inside the files folder into the game folder, overwriting when
   asked.
- If BepInEx is already installed, copy only files\BepInEx\plugins\NineSolsMemoryPractice
  and make sure BepInEx\config\BepInEx.cfg has HideManagerGameObject = true, otherwise
  the mod does not run.

Uninstall
- Double-click "Uninstall.bat". If no other mod uses BepInEx, it asks whether
  to remove BepInEx too.
- Manually: delete BepInEx\plugins\NineSolsMemoryPractice in the game folder. To remove
  BepInEx too, also delete winhttp.dll, doorstop_config.ini, .doorstop_version,
  changelog.txt and the BepInEx folder.

Notes
- A game update may break the mod.
- Includes BepInEx 5.4.23.6 (LGPL-2.1, https://github.com/BepInEx/BepInEx).
- Not affiliated with or endorsed by Red Candle Games.

License
- All rights reserved. You may download and use this mod for personal play.
  Re-uploading, redistributing, selling, or publishing modified versions is not
  allowed without permission. Please share the original link instead:
  https://github.com/ifchen0/NineSolsMemoryPractice
  https://ifchen0.itch.io/nine-sols-memory-practice
- See LICENSE.txt.
