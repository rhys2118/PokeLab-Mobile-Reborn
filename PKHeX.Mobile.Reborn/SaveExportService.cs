using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Builds a NEW Luminescent Platinum save from the RAM previews. The input SaveFile and
/// original on-disk document are never modified. Export remains experimental until the
/// resulting file is independently tested in Luminescent Platinum 2.2F.
/// </summary>
public static class SaveExportService
{
    private const int HashLength = 16;
    private const int HashOffset = SaveUtil.SIZE_G8BDSP - HashLength; // PKLumiHex's inherited BDSP MD5 field.

    public sealed record ValidatedExport(byte[] Bytes, int EditedSlots, bool OriginalChecksumValid);

    public static ValidatedExport BuildValidatedCopy(PokemonPreviewSession session)
    {
        if (session.TotalDraftCount == 0)
            throw new InvalidOperationException("Make at least one preview change before exporting.");

        var source = session.Save;
        byte[] untouched = (byte[])source.Data.Clone();
        if (untouched.Length != SaveUtil.SIZE_G8BDSPLUMI_3)
            throw new InvalidOperationException("Export is limited to the currently supported Luminescent-sized save (0xEF0A4). Older layouts are read-only.");
        if (HashOffset + HashLength > untouched.Length)
            throw new InvalidOperationException("The save is shorter than the expected checksum field.");

        bool originalChecksumValid = source.ChecksumsValid;
        // Validate *all* unreviewed forms before exporting. Transfers and swaps
        // may relocate existing Pokémon, but must not multiply unusual forms or
        // silently turn a different Pokémon into one. PID+EC identify the original
        // instance while still allowing ordinary nickname, IV, and level edits.
        ValidatePreservedUnreviewedForms(session);
        var copy = new SAV8BSLuminescent((byte[])untouched.Clone());
        var allowed = new List<(int Start, int End)> { (HashOffset, HashOffset + HashLength) };
        var expected = new List<(PokemonSlot Location, PB8LUMI Pokemon)>();

        int partyCount = session.PartyCount;
        bool partyEdited = session.DraftLocations.Any(x => x.IsParty);
        if (partyEdited && partyCount is < 1 or > 6)
            throw new InvalidOperationException("Party must contain 1–6 Pokémon.");
        bool foundEmpty = false;
        for (int i = 0; i < 6; i++)
        {
            var pk = session.GetCurrent(new PokemonSlot(true, 0, i));
            if (pk.Species == 0) foundEmpty = true;
            else if (foundEmpty) throw new InvalidOperationException("Party slots must be contiguous.");
        }
        if (partyEdited)
        {
            int countOffset = copy.PartyInfo.Offset + 6 * copy.SIZE_BOXSLOT;
            allowed.Add((countOffset, countOffset + 1));
        }

        // Use the current intended PartyCount, not the source count, when validating
        // moved/added slots. A party-to-box move also compacts the source party.
        foreach (var location in session.DraftLocations.OrderBy(x => x.IsParty ? 0 : 1).ThenBy(x => x.Slot))
        {
            var pk = session.GetCurrent(location);
            var original = session.GetOriginal(location);
            if (pk.Species != 0)
            {
                // Movement and duplication checks for unreviewed forms run on the
                // whole save, not the original content of this destination slot.
                // Otherwise a perfectly safe party→box move would be rejected.
                if (pk.Species > source.MaxSpeciesID ||
                    !PersonalTable.BDSPLUMI.IsPresentInGame(pk.Species, pk.Form))
                    throw new InvalidOperationException($"{location.Description}: species/form not supported.");
                string? genderWarning = LumiCompatibility.FormGenderWarning(pk.Species, pk.Form, pk.Gender);
                if (genderWarning is not null)
                    throw new InvalidOperationException($"{location.Description}: {genderWarning}");
                if (original.Species == 0 && pk.GetMove(0) == 0)
                    throw new InvalidOperationException($"{location.Description}: choose at least one move for this new Pokémon before exporting.");
                if (pk.Form >= Math.Max(1, (int)PersonalTable.BDSPLUMI.GetFormEntry(pk.Species, 0).FormCount))
                    throw new InvalidOperationException($"{location.Description}: unsupported form {pk.Form}.");
                if (pk.CurrentLevel is < 1 or > 100 || pk.Nature is < 0 or >= 25 || pk.StatNature is < 0 or >= 25)
                    throw new InvalidOperationException($"{location.Description}: invalid level or nature.");
                int[] evs = [pk.EV_HP, pk.EV_ATK, pk.EV_DEF, pk.EV_SPA, pk.EV_SPD, pk.EV_SPE];
                if (evs.Any(ev => ev > 252) || evs.Sum() > 510)
                    throw new InvalidOperationException($"{location.Description}: EVs are out of range.");
                for (int i = 0; i < 4; i++)
                    if (pk.GetMove(i) > source.MaxMoveID)
                        throw new InvalidOperationException($"{location.Description}: move {i + 1} is unsupported.");
                if (pk.Species == original.Species && pk.HeldItem != original.HeldItem &&
                    (pk.HeldItem < 0 || pk.HeldItem > ushort.MaxValue ||
                     !source.HeldItems.Contains((ushort)pk.HeldItem)))
                    throw new InvalidOperationException($"{location.Description}: held item is not supported.");
                if (location.IsParty)
                    UpdatePartyStatsPreservingDamage(pk);
                pk.RefreshChecksum();
            }
            int offset = location.IsParty ? copy.GetPartyOffset(location.Slot) : copy.GetBoxSlotOffset(location.Box, location.Slot);
            int length = copy.SIZE_BOXSLOT;
            if (offset < 0 || offset + length > untouched.Length)
                throw new InvalidOperationException($"{location.Description}: invalid save offset.");
            allowed.Add((offset, offset + length));

            // Leave all trade, Pokédex and received-count side effects disabled.
            if (location.IsParty)
                copy.SetPartySlotAtIndex(pk, location.Slot, PKMImportSetting.Skip, PKMImportSetting.Skip);
            else
                copy.SetBoxSlotAtIndex(pk, location.Box, location.Slot, PKMImportSetting.Skip, PKMImportSetting.Skip);
            expected.Add((location, pk));
        }
        if (partyEdited)
            copy.PartyInfo.PartyCount = partyCount;

        if (session.HasTrainerDraft)
        {
            var next = session.CurrentTrainer;
            if (string.IsNullOrWhiteSpace(next.Name) || next.Name.Length > 12 || next.Name.Any(char.IsControl) ||
                next.Money > MyStatus8b.MAX_MONEY || next.Minutes > 59 || next.Seconds > 59)
                throw new InvalidOperationException("Trainer preview is out of range.");
            var before = session.OriginalTrainer;
            int baseOffset = copy.MyStatus.Offset;
            if (next.Name != before.Name)
            {
                allowed.Add((baseOffset, baseOffset + 0x1A));
                copy.MyStatus.OT = next.Name;
            }
            if (next.TID != before.TID || next.SID != before.SID)
            {
                allowed.Add((baseOffset + 0x1C, baseOffset + 0x20));
                copy.MyStatus.TID16 = next.TID;
                copy.MyStatus.SID16 = next.SID;
            }
            if (next.Money != before.Money)
            {
                allowed.Add((baseOffset + 0x20, baseOffset + 0x24));
                copy.MyStatus.Money = next.Money;
            }
            if (next.Hours != before.Hours || next.Minutes != before.Minutes || next.Seconds != before.Seconds)
            {
                allowed.Add((copy.Played.Offset, copy.Played.Offset + 4));
                copy.Played.PlayedHours = next.Hours;
                copy.Played.PlayedMinutes = next.Minutes;
                copy.Played.PlayedSeconds = next.Seconds;
            }
        }

        // Apply metadata previews ONLY to the cloned save. A byte-level allowlist
        // below rejects changes outside the exact expected structures.
        foreach (var change in session.ItemDrafts)
        {
            ushort id = change.Key;
            int qty = change.Value;
            var pocket = ItemStorage8BDSPLumi.GetInventoryPouch(id);
            if (pocket == InventoryType.None || qty > ItemStorage8BDSPLumi.Instance.GetMax(pocket) || qty < 0)
                throw new InvalidOperationException($"Item #{id} is not legal in this bag pocket.");
            int offset = InventoryPouch8b.GetItemOffset(id, copy.Items.Offset);
            allowed.Add((offset, offset + InventoryItem8b.SIZE));
            copy.Items.SetItemQuantity(id, qty);
        }
        foreach (var change in session.BoxNameDrafts)
        {
            if ((uint)change.Key >= copy.BoxCount || change.Value.Length > 16)
                throw new InvalidOperationException("Invalid box name edit.");
            int offset = copy.BoxLayout.Offset + 0x22 * change.Key;
            allowed.Add((offset, offset + 0x22));
            copy.SetBoxName(change.Key, change.Value);
        }
        foreach (var change in session.WallpaperDrafts)
        {
            if ((uint)change.Key >= copy.BoxCount || change.Value is < 0 or > 31)
                throw new InvalidOperationException("Invalid wallpaper edit.");
            int offset = copy.BoxLayout.GetBoxWallpaperOffset(change.Key);
            allowed.Add((offset, offset + 1));
            copy.SetBoxWallpaper(change.Key, change.Value);
        }
        foreach (var change in session.DexDrafts)
        {
            if (change.Key is 0 or > 1010 || (int)change.Value is < 0 or > 3)
                throw new InvalidOperationException("Invalid Pokédex state edit.");
            int offset = copy.Zukan.PokeDex + ((change.Key - 1) / 2);
            allowed.Add((offset, offset + 1));
            copy.Zukan.SetState(change.Key, change.Value);
        }

        // PKLumiHex's SAV8BS.Write() updates the MD5 at 0xE9818, including the expanded save data.
        // No writes are made to the original SaveFile instance.
        byte[] output = copy.Write();
        if (output.Length != untouched.Length || !copy.ChecksumsValid)
            throw new InvalidOperationException("The exported copy failed the PKLumiHex checksum validation.");
        if (!source.Data.AsSpan().SequenceEqual(untouched))
            throw new InvalidOperationException("The source save unexpectedly changed; export was cancelled.");

        // Refuse unexpected changes (e.g., to trainer data, battle teams, other Pokémon, or metadata).
        for (int i = 0; i < untouched.Length; i++)
        {
            if (untouched[i] == output[i])
                continue;
            if (!allowed.Any(range => i >= range.Start && i < range.End))
                throw new InvalidOperationException($"Export changed unexpected save data at 0x{i:X}. No file was written.");
        }

        var reloaded = SaveUtil.GetVariantSAV((byte[])output.Clone()) as SAV8BSLuminescent;
        if (reloaded is null || !reloaded.ChecksumsValid)
            throw new InvalidOperationException("The exported copy could not be reopened with a valid MD5 checksum.");

        foreach (var (location, desired) in expected)
        {
            var actual = location.IsParty
                ? reloaded.GetPartySlotAtIndex(location.Slot)
                : reloaded.GetBoxSlotAtIndex(location.Box, location.Slot);
            if (actual is not PB8LUMI lumi ||
                (desired.Species == 0 ? lumi.Species != 0 : !lumi.Data.AsSpan().SequenceEqual(desired.Data)))
                throw new InvalidOperationException($"{location.Description}: edited Pokémon did not survive save round-trip validation.");
        }
        if (partyEdited && reloaded.PartyCount != partyCount)
            throw new InvalidOperationException("Party count did not survive reload.");
        if (session.HasTrainerDraft)
        {
            var t = session.CurrentTrainer;
            if (reloaded.MyStatus.OT != t.Name || reloaded.MyStatus.TID16 != t.TID ||
                reloaded.MyStatus.SID16 != t.SID || reloaded.MyStatus.Money != t.Money ||
                reloaded.Played.PlayedHours != t.Hours || reloaded.Played.PlayedMinutes != t.Minutes ||
                reloaded.Played.PlayedSeconds != t.Seconds)
                throw new InvalidOperationException("Trainer edits did not survive reload.");
        }
        foreach (var change in session.ItemDrafts)
            if (reloaded.Items.GetItemQuantity(change.Key) != change.Value)
                throw new InvalidOperationException($"Item #{change.Key} failed round-trip validation.");
        foreach (var change in session.BoxNameDrafts)
            if (reloaded.GetBoxName(change.Key) != change.Value)
                throw new InvalidOperationException($"Box {change.Key + 1} name failed round-trip validation.");
        foreach (var change in session.WallpaperDrafts)
            if (reloaded.GetBoxWallpaper(change.Key) != change.Value)
                throw new InvalidOperationException($"Box {change.Key + 1} wallpaper failed round-trip validation.");
        foreach (var change in session.DexDrafts)
            if (reloaded.Zukan.GetState(change.Key) != change.Value)
                throw new InvalidOperationException($"Pokédex species #{change.Key} failed round-trip validation.");
        return new ValidatedExport(output, expected.Count, originalChecksumValid);
    }

