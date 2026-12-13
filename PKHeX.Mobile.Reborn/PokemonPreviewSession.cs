using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Identifies one party slot or one PC box slot. The session never writes to SaveFile.
/// </summary>
public readonly record struct PokemonSlot(bool IsParty, int Box, int Slot)
{
    public string Description => IsParty ? $"Party slot {Slot + 1}" : $"Box {Box + 1}, slot {Slot + 1}";
}

/// <summary>
/// A RAM-only editing sandbox. Draft Pokémon are independent clones and never
/// mutate the source SaveFile. Export is handled separately by SaveExportService,
/// which verifies checksums, reloads bytes and enforces restricted change ranges.
/// </summary>
public enum PokemonBoxSortOrder
{
    Alphabetical,
    PokedexNumber,
    RecentlyMet,
}

/// <summary>RAM-only editing sandbox for Pokémon and game-save metadata.</summary>
public sealed class PokemonPreviewSession
{
    private readonly SAV8BSLuminescent save;
    private readonly Dictionary<PokemonSlot, PB8LUMI> drafts = new();
    private readonly Dictionary<ushort, int> itemDrafts = new();
    private readonly Dictionary<int, string> boxNameDrafts = new();
    private readonly Dictionary<int, int> wallpaperDrafts = new();
    private readonly Dictionary<ushort, ZukanState8b> dexDrafts = new();
    private readonly Stack<Dictionary<PokemonSlot, PB8LUMI>> managementHistory = new();
    private TrainerPreview? trainerDraft;
    // Trash undo is only valid while the immediately preceding management operation
    // was a Trash Can drop. Any other edit invalidates that specific undo action.
    private bool lastManagementWasTrash;

    public sealed record TrainerPreview(string Name, ushort TID, ushort SID, uint Money, ushort Hours, byte Minutes, byte Seconds);
    public TrainerPreview OriginalTrainer => new(save.MyStatus.OT, save.MyStatus.TID16,
        save.MyStatus.SID16, save.MyStatus.Money, save.Played.PlayedHours,
        save.Played.PlayedMinutes, save.Played.PlayedSeconds);
    public TrainerPreview CurrentTrainer => trainerDraft ?? OriginalTrainer;
    public bool HasTrainerDraft => trainerDraft is not null;
    public void SetTrainer(TrainerPreview preview)
    {
        if (string.IsNullOrWhiteSpace(preview.Name) || preview.Name.Length > 12 || preview.Name.Any(char.IsControl) ||
            preview.Money > MyStatus8b.MAX_MONEY || preview.Minutes > 59 || preview.Seconds > 59)
            throw new ArgumentException("Invalid trainer name, money, or playtime.");
        trainerDraft = preview == OriginalTrainer ? null : preview;
    }
    public bool CanUndoManagement => managementHistory.Count > 0;
    public bool CanUndoTrash => lastManagementWasTrash && CanUndoManagement;
    public void UndoTrash()
    {
        if (!CanUndoTrash)
            throw new InvalidOperationException("There is no recent Trash Can deletion to restore.");
        UndoManagement();
    }
    public int PartyCount => Enumerable.Range(0, 6).Count(i => GetCurrent(new PokemonSlot(true, 0, i)).Species != 0);


    public PokemonPreviewSession(SAV8BSLuminescent save) => this.save = save;
    public SAV8BSLuminescent Save => save;
    public int DraftCount => drafts.Count;
    public int MetadataDraftCount => itemDrafts.Count + boxNameDrafts.Count + wallpaperDrafts.Count + dexDrafts.Count + (trainerDraft is null ? 0 : 1);
    public int TotalDraftCount => DraftCount + MetadataDraftCount;
    public IReadOnlyDictionary<ushort,int> ItemDrafts => itemDrafts;
    public IReadOnlyDictionary<int,string> BoxNameDrafts => boxNameDrafts;
    public IReadOnlyDictionary<int,int> WallpaperDrafts => wallpaperDrafts;
    public IReadOnlyDictionary<ushort,ZukanState8b> DexDrafts => dexDrafts;

