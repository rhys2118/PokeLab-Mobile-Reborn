using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Safe preview options for a bundled gift template. Only WB8 Pokémon use the
/// authentic BDSP-event conversion. Other Pokémon are explicitly NEW custom
/// Luminescent Pokémon inspired by the template, not transferred event records.
/// </summary>
internal static class MysteryGiftStageService
{
    internal enum StageKind { Unavailable, NativeBDSP, CustomPokemon, BagItem }

    internal readonly record struct Availability(StageKind Kind, string Reason, string ButtonLabel)
    {
        public bool Enabled => Kind != StageKind.Unavailable;
    }

    public static Availability Evaluate(MysteryGift gift, PokemonPreviewSession? session)
    {
        if (session is null)
            return No("Open a Luminescent Platinum 2.2F save before staging a Pokémon or item.");

        // Never repackage a native BDSP Wonder Card as a generic creation.
        if (gift is WB8 && gift.IsEntity)
        {
            string reason = MysteryGiftRedemption.Check(gift, session);
            return reason.Length == 0
                ? new(StageKind.NativeBDSP,
                    "Original BDSP event data is converted to a Luminescent RAM draft. This is not in-game redemption or a legality certificate.",
                    "🎁 Stage native BDSP event in PC")
                : No(reason);
        }

        if (gift.IsItem)
            return CheckItem(gift, session);

        if (!gift.IsEntity || gift.Species == 0)
            return No("This is an event card rather than a supported Pokémon or item. It remains browse-only.");
        if (gift.IsEgg)
            return No("Egg event conversion needs additional encounter and hatch-location checks.");
        if (gift.Form != 0)
            return No("Cross-generation alternate forms are not mapped to Luminescent yet. This event remains browse-only.");
        if (gift.Species > session.Save.MaxSpeciesID ||
            !PersonalTable.BDSPLUMI.IsPresentInGame(gift.Species, 0) ||
            !LumiCompatibility.IsReviewedForm(gift.Species, 0))
            return No("This species is not a reviewed playable base form in Luminescent 2.2F.");
        if (gift.Level is < 1 or > 100)
            return No("The event does not specify a valid level.");

        var moves = MoveSuggestions.Get(gift.Species, 0, gift.Level, session.Save.MaxMoveID);
        if (!moves.IsOfficialLumiData || moves.DefaultMoves.Length == 0)
            return No("No official Luminescent 2.2F level-up moveset was found for this Pokémon. We won't invent event moves.");
        return new(StageKind.CustomPokemon,
            "CUSTOM ADAPTATION: creates a new Luminescent Pokémon using the gift's species, level and guaranteed-shiny flag, " +
            "but YOUR trainer, BDSP origin placeholder and Luminescent level-up moves. The original event OT, ribbons, " +
            "location, PID, marks and card-redemption status are NOT imported. Not an authentic event Pokémon or legality guarantee.",
            "🧬 Create adapted Pokémon in PC");
    }

    public readonly record struct GiftItem(ushort Id, int Quantity);

    /// <summary>Read all four card entries; reject unknown formats and malformed bundles.</summary>
    public static bool TryReadItemBundle(MysteryGift gift, out GiftItem[] items, out string problem)
    {
        var results = new List<GiftItem>();
        items = [];
        problem = "";
        if (gift is not (WB8 or WC8 or WC9 or WA8))
        {
            problem = "This gift format does not expose a verified four-slot item table.";
            return false;
        }
        for (int i = 0; i < 4; i++)
        {
            int id = gift switch
            {
                WB8 c => c.GetItem(i), WC8 c => c.GetItem(i),
                WC9 c => c.GetItem(i), WA8 c => c.GetItem(i), _ => -1,
            };
            int count = gift switch
            {
                WB8 c => c.GetQuantity(i), WC8 c => c.GetQuantity(i),
                WC9 c => c.GetQuantity(i), WA8 c => c.GetQuantity(i), _ => -1,
            };
            if (id == 0 && count == 0) continue;
            if (id <= 0 || id > ushort.MaxValue || count <= 0)
            {
                problem = "The gift contains an incomplete item entry. No part of the bundle can be staged.";
                return false;
            }
            results.Add(new GiftItem((ushort)id, count));
        }
        if (results.Count == 0)
        {
            problem = "This item card contains no supported item quantities.";
            return false;
        }
        // Multiple entries can list the same item. Combine them before checking limits.
        try
        {
            items = results.GroupBy(item => item.Id)
                .Select(group => new GiftItem(group.Key, checked(group.Sum(item => item.Quantity))))
                .ToArray();
        }
        catch (OverflowException)
        {
            problem = "The bundle quantity exceeds the supported range.";
            return false;
        }
        return true;
    }