    private static void ValidatePreservedUnreviewedForms(PokemonPreviewSession session)
    {
        // An unreviewed species/form may already exist in a legacy save. Never
        // rewrite it into a new instance merely because its location changed.
        var original = new Dictionary<(ushort Species, byte Form, uint PID, uint EC), int>();
        var edited = new Dictionary<(ushort Species, byte Form, uint PID, uint EC), int>();

        static void Count(PB8LUMI pk, Dictionary<(ushort Species, byte Form, uint PID, uint EC), int> target)
        {
            if (pk.Species == 0 || LumiCompatibility.IsReviewedForm(pk.Species, pk.Form))
                return;
            var id = (pk.Species, pk.Form, pk.PID, pk.EncryptionConstant);
            target.TryGetValue(id, out int amount);
            target[id] = amount + 1;
        }

        for (int i = 0; i < 6; i++)
        {
            var slot = new PokemonSlot(true, 0, i);
            Count(session.GetOriginal(slot), original);
            Count(session.GetCurrent(slot), edited);
        }
        for (int box = 0; box < session.Save.BoxCount; box++)
        for (int i = 0; i < session.Save.BoxSlotCount; i++)
        {
            var slot = new PokemonSlot(false, box, i);
            Count(session.GetOriginal(slot), original);
            Count(session.GetCurrent(slot), edited);
        }
        foreach (var (id, amount) in edited)
        {
            if (original.GetValueOrDefault(id) < amount)
                throw new InvalidOperationException(
                    $"{PokemonText.Species(id.Species)} Form {id.Form} is unverified for 2.2F. " +
                    "It may be moved or edited without changing its original PID, " +
                    "but it cannot be created, duplicated, or changed to a new unverified form. " +
                    "Export cancelled to avoid a possible Ditto or unsupported model.");
        }
    }

