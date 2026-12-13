using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Conservative import of native BDSP Wonder Card Pokémon into the existing
/// Luminescent RAM preview. This does not set a redeemed Wonder Card flag and
/// does not certify encounter legality for the Luminescent 2.2F mod.
/// </summary>
internal static class MysteryGiftRedemption
{
    public static string Check(MysteryGift gift, PokemonPreviewSession? session)
    {
        if (gift is not WB8)
            return "Only native Brilliant Diamond / Shining Pearl (WB8) Pokémon cards can be staged. Other generations and item gifts remain browse-only.";
        if (!gift.IsEntity || gift.Species == 0)
            return "This card is not a Pokémon gift. Item redemption is not supported.";
        if (session is null)
            return "Open a Luminescent Platinum 2.2F save from the dashboard before receiving a gift.";
        if (gift.IsEgg)
            return "Egg gifts need additional encounter checks and are not supported in this release.";
        if (gift.Species > session.Save.MaxSpeciesID ||
            !PersonalTable.BDSPLUMI.IsPresentInGame(gift.Species, gift.Form))
            return "The species or form is not present in the bundled Luminescent 2.2F table.";
        if (!LumiCompatibility.IsReviewedForm(gift.Species, gift.Form))
            return "This form has not been verified for safe creation in Luminescent 2.2F.";
        if (gift.Level is < 1 or > 100)
            return "The event template does not specify a usable Pokémon level.";
        if (gift.Moves.Move1 == 0)
            return "The template does not specify a first battle move. Automatic move substitution is disabled for imported events.";
        ushort[] moves = [gift.Moves.Move1, gift.Moves.Move2, gift.Moves.Move3, gift.Moves.Move4];
        if (moves.Any(m => m > session.Save.MaxMoveID))
            return "The event lists a move unsupported by this save format.";
        return string.Empty;
    }

    public static PB8LUMI Prepare(MysteryGift gift, PokemonPreviewSession session)
    {
        string reason = Check(gift, session);
        if (reason.Length > 0)
            throw new InvalidOperationException(reason);
        if (gift is not WB8 wb8)
            throw new InvalidOperationException("Only native BDSP Wonder Cards are supported.");

        // The core converter sets OT, PID/EC, moves, ribbons, etc. from the
        // actual event template. Never synthesize a generic Pokémon here.
        PB8 standard = wb8.ConvertToPKM(session.Save, EncounterCriteria.Unrestricted);
        PB8LUMI pokemon = standard.ConvertToPB8LUMI();
        if (pokemon.Species != gift.Species || pokemon.Form != gift.Form || pokemon.IsEgg)
            throw new InvalidOperationException("The converted event does not match the card's species/form.");
        if (pokemon.Version != (int)GameVersion.BD && pokemon.Version != (int)GameVersion.SP)
            throw new InvalidOperationException("The converted Pokémon does not have a BDSP origin game.");
        if (!PersonalTable.BDSPLUMI.IsPresentInGame(pokemon.Species, pokemon.Form) ||
            !LumiCompatibility.IsReviewedForm(pokemon.Species, pokemon.Form))
            throw new InvalidOperationException("The converted form is not supported by Luminescent 2.2F.");
        if (pokemon.CurrentLevel is < 1 or > 100 || pokemon.GetMove(0) == 0)
            throw new InvalidOperationException("The conversion produced an invalid level or empty moveset.");
        for (int i = 0; i < 4; ++i)
            if (pokemon.GetMove(i) > session.Save.MaxMoveID)
                throw new InvalidOperationException("The conversion produced an unsupported move.");
        if (pokemon.HeldItem != 0 &&
            (pokemon.HeldItem > ushort.MaxValue || !session.Save.HeldItems.Contains((ushort)pokemon.HeldItem)))
            throw new InvalidOperationException("The gift holds an item not supported by this save.");

        pokemon.RefreshChecksum();
        return pokemon;
    }

    public static void Stage(PokemonPreviewSession session, MysteryGift gift, PokemonSlot destination)
    {
        if (destination.IsParty || destination.Box < 0 || destination.Box >= session.Save.BoxCount ||
            destination.Slot < 0 || destination.Slot >= session.Save.BoxSlotCount)
            throw new InvalidOperationException("Choose a valid PC box slot, not a party slot.");
        if (session.GetOriginal(destination).Species != 0 || session.GetCurrent(destination).Species != 0)
            throw new InvalidOperationException("The selected PC slot is no longer empty. No Pokémon was replaced.");

        PB8LUMI pokemon = Prepare(gift, session);
        session.StoreDraft(destination, pokemon);
        try
        {
            // Exercise the exact same byte-range/checksum/round-trip validator
            // used for Export Edited COPY. A failure rolls back this new draft.
            _ = SaveExportService.BuildValidatedCopy(session);
        }
        catch
        {
            session.Discard(destination);
            throw;
        }
    }
}
