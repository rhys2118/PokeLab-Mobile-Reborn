using Microsoft.Maui.Graphics;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Cosmetic save-profile banner. The profile comes from parsed save bytes,
/// never a filename, extension, selected folder, or previous loaded file.
/// </summary>
public static class SpearowGameTheme
{
    public static Color Banner(SaveExportNaming.GameProfile profile) => profile switch
    {
        SaveExportNaming.GameProfile.BrilliantDiamond => Color.FromArgb("#2357A7"),
        SaveExportNaming.GameProfile.ShiningPearl => Color.FromArgb("#B52E72"),
        SaveExportNaming.GameProfile.LuminescentPlatinum => PokemonTheme.ScarletDark,
        _ => PokemonTheme.ScarletDark,
    };

    public static string Caption(SaveExportNaming.GameProfile profile) => profile switch
    {
        SaveExportNaming.GameProfile.BrilliantDiamond => "ORIGINAL BRILLIANT DIAMOND · FEAROW #022",
        SaveExportNaming.GameProfile.ShiningPearl => "ORIGINAL SHINING PEARL · FEAROW #022",
        SaveExportNaming.GameProfile.LuminescentPlatinum => "LUMINESCENT PLATINUM 2.2F · FEAROW #022",
        _ => "FEAROW #022 · OPEN A SAVE TO DETECT GAME",
    };
}