    private static void UpdatePartyStatsPreservingDamage(PB8LUMI pk)
    {
        int oldMax = pk.Stat_HPMax;
        int oldCurrent = pk.Stat_HPCurrent;
        ushort[] stats = pk.GetStats(pk.PersonalInfo); // HP, Attack, Defense, Speed, SpA, SpD
        int newMax = stats[0];
        pk.Stat_HPMax = newMax;
        pk.Stat_HPCurrent = oldMax <= 0 ? newMax : oldCurrent == 0 ? 0
            : Math.Clamp(oldCurrent + (newMax - oldMax), 1, newMax);
        pk.Stat_ATK = stats[1];
        pk.Stat_DEF = stats[2];
        pk.Stat_SPE = stats[3];
        pk.Stat_SPA = stats[4];
        pk.Stat_SPD = stats[5];
        pk.Stat_Level = pk.CurrentLevel;
    }
}

// Form compatibility rules bundled with export service to guarantee compilation.
public static class LumiCompatibility
{
    public sealed record FormChoice(byte Value, string Label);

    // Deliberately narrow, version-specific allowlist. Add more only after checking
    // form indices against the game and the current https://luminescent.team/pokedex .
    private static readonly Dictionary<(ushort Species, byte Form), string> Reviewed22 = new()
    {
        [(3, 3)] = "Clone Venusaur",
        [(6, 4)] = "Clone Charizard",
        [(9, 3)] = "Clone Blastoise",
        [(25, 1)] = "Cosplay Pikachu",
        [(25, 2)] = "Rock Star Pikachu",
        [(25, 3)] = "Belle Pikachu",
        [(25, 4)] = "Pop Star Pikachu",
        [(25, 5)] = "Ph.D. Pikachu",
        [(25, 6)] = "Libre Pikachu",
        [(25, 16)] = "Clone Pikachu",
        [(26, 1)] = "Alolan Raichu",
        [(19, 1)] = "Alolan Rattata",
        [(20, 1)] = "Alolan Raticate",
        [(27, 1)] = "Alolan Sandshrew",
        [(28, 1)] = "Alolan Sandslash",
        [(37, 1)] = "Alolan Vulpix",
        [(38, 1)] = "Alolan Ninetales",
        [(50, 1)] = "Alolan Diglett",
        [(51, 1)] = "Alolan Dugtrio",
        [(52, 1)] = "Alolan Meowth",
        [(52, 2)] = "Galarian Meowth",
        [(53, 1)] = "Alolan Persian",
        [(74, 1)] = "Alolan Geodude",
        [(75, 1)] = "Alolan Graveler",
        [(76, 1)] = "Alolan Golem",
        [(77, 1)] = "Galarian Ponyta",
        [(78, 1)] = "Galarian Rapidash",
        [(79, 1)] = "Galarian Slowpoke",
        [(80, 1)] = "Galarian Slowbro",
        [(83, 1)] = "Galarian Farfetch’d",
        [(88, 1)] = "Alolan Grimer",
        [(89, 1)] = "Alolan Muk",
        [(94, 3)] = "Stitched Gengar",
        [(95, 1)] = "Crystal Onix",
        [(103, 1)] = "Alolan Exeggutor",
        [(105, 1)] = "Alolan Marowak",
        [(110, 1)] = "Galarian Weezing",
        [(122, 1)] = "Galarian Mr. Mime",
        [(133, 1)] = "Partner Eevee",
        [(133, 3)] = "Bandana Partner Eevee",
        [(150, 3)] = "Mk II Armored Mewtwo",
        [(150, 4)] = "Mk I Armored Mewtwo",
        [(172, 1)] = "Spiky-Eared Pichu",
        // Regional forms: Team Lumi 2.2F PersonalTable valid_flag=1, verified
        // against the bundled BDSPLUMI form index, species, presence bit and types.
        // Source revision 0f60f128e28c8c365bdec025cbe18d8d39d9ba06 (gamedata2.0).
        [(58, 1)] = "Hisuian Growlithe",
        [(59, 1)] = "Hisuian Arcanine",
        [(100, 1)] = "Hisuian Voltorb",
        [(101, 1)] = "Hisuian Electrode",
        [(157, 1)] = "Hisuian Typhlosion",
        [(199, 1)] = "Galarian Slowking",
        [(211, 1)] = "Hisuian Qwilfish",
        [(215, 1)] = "Hisuian Sneasel",
        [(222, 1)] = "Galarian Corsola",
        [(263, 1)] = "Galarian Zigzagoon",
        [(264, 1)] = "Galarian Linoone",
        // Additional alternate forms listed by Team Lumi's 2.2F Pokédex.
        // Form indexes are the actual in-save indexes, not UI picker indexes.
        [(386, 1)] = "Deoxys Attack Forme",
        [(386, 2)] = "Deoxys Defense Forme",
        [(386, 3)] = "Deoxys Speed Forme",
        [(412, 1)] = "Burmy Sandy Cloak",
        [(412, 2)] = "Burmy Trash Cloak",
        [(413, 1)] = "Wormadam Sandy Cloak",
        [(413, 2)] = "Wormadam Trash Cloak",
        [(422, 1)] = "Shellos East Sea",
        [(423, 1)] = "Gastrodon East Sea",
        [(479, 1)] = "Heat Rotom",
        [(479, 2)] = "Wash Rotom",
        [(479, 3)] = "Frost Rotom",
        [(479, 4)] = "Fan Rotom",
        [(479, 5)] = "Mow Rotom",
        [(487, 1)] = "Giratina Origin Forme",
        [(492, 1)] = "Shaymin Sky Forme",
    };

