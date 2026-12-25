Nine Sols - Battle Memories Extended {VERSION}
================================

[繁體中文]

功能
- 「交戰回憶」模式中，存檔點選單會出現「神遊」，可以傳送到所有存檔點，用來練習任何區域。
- 交戰回憶的 boss 挑戰點合併到神遊地圖上（金黃色圖示），選了就直接進入 boss 戰，打完回到起點。
  原本的「交戰」入口已併入神遊，所以會隱藏。
- 移除 boss 房的交戰回憶門，也可以走進 boss 房。
- 少數沒有存檔點、但有戰鬥的支線區域另有藍色圖示可以直接進入。
  有小 boss 的區域顯示金黃色小 boss 符號和名字；有存檔點的區域則標在離小 boss 最近的存檔點上。
  新增的圖示會顯示所在區域的預覽圖。
- 新崑崙中央大殿多一個巨型電梯的圖示，進入時從電梯走出來。
- 地圖、物品欄、圖鑑分頁在交戰回憶中也能使用（物品欄、圖鑑在存檔點選單也能開），圖鑑全部解開。按地圖鍵會直接顯示地圖。
- 易持有天梯通行牌與古礦坑通行令牌，對應的門都能打開。
- 靠近還沒啟動的機關時會自動啟動：互動面板、玄蝶駭入點，收起的繩子也會放下；
  附近可破壞的牆會被打破，上鎖的升降梯和因劇情關閉的出口也會打開。很多開關和牆只能從
  單側操作，這樣路線就能雙向走。需要玩小遊戲的駭入面板會留給你自己駭入。
  可在設定檔用 Gameplay.AutoOpenDoors 關閉。
- 新崑崙運算場和新崑崙中央大殿裡還關著的門，靠近時都會打開，駭入門也包括在內。
- 守著單向門的砲台一開始就是關閉的，這些路線也能雙向走。
- 四季閣以最終決戰前的和平狀態進入，古樹可以當一般存檔點使用。
- 跳過新崑崙中央大殿的無線電通話。
- 跳過新崑崙運算場入口的驚嚇演出，直接從花入口開始。
- 研究所存檔點旁的「逃出研究所」圖示，從羿在易公回憶後醒來的劇情之後直接開始逃出；
  途中死掉也在那裡重生，HUD 會保持顯示。
- 地圖上多一個 boss 挑戰「羿」：在易公的 boss 房配上第三階段音樂，和 mod 操控的另一個羿對戰。
  對手使用和玩家相同的招式（劍招連段、蓄力斬、衝刺、空中攻擊、格擋、貼符、踢擊、喝藥），
  血量越低會混入越多節奏型連招，打贏後回到起點。可在設定檔用 YiBoss.Enabled 關閉。
  全力時玩家保持距離，對手會結手印張開護盾，只有蓄力斬、2 級以上穿雲箭、無量反擊打得破。
- 每次都從遊戲內建的交戰回憶資料開始，也不會存檔；玉石、符咒流派、弓箭的組合會沿用上一次的設定。
- 一律開啟摧毀天禍肉塊的符咒能力；回到起點時，會還原在各區域造成的劇情變化。
- 少數在劇情外無法運作的區域，走進去會直接送回起點；劇情動畫卡住時會嘗試重播，不行就送回起點。
- 只在交戰回憶模式生效，不會寫入一般存檔，也不會寫入交戰回憶的存檔欄位。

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
  https://github.com/ifchen0/NineSolsBattleMemoriesExtended
  https://ifchen0.itch.io/nine-sols-battle-memories-extended
- 詳見 LICENSE.txt。


[English]

Features
- In Battle Memories, the save point menu gets the regular teleport map, so every
  save point can be reached for practice.
- Battle Memories boss challenges are shown on the same map (gold icons); picking one
  starts the boss fight and returns you to the start afterwards. The original boss
  challenge entry is hidden, as it is merged into the map.
- The Battle Memories doors of boss rooms are removed, so boss rooms can also be
  entered on foot.
- A few side areas without a save point, ones with a fight, get their own blue
  icons. Areas with a mini boss show the mini boss symbol in gold and the mini boss
  name (on the save point nearest the mini boss where the area has save points). The
  added icons show the preview picture of the area they are in.
- The New Kunlun Central Hall gets an icon at its giant elevator; you walk out of
  the elevator.
- The map, inventory and encyclopedia tabs work in Battle Memories (the inventory and
  encyclopedia also in the save point menu);
  the encyclopedia has every entry unlocked. The map key opens the map directly.
- Yi holds the sky elevator pass and the Abandoned Mines pass, so their doors open.
- Switches that are still unused are used for you when you come near: interact
  panels, Nymph hack points, and rolled-up ropes. Breakable walls nearby are broken,
  and nearby locked lifts and story-locked exits open too. Many switches and walls
  work from one side only, so this lets routes be taken in both directions. Hack
  panels with a mini game are left for you to hack. Turn it off with
  Gameplay.AutoOpenDoors in the config file.
- In the New Kunlun Cortex Center and the New Kunlun Central Hall, every door that is
  still shut opens when you come near, hack doors included.
- Turrets that guard one-way doors start shut down, so those routes can be taken in
  both directions too.
- The Four Seasons Pavilion is entered in its peaceful state from before the final
  battle; its tree works as a regular save point.
- The radio call in the New Kunlun Central Hall is skipped.
- The jump scare at the entrance of the New Kunlun Cortex Center is skipped; you
  start at the flower entrance.
- The "Escape" icon next to the lab save point starts the escape right after Yi
  wakes up from Eigong's memory; a death respawns there, and the HUD stays visible.
- A new boss challenge on the map, "羿" (Yi): fight a second Yi, controlled by the
  mod, in Eigong's arena with the music of Eigong's third phase. Two Celestial
  Enforcers stand behind it in the intro and leave before the fight. It uses the player's
  own moves (sword combos, charged slashes, dashes, air attacks, parries, the talisman
  palm, the kick, potions) and mixes in more rhythm combos as its health drops;
  beating it returns you to the hub. Turn it off with YiBoss.Enabled in the config
  file. At full strength, if you keep your distance, it raises a shield that only the
  charged slash, the piercing arrow from level 2 and the Unbounded Counter break.
- Every run starts from the built-in Battle Memories data and nothing is saved;
  your jades, talisman style and arrows are kept between runs.
- The talisman skill that destroys Tianhuo growths is always unlocked; returning to
  the hub undoes the story changes made in the areas you visited.
- A few areas that cannot work outside the story send you back to the hub; a stuck
  cutscene is restarted, or sends you back to the hub if that fails.
- Only active in Battle Memories. Regular saves and the Battle Memories save slot are
  never written.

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
  https://github.com/ifchen0/NineSolsBattleMemoriesExtended
  https://ifchen0.itch.io/nine-sols-battle-memories-extended
- See LICENSE.txt.
