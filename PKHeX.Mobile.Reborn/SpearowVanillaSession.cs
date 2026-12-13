using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Deliberately limited original-BDSP session. Only IV/EV edits to existing
/// compatible PB8 Pokémon are accepted. Nothing mutates the source SAV8BS.
/// Save reconstruction and MD5 verification occur before file creation.
/// </summary>
public sealed class SpearowVanillaSession
{
    private readonly SAV8BS source;
    // Immutable baseline for the original imported save. Recomputed MD5 alone
    // must never authorise unrelated external changes made during this session.
    private readonly byte[] sourceBytesOnOpen;
    private readonly Dictionary<PokemonSlot, PB8> drafts = new();
    private readonly HashSet<PokemonSlot> createdSlots = new();
    private readonly HashSet<PokemonSlot> managedSlots = new();

    public SpearowVanillaSession(SAV8BS source)
    {
        if (source is SAV8BSLuminescent || source.GetType() != typeof(SAV8BS))
            throw new InvalidOperationException("The vanilla editor never accepts a Luminescent save.");
        if (SaveExportNaming.ForParsedSave(source) != SaveExportNaming.GameProfile.BrilliantDiamond)
            throw new InvalidOperationException("Spearow retail editing currently supports original Brilliant Diamond only; Shining Pearl is deferred.");
        if (!source.ChecksumsValid)
            throw new InvalidOperationException("Original BDSP MD5 checksum is invalid. No edits are permitted.");
        this.source = source;
        sourceBytesOnOpen = (byte[])source.Data.Clone();
    }

    public SAV8BS Source => source;
    public int DraftCount => drafts.Count;
    public bool HasDraft(PokemonSlot slot) => drafts.ContainsKey(slot);
    public int PartyCount => Enumerable.Range(0, 6)
        .Count(index => GetCurrent(new PokemonSlot(true, 0, index)).Species != 0);
    public int MetadataDraftCount => boxNameDrafts.Count + wallpaperDrafts.Count +
        itemDrafts.Count + dexDrafts.Count + (moneyDraft.HasValue ? 1 : 0) + (trainerDraft is null ? 0 : 1);
    public int TotalDraftCount => DraftCount + MetadataDraftCount;
    public bool CanExport => source.Data.Length == SaveUtil.SIZE_G8BDSP_3 && source.SaveRevision == (int)Gem8Version.V1_3;

    private void ValidateSlot(PokemonSlot slot)
    {
        if (slot.IsParty)
        {
            if (slot.Slot < 0 || slot.Slot >= 6)
                throw new ArgumentOutOfRangeException(nameof(slot));
        }
        else if (slot.Box < 0 || slot.Box >= source.BoxCount ||
                 slot.Slot < 0 || slot.Slot >= source.BoxSlotCount)
            throw new ArgumentOutOfRangeException(nameof(slot));
    }

    public PB8 GetOriginal(PokemonSlot slot)
    {
        ValidateSlot(slot);
        var pkm = slot.IsParty
            ? (slot.Slot < source.PartyCount ? source.GetPartySlotAtIndex(slot.Slot) : source.BlankPKM)
            : source.GetBoxSlotAtIndex(slot.Box, slot.Slot);
        if (pkm is not PB8 pk || pk is PB8LUMI)
            throw new InvalidOperationException("Expected an original BDSP Pokémon record.");
        return pk.Clone();
    }

    public PB8 GetCurrent(PokemonSlot slot) =>
        drafts.TryGetValue(slot, out var pk) ? pk.Clone() : GetOriginal(slot);

    /// <summary>
    /// Original BDSP's personal-table gender ratio. Restrict picker options
    /// before staging an edit; a form-specific restriction is always checked
    /// again by the native PB8 save validator.
    /// </summary>
    public static int[] AllowedGenderValues(int ratio) => ratio switch
    {
        0 => [0],           // male-only
        254 => [1],         // female-only
        255 => [2],         // genderless
        >= 1 and <= 253 => [0, 1],
        _ => [],
    };

    public bool SupportedInRetail(PB8 pokemon) =>
        pokemon.Species != 0 && pokemon.Species <= source.MaxSpeciesID &&
        PersonalTable.BDSP.IsPresentInGame(pokemon.Species, pokemon.Form);


    // Original BD-only metadata drafts. No source SAV8BS bytes are changed.
    private readonly Dictionary<int, string> boxNameDrafts = new();
    private readonly Dictionary<int, int> wallpaperDrafts = new();
    private readonly Dictionary<ushort, int> itemDrafts = new();
    private readonly Dictionary<ushort, ZukanState8b> dexDrafts = new();
    private uint? moneyDraft;

    /// <summary>Retail BD trainer profile preview. Changing the Trainer ID or
    /// name can make existing Pokémon appear outsider-owned in-game.</summary>
    public sealed record TrainerPreview(string Name, ushort TID, ushort SID, bool Male,
        byte Badges, ushort Hours, byte Minutes, byte Seconds);
    private TrainerPreview? trainerDraft;
    public TrainerPreview OriginalTrainer => new(source.MyStatus.OT,
        source.MyStatus.TID16, source.MyStatus.SID16, source.MyStatus.Male,
        source.MyStatus.BadgeCount, source.Played.PlayedHours,
        source.Played.PlayedMinutes, source.Played.PlayedSeconds);
    public TrainerPreview CurrentTrainer => trainerDraft ?? OriginalTrainer;

    public void SetTrainer(TrainerPreview preview)
    {
        if (!CanExport)
            throw new InvalidOperationException("This original BD revision is browse-only.");
        if (preview is null || preview.Name is null || preview.Name.Length > source.MaxStringLengthOT ||
            preview.Name.Any(char.IsControl) || preview.Badges > MyStatus8b.MAX_BADGE ||
            preview.Minutes > 59 || preview.Seconds > 59)
            throw new ArgumentException("Invalid trainer name, badges or playtime.");
        trainerDraft = preview == OriginalTrainer ? null : preview;
    }

    public uint CurrentMoney => moneyDraft ?? source.MyStatus.Money;
    public void SetMoney(uint value)
    {
        if (!CanExport) throw new InvalidOperationException("This BD revision is browse-only.");
        if (value > MyStatus8b.MAX_MONEY)
            throw new ArgumentOutOfRangeException(nameof(value), "Money must be at most 999,999.");
        moneyDraft = value == source.MyStatus.Money ? null : value;
    }

    public string GetBoxName(int box) =>
        boxNameDrafts.TryGetValue(box, out var result) ? result : source.GetBoxName(box);
    public void SetBoxName(int box, string name)
    {
        if (!CanExport) throw new InvalidOperationException("This BD revision is browse-only.");
        if (box < 0 || box >= source.BoxCount ||
            name is null || name.Length > 16 || name.Any(char.IsControl))
            throw new ArgumentException("Box name must contain at most 16 printable characters.");
        if (string.IsNullOrWhiteSpace(name)) name = $"Box {box + 1}";
        if (name == source.GetBoxName(box)) boxNameDrafts.Remove(box);
        else boxNameDrafts[box] = name;
    }

    public int GetBoxWallpaper(int box) =>
        wallpaperDrafts.TryGetValue(box, out int id) ? id : source.GetBoxWallpaper(box);
    public void SetBoxWallpaper(int box, int value)
    {
        if (!CanExport) throw new InvalidOperationException("This BD revision is browse-only.");
        if (box < 0 || box >= source.BoxCount || value is < 0 or > 31)
            throw new ArgumentOutOfRangeException(nameof(value), "Box wallpaper must be 0–31.");
        if (value == source.GetBoxWallpaper(box)) wallpaperDrafts.Remove(box);
        else wallpaperDrafts[box] = value;
    }

    public int GetItemQuantity(ushort itemId) =>
        itemDrafts.TryGetValue(itemId, out int qty) ? qty : source.Items.GetItemQuantity(itemId);
    public void SetItemQuantity(ushort itemId, int qty)
    {
        if (!CanExport) throw new InvalidOperationException("This BD revision is browse-only.");
        var pouch = ItemStorage8BDSP.GetInventoryPouch(itemId);
        if (pouch == InventoryType.None)
            throw new InvalidOperationException("Item ID is unavailable in original Brilliant Diamond.");
        int limit = ItemStorage8BDSP.Instance.GetMax(pouch);
        if (qty is < 0 || qty > limit || !ItemStorage8BDSP.Instance.IsLegal(pouch, itemId, qty))
            throw new ArgumentOutOfRangeException(nameof(qty), "Item quantity or availability is invalid.");
        if (qty == source.Items.GetItemQuantity(itemId)) itemDrafts.Remove(itemId);
        else itemDrafts[itemId] = qty;
    }