    public static bool IsReviewedForm(ushort species, byte form) =>
        form == 0 || Reviewed22.ContainsKey((species, form)) ||
        // Unown's letter forms are explicitly listed individually in the 2.2F Pokédex.
        species == 201 && form is >= 1 and <= 27;

    /// <summary>
    /// The Luminescent personal table can constrain gender per species AND form.
    /// 0 = male-only, 254 = female-only, 255 = genderless. Other ratios allow
    /// either male or female and must never be treated as sex-locked.
    /// This is a structural compatibility check, not an encounter-legality check.
    /// </summary>
    public static int? RequiredGender(ushort species, byte form)
    {
        if (species == 0 || !PersonalTable.BDSPLUMI.IsPresentInGame(species, form))
            return null;
        return PersonalTable.BDSPLUMI.GetFormEntry(species, form).Gender switch
        {
            0 => 0,   // male
            254 => 1, // female
            255 => 2, // genderless
            _ => null,
        };
    }

    /// <summary>
    /// Gender picker choices for a given Luminescent form. Mixed-gender species
    /// expose only Male/Female; genderless is offered only to genderless forms.
    /// Locked forms have a single choice and should disable editing in the UI.
    /// </summary>
    public static IReadOnlyList<int> AllowedGenders(ushort species, byte form) =>
        RequiredGender(species, form) switch
        {
            0 => [0],
            1 => [1],
            2 => [2],
            _ => [0, 1],
        };

