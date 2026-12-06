English | [简体中文](DEVLOG_ZH.md)

# Development notes

## Why an in-game version

The standalone trainer reads and writes game memory from outside the process. After the game moved to build 27076172 it needed new offsets and scans again. An in-game mod reaches classes and fields by name through MelonLoader's generated interfaces, so most game updates only need the names checked.

An earlier BepInEx attempt stopped at native startup on this game. A modified MelonLoader 0.7.3 bootstrap from an existing community package for this game does start: the game ships `gpShell.dll`, and that bootstrap hosts CoreCLR directly from the game folder's `dotnet` directory. The trainer was ported to it as a `MelonMod`, with its panel driven from MelonLoader's update and GUI callbacks.

This build of the game strips many IMGUI helpers, such as `GUI.Window`, `GUI.TextField` and parts of `GUILayout`. The panel lays itself out by hand and calls only methods that still have native code. The names used by the source were checked against the build's IL2CPP metadata before any in-game test.

## v0.2.9 · The cursor over the panel

The game hides the system cursor and draws its own cursor image on a UGUI canvas (`Game.CursorManager`). IMGUI draws after every canvas, so the panel covered that image: inside the panel the pointer was gone. When the game switches to the system cursor, the system pointer stays on top, which is why it only disappeared some of the time. When exactly the game switches was not pinned down in game.

`UI/CursorOverlay.cs` redraws the game's current cursor image above the panel. It runs only during the repaint pass and copies the image's sprite, colour and corners. It changes no game state. `GUI.DrawTextureWithTexCoords` has no native code in this build, so it uses `Graphics.DrawTexture`. If anything goes wrong, only the overlay is turned off and the reason is shown once.

Other changes: writes are on by default (`EnableWrites = true`; an existing setting keeps its value), the panel text follows, and a `PathMap` keeps local folder names out of the DLL.

## Verification

- Offline, using the published source: MenuModel, InputCapture (14 cases), ScenePolicy (28) and StandaloneExclusion (18) pass. A static check of the interop calls gives the same 10 reviewed false positives as v0.2.8.
- In game on build 27076172 with the v0.2.8 feature code: reading, attributes and inventory, adding items, minigame speed, dual cultivation, forging, alchemy, recipe exploration, jade scraping, and memory-stone activation and replay. Technique learning, meridian guidance and persuasion were not tested in game.
- The v0.2.9 cursor overlay had not been confirmed in game when this was published.
- A clean first install on a computer without the loader was not tried.

## Package

One 7z at maximum compression was 37.7 MB, so the release keeps the two parts made for a 30 MB forum limit: the .NET runtime, and everything else. Both pass `7z t`. The 394 extracted files match the staging folder by SHA-256. Apart from the trimmed `Config.cfg` and two added notice files, the loader files are byte-identical to the working local install. The game's generated interfaces and Cpp2IL output are not included; they are generated from the player's own game on first launch.

The published source, with one omitted game-data file restored locally, rebuilds a DLL whose code and metadata match the release DLL (`849a0397a82c4a6d99c85bffd4cd82c219bc7f61c0b01c8744c6fada7e9e1b6c`). Only the module ID and debug identity differ (71 bytes). The original build also recorded Git and source-link details that a copy outside the repository does not have.

[Project overview](README.md) · [Release](https://github.com/Haaaaa96/single-player-trainers/releases/tag/worldapart-mod-v0.2.9)
