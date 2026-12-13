namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Pidgeotto: destinations offered by the PC's Send to… / Copy to… menus.
/// Only unoccupied slots are offered; sending never overwrites another Pokémon.
/// The actual mutation still runs through PokemonPreviewSession's guardrails.
/// </summary>
public static class PokemonSendTo
{
    public sealed record Destination(string Label, PokemonSlot Slot, int FreeSlots);

    public static IReadOnlyList<Destination> Available(
        PokemonPreviewSession session, PokemonSlot source, bool copy)
    {
        ArgumentNullException.ThrowIfNull(session);
        var candidate = session.GetCurrent(source);
        if (candidate.Species == 0) return Array.Empty<Destination>();
        if (copy && !LumiCompatibility.IsReviewedForm(candidate.Species, candidate.Form))
            return Array.Empty<Destination>();

        var result = new List<Destination>();
        int partyCount = session.PartyCount;
        if (!copy && !source.IsParty && partyCount < 6)
            result.Add(new Destination($"Party · {6 - partyCount} space(s)",
                new PokemonSlot(true, 0, partyCount), 6 - partyCount));

        // Moving the last party Pokémon into an empty PC slot is prohibited.
        // Copying it is allowed because it does not remove the party member.
        if (!copy && source.IsParty && partyCount <= 1)
            return result;

        for (int box = 0; box < session.Save.BoxCount; box++)
        {
            int firstFree = -1;
            int freeCount = 0;
            for (int slot = 0; slot < session.Save.BoxSlotCount; slot++)
            {
                if (session.GetCurrent(new PokemonSlot(false, box, slot)).Species != 0)
                    continue;
                if (firstFree < 0) firstFree = slot;
                freeCount++;
            }
            if (freeCount <= 0) continue;
            result.Add(new Destination($"Box {box + 1} · {session.GetBoxName(box)} · {freeCount} free",
                new PokemonSlot(false, box, firstFree), freeCount));
        }
        return result;
    }
}
