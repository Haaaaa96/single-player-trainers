[English](README.md) | 简体中文

# WorldApartMod v0.2.9 · 不问凡尘内置修改器

《不问凡尘》Windows x64 Steam build 27076172 的游戏内修改器，通过 MelonLoader 0.7.3 加载。在这个游戏版本上，它接替[独立版 v1.3](../worldapart/README_ZH.md)。v0.2.9 让鼠标在面板上不再消失，并默认开放修改。

[第1部分：.NET 运行库](https://github.com/Haaaaa96/single-player-trainers/releases/download/worldapart-mod-v0.2.9/WorldApartMod-v0.2.9-part1-runtime.7z) · [第2部分：修改器与加载器](https://github.com/Haaaaa96/single-player-trainers/releases/download/worldapart-mod-v0.2.9/WorldApartMod-v0.2.9-part2-mod.7z) · [版本归档](https://github.com/Haaaaa96/single-player-trainers/releases/tag/worldapart-mod-v0.2.9) · [开发记录](DEVLOG_ZH.md) · [源码与构建](../../sources/worldapart-mod/README_ZH.md)

仅作研究归档。结果只适用于记录中的环境，不涵盖其他游戏版本、电脑或 MOD 组合，不提供支持，也不承诺更新，详见[使用边界](../../TERMS_ZH.md)。

## 功能

- **角色与资源：** 修为、灵石、气血、灵力等当前数值，灵根点、道途点，寿元上限只增不减。
- **背包数量：** 分类查看背包，直接改数量。
- **添加物品：** 打开页面即列出游戏完整物品目录，可分类、搜索，按数量添加。
- **小游戏辅助：** 小游戏速度、双修、炼器（最高品阶、全部词条、天赋点）、炼丹（最高品阶及天赋）、丹方探索、刮玉全部揭示、功法学习、疏经导脉、秒说服。
- **留影：** 查看各角色的留影进度和所在位置，激活未完成阶段，重玩已完成阶段。

每次修改前都会重新读取要改的游戏对象。核对不通过时只停用这一项，面板上会写明原因。

## 安装

1. 关闭游戏，把两个压缩包解压到同一个文件夹，会合并成一个“放进游戏目录”文件夹。
2. Steam 库里右键游戏 → **管理 → 浏览本地文件**，把“放进游戏目录”里的全部内容复制到游戏目录，同名文件选择替换。改过的 MelonLoader 0.7.3 引导、.NET 运行库、Cpp2IL 和 Unity 参考库都已附带，首次启动不需要下载任何东西。
3. 启动游戏。第一次启动要为当前游戏版本生成接口文件，可能要等几分钟，窗口可能显示“未响应”，请勿关闭。
4. 进入存档后按反引号键（Esc 下面）开关面板。左侧选页面，点“读取 / 刷新”，填好数值后点按钮执行。

已经装过本游戏可用的 MelonLoader 0.7.3 兼容版时，只需复制 `Mods/WorldApartMod.dll`。热键和只读模式在 `UserData/MelonPreferences.cfg` 的 `[WorldApartTrainerMod]` 一节（`ToggleKey`、`EnableWrites`）。

卸载：关闭游戏后删除 `Mods/WorldApartMod.dll`。不再用任何 MelonLoader MOD 时，可再删除 `winhttp.dll`、`System.Private.CoreLib.dll` 以及 `MelonLoader`、`dotnet`、`LoaderCompatibility` 文件夹。已存档的修改不会撤销。

修改前先备份存档。留影“重玩”会删除所选阶段的完成记录。不要和独立版修改器同时使用。

同样的 394 个文件也发在 [Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3851812765)。游戏的创意工坊只加载官方格式的内容，订阅后仍要手动复制。

[角色与资源](https://github.com/Haaaaa96/single-player-trainers/releases/download/worldapart-mod-v0.2.9/WorldApartMod-v0.2.9-01-character.png) · [添加物品](https://github.com/Haaaaa96/single-player-trainers/releases/download/worldapart-mod-v0.2.9/WorldApartMod-v0.2.9-02-add-items.png)。两张图都是 v0.2.9 面板配示例数值。