    public int GetItemQuantity(ushort id) => itemDrafts.TryGetValue(id, out var qty) ? qty : save.Items.GetItemQuantity(id);
    public void SetItemQuantity(ushort id, int qty)
    {
        var type = ItemStorage8BDSPLumi.GetInventoryPouch(id);
        if (type == InventoryType.None)
            throw new InvalidOperationException("Item is not supported by this PKLumiHex item table.");
        var maximum = ItemStorage8BDSPLumi.Instance.GetMax(type);
        if (qty < 0 || qty > maximum)
            throw new ArgumentOutOfRangeException(nameof(qty), $"Quantity must be 0 through {maximum}.");
        if (qty == save.Items.GetItemQuantity(id)) itemDrafts.Remove(id);
        else itemDrafts[id] = qty;
    }

    public string GetBoxName(int box) => boxNameDrafts.TryGetValue(box, out var name) ? name : save.GetBoxName(box);
    public void SetBoxName(int box, string name)
    {
        if ((uint)box >= save.BoxCount || name.Length > 16 || name.Any(char.IsControl))
            throw new ArgumentException("Choose a valid box and a name of at most 16 characters.");
        // Clearing the editor field means the visible fallback box name, not a
        // mismatching empty string that would fail the save round-trip check.
        if (string.IsNullOrWhiteSpace(name)) name = $"Box {box + 1}";
        if (name == save.GetBoxName(box)) boxNameDrafts.Remove(box);
        else boxNameDrafts[box] = name;
    }

    public int GetBoxWallpaper(int box) => wallpaperDrafts.TryGetValue(box, out var id) ? id : save.GetBoxWallpaper(box);
    public void SetBoxWallpaper(int box, int id)
    {
        if ((uint)box >= save.BoxCount || id is < 0 or > 31)
            throw new ArgumentOutOfRangeException(nameof(id), "Wallpaper ID must be 0 through 31.");
        if (id == save.GetBoxWallpaper(box)) wallpaperDrafts.Remove(box);
        else wallpaperDrafts[box] = id;
    }

    public ZukanState8b GetDexState(ushort species) => dexDrafts.TryGetValue(species, out var state)
        ? state : save.Zukan.GetState(species);
    public void SetDexState(ushort species, ZukanState8b state)
    {
        if (species is 0 or > 1010 || (int)state is < 0 or > 3)
            throw new ArgumentOutOfRangeException(nameof(species));
        // Only modify the compact seen/caught state nibble. Never "complete all" or alter
        // language, gender, form, shiny or certificate flags automatically.
        if (state == save.Zukan.GetState(species)) dexDrafts.Remove(species);
        else dexDrafts[species] = state;
    }
    public IReadOnlyList<PokemonSlot> DraftLocations => drafts.Keys.ToArray();
    public bool HasDraft(PokemonSlot location) => drafts.ContainsKey(location);

    public PB8LUMI GetOriginal(PokemonSlot location)
    {
        ValidateLocation(location);
        var pk = location.IsParty
            ? location.Slot < save.PartyCount ? save.GetPartySlotAtIndex(location.Slot) : save.BlankPKM
            : save.GetBoxSlotAtIndex(location.Box, location.Slot);
        if (pk is not PB8LUMI lumi)
            throw new InvalidOperationException("The selected slot is not a Luminescent Platinum Pokémon.");
        return lumi.Clone();
    }

    public PB8LUMI GetCurrent(PokemonSlot location) =>
        drafts.TryGetValue(location, out var draft) ? draft.Clone() : GetOriginal(location);

    public void StoreDraft(PokemonSlot location, PB8LUMI candidate)
    {
        ValidateLocation(location);
        var current = GetCurrent(location);
        if (candidate.Species == 0 || (location.IsParty && current.Species == 0) ||
            (current.Species != 0 && candidate.Species != current.Species))
            throw new InvalidOperationException("Use Pokémon management to move, replace or delete Pokémon.");
        if (candidate.Species > save.MaxSpeciesID ||
            !PersonalTable.BDSPLUMI.IsPresentInGame(candidate.Species, candidate.Form))
            throw new InvalidOperationException("The chosen species/form is not supported by the bundled Luminescent table.");
        string? genderWarning = LumiCompatibility.FormGenderWarning(candidate.Species, candidate.Form, candidate.Gender);
        if (genderWarning is not null)
            throw new InvalidOperationException(genderWarning);
        // An unrelated edit after a management action invalidates its old undo snapshot.
        managementHistory.Clear();
        lastManagementWasTrash = false;
        Put(location, candidate);
    }

