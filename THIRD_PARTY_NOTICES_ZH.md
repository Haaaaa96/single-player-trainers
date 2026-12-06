[English](THIRD_PARTY_NOTICES.md) | 简体中文

# 第三方组件与许可

原创内容的归档与使用约定不覆盖第三方许可证；请保留各组件署名与许可文本。

## 不问凡尘

使用 Python 3.14.7、Frida 17.7.3、PyInstaller 6.22.3 及其依赖。

- [完整组件说明](third_party/THIRD_PARTY_NOTICES.md)
- [许可及版权文本](third_party/notices/)、[直接组件许可](third_party/licenses/)
- [第三方库构建与替换说明](third_party/REBUILD.md)
- [锁定来源及校验值](third_party/sources-lock.json)
- [对应第三方源码材料](https://github.com/Haaaaa96/single-player-trainers/releases/tag/worldapart-v1.3-new)

第三方源码 ZIP 供开发者查看、修改或重新链接运行库；它与可执行程序归档分别保存。

## 吾今有世家

归档包只包含 HouseOfLegacyTrainer.dll 和 README，不附游戏代码或 BepInEx 加载器。前置框架通过 [BepInEx 官方项目](https://github.com/BepInEx/BepInEx) 获取，遵循其原有许可。

## 大侠立志传

HaxxToyBox 原作 Haxx / neeetman，公开源码采用 Apache-2.0；EnhanceGameplay 原作页署名 630444540 / gmhaxx，所据整合帖作者 masterZP.。完整来源、原作者与使用说明见[游戏页](games/wulin-toybox/README.md)。第三方材料的具体公开范围以该下载页为准。

## 造化仙缘

[alpha.51完整包](https://github.com/Haaaaa96/single-player-trainers/releases/tag/zaohua-v0.12.0-alpha.51)包含BepInEx 6.0.0-be.788+5b766a3、UnityDoorstop及加载器依赖。`ThirdParty`目录保留上游版权、许可证、锁定来源及构建／替换说明，对应源码归档已随包提供，无需另取这些材料。

BepInEx与UnityDoorstop的LGPL权利，以及各依赖自身许可继续有效，不因本仓库归档约定受限；这些许可不自动授予ZaohuaTrainer或游戏文件新的权利。本次未公开修改器实现源码或游戏程序集。

## HookshotTrainer

Hookshot v2.3.1 及本项目涉及的 Eden 着色器翻译代码采用 GPL-3.0-or-later。物品目录适配器参考了 Traiver 的 OOT-SW2SE，遵循其 MIT 许可。源码包保留相关许可文本。构建使用本地提供的游戏文件，NVIDIA DLSS SDK 另有分发条款。[Hookshot 许可](sources/hookshot/notices/Hookshot-COPYING.txt) · [OOT-SW2SE 许可](sources/hookshot/notices/OOT-SW2SE-LICENSE.txt)

## RiseAloneTrainer

V1.8.2 完整包包含 [BepInEx 6.0.0-be.793](https://github.com/BepInEx/BepInEx/tree/dbc82f05b8ea34833de5b6a723eb60dd8398e0b1)、Doorstop、.NET 运行时和上游 Unity 基础库。随附的第三方许可及对应源码归档位于包内 `BepInEx/licenses`，各组件沿用其原有条款。

## WorldApartMod

v0.2.9 发布包附带改过的 MelonLoader 0.7.3 引导（[Apache-2.0](https://github.com/LavaGang/MelonLoader/tree/v0.7.3)）及其源码改动、Il2CppInterop 1.5.3 源码、.NET 运行库、Cpp2IL 2022.1.0-pre-release.21（MIT）和为 MelonLoader 发布的 Unity 2022.3.43 参考程序集。许可声明、许可证和源码在包内 `LoaderCompatibility/` 与 `MelonLoader/Documentation/`；`LoaderCompatibility/ThirdParty/PACKAGE-NOTES.txt` 列出增删内容。各依赖沿用各自许可。