    public static string? FormGenderWarning(ushort species, byte form, int gender)
    {
        if (species == 0 || !PersonalTable.BDSPLUMI.IsPresentInGame(species, form))
            return null;
        int? required = RequiredGender(species, form);
        // Mixed-gender species support Male and Female, never Genderless.
        // Gender 2 is only compatible with personal-table ratio 255.
        bool compatible = required is int exact ? gender == exact : gender is 0 or 1;
        if (compatible)
            return null;
        string expected = required switch
        {
            0 => "male-only",
            1 => "female-only",
            2 => "genderless",
            _ => "male or female",
        };
        string current = gender switch
        {
            0 => "male",
            1 => "female",
            2 => "genderless",
            _ => "unknown",
        };
        return $"{PokemonText.Species(species)} (form {form}) requires {expected} according to the bundled " +
               $"Luminescent personal table, but the selected gender is {current}. " +
               "Correct the gender in a RAM-only preview before exporting; a valid checksum " +
               "does not guarantee compatibility with the game.";
    }

    public static IReadOnlyList<FormChoice> GetFormChoices(ushort species, byte currentForm, int formCount)
    {
        var choices = new List<FormChoice>();
        for (int i = 0; i < Math.Min(formCount, 256); i++)
        {
            byte form = (byte)i;
            if (!IsReviewedForm(species, form) && form != currentForm)
                continue; // Hide unsupported or unverified choices, including Butterfree 1.
            choices.Add(new FormChoice(form, FormLabel(species, form)));
        }
        // An out-of-range form already in the save should remain visible for diagnosis.
        if (currentForm >= formCount && currentForm != 0)
            choices.Add(new FormChoice(currentForm, FormLabel(species, currentForm)));
        return choices;
    }