    private void Put(PokemonSlot location, PB8LUMI candidate)
    {
        ValidateLocation(location);
        var clone = candidate.Clone();
        clone.RefreshChecksum();
        drafts[location] = clone;
    }

    private void RememberManagement()
    {
        lastManagementWasTrash = false;
        managementHistory.Push(drafts.ToDictionary(x => x.Key, x => x.Value.Clone()));
        if (managementHistory.Count > 25)
        {
            var kept = managementHistory.Take(25).Reverse().ToArray();
            managementHistory.Clear();
            foreach (var entry in kept) managementHistory.Push(entry);
        }
    }
    public void UndoManagement()
    {
        lastManagementWasTrash = false;
        if (managementHistory.Count == 0) return;
        var previous = managementHistory.Pop();
        drafts.Clear();
        foreach (var (slot, pk) in previous) drafts.Add(slot, pk);
    }

    public void ClonePokemon(PokemonSlot source, PokemonSlot destination)
    {
        ValidateLocation(source); ValidateLocation(destination);
        if (destination.IsParty || GetCurrent(destination).Species != 0)
            throw new InvalidOperationException("Cloning requires an empty PC box slot.");
        var pokemon = GetCurrent(source);
        if (pokemon.Species == 0) throw new InvalidOperationException("Choose an occupied source slot.");
        if (!LumiCompatibility.IsReviewedForm(pokemon.Species, pokemon.Form))
            throw new InvalidOperationException(
                "This Pokémon already has a form that has not been verified for Luminescent 2.2F. " +
                "You may MOVE the original, but cloning that form could create an unsupported Pokémon.");
        RememberManagement();
        Put(destination, pokemon);
    }

    /// <summary>
    /// Reorder only the selected PC box's actual Pokémon slots in RAM.
    /// Exports will retain the new order; the original save stays unchanged.
    /// Empty slots collect at the end and the Party is never modified.
    /// Returns the number of occupied Pokémon that changed slot. One Undo
    /// reverses the entire sort, including any already-edited draft Pokémon.
    /// </summary>
    public int SortBox(int box, PokemonBoxSortOrder order)
    {
        if (box < 0 || box >= save.BoxCount)
            throw new ArgumentOutOfRangeException(nameof(box));
        if (!Enum.IsDefined(order))
            throw new ArgumentOutOfRangeException(nameof(order));

        var snapshot = Enumerable.Range(0, save.BoxSlotCount)
            .Select(i => (Index: i, Pokemon: GetCurrent(new PokemonSlot(false, box, i))))
            .ToArray();
        var occupied = snapshot.Where(entry => entry.Pokemon.Species != 0);
        var sorted = (order switch
        {
            PokemonBoxSortOrder.Alphabetical => occupied
                .OrderBy(x => PokemonText.Name(x.Pokemon), StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Pokemon.Species).ThenBy(x => x.Index),
            PokemonBoxSortOrder.PokedexNumber => occupied
                .OrderBy(x => x.Pokemon.Species).ThenBy(x => x.Pokemon.Form)
                .ThenBy(x => x.Index),
            PokemonBoxSortOrder.RecentlyMet => occupied
                .OrderByDescending(x => x.Pokemon.MetDate ?? DateOnly.MinValue)
                .ThenBy(x => x.Index),
            _ => throw new ArgumentOutOfRangeException(nameof(order)),
        }).ToArray();
        // Compare source slots, not just species: duplicates and custom forms
        // must keep their entire record and identity during a reorder.
        int moved = 0;
        for (int i = 0; i < sorted.Length; i++)
            if (sorted[i].Index != i) moved++;
        if (moved == 0) return 0;

        RememberManagement();
        for (int i = 0; i < snapshot.Length; i++)
        {
            var desired = i < sorted.Length ? sorted[i].Pokemon : new PB8LUMI();
            var previous = snapshot[i].Pokemon;
            if (i < sorted.Length && sorted[i].Index == i)
                continue; // Preserve unchanged slot bytes and earlier drafts.
            if (desired.Species == 0 && previous.Species == 0)
                continue; // Do not rewrite already-empty box records.
            Put(new PokemonSlot(false, box, i), desired);
        }
        return moved;
    }