    public ZukanState8b GetDexState(ushort species) =>
        dexDrafts.TryGetValue(species, out var state) ? state : source.Zukan.GetState(species);
    public void SetDexState(ushort species, ZukanState8b state)
    {
        if (!CanExport) throw new InvalidOperationException("This BD revision is browse-only.");
        // Original BD uses 493 four-byte dex entries, unlike Luminescent.
        if (species is 0 or > 493 || (int)state is < 0 or > 3)
            throw new ArgumentOutOfRangeException(nameof(species), "Original BD Pokédex is limited to 493 species.");
        if (state == source.Zukan.GetState(species)) dexDrafts.Remove(species);
        else dexDrafts[species] = state;
    }

    /// <summary>Apply a multi-field retail metadata preview atomically, including rollback on validation failure.</summary>
    public void ApplyMetadataBatch(uint money, int box, string boxName, int wallpaper,
        ushort itemId, int itemQuantity, ushort dexSpecies, ZukanState8b dexState,
        TrainerPreview? trainer = null)
    {
        var previousMoney = moneyDraft;
        var previousTrainer = trainerDraft;
        var previousNames = boxNameDrafts.ToDictionary(x => x.Key, x => x.Value);
        var previousWallpapers = wallpaperDrafts.ToDictionary(x => x.Key, x => x.Value);
        var previousItems = itemDrafts.ToDictionary(x => x.Key, x => x.Value);
        var previousDex = dexDrafts.ToDictionary(x => x.Key, x => x.Value);
        try
        {
            SetMoney(money);
            SetBoxName(box, boxName);
            SetBoxWallpaper(box, wallpaper);
            SetItemQuantity(itemId, itemQuantity);
            SetDexState(dexSpecies, dexState);
            if (trainer is not null) SetTrainer(trainer);
            // Metadata is a single preview transaction. Do not accept fields
            // that pass individual range checks but fail native BD export.
            // An all-original, no-change batch is a valid no-op.
            if (TotalDraftCount > 0)
                _ = BuildValidatedCopy();
        }
        catch
        {
            moneyDraft = previousMoney;
            trainerDraft = previousTrainer;
            boxNameDrafts.Clear();
            wallpaperDrafts.Clear();
            itemDrafts.Clear();
            dexDrafts.Clear();
            foreach (var (key, value) in previousNames) boxNameDrafts[key] = value;
            foreach (var (key, value) in previousWallpapers) wallpaperDrafts[key] = value;
            foreach (var (key, value) in previousItems) itemDrafts[key] = value;
            foreach (var (key, value) in previousDex) dexDrafts[key] = value;
            throw;
        }
    }

    /// <summary>Create a native PB8 in an empty retail PC slot. This is format-compatible,
    /// NOT encounter-legality or Mystery Gift verification.</summary>
    /// <summary>
    /// Stage only a native original-BDSP WB8 Pokémon card in the first empty PC
    /// slot. Does not modify redemption flags or convert to PB8LUMI.
    /// Encounter legality must pass before a separate validated copy is offered.
    /// </summary>
    /// <summary>
    /// Lightweight read-only eligibility for the shared Mystery Gift UI.
    /// Successful preflight does NOT guarantee encounter legality or an
    /// available PC slot. StageRetailWonderCard performs those checks and
    /// a complete validated save-copy round-trip before editing RAM.
    /// </summary>
    public bool CanPreviewRetailWonderCard(MysteryGift? gift)
    {
        if (!CanExport || gift is not WB8 card || !card.IsEntity ||
            card.Species == 0 || card.IsEgg ||
            card.Level is < 1 or > 100 || card.Moves.Move1 == 0 ||
            card.Species > source.MaxSpeciesID ||
            !PersonalTable.BDSP.IsPresentInGame(card.Species, card.Form))
            return false;
        if (card.HeldItem != 0 &&
            !source.HeldItems.Contains((ushort)card.HeldItem))
            return false;
        if (new ushort[]
        {
            card.Moves.Move1, card.Moves.Move2,
            card.Moves.Move3, card.Moves.Move4,
        }.Any(move => move > source.MaxMoveID))
            return false;

        // The shared gallery must not offer a staging button if every PC
        // slot is occupied or battle-team protected. The final staging
        // operation still rechecks the destination and full encounter.
        for (int box = 0; box < source.BoxCount; box++)
            for (int slot = 0; slot < source.BoxSlotCount; slot++)
                if (!source.IsSlotOverwriteProtected(box, slot) &&
                    GetCurrent(new PokemonSlot(false, box, slot)).Species == 0)
                    return true;
        return false;
    }

    public PokemonSlot StageRetailWonderCard(WB8 card)
    {
        if (!CanExport)
            throw new InvalidOperationException("This original BD revision is browse-only.");
        if (card is null || !card.IsEntity || card.Species == 0 || card.IsEgg)
            throw new InvalidOperationException("Only non-egg native BDSP Pokémon Wonder Cards are accepted.");
        if (card.Level is < 1 or > 100 || card.Moves.Move1 == 0 ||
            card.Species > source.MaxSpeciesID ||
            !PersonalTable.BDSP.IsPresentInGame(card.Species, card.Form))
            throw new InvalidOperationException("The card specifies an unsupported retail BD species, form or moveset.");
        if (new ushort[] { card.Moves.Move1, card.Moves.Move2, card.Moves.Move3, card.Moves.Move4 }
            .Any(move => move > source.MaxMoveID))
            throw new InvalidOperationException("The card references an unsupported original BD move.");

        // Use a clone as the conversion trainer to guarantee no conversion
        // side effects can ever touch the imported SAV8BS instance.
        var trainerCopy = new SAV8BS((byte[])source.Data.Clone());
        var pk = card.ConvertToPKM(trainerCopy, EncounterCriteria.Unrestricted);
        if (pk.GetType() != typeof(PB8) || !SupportedInRetail(pk) ||
            pk.Species != card.Species || pk.Form != card.Form ||
            pk.IsEgg || pk.GetMove(0) == 0 ||
            pk.CurrentLevel is < 1 or > 100 ||
            pk.Version != (int)GameVersion.BD)
            throw new InvalidOperationException("This Wonder Card did not produce a compatible original BD Pokémon.");
        for (int i = 0; i < 4; i++)
            if (pk.GetMove(i) > source.MaxMoveID)
                throw new InvalidOperationException("Converted Wonder Card uses an unavailable retail move.");
        if (pk.HeldItem != 0 &&
            (pk.HeldItem is < 0 or > ushort.MaxValue ||
             !source.HeldItems.Contains((ushort)pk.HeldItem)))
            throw new InvalidOperationException("Gift held item is unsupported in original BD.");
        var legality = new LegalityAnalysis(pk, source.Personal);
        if (!legality.Parsed || !legality.Valid)
            throw new InvalidOperationException("The retail Wonder Card Pokémon did not pass PKHeX's available encounter-legality checks.");

        PokemonSlot? empty = null;
        for (int box = 0; box < source.BoxCount && empty is null; box++)
            for (int i = 0; i < source.BoxSlotCount; i++)
            {
                var candidate = new PokemonSlot(false, box, i);
                if (GetCurrent(candidate).Species == 0 &&
                    !source.IsSlotOverwriteProtected(box, i))
                {
                    empty = candidate;
                    break;
                }
            }
        if (empty is not PokemonSlot destination)
            throw new InvalidOperationException("No unprotected empty retail PC slot is available.");

        SaveManagementSnapshot();
        try
        {
            StageManaged(destination, pk, true);
            _ = BuildValidatedCopy();
        }
        catch
        {
            UndoBoxSwap();
            throw;
        }
        return destination;
    }

