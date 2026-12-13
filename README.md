# PokéLab Mobile Reborn

An independent Android save editor for Pokémon Brilliant Diamond and Luminescent Platinum, with an interface that adapts to the Samsung Galaxy Z Fold6. PokéLab builds on PKHeX and PKLumiHex. It is not affiliated with either upstream project or Team Luminescent.

This is the **source-only snapshot** of PokéLab's Fearow 22.1.3 app code, tests and modified PKHeX.Core source files. The files in `SOURCE-MANIFEST.tsv` are unmodified, with their original paths and Git blob IDs. Fearow 22.1.3 was tested with original Brilliant Diamond 1.3.0 and Luminescent Platinum 2.2F saves. This public snapshot is not the complete build tree, a matching source distribution for the existing signed APK, or a downloadable Android release.

## What's here

- `PKHeX.Mobile.Reborn/`: MAUI Android application code, including storage, editing, save export and foldable UI.
- `PKHeX.Core/`: PokéLab's changed source files and project settings, not a complete copy of the core.
- `tests/`: test sources for the editor and save handling. They are not an independent test package.

The referenced upstream core is [PKLumiHex at revision 3de2cd7](https://github.com/TalonSabre/PKLumiHex/tree/3de2cd7f9cfb1ebbf55c4b47cdf73e548901e7c0), itself based on [PKHeX](https://github.com/kwsch/PKHeX). Paths and upstream revision are provided to make the app integration reviewable. Cloning this snapshot by itself will not produce a build: the full core, app resources and some game-specific data are intentionally absent. The project targets .NET 10 MAUI for Android.

## Licence and scope

See [GPLv3](LICENSE) and the [inherited licence](PKLumiHex-LICENSE.txt). PokéLab source in this snapshot is shared under GPLv3; applicable upstream notices remain in place. See [third-party notices](THIRD_PARTY_NOTICES.md).

No APK, Pokémon sprites, app logo or splash art, event databases, Luminescent 2.2F move table, game/save files, game binaries, release signing material, or private Git history are included. Please don't add those items to this repository without checking the applicable terms.