    /// <summary>Move to an empty slot or swap if occupied. Party stays contiguous.</summary>
    public void MovePokemon(PokemonSlot source, PokemonSlot destination)
    {
        ValidateLocation(source); ValidateLocation(destination);
        if (source == destination) return;
        var moving = GetCurrent(source);
        if (moving.Species == 0) throw new InvalidOperationException("Source slot is empty.");
        var displaced = GetCurrent(destination);
        int count = PartyCount;
        if (destination.IsParty && displaced.Species == 0 && destination.Slot != count)
            throw new InvalidOperationException("An empty party destination must be the next available party slot.");
        if (destination.IsParty && displaced.Species == 0 && count >= 6)
            throw new InvalidOperationException("The party already has six Pokémon.");
        if (source.IsParty && !destination.IsParty && displaced.Species == 0 && count <= 1)
            throw new InvalidOperationException("Keep at least one Pokémon in your party.");
        RememberManagement();
        if (source.IsParty && displaced.Species == 0)
        {
            // Removing a party Pokémon slides all later party members down one slot.
            for (int i = source.Slot; i < count - 1; i++)
                Put(new PokemonSlot(true, 0, i), GetCurrent(new PokemonSlot(true, 0, i + 1)));
            Put(new PokemonSlot(true, 0, count - 1), new PB8LUMI());
            if (destination.IsParty)
                Put(new PokemonSlot(true, 0, count - 1), moving); // move to end
            else Put(destination, moving);
        }
        else
        {
            Put(destination, moving);
            Put(source, displaced.Species == 0 ? new PB8LUMI() : displaced);
        }
        CheckPartyContiguous();
    }

    /// <summary>
    /// Move a group into empty slots in one PC box (skipping occupied slots), or
    /// append a group of PC Pokémon to the Party. All destinations are checked
    /// before ANY drafts or history entries change.
    /// </summary>
    public void MovePokemonBatch(IEnumerable<PokemonSlot> sources, PokemonSlot dropTarget)
    {
        var selected = sources.Distinct()
            .OrderBy(x => x.IsParty ? 0 : 1).ThenBy(x => x.Box).ThenBy(x => x.Slot).ToArray();
        if (selected.Length == 0 || selected.Length > save.BoxSlotCount)
            throw new InvalidOperationException("Select between 1 and one full PC box of Pokémon.");
        ValidateLocation(dropTarget);
        foreach (var slot in selected) ValidateLocation(slot);
        var pokemon = selected.Select(GetCurrent).ToArray();
        if (pokemon.Any(pk => pk.Species == 0))
            throw new InvalidOperationException("Some selected Pokémon are no longer in their original slots.");

        var sourceSet = selected.ToHashSet();
        int selectedPartyCount = selected.Count(s => s.IsParty);
        int count = PartyCount;
        if (count - selectedPartyCount < 1)
            throw new InvalidOperationException("Keep at least one Pokémon in the Party.");
        PokemonSlot[] destinations;
        if (dropTarget.IsParty)
        {
            if (selectedPartyCount != 0 || dropTarget.Slot != count || count + selected.Length > 6)
                throw new InvalidOperationException("A Party group drop must start at the next free Party slot and fit within six Pokémon.");
            destinations = Enumerable.Range(count, selected.Length)
                .Select(i => new PokemonSlot(true, 0, i)).ToArray();
        }
        else
        {
            // Start at the drop position, wrap around the selected box, and
            // fill empty slots without overwriting unselected Pokémon.
            destinations = Enumerable.Range(0, save.BoxSlotCount)
                .Select(i => new PokemonSlot(false, dropTarget.Box,
                    (dropTarget.Slot + i) % save.BoxSlotCount))
                .Where(slot => sourceSet.Contains(slot) || GetCurrent(slot).Species == 0)
                .Take(selected.Length).ToArray();
            if (destinations.Length != selected.Length)
                throw new InvalidOperationException("This PC box does not have enough free slots for the whole selection.");
        }

        PB8LUMI[] compactParty = Enumerable.Range(0, count)
            .Where(i => !sourceSet.Contains(new PokemonSlot(true, 0, i)))
            .Select(i => GetCurrent(new PokemonSlot(true, 0, i))).ToArray();
        if (dropTarget.IsParty)
            compactParty = compactParty.Concat(pokemon).ToArray();

        RememberManagement(); // one undo history entry for the ENTIRE operation
        if (selectedPartyCount != 0 || dropTarget.IsParty)
        {
            for (int i = 0; i < 6; i++)
                Put(new PokemonSlot(true, 0, i), i < compactParty.Length ? compactParty[i] : new PB8LUMI());
        }
        foreach (var slot in selected.Where(s => !s.IsParty)) Put(slot, new PB8LUMI());
        for (int i = 0; i < destinations.Length; i++) Put(destinations[i], pokemon[i]);
        CheckPartyContiguous();
    }