    /// <summary>Prefer the currently selected PC box when Add is used without
    /// tapping a specific empty card. This is a lookup only; no save mutation.</summary>
    public PokemonSlot? FindAvailablePcSlot(int preferredBox = 0)
    {
        if (!CanExport || source.BoxCount <= 0) return null;
        int first = Math.Clamp(preferredBox, 0, source.BoxCount - 1);
        for (int offset = 0; offset < source.BoxCount; offset++)
        {
            int box = (first + offset) % source.BoxCount;
            for (int slot = 0; slot < source.BoxSlotCount; slot++)
            {
                var candidate = new PokemonSlot(false, box, slot);
                if (GetCurrent(candidate).Species == 0 &&
                    !source.IsSlotOverwriteProtected(box, slot))
                    return candidate;
            }
        }
        return null;
    }

    public PokemonSlot CreateBoxPokemon(ushort species, int level = 5, int initialIV = 20,
        PokemonSlot? preferredSlot = null)
    {
        if (!CanExport)
            throw new InvalidOperationException("This BD revision is browse-only.");
        if (level is < 1 or > 100 || initialIV is < 0 or > 31)
            throw new ArgumentOutOfRangeException(nameof(level), "Level must be 1–100 and IV 0–31.");
        if (species == 0 || species > source.MaxSpeciesID ||
            !PersonalTable.BDSP.IsPresentInGame(species, 0))
            throw new ArgumentException("Species is not supported in original Brilliant Diamond.");
        PokemonSlot? target = null;
        if (preferredSlot is PokemonSlot requested)
        {
            if (requested.IsParty)
                throw new InvalidOperationException("Creation needs an empty PC slot, not a Party slot.");
            ValidateSlot(requested);
            if (GetCurrent(requested).Species != 0 ||
                source.IsSlotOverwriteProtected(requested.Box, requested.Slot))
                throw new InvalidOperationException(
                    "That PC slot is no longer empty or is protected. No Pokémon was created.");
            target = requested;
        }
        else target = FindAvailablePcSlot();
        if (target is not PokemonSlot destination)
            throw new InvalidOperationException("No empty retail PC slot is available.");
        var today = DateTime.Today;
        var trainer = CurrentTrainer;
        var pk = new PB8
        {
            Species = species,
            ID32 = (uint)(trainer.TID | (trainer.SID << 16)),
            OT_Name = trainer.Name,
            OT_Gender = trainer.Male ? 0 : 1,
            Language = source.Language,
            Version = (int)GameVersion.BD,
            Ball = 4,
            Met_Level = level,
            Met_Location = 1, // Placeholder: not a claimed encounter
            Met_Year = today.Year % 100,
            Met_Month = today.Month,
            Met_Day = today.Day,
            Nature = 0,
            StatNature = 0,
        };
        pk.EncryptionConstant = Util.Rand32();
        pk.PID = Util.Rand32();
        pk.Gender = pk.PersonalInfo.RandomGender();
        pk.RefreshAbility(0);
        pk.CurrentLevel = level;
        pk.CurrentFriendship = pk.PersonalInfo.BaseFriendship;
        pk.HeightScalar = 128;
        pk.WeightScalar = 128;
        pk.Nickname = PokemonText.Species(species);
        pk.IsNicknamed = false;
        pk.SetIsShiny(false);
        pk.IV_HP = pk.IV_ATK = pk.IV_DEF = pk.IV_SPA = pk.IV_SPD = pk.IV_SPE = initialIV;
        ushort[] stats = pk.GetStats(pk.PersonalInfo);
        pk.Stat_HPMax = pk.Stat_HPCurrent = stats[0];
        pk.Stat_ATK = stats[1];
        pk.Stat_DEF = stats[2];
        pk.Stat_SPE = stats[3];
        pk.Stat_SPA = stats[4];
        pk.Stat_SPD = stats[5];
        pk.Stat_Level = pk.CurrentLevel;
        // A newly created PB8 receives up to four native BDSP level-up
        // defaults, exactly as the Luminescent creation flow does with its
        // *own* move source. Never put a generic Tackle on every species.
        var defaults = MoveSuggestions.GetRetail(species, 0, level, source.MaxMoveID).DefaultMoves;
        if (defaults.Length == 0)
            throw new InvalidOperationException(
                "No original BDSP level-up moves were found for this Pokémon at this level. Creation was not staged.");
        for (int i = 0; i < defaults.Length; i++)
            pk.SetMove(i, defaults[i]);
        pk.HealPP();
        pk.RefreshChecksum();
        // Treat creation as a reversible PC management action, not a
        // permanent draft that silently clears the existing undo history.
        SaveManagementSnapshot();
        try
        {
            StageManaged(destination, pk, true);
            // Validate the entire native BD save round-trip before offering a
            // created Pokémon as an exportable preview. A failure restores
            // all prior Pokémon, metadata and PC undo history.
            _ = BuildValidatedCopy();
        }
        catch
        {
            UndoBoxSwap();
            throw;
        }
        return destination;
    }

    public void StoreIvEv(PokemonSlot slot, IReadOnlyList<int> ivs, IReadOnlyList<int> evs)
    {
        if (!CanExport)
            throw new InvalidOperationException("This BDSP revision is browse-only in Spearow #021.");
        if (ivs.Count != 6 || evs.Count != 6 ||
            ivs.Any(n => n < 0 || n > 31) ||
            evs.Any(n => n < 0 || n > 252) || evs.Sum() > 510)
            throw new ArgumentException("IVs must be 0–31, EVs 0–252, and total EVs at most 510.");
        var pk = GetCurrent(slot);
        if (!SupportedInRetail(pk))
            throw new InvalidOperationException("Species/form not supported by the original BDSP personal table.");
        pk.IV_HP = ivs[0]; pk.IV_ATK = ivs[1]; pk.IV_DEF = ivs[2];
        pk.IV_SPA = ivs[3]; pk.IV_SPD = ivs[4]; pk.IV_SPE = ivs[5];
        pk.EV_HP = evs[0]; pk.EV_ATK = evs[1]; pk.EV_DEF = evs[2];
        pk.EV_SPA = evs[3]; pk.EV_SPD = evs[4]; pk.EV_SPE = evs[5];
        // Use the same native PB8 validation/stat-recalculation path as all
        // other Pokémon edits. This also invalidates stale box-move undo
        // snapshots instead of silently undoing a later IV/EV change.
        StorePokemon(slot, pk);
    }

