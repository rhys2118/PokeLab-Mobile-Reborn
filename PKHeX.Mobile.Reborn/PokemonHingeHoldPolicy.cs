namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Platform-neutral safety policy for Fold6's opt-in magnetic hinge handoff.
/// The gesture must originate from a native Pokémon drag, reach the seam,
/// remain there deliberately and occur while the physical hinge is half open.
/// No save data is mutated by this policy.
/// </summary>
public static class PokemonHingeHoldPolicy
{
    public static readonly TimeSpan RequiredHover = TimeSpan.FromMilliseconds(300);

    public static bool IsActive(bool enabled, string? layout, double? hingeAngle,
        bool hasSession, bool drawerOpen, bool selectingMultiple)
        => enabled && hasSession && !drawerOpen && !selectingMultiple &&
           hingeAngle is >= 25 and <= 150 &&
           layout is "book" or "flex";

    public static bool CanCatch(bool enabled, string? layout, double? hingeAngle,
        bool hasSession, bool drawerOpen, bool selectingMultiple,
        int draggedCount, TimeSpan timeInHingeZone)
        => IsActive(enabled, layout, hingeAngle, hasSession, drawerOpen, selectingMultiple) &&
           draggedCount == 1 && timeInHingeZone >= RequiredHover;

    public static bool MatchesSource(ushort expectedSpecies, byte expectedForm,
        uint expectedPid, uint expectedEncryptionConstant,
        ushort actualSpecies, byte actualForm, uint actualPid,
        uint actualEncryptionConstant)
        => expectedSpecies != 0 &&
           expectedSpecies == actualSpecies &&
           expectedForm == actualForm &&
           expectedPid == actualPid &&
           expectedEncryptionConstant == actualEncryptionConstant;
}
