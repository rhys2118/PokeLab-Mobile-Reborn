# PokéLab Mobile Reborn

An independent Android save editor for Pokémon Brilliant Diamond and Luminescent Platinum, with an interface that adapts to the Samsung Galaxy Z Fold6. PokéLab builds on PKHeX and PKLumiHex. It is not affiliated with either upstream project or Team Luminescent.

## Public debut

**Fearow 22.1.10** is the signed, device-tested candidate with the approved animated quick tutorial and cleaner navigation. Its public release is being prepared; the APK is not publicly downloadable until the reviewed release assets have been attached and published. See [release notes](RELEASE_NOTES.md) and the [Releases page](https://github.com/rhys2118/PokeLab-Mobile-Reborn/releases). The signed APK's matching history-free source will be attached to that release.

## Existing source review snapshot

This is the **source-only snapshot** of PokéLab's Fearow 22.1.4 (Android build 55) stable release: app code, tests and modified PKHeX.Core source files. The files in `SOURCE-MANIFEST.tsv` are unmodified, with their original paths and Git blob IDs. Fearow 22.1.3 was physically tested with original Brilliant Diamond 1.3.0 and Luminescent Platinum 2.2F saves. The 22.1.4 regional fixes passed separate physical testing and the combined signed candidate passed both game-format automated regression suites and Android compilation. On 14 December 2026 the maintainer confirmed all six final physical checks on the combined signed APK, including upgrade installation, both save profiles, regional forms, Fold6 interactions, and export/reopening in Eden Duo. The exact tested APK was promoted to stable in the private development repository. Public binary distribution remains pending complete corresponding-source preparation and third-party resource licensing review. This public snapshot is not the complete build tree, a matching source distribution for a signed APK, or a downloadable Android release.

## What's new in Fearow 22.1.4

- Restored 11 Luminescent Platinum 2.2F regional form selections: Hisuian Growlithe, Arcanine, Voltorb, Electrode, Typhlosion, Qwilfish and Sneasel; Galarian Slowking, Corsola, Zigzagoon and Linoone.
- Added normal and shiny portrait references pinned to [Team Luminescent's 2.2F source revision](https://github.com/TeamLumi/luminescent-team/tree/0f60f128e28c8c365bdec025cbe18d8d39d9ba06). Artwork requires internet access; no new images are distributed here.
- Added **Use default moves for selected form**. This explicit, confirmed action uses the selected form and level, resets battle move PP and PP Ups, and preserves relearn and encounter data. Selecting a different form alone does not overwrite moves.
- Added synthetic tests for the regional personal data, save round-trips, source-byte preservation and Hisuian Typhlosion's form-specific move defaults. These are structural and reference-data checks, not full encounter legality.
- Retained the shared workspace and Fold6 features from Fearow 22.1.3.

Thanks to community feedback for identifying the regional form omissions and encouraging transparency about AI assistance.

## AI-assisted development

PokéLab Mobile Reborn is an AI-assisted community project. OpenAI's ChatGPT has been used extensively for code generation, debugging, documentation and automated regression-test development. The maintainer directs the project, chooses features, reviews changes and performs physical-device and in-game testing. AI-assisted contributions can contain errors; independent review, corrections and community contributions are welcome.

## What's here

- `PKHeX.Mobile.Reborn/`: MAUI Android application code, including storage, editing, save export and foldable UI.
- `PKHeX.Core/`: PokéLab's changed source files and project settings, not a complete copy of the core.
- `tests/`: test sources for the editor and save handling. They are not an independent test package.

The referenced upstream core is [PKLumiHex at revision 3de2cd7](https://github.com/TalonSabre/PKLumiHex/tree/3de2cd7f9cfb1ebbf55c4b47cdf73e548901e7c0), itself based on [PKHeX](https://github.com/kwsch/PKHeX). Paths and upstream revision are provided to make the app integration reviewable. Cloning this snapshot by itself will not produce a build: the full core, app resources and some game-specific data are intentionally absent. The project targets .NET 10 MAUI for Android.

## Licence and scope

See [GPLv3](LICENSE) and the [inherited licence](PKLumiHex-LICENSE.txt). PokéLab source in this snapshot is shared under GPLv3; applicable upstream notices remain in place. See [third-party notices](THIRD_PARTY_NOTICES.md).

No APK, Pokémon sprites, app logo or splash art, event databases, Luminescent 2.2F move table, game/save files, game binaries, release signing material, or private Git history are included. Please don't add those items to this repository without checking the applicable terms.
