English | [简体中文](THIRD_PARTY_NOTICES_ZH.md)

# Third-party notices

The archive terms do not replace third-party licenses. Required copyright, author and license records are preserved without adding an acknowledgements or contact section.

## World Apart

The historical artifact uses Python 3.14.7, Frida 17.7.3, PyInstaller 6.22.3 and their dependencies.

- [Component records](third_party/THIRD_PARTY_NOTICES.md)
- [License notices](third_party/notices/) and [direct component licenses](third_party/licenses/)
- [Dependency rebuilding and replacement notes](third_party/REBUILD.md)
- [Pinned sources and hashes](third_party/sources-lock.json)
- [Corresponding dependency source archive](https://github.com/Haaaaa96/single-player-trainers/releases/tag/worldapart-v1.3-new)

Dependency sources and the trainer implementation are separate materials; publishing them does not grant redistribution rights over game assets.

## House of Legacy

The plugin artifact contains the DLL and operating notes, not game code or the BepInEx loader. The public implementation needs local reference assemblies. [BepInEx](https://github.com/BepInEx/BepInEx) and its components retain their upstream licenses.

## WulinToyBox

HaxxToyBox is derived from Haxx / neeetman's [WuLinToyBoxMod](https://github.com/neeetman/WuLinToyBoxMod), under Apache-2.0. [License](games/wulin-toybox/LICENSE.txt) · [Notice](games/wulin-toybox/NOTICE.txt).

The earlier integration referenced masterZP.'s package and the EnhanceGameplay module attributed to 630444540 / gmhaxx. Those dependencies are not made part of the HaxxToyBox license. The public plugin package does not redistribute the loader, EnhanceGameplay, UniverseLib or Unity game libraries. Exact prerequisites remain in the [project notes](games/wulin-toybox/GUIDE.md).

The helper tools under `third_party/` retain their [existing MIT license](third_party/TOOL_LICENSE.txt); this is not a blanket license for all trainer source.

## ZaohuaTrainer

The [alpha.51 full bundle](https://github.com/Haaaaa96/single-player-trainers/releases/tag/zaohua-v0.12.0-alpha.51) includes BepInEx 6.0.0-be.788+5b766a3, UnityDoorstop and loader dependencies. Its `ThirdParty` directory preserves upstream copyright notices, licenses, pinned sources and build/replacement information. Corresponding source archives are inside the package; no separate source download is required for these bundled materials.

BepInEx and UnityDoorstop's LGPL rights and each dependency's own license remain in force. This is not a new license for ZaohuaTrainer or game files. The trainer implementation and game assemblies are not included as source in this publication.

## HookshotTrainer

Hookshot v2.3.1 and the affected Eden shader translator code use GPL-3.0-or-later. The inventory catalog adapter uses research from Traiver’s MIT-licensed OOT-SW2SE. The source package includes the relevant license texts. The build uses locally supplied game files. The NVIDIA DLSS SDK has separate distribution terms. [Hookshot license](sources/hookshot/notices/Hookshot-COPYING.txt) · [OOT-SW2SE license](sources/hookshot/notices/OOT-SW2SE-LICENSE.txt)

## RiseAloneTrainer

The V1.8.2 complete package includes [BepInEx 6.0.0-be.793](https://github.com/BepInEx/BepInEx/tree/dbc82f05b8ea34833de5b6a723eb60dd8398e0b1), Doorstop, the .NET runtime and upstream Unity reference libraries. Bundled notices and corresponding source archives are under `BepInEx/licenses` inside the release. Each dependency retains its own terms.

## WorldApartMod

The v0.2.9 release archives include a modified MelonLoader 0.7.3 bootstrap ([Apache-2.0](https://github.com/LavaGang/MelonLoader/tree/v0.7.3)) with its source overlays, Il2CppInterop 1.5.3 source, the .NET runtime, Cpp2IL 2022.1.0-pre-release.21 (MIT) and the Unity 2022.3.43 reference assemblies published for MelonLoader. Notices, licenses and sources are under `LoaderCompatibility/` and `MelonLoader/Documentation/` inside the archives; `LoaderCompatibility/ThirdParty/PACKAGE-NOTES.txt` lists what was added or removed. Each dependency keeps its own terms.