    /// <summary>
    /// Stage a broader retail PB8 edit without changing the original save.
    /// Identity-preserving edits are the first full-editor foundation; creating
    /// or moving Pokémon requires separate party/box invariants.
    /// </summary>
    public void StorePokemon(PokemonSlot slot, PB8 candidate)
    {
        if (!CanExport)
            throw new InvalidOperationException("This original BD revision is browse-only.");
        ValidateSlot(slot);
        if (candidate is null || candidate.GetType() != typeof(PB8))
            throw new InvalidOperationException("Only native retail PB8 records are accepted.");
        var original = GetOriginal(slot);
        var identitySource = drafts.ContainsKey(slot) ? GetCurrent(slot) : original;
        if (identitySource.Species == 0 || candidate.Species != identitySource.Species ||
            candidate.Form != identitySource.Form || candidate.PID != identitySource.PID ||
            candidate.EncryptionConstant != identitySource.EncryptionConstant)
            throw new InvalidOperationException("Creation, identity changes and slot transfers require the separate management editor.");
        if (!SupportedInRetail(candidate))
            throw new InvalidOperationException("Species/form is unavailable in original Brilliant Diamond.");
        if (candidate.CurrentLevel is < 1 or > 100 ||
            candidate.Nature is < 0 or >= 25 || candidate.StatNature is < 0 or >= 25)
            throw new InvalidOperationException("Invalid retail level or nature.");
        if ((candidate.Met_Level != identitySource.Met_Level &&
             candidate.Met_Level is < 0 or > 100) ||
            (candidate.Met_Location != identitySource.Met_Location &&
             candidate.Met_Location is < 0 or > ushort.MaxValue) ||
            (candidate.Ball != identitySource.Ball &&
             candidate.Ball is < 0 or > ushort.MaxValue) ||
            candidate.Ball > source.MaxBallID)
            throw new InvalidOperationException("Invalid retail met level, met location or Poké Ball.");
        int[] ivs = [candidate.IV_HP, candidate.IV_ATK, candidate.IV_DEF,
                     candidate.IV_SPA, candidate.IV_SPD, candidate.IV_SPE];
        int[] evs = [candidate.EV_HP, candidate.EV_ATK, candidate.EV_DEF,
                     candidate.EV_SPA, candidate.EV_SPD, candidate.EV_SPE];
        if (ivs.Any(x => x is < 0 or > 31) ||
            evs.Any(x => x is < 0 or > 252) || evs.Sum() > 510)
            throw new InvalidOperationException("Invalid IV/EV allocation.");
        for (int i = 0; i < 4; i++)
        {
            if (candidate.GetMove(i) > source.MaxMoveID ||
                candidate.GetRelearnMove(i) > source.MaxMoveID)
                throw new InvalidOperationException("Move exceeds original BDSP's supported move range.");
        }
        if (candidate.HeldItem != 0 &&
            (candidate.HeldItem is < 0 or > ushort.MaxValue ||
             !source.HeldItems.Contains((ushort)candidate.HeldItem)))
            throw new InvalidOperationException("Held item is unavailable in original BDSP.");
        if (candidate.Gender != identitySource.Gender)
        {
            int ratio = candidate.PersonalInfo.Gender;
            int gender = candidate.Gender;
            if (gender is < 0 or > 2 ||
                (ratio == 255 && gender != 2) ||
                (ratio == 254 && gender != 1) ||
                (ratio == 0 && gender != 0) ||
                (ratio is > 0 and < 254 && gender == 2))
                throw new InvalidOperationException("Gender is incompatible with this original BD species/form.");
        }
        if (candidate.Ability != identitySource.Ability &&
            !Enumerable.Range(0, Math.Min(3, candidate.PersonalInfo.AbilityCount))
                .Any(i => candidate.PersonalInfo.GetAbilityAtIndex(i) == candidate.Ability))
            throw new InvalidOperationException("Ability is not available for this original BD species/form.");
        for (int i = 0; i < 4; i++)
        {
            int pp = i switch { 0 => candidate.Move1_PP, 1 => candidate.Move2_PP,
                                2 => candidate.Move3_PP, _ => candidate.Move4_PP };
            int ups = i switch { 0 => candidate.Move1_PPUps, 1 => candidate.Move2_PPUps,
                                 2 => candidate.Move3_PPUps, _ => candidate.Move4_PPUps };
            int oldPP = i switch { 0 => identitySource.Move1_PP, 1 => identitySource.Move2_PP,
                                   2 => identitySource.Move3_PP, _ => identitySource.Move4_PP };
            int oldUps = i switch { 0 => identitySource.Move1_PPUps, 1 => identitySource.Move2_PPUps,
                                    2 => identitySource.Move3_PPUps, _ => identitySource.Move4_PPUps };
            if ((pp != oldPP || ups != oldUps || candidate.GetMove(i) != identitySource.GetMove(i)) &&
                (ups is < 0 or > 3 || pp < 0 || pp > candidate.GetMovePP(candidate.GetMove(i), ups)))
                throw new InvalidOperationException($"Move {i + 1} has invalid PP or PP Ups.");
        }
        boxUndo.Clear();
        var staged = candidate.Clone();
        // Keep battle stats consistent when nature, IVs, EVs or other values change.
        // Preserve a fainted Pokémon and proportionally preserve existing damage.
        ushort[] stats = staged.GetStats(staged.PersonalInfo);
        int originalMax = staged.Stat_HPMax;
        int originalCurrent = staged.Stat_HPCurrent;
        staged.Stat_HPMax = stats[0];
        staged.Stat_HPCurrent = originalCurrent == 0 && originalMax > 0
            ? 0
            : originalMax > 0
                ? Math.Clamp((int)Math.Round((double)originalCurrent * stats[0] / originalMax), 1, stats[0])
                : stats[0];
        staged.Stat_ATK = stats[1];
        staged.Stat_DEF = stats[2];
        staged.Stat_SPE = stats[3];
        staged.Stat_SPA = stats[4];
        staged.Stat_SPD = stats[5];
        staged.Stat_Level = staged.CurrentLevel;
        staged.RefreshChecksum();
        if (staged.Data.AsSpan().SequenceEqual(original.Data))
            drafts.Remove(slot);
        else
            drafts[slot] = staged;
    }

    /// <summary>Only forms present in the original BDSP personal table are offered.</summary>
    public byte[] GetRetailForms(PokemonSlot slot)
    {
        var pk = GetCurrent(slot);
        if (pk.Species == 0) return [];
        int count = Math.Clamp((int)PersonalTable.BDSP.GetFormEntry(pk.Species, 0).FormCount, 1, 255);
        return Enumerable.Range(0, count).Select(i => (byte)i)
            .Where(form => PersonalTable.BDSP.IsPresentInGame(pk.Species, form)).ToArray();
    }

    /// <summary>Apply a reviewed alternate form, normalising incompatible
    /// gender/ability and recalculating battle stats. No encounter legality
    /// is asserted just because the form exists in the personal table.</summary>
    public void SetPokemonForm(PokemonSlot slot, byte form)
    {
        if (!CanExport)
            throw new InvalidOperationException("This original BD revision is browse-only.");
        var pk = GetCurrent(slot);
        if (!SupportedInRetail(pk) || !GetRetailForms(slot).Contains(form))
            throw new InvalidOperationException("That Pokémon form is not present in original Brilliant Diamond.");
        if (pk.Form == form) return;
        pk.Form = form;
        int genderRatio = pk.PersonalInfo.Gender;
        if (genderRatio == 255) pk.Gender = 2;
        else if (genderRatio == 254) pk.Gender = 1;
        else if (genderRatio == 0 || pk.Gender == 2) pk.Gender = 0;
        if (!Enumerable.Range(0, Math.Min(3, pk.PersonalInfo.AbilityCount))
            .Any(i => pk.PersonalInfo.GetAbilityAtIndex(i) == pk.Ability))
            pk.RefreshAbility(0);

        ushort[] stats = pk.GetStats(pk.PersonalInfo);
        int oldMax = pk.Stat_HPMax;
        int oldHP = pk.Stat_HPCurrent;
        pk.Stat_HPMax = stats[0];
        pk.Stat_HPCurrent = oldMax <= 0 ? stats[0] : oldHP == 0 ? 0 :
            Math.Clamp((int)Math.Round((double)oldHP * stats[0] / oldMax), 1, stats[0]);
        pk.Stat_ATK = stats[1];
        pk.Stat_DEF = stats[2];
        pk.Stat_SPE = stats[3];
        pk.Stat_SPA = stats[4];
        pk.Stat_SPD = stats[5];
        pk.Stat_Level = pk.CurrentLevel;
        pk.RefreshChecksum();
        boxUndo.Clear();
        managedSlots.Add(slot);
        drafts[slot] = pk;
    }

    /// <summary>Return the original BD abilities for the requested *target*
    /// form. Never present the previous form's ability list as valid for an
    /// alternate form, even when those forms share a species ID.</summary>
    public (int Slot, int Ability)[] GetRetailAbilitySlots(PokemonSlot slot, byte form)
    {
        ValidateSlot(slot);
        var pokemon = GetCurrent(slot);
        if (pokemon.Species == 0 || !GetRetailForms(slot).Contains(form))
            return [];
        var info = PersonalTable.BDSP.GetFormEntry(pokemon.Species, form);
        return Enumerable.Range(0, Math.Min(3, info.AbilityCount))
            .Select(i => (Slot: i, Ability: info.GetAbilityAtIndex(i))).ToArray();
    }

