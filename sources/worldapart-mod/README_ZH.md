[English](README.md) | 简体中文

# WorldApartMod · 源码与构建

本快照包含修改器本体（`Plugin.cs`、`Features/`、`Runtime/`、`UI/`）、项目文件和四个离线测试项目。测试直接链接正式代码，用小型替身代替游戏。

未公开 `Features/PhotoCatalog.cs`。它是从游戏配置提取的留影阶段表，含角色编号和名字、阶段与奖励编号。缺少它时修改器项目无法编译，四个测试项目不受影响。公开副本中，`StandaloneExclusionTests.cs` 里两个路径样例的用户名和应用名已替换。

需要 .NET 8 SDK，以及一个已由 MelonLoader 0.7.3 生成过接口文件的游戏目录（`MelonLoader/net6` 和 `MelonLoader/Il2CppAssemblies`）。项目只引用这些文件，不会把游戏文件复制进输出。游戏不在默认 Steam 路径时传入游戏目录：

```powershell
dotnet build WorldApartMod.csproj -c Release -p:GameDir="D:\SteamLibrary\steamapps\common\A1"
dotnet run --project Tests/ScenePolicy/ScenePolicyTests.csproj
```

输出在 `../.tmp/worldapart-mod-build`。在本地补回留影表后，这份源码编译出的 DLL 与发布 DLL（`849a0397a82c4a6d99c85bffd4cd82c219bc7f61c0b01c8744c6fada7e9e1b6c`）的代码和元数据一致，只有模块编号和调试标识不同，因为原版是在 Git 仓库里编译的。

修改器本身不含第三方代码。加载器、运行库及其许可证在发布包的 `LoaderCompatibility/` 和 `MelonLoader/Documentation/` 里。[项目说明](../../games/worldapart-mod/README_ZH.md)
