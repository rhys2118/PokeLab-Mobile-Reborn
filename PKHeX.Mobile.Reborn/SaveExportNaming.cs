using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Human-readable labels for separately exported save copies.
/// Never infer a save format from its filename or its containing folder.
/// Detect from the already parsed save type and (for vanilla BDSP) game ID.
/// This does NOT make the mobile editor compatible with retail BDSP yet.
/// </summary>
public static class SaveExportNaming
{
    public enum GameProfile { Unknown, BrilliantDiamond, ShiningPearl, LuminescentPlatinum }

    public static GameProfile ForParsedSave(SaveFile save) => save switch
    {
        SAV8BSLuminescent => GameProfile.LuminescentPlatinum,
        SAV8BS vanilla => vanilla.MyStatus.ROMCode switch
        {
            0 => GameProfile.BrilliantDiamond,
            1 => GameProfile.ShiningPearl,
            _ => GameProfile.Unknown,
        },
        _ => GameProfile.Unknown,
    };

    public static string DisplayName(GameProfile profile) => profile switch
    {
        GameProfile.BrilliantDiamond => "Pokémon Brilliant Diamond (original)",
        GameProfile.ShiningPearl => "Pokémon Shining Pearl (original)",
        GameProfile.LuminescentPlatinum => "Luminescent Platinum 2.2F",
        _ => "Unrecognised Pokémon save format",
    };

    /// <summary>Folder label for users to choose in the Android document picker.</summary>
    public static string SuggestedFolder(GameProfile profile) => profile switch
    {
        GameProfile.BrilliantDiamond => "PokéLab Exports/Brilliant Diamond",
        GameProfile.ShiningPearl => "PokéLab Exports/Shining Pearl",
        GameProfile.LuminescentPlatinum => "PokéLab Exports/Luminescent Platinum 2.2F",
        _ => "PokéLab Exports/Unidentified (do not import into game)",
    };

    /// <summary>
    /// Safe archive name. The original SaveData.bin is never renamed.
    /// For in-game imports the emulator may require the exact SaveData.bin
    /// filename in that game's own save directory.
    /// </summary>
    public static string SuggestedFilename(GameProfile profile, DateTime date)
    {
        string gameCode = profile switch
        {
            GameProfile.BrilliantDiamond => "OriginalBD",
            GameProfile.ShiningPearl => "OriginalSP",
            GameProfile.LuminescentPlatinum => "LuminescentPlatinum-2.2F",
            _ => throw new NotSupportedException("A game profile must be recognised before exporting."),
        };
        return $"SaveData-{gameCode}-Edited-{date:yyyyMMdd-HHmmss}.bin";
    }
}