    /// <summary>Atomic multi-field Pokémon preview: invalid form, ability or PID
    /// operations roll back all staged fields and restore management undo.
    /// A selected ability slot is applied AFTER changing forms, so the target
    /// personal table is used rather than the previous form's ability list.</summary>
    public void ApplyPokemonEdit(PokemonSlot slot, PB8 candidate, byte form, bool shiny,
        int requestedAbilitySlot = -1)
    {
        if (!CanExport)
            throw new InvalidOperationException("This original BD revision is browse-only.");
        // An unchanged Apply is not a new edit. Do not clear the unrelated
        // PC management Undo stack just because the user opened an editor
        // and accepted the existing values without changing a single field.
        var before = GetCurrent(slot);
        if (candidate is not null && requestedAbilitySlot == -1 &&
            before.Form == form && before.IsShiny == shiny &&
            candidate.GetType() == typeof(PB8) &&
            candidate.Data.AsSpan().SequenceEqual(before.Data))
            return;
        var wasDrafted = drafts.TryGetValue(slot, out var existing);
        var oldDraft = wasDrafted ? existing!.Clone() : null;
        bool oldManaged = managedSlots.Contains(slot);
        var oldUndo = boxUndo.ToArray();
        try
        {
            StorePokemon(slot, candidate);
            SetPokemonForm(slot, form);
            if (requestedAbilitySlot != -1)
            {
                if (!GetRetailAbilitySlots(slot, form)
                    .Any(choice => choice.Slot == requestedAbilitySlot))
                    throw new InvalidOperationException(
                        "The selected ability slot is unavailable for this original BD form.");
                var targetFormPokemon = GetCurrent(slot);
                targetFormPokemon.RefreshAbility(requestedAbilitySlot);
                // Validate and stage through the existing guarded PB8 path.
                StorePokemon(slot, targetFormPokemon);
            }
            SetPokemonShiny(slot, shiny);
        }
        catch
        {
            if (wasDrafted && oldDraft is not null) drafts[slot] = oldDraft;
            else drafts.Remove(slot);
            if (oldManaged) managedSlots.Add(slot);
            else managedSlots.Remove(slot);
            boxUndo.Clear();
            for (int i = oldUndo.Length - 1; i >= 0; i--)
                boxUndo.Push(oldUndo[i]);
            throw;
        }
    }

    /// <summary>Toggle shininess through PKHeX's native PID operation.
    /// A PID change is staged as an explicitly reviewed retail identity edit.</summary>
    public void SetPokemonShiny(PokemonSlot slot, bool shiny)
    {
        if (!CanExport)
            throw new InvalidOperationException("This BD revision is browse-only.");
        var pk = GetCurrent(slot);
        if (!SupportedInRetail(pk))
            throw new InvalidOperationException("Only original BD-compatible species/forms can be made shiny.");
        if (pk.IsShiny == shiny) return;
        pk.SetIsShiny(shiny);
        if (pk.IsShiny != shiny)
            throw new InvalidOperationException("Could not generate the requested shiny state.");
        pk.RefreshChecksum();
        boxUndo.Clear();
        managedSlots.Add(slot);
        drafts[slot] = pk;
    }

    /// <summary>Read-only PKHeX encounter legality results, distinct from
    /// base-game species/form support. Analysis never changes a preview.</summary>
    public string GetLegalityReport(PokemonSlot slot)
    {
        var pk = GetCurrent(slot);
        if (pk.Species == 0) return "This Pokémon slot is empty.";
        if (!SupportedInRetail(pk))
            return "This species/form is unavailable in original Brilliant Diamond.";
        try
        {
            var result = new LegalityAnalysis(pk, source.Personal);
            string status = !result.Parsed
                ? "Legality analysis did not complete."
                : result.Valid ? "PKHeX checks currently report VALID." :
                                 "PKHeX checks have identified legality concerns.";
            var issues = result.Results.Where(x => !x.Valid)
                .Select(x => x.Comment).Distinct().Take(12).ToArray();
            return status + (issues.Length == 0 ? "\nNo specific invalid checks were reported." :
                "\n" + string.Join("\n", issues)) +
                "\n\nA passed check is not a guarantee that a modified Pokémon is obtainable or safe in-game.";
        }
        catch (Exception ex)
        {
            return "Legality analysis could not complete: " + ex.Message +
                "\nOriginal BD species/form support does not establish encounter legality.";
        }
    }

    // Swapping two populated PC slots preserves party metadata and avoids
    // the special empty-slot serialization rules of the BDSP save format.
    private readonly Stack<(Dictionary<PokemonSlot, PB8> Drafts,
        HashSet<PokemonSlot> Created, HashSet<PokemonSlot> Managed)> boxUndo = new();
    public bool CanUndoBoxSwap => boxUndo.Count > 0;

    private void SaveManagementSnapshot()
    {
        boxUndo.Push((drafts.ToDictionary(x => x.Key, x => x.Value.Clone()),
            new HashSet<PokemonSlot>(createdSlots),
            new HashSet<PokemonSlot>(managedSlots)));
    }

    private void StageManaged(PokemonSlot slot, PB8 pokemon, bool created)
    {
        var pk = pokemon.Clone();
        if (pk.Species != 0)
        {
            // Original BD stores party-format PB8 records in PC boxes. A box
            // Pokémon may lack populated party battle stats, and PKHeX's
            // SetPartySlotAtIndex automatically resets them when imported into
            // the Party. Normalise the draft *before* save verification so the
            // expected bytes match the real retail Party serialisation.
            if (slot.IsParty && !pk.PartyStatsPresent)
                pk.ResetPartyStats();
            pk.RefreshChecksum();
        }
        drafts[slot] = pk;
        managedSlots.Add(slot);
        if (created && pk.Species != 0) createdSlots.Add(slot);
        else createdSlots.Remove(slot);
    }

    private void ValidatePartyState()
    {
        bool seenEmpty = false;
        int count = 0;
        for (int i = 0; i < 6; i++)
        {
            bool occupied = GetCurrent(new PokemonSlot(true, 0, i)).Species != 0;
            if (!occupied) seenEmpty = true;
            else if (seenEmpty) throw new InvalidOperationException("Party Pokémon must occupy consecutive slots.");
            else count++;
        }
        if (count is < 1 or > 6)
            throw new InvalidOperationException("Brilliant Diamond must retain 1–6 party Pokémon.");
    }

    /// <summary>Move or swap native PB8 records between Party and PC slots.
    /// No game-data legality is inferred. Every management action is undoable.</summary>
    public void MovePokemon(PokemonSlot first, PokemonSlot second)
    {
        if (!CanExport)
            throw new InvalidOperationException("This original BD revision is browse-only.");
        ValidateSlot(first);
        ValidateSlot(second);
        if (first == second) return;

        var a = GetCurrent(first);
        var b = GetCurrent(second);
        if (a.Species == 0)
            throw new InvalidOperationException("Select an occupied Pokémon source slot.");
        if (!SupportedInRetail(a) || (b.Species != 0 && !SupportedInRetail(b)))
            throw new InvalidOperationException("Both Pokémon must be supported by original BD.");
        if ((!first.IsParty && source.IsSlotOverwriteProtected(first.Box, first.Slot)) ||
            (!second.IsParty && source.IsSlotOverwriteProtected(second.Box, second.Slot)))
            throw new InvalidOperationException("A protected battle-team PC slot cannot be overwritten.");

        int count = PartyCount;
        if (second.IsParty && b.Species == 0 && (second.Slot != count || count >= 6))
            throw new InvalidOperationException("A new Party member must go into the next empty Party slot.");
        if (first.IsParty && !second.IsParty && b.Species == 0 && count <= 1)
            throw new InvalidOperationException("The last Party Pokémon cannot be moved to an empty PC slot.");

        var sourceCreated = createdSlots.Contains(first);
        var targetCreated = createdSlots.Contains(second);
        SaveManagementSnapshot();
        try
        {
            if (first.IsParty && b.Species == 0)
            {
                // Capture from the pre-move Party before staging any changes.
                var compact = new List<(PokemonSlot Location, PB8 Pkm, bool Created)>();
                for (int i = first.Slot; i < count - 1; i++)
                {
                    var next = new PokemonSlot(true, 0, i + 1);
                    compact.Add((new PokemonSlot(true, 0, i), GetCurrent(next),
                        createdSlots.Contains(next)));
                }
                compact.Add((new PokemonSlot(true, 0, count - 1), new PB8(), false));
                foreach (var (location, pokemon, isCreated) in compact)
                    StageManaged(location, pokemon, isCreated);
                if (second.IsParty)
                    StageManaged(new PokemonSlot(true, 0, count - 1), a, sourceCreated);
                else
                    StageManaged(second, a, sourceCreated);
            }
            else
            {
                StageManaged(second, a, sourceCreated);
                StageManaged(first, b, targetCreated);
            }

            if (first.IsParty || second.IsParty)
                ValidatePartyState();
            _ = BuildValidatedCopy(); // Reject malformed retail moves before keeping RAM previews.
        }
        catch
        {
            UndoBoxSwap();
            throw;
        }
    }

