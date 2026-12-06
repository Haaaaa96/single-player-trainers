English | [简体中文](README_ZH.md)

# Source snapshots

| Project | Implementation and build notes | Main boundary |
|---|---|---|
| World Apart | [Source](worldapart) · [Build](worldapart/BUILD.md) | Some game-derived inputs are intentionally omitted; read the exact list before attempting a build. |
| WorldApartMod | [Source and build](worldapart-mod/README.md) | One game-derived table is omitted, so the mod itself does not compile from this tree; the offline tests do. |
| House of Legacy | [Source](house-of-legacy) · [Build](house-of-legacy/BUILD.md) | Requires local game and BepInEx assemblies, which are not redistributed here. |
| WulinToyBox | [Source](wulin-toybox) · [Build](wulin-toybox/BUILD.md) | Requires the original loader and generated interop dependencies; upstream Apache-2.0 notices remain. |
| NX2naviTrainer | [Source](nx2navi) · [Build](nx2navi/BUILD.md) | Requires the NX2navi 0.6.1 Windows build kit and retained cache from the matching Switch 2 v1.1.1 game. |
| HookshotTrainer | [Source and build instructions](hookshot/) | Requires Hookshot v2.3.1 and retained build files from the matching Switch 2 game v1.1.1. |

The export includes implementation files and selected existing tests. Tests are code for inspection, not evidence that all tests or game scenarios were rerun during this publication. Personal defaults were sanitized only in these copies. File manifests identify what is present; per-project build notes describe exclusions.

Original code without an explicit license has no newly granted open-source license. Third-party code keeps its existing terms; see [archive terms](../TERMS.md) and [third-party notices](../THIRD_PARTY_NOTICES.md).