    private static Availability CheckItem(MysteryGift gift, PokemonPreviewSession session)
    {
        if (!TryReadItemBundle(gift, out var items, out var problem)) return No(problem);
        foreach (var item in items)
        {
            // Cross-generation IDs are never assumed to match Luminescent IDs
            // except basic Poké Balls whose mapping has been checked.
            if (gift is not WB8 && item.Id is < 1 or > 16)
                return No("Cross-generation item IDs can differ. Only basic Poké Balls (IDs 1–16) are currently mapped. Entire bundle withheld.");
            var pouch = ItemStorage8BDSPLumi.GetInventoryPouch(item.Id);
            if (pouch is InventoryType.None or InventoryType.KeyItems or InventoryType.TMHMs)
                return No($"Item #{item.Id} is not eligible for safe Bag staging; no part of this bundle can be staged.");
            if (gift is not WB8 && pouch != InventoryType.Balls)
                return No($"Item #{item.Id} is not a verified basic Poké Ball.");
            int limit = ItemStorage8BDSPLumi.Instance.GetMax(pouch);
            if (item.Quantity > limit - session.GetItemQuantity(item.Id))
                return No($"Item #{item.Id} would exceed the Bag maximum. All bundle items remain unchanged.");
        }
        return new(StageKind.BagItem,
            $"Stages all {items.Length} supported item type(s) together into the RAM Bag preview. No card-redemption flags change. " +
            "If one entry is invalid or too large, the entire bundle is blocked.",
            items.Length > 1 ? "🎒 Stage complete item bundle" : "🎒 Stage item in Bag preview");
    }

    private static Availability No(string message) =>
        new(StageKind.Unavailable, message, "Gift staging unavailable");

    public static PB8LUMI PreparePokemon(PokemonPreviewSession session, MysteryGift gift, StageKind kind)
    {
        var eligibility = Evaluate(gift, session);
        if (eligibility.Kind != kind || kind is not (StageKind.NativeBDSP or StageKind.CustomPokemon))
            throw new InvalidOperationException(eligibility.Reason);
        PB8LUMI pk = kind == StageKind.NativeBDSP
            ? MysteryGiftRedemption.Prepare(gift, session)
            : PokemonFactory.CreateBoxPokemon(session.Save, gift.Species, gift.Level);
        if (kind == StageKind.CustomPokemon)
        {
            pk.SetIsShiny(gift.IsShiny);
            if (pk.IsShiny != gift.IsShiny)
                throw new InvalidOperationException("The adapted gift did not retain its requested shiny state.");
        }
        // Reject mismatches before staging. This is a structural safeguard, not
        // a Luminescent encounter-legality or in-game compatibility certificate.
        if (pk.Form != gift.Form || pk.IsEgg ||
            !PersonalTable.BDSPLUMI.IsPresentInGame(pk.Species, pk.Form) ||
            !LumiCompatibility.IsReviewedForm(pk.Species, pk.Form))
            throw new InvalidOperationException("The generated gift has an unsupported or mismatched Luminescent form.");
        if (pk.GetMove(0) == 0 || pk.Species != gift.Species || pk.CurrentLevel != gift.Level)
            throw new InvalidOperationException("The generated Pokémon does not match the expected species, level or moveset.");
        pk.RefreshChecksum();
        if (!pk.ChecksumValid)
            throw new InvalidOperationException("The generated gift failed its Pokémon checksum check.");
        return pk;
    }

    public static void StagePreparedPokemon(PokemonPreviewSession session, MysteryGift gift,
        PokemonSlot destination, StageKind kind, PB8LUMI prepared)
    {
        var current = Evaluate(gift, session);
        if (current.Kind != kind || kind is not (StageKind.NativeBDSP or StageKind.CustomPokemon))
            throw new InvalidOperationException("The gift's compatibility changed. No Pokémon was staged.");
        if (destination.IsParty || destination.Box < 0 || destination.Box >= session.Save.BoxCount ||
            destination.Slot < 0 || destination.Slot >= session.Save.BoxSlotCount ||
            session.GetOriginal(destination).Species != 0 || session.GetCurrent(destination).Species != 0)
            throw new InvalidOperationException("Choose an empty PC slot. No occupied slot can be replaced.");
        if (prepared.Species != gift.Species || prepared.CurrentLevel != gift.Level || prepared.GetMove(0) == 0)
            throw new InvalidOperationException("The prepared Pokémon is not a valid match for this gift.");
        session.StoreDraft(destination, prepared);
        try { _ = SaveExportService.BuildValidatedCopy(session); }
        catch
        {
            session.Discard(destination);
            throw;
        }
        GiftStageHistory.RecordPokemon(session, gift, destination);
    }

    public static void StagePokemon(PokemonPreviewSession session, MysteryGift gift, PokemonSlot destination, StageKind kind)
        => StagePreparedPokemon(session, gift, destination, kind, PreparePokemon(session, gift, kind));

    public static void StageItem(PokemonPreviewSession session, MysteryGift gift)
    {
        var availability = Evaluate(gift, session);
        if (availability.Kind != StageKind.BagItem)
            throw new InvalidOperationException(availability.Reason);
        if (!TryReadItemBundle(gift, out var items, out var reason))
            throw new InvalidOperationException(reason);
        var originals = items.Select(item => new GiftStageHistory.Line(item.Id,
            session.GetItemQuantity(item.Id), checked(session.GetItemQuantity(item.Id) + item.Quantity))).ToArray();
        int applied = 0;
        try
        {
            foreach (var item in originals)
            {
                session.SetItemQuantity(item.Id, item.After);
                applied++;
            }
            _ = SaveExportService.BuildValidatedCopy(session);
        }
        catch
        {
            for (int i = 0; i < applied; i++)
                session.SetItemQuantity(originals[i].Id, originals[i].Before);
            throw;
        }
        GiftStageHistory.RecordItems(session, gift, originals);
    }
}