    /// <summary>Copy an existing Party/PC Pokémon into an empty PC slot.
    /// Copies intentionally retain their source PID/EC; this does not promise
    /// encounter legality, and export should be tested on a disposable save.</summary>
    public void CopyPokemonToEmptyBox(PokemonSlot first, PokemonSlot destination)
    {
        if (!CanExport)
            throw new InvalidOperationException("This BD revision is browse-only.");
        ValidateSlot(first);
        ValidateSlot(destination);
        if (destination.IsParty)
            throw new InvalidOperationException("Copying into the Party is not supported.");
        var pk = GetCurrent(first);
        if (!SupportedInRetail(pk))
            throw new InvalidOperationException("Cannot copy unsupported retail species/forms.");
        if (GetCurrent(destination).Species != 0)
            throw new InvalidOperationException("Copy destinations must be empty PC slots.");
        if (source.IsSlotOverwriteProtected(destination.Box, destination.Slot))
            throw new InvalidOperationException("Cannot copy into a protected battle-team PC slot.");
        SaveManagementSnapshot();
        try
        {
            StageManaged(destination, pk, true);
            _ = BuildValidatedCopy(); // A PC copy must survive the same checks as creation.
        }
        catch
        {
            UndoBoxSwap();
            throw;
        }
    }

    /// <summary>Reversible Trash Can deletion, compacting Party slots when needed.</summary>
    public void DeletePokemon(PokemonSlot slot)
    {
        if (!CanExport)
            throw new InvalidOperationException("This BD revision is browse-only.");
        ValidateSlot(slot);
        if (GetCurrent(slot).Species == 0)
            throw new InvalidOperationException("The selected Pokémon slot is already empty.");
        if (slot.IsParty && PartyCount <= 1)
            throw new InvalidOperationException("The last Party Pokémon cannot be deleted.");
        if (!slot.IsParty && source.IsSlotOverwriteProtected(slot.Box, slot.Slot))
            throw new InvalidOperationException("A protected battle-team PC slot cannot be deleted.");

        var compact = new List<(PokemonSlot Location, PB8 Pkm, bool Created)>();
        if (slot.IsParty)
        {
            int count = PartyCount;
            for (int i = slot.Slot; i < count - 1; i++)
            {
                var next = new PokemonSlot(true, 0, i + 1);
                compact.Add((new PokemonSlot(true, 0, i), GetCurrent(next),
                    createdSlots.Contains(next)));
            }
            compact.Add((new PokemonSlot(true, 0, count - 1), new PB8(), false));
        }

        SaveManagementSnapshot();
        try
        {
            if (slot.IsParty)
            {
                foreach (var (location, pk, wasCreated) in compact)
                    StageManaged(location, pk, wasCreated);
                ValidatePartyState();
            }
            else
                StageManaged(slot, new PB8(), false);
            _ = BuildValidatedCopy(); // Roll back rather than retaining a broken deletion preview.
        }
        catch
        {
            UndoBoxSwap();
            throw;
        }
    }

    /// <summary>Sort only one native retail PC box, preserving all Pokémon
    /// records and refusing changes to battle-team-protected slots.</summary>
    public int SortBox(int box, PokemonBoxSortOrder order)
    {
        if (!CanExport)
            throw new InvalidOperationException("This BD revision is browse-only.");
        if (box < 0 || box >= source.BoxCount)
            throw new ArgumentOutOfRangeException(nameof(box));
        var current = Enumerable.Range(0, source.BoxSlotCount)
            .Select(i =>
            {
                var slot = new PokemonSlot(false, box, i);
                return (Slot: slot, Pokemon: GetCurrent(slot), Created: createdSlots.Contains(slot));
            }).ToArray();
        var occupied = current.Where(x => x.Pokemon.Species != 0).ToArray();
        if (occupied.Any(x => !SupportedInRetail(x.Pokemon)))
            throw new InvalidOperationException("Cannot sort a PC box containing unavailable retail species/forms.");

        var ordered = order switch
        {
            PokemonBoxSortOrder.Alphabetical => occupied
                .OrderBy(x => PokemonText.Species(x.Pokemon.Species), StringComparer.OrdinalIgnoreCase).ToArray(),
            PokemonBoxSortOrder.PokedexNumber => occupied
                .OrderBy(x => x.Pokemon.Species).ThenBy(x => x.Pokemon.Form).ToArray(),
            PokemonBoxSortOrder.RecentlyMet => occupied
                .OrderByDescending(x => x.Pokemon.Met_Year)
                .ThenByDescending(x => x.Pokemon.Met_Month)
                .ThenByDescending(x => x.Pokemon.Met_Day).ToArray(),
            _ => throw new ArgumentOutOfRangeException(nameof(order)),
        };

        var planned = new List<(PokemonSlot Slot, PB8 Pokemon, bool Created)>();
        for (int i = 0; i < current.Length; i++)
        {
            var desired = i < ordered.Length ? ordered[i] :
                (Slot: current[i].Slot, Pokemon: new PB8(), Created: false);
            var before = current[i];
            if (before.Pokemon.Species == 0 && desired.Pokemon.Species == 0)
                continue;
            if (before.Pokemon.Data.AsSpan().SequenceEqual(desired.Pokemon.Data) &&
                before.Created == desired.Created)
                continue;
            if (source.IsSlotOverwriteProtected(before.Slot.Box, before.Slot.Slot))
                throw new InvalidOperationException("Sorting would overwrite a protected battle-team slot.");
            planned.Add((before.Slot, desired.Pokemon, desired.Created));
        }
        if (planned.Count == 0) return 0;
        SaveManagementSnapshot();
        try
        {
            foreach (var (slot, pk, wasCreated) in planned)
                StageManaged(slot, pk, wasCreated);
            // Match other native BD PC management operations: only retain
            // a sort after its complete save has passed round-trip checks.
            _ = BuildValidatedCopy();
        }
        catch
        {
            UndoBoxSwap();
            throw;
        }
        return planned.Count;
    }