    public static string FormLabel(ushort species, byte form)
    {
        if (form == 0) return "Normal / base form";
        if (Reviewed22.TryGetValue((species, form), out string? name)) return name;
        if (species == 201 && form is >= 1 and <= 25) return $"Unown {(char)('A' + form)}";
        if (species == 201 && form == 26) return "Unown !";
        if (species == 201 && form == 27) return "Unown ?";
        return $"⚠ Form {form} (already in save; not verified for 2.2F)";
    }

    public static string? FormWarning(ushort species, byte form)
    {
        if (form == 0 || IsReviewedForm(species, form)) return null;
        return $"{PokemonText.Species(species)} Form {form} has not been verified for Luminescent Platinum 2.2F. " +
               "PKLumiHex personal data may list forms that display as Ditto in-game. " +
               "This form cannot be newly selected until confirmed in the official Pokédex.";
    }

    /// <summary>Legacy advisory for older PKLumiHex species data; NOT a 2.2F verdict.</summary>
    public static string? LegacyWarning(ushort species, byte form)
    {
        if (form != 0 && IsReviewedForm(species, form)) return null;
        if (FormInfo.WithUnavailableForm.Contains(species) && FormInfo.Unavailable(species).Contains(form))
            return $"Older PKLumiHex flags {PokemonText.Species(species)} Form {form} as unavailable (may appear as Ditto). " +
                   "It is not a verified 2.2F availability check.";
        if (species > 493 && !FormInfo.NewGenAvailables.Contains(species))
            return $"{PokemonText.Species(species)} is not in the older PKLumiHex availability list. " +
                   "Check the official Luminescent Platinum 2.2F Pokédex before exporting.";
        return FormWarning(species, form);
    }
}
