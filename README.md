English | [简体中文](README_ZH.md)

# Single-Player Trainer Research

A personal record of experiments, implementation work and fixes for single-player game trainers.

This repository keeps selected source snapshots, development notes and versioned artifacts together. It documents what was attempted, what was observed and what remains unverified.

**Research archive, provided as-is.** Results are specific to the recorded environment. Compatibility with other computers, game versions or mod combinations, and the effects of using these tools, are not guaranteed. Use is at your own risk. No user support, issue intake, feature requests or ongoing maintenance is offered.

## Projects

| Project | Archived version | Approach | Explore |
|---|---|---|---|
| World Apart / 不问凡尘 | v1.3, read-performance revision | Standalone Python trainer with a shared native broker | [Overview](games/worldapart/README.md) · [Source](sources/worldapart) · [Development log](games/worldapart/DEVLOG.md) · [Artifacts](https://github.com/Haaaaa96/single-player-trainers/releases/tag/worldapart-v1.3-new) |
| World Apart / 不问凡尘 | WorldApartMod v0.2.9 | MelonLoader 0.7.3 IL2CPP in-game mod; complete loader bundle | [Overview](games/worldapart-mod/README.md) · [Source](sources/worldapart-mod/README.md) · [Development log](games/worldapart-mod/DEVLOG.md) · [Release](https://github.com/Haaaaa96/single-player-trainers/releases/tag/worldapart-mod-v0.2.9) |
| House of Legacy / 吾今有世家 | v0.3.0, experimental | C# plugin for a Unity Mono game | [Overview](games/house-of-legacy/README.md) · [Source](sources/house-of-legacy) · [Development log](games/house-of-legacy/DEVLOG.md) · [Artifacts](https://github.com/Haaaaa96/single-player-trainers/releases/tag/house-of-legacy-v0.3.0) |
| Hero's Adventure / 大侠立志传 | WulinToyBox v1.1.0 | Revisions to an existing IL2CPP plugin | [Overview](games/wulin-toybox/README.md) · [Source](sources/wulin-toybox) · [Development log](games/wulin-toybox/DEVLOG.md) · [Artifacts](https://github.com/Haaaaa96/single-player-trainers/releases/tag/wulin-toybox-v1.1.0) |
| Destiny of Immortal / 造化仙缘 | ZaohuaTrainer v0.12.0-alpha.52, experimental | BepInEx 6 plugin; full loader bundle | [Overview](games/zaohua/README.md) · [Development log](games/zaohua/DEVLOG.md) · [Artifacts](https://github.com/Haaaaa96/single-player-trainers/releases/tag/zaohua-v0.12.0-alpha.52) |
| Probably Stolen / 深空当铺：可能是偷的 | ProbablyStolenTrainer v1.10.3 | Native Unity Mono mod; no extra loader | [Overview](games/probably-stolen/README.md) · [Development log](games/probably-stolen/DEVLOG.md) · [Artifacts](https://github.com/Haaaaa96/single-player-trainers/releases/tag/probably-stolen-v1.10.3) |
| The Legend of Zelda: Ocarina of Time (Switch 2) | NX2naviTrainer v0.1.1 | In-game trainer built with NX2navi v0.6.1 for Windows x64 | [Overview](games/nx2navi/README.md) · [Build](sources/nx2navi/BUILD.md) · [Development log](games/nx2navi/DEVLOG.md) · [Release](https://github.com/Haaaaa96/single-player-trainers/releases/tag/nx2navi-v0.1.1) |
| The Legend of Zelda: Ocarina of Time (Switch 2) | HookshotTrainer 0.2.25-dev | In-game trainer for Hookshot v2.3.1 on Windows x64 | [Overview](games/hookshot/README.md) · [Source](sources/hookshot/) · [Development log](games/hookshot/DEVLOG.md) · [Release](https://github.com/Haaaaa96/single-player-trainers/releases/tag/hookshot-v0.2.25-dev) |
| 重生2我独自逆袭 | RiseAloneTrainer V1.8.2 | BepInEx 6 IL2CPP in-game plugin | [Overview](games/rise-alone/README.md) · [Source](sources/rise-alone/README.md) · [Development log](games/rise-alone/DEVLOG.md) · [Release](https://github.com/Haaaaa96/single-player-trainers/releases/tag/rise-alone-v1.8.2) |

## Background

The work began with small, local changes to game values and grew into experiments with object discovery, runtime validation, native-session reuse and in-game interfaces. The notes retain failed approaches and limited evidence as well as successful changes. The purpose is to preserve the research process, not to promise a maintained product.

## Technical approach

- **World Apart:** Python/Tk UI, IL2CPP metadata and object validation, bounded memory discovery, and a shared native broker for reviewed game calls. Feature-specific checks stay separate from version hints.
- **House of Legacy:** a BepInEx 5 plugin with guarded edits, pause ownership and input isolation while its window is open.
- **WulinToyBox:** targeted changes to the upstream plugin's data reads, search, lists, input handling and UI. Original dependencies and licenses remain separate.

## Source and development

For projects with a published source snapshot, start with their `BUILD.md`. ZaohuaTrainer and ProbablyStolenTrainer currently have binary archives and development notes; their implementation source is not part of this publication. These are privacy-reviewed source snapshots, not a mirror of the private working directory or its Git history. Some build inputs belong to the game or third parties and are deliberately absent; the project notes list those gaps.

No game executable, game assembly, save, runtime log, credential or personal configuration is intentionally included in the source export. Source publication does not mean that a fresh build was tested this time or will reproduce an older executable byte for byte. The trainer interfaces themselves may still be Chinese.

- [Source scope and build entry points](sources/README.md)
- [Development method and lessons](docs/DEVELOPMENT.md)
- [Privacy and provenance boundaries](docs/PRIVACY.md)
- [Artifact checksums](releases.json)

## Repository layout

```text
README.md / README_ZH.md       English and Chinese entry points
games/<game>/                 Overview, operating notes and development log
sources/<game>/               Selected implementation, tests and build notes
docs/                         Development method and privacy boundaries
third_party/                  Required licenses and source/build materials
releases.json                 Archived artifact identities
```

Releases retain historical files. Their bundled wording may reflect an earlier publication style; it does not establish a support commitment. Automatic “Source code” downloads are repository snapshots, while named release assets identify the archived programs and separate dependency sources. A checksum identifies bytes, not safety or compatibility.

## Licensing

Original source is publicly readable; this publication does not silently apply a new open-source license to it. WulinToyBox and third-party components retain their existing licenses and required attribution. Game names and assets belong to their respective owners.

[Archive terms](TERMS.md) · [Third-party notices](THIRD_PARTY_NOTICES.md)