    /// <summary>
    /// Move selected original-BD Party/PC Pokémon as one reversible operation.
    /// Occupied, unselected PC destinations are never overwritten. A batch
    /// never silently removes the final Party Pokémon.
    /// </summary>
    public void MovePokemonBatch(IEnumerable<PokemonSlot> sources, PokemonSlot dropTarget)
    {
        if (!CanExport)
            throw new InvalidOperationException("This original BD revision is browse-only.");
        if (sources is null) throw new ArgumentNullException(nameof(sources));
        var selected = sources.Distinct()
            .OrderBy(slot => slot.IsParty ? 0 : 1)
            .ThenBy(slot => slot.Box).ThenBy(slot => slot.Slot).ToArray();
        if (selected.Length is 0 || selected.Length > source.BoxSlotCount)
            throw new InvalidOperationException("Select between 1 and one PC box of Pokémon.");
        ValidateSlot(dropTarget);
        foreach (var slot in selected) ValidateSlot(slot);
        var pokemon = selected.Select(GetCurrent).ToArray();
        if (pokemon.Any(pk => !SupportedInRetail(pk)))
            throw new InvalidOperationException("Selected slots must contain compatible retail Pokémon.");
        var selectedSet = selected.ToHashSet();
        foreach (var slot in selected)
            if (!slot.IsParty && source.IsSlotOverwriteProtected(slot.Box, slot.Slot))
                throw new InvalidOperationException("Protected battle-team PC Pokémon cannot be moved.");

        int originalPartyCount = PartyCount;
        int partySources = selected.Count(slot => slot.IsParty);
        if (originalPartyCount - partySources < 1)
            throw new InvalidOperationException("At least one Pokémon must remain in the Party.");

        PokemonSlot[] destinations;
        if (dropTarget.IsParty)
        {
            if (partySources != 0 || dropTarget.Slot != originalPartyCount ||
                originalPartyCount + selected.Length > 6)
                throw new InvalidOperationException(
                    "A selected PC group must fit after the last occupied Party slot.");
            destinations = Enumerable.Range(originalPartyCount, selected.Length)
                .Select(i => new PokemonSlot(true, 0, i)).ToArray();
        }
        else
        {
            destinations = Enumerable.Range(0, source.BoxSlotCount)
                .Select(i => new PokemonSlot(false, dropTarget.Box,
                    (dropTarget.Slot + i) % source.BoxSlotCount))
                .Where(slot => !source.IsSlotOverwriteProtected(slot.Box, slot.Slot) &&
                    (selectedSet.Contains(slot) || GetCurrent(slot).Species == 0))
                .Take(selected.Length).ToArray();
            if (destinations.Length != selected.Length)
                throw new InvalidOperationException(
                    "The target box has too few unprotected empty slots for this group.");
        }

        // Capture everything before staging. Destinations may overlap selected
        // sources in the same box, so reading them after clearing is unsafe.
        var wasCreated = selected.Select(createdSlots.Contains).ToArray();
        var remainingParty = Enumerable.Range(0, originalPartyCount)
            .Select(i => new PokemonSlot(true, 0, i))
            .Where(slot => !selectedSet.Contains(slot))
            .Select(slot => (Pokemon: GetCurrent(slot), Created: createdSlots.Contains(slot)))
            .ToList();
        if (dropTarget.IsParty)
            for (int i = 0; i < selected.Length; i++)
                remainingParty.Add((pokemon[i], wasCreated[i]));

        SaveManagementSnapshot();
        try
        {
            if (partySources != 0 || dropTarget.IsParty)
            {
                int writeCount = Math.Max(originalPartyCount, remainingParty.Count);
                for (int i = 0; i < writeCount; i++)
                {
                    var slot = new PokemonSlot(true, 0, i);
                    if (i < remainingParty.Count)
                        StageManaged(slot, remainingParty[i].Pokemon, remainingParty[i].Created);
                    else
                        StageManaged(slot, new PB8(), false);
                }
            }
            foreach (var slot in selected.Where(slot => !slot.IsParty))
                StageManaged(slot, new PB8(), false);
            for (int i = 0; i < selected.Length; i++)
                StageManaged(destinations[i], pokemon[i], wasCreated[i]);

            if (partySources != 0 || dropTarget.IsParty) ValidatePartyState();
            _ = BuildValidatedCopy(); // Reject malformed native BD layout now.
        }
        catch
        {
            UndoBoxSwap();
            throw;
        }
    }

    /// <summary>
    /// Remove several Party/PC Pokémon as one undoable Trash Can operation.
    /// The original imported save is never changed, and Party survivors remain
    /// contiguous even when several members were selected.
    /// </summary>
    public void DeletePokemonBatch(IEnumerable<PokemonSlot> sources)
    {
        if (!CanExport)
            throw new InvalidOperationException("This original BD revision is browse-only.");
        if (sources is null) throw new ArgumentNullException(nameof(sources));
        var selected = sources.Distinct()
            .OrderBy(slot => slot.IsParty ? 0 : 1)
            .ThenBy(slot => slot.Box).ThenBy(slot => slot.Slot).ToArray();
        if (selected.Length is 0 || selected.Length > source.BoxSlotCount)
            throw new InvalidOperationException("Select between 1 and one PC box of Pokémon.");
        foreach (var slot in selected)
        {
            ValidateSlot(slot);
            if (GetCurrent(slot).Species == 0)
                throw new InvalidOperationException("A selected Pokémon slot is empty.");
            if (!slot.IsParty && source.IsSlotOverwriteProtected(slot.Box, slot.Slot))
                throw new InvalidOperationException("A protected battle-team slot cannot be deleted.");
        }
        var selectedSet = selected.ToHashSet();
        int originalPartyCount = PartyCount;
        int partySources = selected.Count(slot => slot.IsParty);
        if (originalPartyCount - partySources < 1)
            throw new InvalidOperationException("The last Party Pokémon cannot be deleted.");
        var remainingParty = Enumerable.Range(0, originalPartyCount)
            .Select(i => new PokemonSlot(true, 0, i))
            .Where(slot => !selectedSet.Contains(slot))
            .Select(slot => (Pokemon: GetCurrent(slot), Created: createdSlots.Contains(slot)))
            .ToArray();
        SaveManagementSnapshot();
        try
        {
            if (partySources > 0)
                for (int i = 0; i < originalPartyCount; i++)
                {
                    var slot = new PokemonSlot(true, 0, i);
                    if (i < remainingParty.Length)
                        StageManaged(slot, remainingParty[i].Pokemon, remainingParty[i].Created);
                    else
                        StageManaged(slot, new PB8(), false);
                }
            foreach (var slot in selected.Where(slot => !slot.IsParty))
                StageManaged(slot, new PB8(), false);
            if (partySources > 0) ValidatePartyState();
            _ = BuildValidatedCopy();
        }
        catch
        {
            UndoBoxSwap();
            throw;
        }
    }

    public void MoveOrSwapBoxSlots(PokemonSlot first, PokemonSlot second)
    {
        if (first.IsParty || second.IsParty)
            throw new InvalidOperationException("Use Party movement for Party slots.");
        MovePokemon(first, second);
    }

    // Backwards-compatible test API.
    public void SwapOccupiedBoxSlots(PokemonSlot first, PokemonSlot second) =>
        MoveOrSwapBoxSlots(first, second);

    public bool UndoBoxSwap()
    {
        if (boxUndo.Count == 0) return false;
        var snapshot = boxUndo.Pop();
        drafts.Clear();
        createdSlots.Clear();
        managedSlots.Clear();
        foreach (var (slot, pokemon) in snapshot.Drafts)
            drafts[slot] = pokemon.Clone();
        foreach (var slot in snapshot.Created)
            createdSlots.Add(slot);
        foreach (var slot in snapshot.Managed)
            managedSlots.Add(slot);
        return true;
    }

    /// <summary>
    /// Drop one ordinary Pokémon editor preview, without discarding trainer,
    /// Bag, Pokédex, or other Pokémon drafts. A management-created, moved, or
    /// copied slot must be restored via Undo/Discard All as a *group*, because
    /// reverting it alone could duplicate a Pokémon or corrupt Party order.
    /// </summary>
    public bool DiscardPokemonPreview(PokemonSlot slot)
    {
        if (!CanExport)
            throw new InvalidOperationException("This original BD revision is browse-only.");
        ValidateSlot(slot);
        // Also check undo snapshots, since a slot could have been managed
        // earlier and later restored to its original location. Discarding it
        // alone must never split a grouped Party/PC operation.
        if (createdSlots.Contains(slot) || managedSlots.Contains(slot) ||
            boxUndo.Any(snapshot => snapshot.Created.Contains(slot) ||
                                    snapshot.Managed.Contains(slot)))
            throw new InvalidOperationException(
                "This Pokémon was created or moved as part of a management action. " +
                "Use Undo to restore the whole action, or Discard All to reset the save previews.");
        if (!drafts.Remove(slot))
            return false;
        // Preserve unrelated Move/Copy/Delete/Creation Undo operations, but
        // remove this editor-only draft from their saved snapshots. Without
        // this, Undo can accidentally resurrect a discarded Pokémon edit.
        foreach (var snapshot in boxUndo)
            snapshot.Drafts.Remove(slot);
        return true;
    }

    public void DiscardAll()
    {
        drafts.Clear(); boxUndo.Clear(); createdSlots.Clear(); managedSlots.Clear();
        boxNameDrafts.Clear(); wallpaperDrafts.Clear(); itemDrafts.Clear(); dexDrafts.Clear();
        moneyDraft = null;
        trainerDraft = null;
    }

