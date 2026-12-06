English | [简体中文](README_ZH.md)

# WorldApartMod v0.2.9 · 不问凡尘 in-game trainer

An in-game trainer for the Windows x64 Steam build 27076172 of 不问凡尘 (World Apart), loaded through MelonLoader 0.7.3. For this game build it takes over from the [standalone v1.3 trainer](../worldapart/README.md). v0.2.9 keeps the mouse cursor visible over the panel and allows changes by default.

[Part 1: .NET runtime](https://github.com/Haaaaa96/single-player-trainers/releases/download/worldapart-mod-v0.2.9/WorldApartMod-v0.2.9-part1-runtime.7z) · [Part 2: trainer and loader](https://github.com/Haaaaa96/single-player-trainers/releases/download/worldapart-mod-v0.2.9/WorldApartMod-v0.2.9-part2-mod.7z) · [Release](https://github.com/Haaaaa96/single-player-trainers/releases/tag/worldapart-mod-v0.2.9) · [Development notes](DEVLOG.md) · [Source and build](../../sources/worldapart-mod/README.md)

Research archive. Results apply to the recorded environment; other game builds, computers and mod combinations are not covered. No support or future updates are promised. See the [terms](../../TERMS.md). The panel is in Chinese.

## Features

- **Character and resources:** current cultivation, spirit stones, health, spiritual energy and similar values; spiritual-root and path points; the lifespan cap can only be raised.
- **Inventory:** browse by category and set quantities.
- **Add items:** the game's full item catalogue loads when the page opens, with categories, search and a quantity field.
- **Minigame assistance:** minigame speed, dual cultivation, forging (top tier, every affix, talent points), alchemy (top tier and talents), recipe exploration, revealing the whole jade, technique learning, meridian guidance and instant persuasion.
- **Memory stones:** progress and location for each character, activating unfinished stages and replaying finished ones.

Before each change the trainer re-reads the live game objects it is about to touch. When a check fails, only that function is turned off and the panel says why.

## Installation

1. Exit the game. Extract both archives into the same folder. They merge into one folder named `放进游戏目录` ("put into the game folder").
2. In Steam choose **Manage → Browse local files** and copy everything inside that folder into the game folder, replacing files with the same name. The modified MelonLoader 0.7.3 bootstrap, the .NET runtime, Cpp2IL and the Unity reference libraries are all included, so nothing is downloaded on first launch.
3. Start the game. The first launch generates interfaces for the installed game build. This can take several minutes, and the window may show "Not responding" meanwhile.
4. Load a save and press the backtick key below Esc to toggle the panel. Pick a page, click **读取 / 刷新** (read / refresh), fill in a value and click the action button.

If a compatible MelonLoader 0.7.3 setup for this game is already installed, copying `Mods/WorldApartMod.dll` is enough. The hotkey and read-only mode are `ToggleKey` and `EnableWrites` under `[WorldApartTrainerMod]` in `UserData/MelonPreferences.cfg`.

To uninstall, exit the game and delete `Mods/WorldApartMod.dll`. If no other MelonLoader mod is used, `winhttp.dll`, `System.Private.CoreLib.dll` and the `MelonLoader`, `dotnet` and `LoaderCompatibility` folders can go too. Changes already saved in the game stay.

Back up saves first. Replaying a memory stone deletes that stage's completion record. Do not run this trainer and the standalone one at the same time.

The same 394 files are also on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3851812765). The game's Workshop only loads its own content format, so those files still have to be copied by hand.

[Character and resources](https://github.com/Haaaaa96/single-player-trainers/releases/download/worldapart-mod-v0.2.9/WorldApartMod-v0.2.9-01-character.png) · [Add items](https://github.com/Haaaaa96/single-player-trainers/releases/download/worldapart-mod-v0.2.9/WorldApartMod-v0.2.9-02-add-items.png). Both previews show the v0.2.9 panel with sample values.
