using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Common species-picker eligibility. The user sees the same Pokédex screen,
/// but Brilliant Diamond and Luminescent retain their native personal tables.
/// Kept MAUI-free for synthetic regression tests.
/// </summary>
public static class PokemonSpeciesPickerPolicy
{
    public static bool IsAvailable(ushort species, int maxSpeciesId, bool isRetail)
    {
        if (species == 0 || species > maxSpeciesId) return false;
        return isRetail
            ? PersonalTable.BDSP.IsPresentInGame(species, 0)
            : PersonalTable.BDSPLUMI.IsPresentInGame(species, 0);
    }

    public static (int First, int Second) GetTypes(ushort species, bool isRetail)
    {
        if (isRetail)
        {
            var info = PersonalTable.BDSP.GetFormEntry(species, 0);
            return (info.Type1, info.Type2);
        }

        var lumi = PersonalTable.BDSPLUMI.GetFormEntry(species, 0);
        return (lumi.Type1, lumi.Type2);
    }
}