    /// <summary>
    /// Delete a selected group as ONE reversible Trash Can action. Reject
    /// deleting the last Party Pokémon before modifying any draft.
    /// </summary>
    public void DeletePokemonBatch(IEnumerable<PokemonSlot> sources)
    {
        var selected = sources.Distinct().ToArray();
        if (selected.Length == 0 || selected.Length > save.BoxSlotCount)
            throw new InvalidOperationException("Select between 1 and one full PC box of Pokémon.");
        foreach (var slot in selected)
        {
            ValidateLocation(slot);
            if (GetCurrent(slot).Species == 0)
                throw new InvalidOperationException("A selected slot is now empty.");
        }
        int count = PartyCount;
        var sourceSet = selected.ToHashSet();
        int partyRemoved = selected.Count(slot => slot.IsParty);
        if (count - partyRemoved < 1)
            throw new InvalidOperationException("The last Party Pokémon cannot go into the Trash Can.");
        var compactParty = Enumerable.Range(0, count)
            .Where(i => !sourceSet.Contains(new PokemonSlot(true, 0, i)))
            .Select(i => GetCurrent(new PokemonSlot(true, 0, i))).ToArray();
        RememberManagement();
        if (partyRemoved > 0)
        {
            for (int i = 0; i < 6; i++)
                Put(new PokemonSlot(true, 0, i), i < compactParty.Length ? compactParty[i] : new PB8LUMI());
        }
        foreach (var slot in selected.Where(x => !x.IsParty)) Put(slot, new PB8LUMI());
        CheckPartyContiguous();
        lastManagementWasTrash = true;
    }

    public void DeletePokemon(PokemonSlot source)
    {
        ValidateLocation(source);
        if (GetCurrent(source).Species == 0) throw new InvalidOperationException("This slot is already empty.");
        int count = PartyCount;
        if (source.IsParty && count <= 1)
            throw new InvalidOperationException("You cannot delete the last party Pokémon.");
        RememberManagement();
        if (source.IsParty)
        {
            for (int i = source.Slot; i < count - 1; i++)
                Put(new PokemonSlot(true, 0, i), GetCurrent(new PokemonSlot(true, 0, i + 1)));
            Put(new PokemonSlot(true, 0, count - 1), new PB8LUMI());
        }
        else Put(source, new PB8LUMI());
        CheckPartyContiguous();
    }

    private void CheckPartyContiguous()
    {
        bool empty = false;
        for (int i = 0; i < 6; i++)
        {
            bool occupied = GetCurrent(new PokemonSlot(true, 0, i)).Species != 0;
            if (!occupied) empty = true;
            else if (empty) throw new InvalidOperationException("Party cannot contain gaps.");
        }
        if (PartyCount == 0) throw new InvalidOperationException("Party must not be empty.");
    }

    public void Discard(PokemonSlot location)
    {
        managementHistory.Clear();
        lastManagementWasTrash = false;
        drafts.Remove(location);
    }
    public void DiscardAll()
    {
        drafts.Clear(); itemDrafts.Clear(); boxNameDrafts.Clear(); wallpaperDrafts.Clear(); dexDrafts.Clear();
        trainerDraft = null; managementHistory.Clear(); lastManagementWasTrash = false;
    }

    private void ValidateLocation(PokemonSlot location)
    {
        if (location.IsParty)
        {
            if (location.Slot < 0 || location.Slot >= 6)
                throw new ArgumentOutOfRangeException(nameof(location));
        }
        else if (location.Box < 0 || location.Box >= save.BoxCount ||
                 location.Slot < 0 || location.Slot >= save.BoxSlotCount)
        {
            throw new ArgumentOutOfRangeException(nameof(location));
        }
    }
}