    public byte[] BuildValidatedCopy()
    {
        if (!CanExport || TotalDraftCount == 0)
            throw new InvalidOperationException("No validated edits are ready for export.");
        if (!source.ChecksumsValid)
            throw new InvalidOperationException("Original checksum changed or became invalid.");
        if (!source.Data.AsSpan().SequenceEqual(sourceBytesOnOpen))
            throw new InvalidOperationException("The imported save changed outside this Spearow session. Reopen the original save rather than exporting unreviewed changes.");

        var original = (byte[])sourceBytesOnOpen.Clone();
        var copy = new SAV8BS((byte[])original.Clone());
        var allowedRanges = new List<(int Start, int End)>
        {
            (SaveUtil.SIZE_G8BDSP - 16, SaveUtil.SIZE_G8BDSP)
        };
        bool partyEdited = drafts.Keys.Any(x => x.IsParty);
        int partyCount = PartyCount;
        if (partyEdited)
        {
            ValidatePartyState();
            int countOffset = copy.PartyInfo.Offset + 6 * copy.SIZE_BOXSLOT;
            allowedRanges.Add((countOffset, countOffset + 1));
        }

        foreach (var (slot, pk) in drafts.OrderBy(x => x.Key.IsParty ? 0 : 1)
                                         .ThenBy(x => x.Key.Box).ThenBy(x => x.Key.Slot))
        {
            if (pk.Species != 0 && !SupportedInRetail(pk))
                throw new InvalidOperationException($"{slot.Description}: species/form is incompatible.");
            // Identity changes are only permitted for slots visited by the explicit
            // management operations or the native PC creation path.
            var current = GetOriginal(slot);
            bool sameIdentity = pk.Species == current.Species && pk.Form == current.Form &&
                pk.PID == current.PID && pk.EncryptionConstant == current.EncryptionConstant;
            if (!sameIdentity && !managedSlots.Contains(slot) && !createdSlots.Contains(slot))
                throw new InvalidOperationException("Unreviewed Pokémon identity change blocked.");
            int offset = slot.IsParty ? copy.GetPartyOffset(slot.Slot)
                                      : copy.GetBoxSlotOffset(slot.Box, slot.Slot);
            int end = checked(offset + copy.SIZE_BOXSLOT);
            if (offset < 0 || end > original.Length)
                throw new InvalidOperationException("Edited slot lies outside the save.");
            allowedRanges.Add((offset, end));

            var safePK = pk.Clone();
            safePK.RefreshChecksum();
            if (slot.IsParty)
                copy.SetPartySlotAtIndex(safePK, slot.Slot, PKMImportSetting.Skip, PKMImportSetting.Skip);
            else
                copy.SetBoxSlotAtIndex(safePK, slot.Box, slot.Slot, PKMImportSetting.Skip, PKMImportSetting.Skip);
        }

        if (partyEdited)
            copy.PartyInfo.PartyCount = partyCount;

        // Metadata changes are written ONLY to the cloned save, with explicit
        // per-field byte ranges validated against the untouched imported bytes.
        if (trainerDraft is TrainerPreview trainer)
        {
            var existing = OriginalTrainer;
            int status = copy.MyStatus.Offset;
            int played = copy.Played.Offset;
            if (trainer.Name != existing.Name)
            {
                allowedRanges.Add((status, status + 0x1A));
                copy.MyStatus.OT = trainer.Name;
            }
            if (trainer.TID != existing.TID)
            {
                allowedRanges.Add((status + 0x1C, status + 0x1E));
                copy.MyStatus.TID16 = trainer.TID;
            }
            if (trainer.SID != existing.SID)
            {
                allowedRanges.Add((status + 0x1E, status + 0x20));
                copy.MyStatus.SID16 = trainer.SID;
            }
            if (trainer.Male != existing.Male)
            {
                allowedRanges.Add((status + 0x24, status + 0x25));
                copy.MyStatus.Male = trainer.Male;
            }
            if (trainer.Badges != existing.Badges)
            {
                allowedRanges.Add((status + 0x29, status + 0x2A));
                copy.MyStatus.BadgeCount = trainer.Badges;
            }
            if (trainer.Hours != existing.Hours)
            {
                allowedRanges.Add((played, played + 2));
                copy.Played.PlayedHours = trainer.Hours;
            }
            if (trainer.Minutes != existing.Minutes)
            {
                allowedRanges.Add((played + 2, played + 3));
                copy.Played.PlayedMinutes = trainer.Minutes;
            }
            if (trainer.Seconds != existing.Seconds)
            {
                allowedRanges.Add((played + 3, played + 4));
                copy.Played.PlayedSeconds = trainer.Seconds;
            }
        }
        if (moneyDraft is uint money)
        {
            allowedRanges.Add((copy.MyStatus.Offset + 0x20, copy.MyStatus.Offset + 0x24));
            copy.MyStatus.Money = money;
        }
        foreach (var (box, name) in boxNameDrafts)
        {
            int offset = copy.BoxLayout.Offset + (0x22 * box);
            allowedRanges.Add((offset, offset + 0x22));
            copy.SetBoxName(box, name);
        }
        foreach (var (box, wallpaper) in wallpaperDrafts)
        {
            int offset = copy.BoxLayout.GetBoxWallpaperOffset(box);
            allowedRanges.Add((offset, offset + 1));
            copy.SetBoxWallpaper(box, wallpaper);
        }
        foreach (var (itemId, qty) in itemDrafts)
        {
            int offset = InventoryPouch8b.GetItemOffset(itemId, copy.Items.Offset);
            allowedRanges.Add((offset, offset + InventoryItem8b.SIZE));
            copy.Items.SetItemQuantity(itemId, qty);
        }
        foreach (var (species, state) in dexDrafts)
        {
            int offset = copy.Zukan.PokeDex + ((species - 1) * sizeof(int));
            allowedRanges.Add((offset, offset + sizeof(int)));
            copy.Zukan.SetState(species, state);
        }

        byte[] output = copy.Write();
        if (output.Length != original.Length)
            throw new InvalidOperationException("Export changed the save length.");
        for (int i = 0; i < original.Length; i++)
        {
            if (original[i] == output[i]) continue;
            if (!allowedRanges.Any(r => i >= r.Start && i < r.End))
                throw new InvalidOperationException($"Unexpected change outside approved Pokémon slots at 0x{i:X}.");
        }

        var reloaded = SaveUtil.GetVariantSAV((byte[])output.Clone());
        if (reloaded is not SAV8BS verified || verified is SAV8BSLuminescent ||
            SaveExportNaming.ForParsedSave(verified) != SaveExportNaming.ForParsedSave(source) ||
            !verified.ChecksumsValid)
            throw new InvalidOperationException("Export failed format, game-profile or MD5 validation.");
        foreach (var (slot, expected) in drafts)
        {
            var actual = slot.IsParty ? verified.GetPartySlotAtIndex(slot.Slot)
                                      : verified.GetBoxSlotAtIndex(slot.Box, slot.Slot);
            if (expected.Species == 0 ? actual.Species != 0 :
                !actual.Data.AsSpan().SequenceEqual(expected.Data))
                throw new InvalidOperationException($"Export round-trip failed for {slot.Description}.");
        }
        if (partyEdited && verified.PartyCount != partyCount)
            throw new InvalidOperationException("Party count failed the export round-trip.");
        if (trainerDraft is TrainerPreview expectedTrainer)
        {
            var status = verified.MyStatus;
            var played = verified.Played;
            if (status.OT != expectedTrainer.Name || status.TID16 != expectedTrainer.TID ||
                status.SID16 != expectedTrainer.SID || status.Male != expectedTrainer.Male ||
                status.BadgeCount != expectedTrainer.Badges ||
                played.PlayedHours != expectedTrainer.Hours ||
                played.PlayedMinutes != expectedTrainer.Minutes ||
                played.PlayedSeconds != expectedTrainer.Seconds)
                throw new InvalidOperationException("Trainer profile failed the export round-trip.");
        }
        if (moneyDraft.HasValue && verified.MyStatus.Money != moneyDraft.Value)
            throw new InvalidOperationException("Trainer money failed the export round-trip.");
        foreach (var (box, name) in boxNameDrafts)
            if (verified.GetBoxName(box) != name)
                throw new InvalidOperationException("Box name failed the export round-trip.");
        foreach (var (box, wallpaper) in wallpaperDrafts)
            if (verified.GetBoxWallpaper(box) != wallpaper)
                throw new InvalidOperationException("Box wallpaper failed the export round-trip.");
        foreach (var (itemId, qty) in itemDrafts)
            if (verified.Items.GetItemQuantity(itemId) != qty)
                throw new InvalidOperationException("Item quantity failed the export round-trip.");
        foreach (var (species, state) in dexDrafts)
            if (verified.Zukan.GetState(species) != state)
                throw new InvalidOperationException("Pokédex state failed the export round-trip.");
        if (!source.Data.AsSpan().SequenceEqual(original))
            throw new InvalidOperationException("Imported save was unexpectedly modified.");
        return output;
    }
}
