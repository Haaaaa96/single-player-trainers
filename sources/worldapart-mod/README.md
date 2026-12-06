English | [简体中文](README_ZH.md)

# WorldApartMod · Source and build

This snapshot holds the mod (`Plugin.cs`, `Features/`, `Runtime/`, `UI/`), its project file and four offline test projects. The tests link the production files and replace the game with small fakes.

`Features/PhotoCatalog.cs` is left out. It is a table of memory-stone stages taken from the game's configuration: character IDs and names, stage and reward IDs. Without it the mod project does not compile. The four test projects build and run without it. In `StandaloneExclusionTests.cs` the sample user and package names in two path fixtures were changed for this copy.

Requirements: the .NET 8 SDK, and a game folder where MelonLoader 0.7.3 has already generated its interfaces (`MelonLoader/net6` and `MelonLoader/Il2CppAssemblies`). The project only references those files; nothing from the game is copied into the output. Pass the game folder if it is not the default Steam path:

```powershell
dotnet build WorldApartMod.csproj -c Release -p:GameDir="D:\SteamLibrary\steamapps\common\A1"
dotnet run --project Tests/ScenePolicy/ScenePolicyTests.csproj
```

Build output goes to `../.tmp/worldapart-mod-build`. With the catalog restored locally, this source rebuilt a DLL whose code and metadata match the release DLL (`849a0397a82c4a6d99c85bffd4cd82c219bc7f61c0b01c8744c6fada7e9e1b6c`); only the module ID and debug identity differ, because the original build ran inside a Git repository.

The mod contains no third-party code. The release archives carry the loader, runtime and their licenses under `LoaderCompatibility/` and `MelonLoader/Documentation/`. [Project overview](../../games/worldapart-mod/README.md)
