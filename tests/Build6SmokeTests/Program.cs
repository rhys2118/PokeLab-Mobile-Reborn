using PKHeX.Core;
using PKHeX.Mobile.Reborn;

static void Check(bool condition, string message)
{
    if (!condition)
        throw new Exception("Smoke test failed: " + message);
}

// A synthetic save is safe to distribute. Never commit a user's actual save file.
var sav = new SAV8BSLuminescent();
sav.MyStatus.OT = "TEST";
var pokemon = new PB8LUMI { Species = 133, Nickname = "Eevee", Nature = 0, StatNature = 0 };
pokemon.CurrentLevel = 5;
pokemon.IV_HP = 12;
pokemon.SetMove(0, 33); // Tackle, so cloned synthetic Pokémon satisfy export safeguards.
pokemon.RefreshChecksum();
sav.SetBoxSlotAtIndex(pokemon, 0, 0, PKMImportSetting.Skip, PKMImportSetting.Skip);
sav.SetPartySlotAtIndex(pokemon, 0, PKMImportSetting.Skip, PKMImportSetting.Skip);

var session = new PokemonPreviewSession(sav);
var box = new PokemonSlot(false, 0, 0);
var party = new PokemonSlot(true, 0, 0);
Check(session.GetOriginal(box).Species == 133, "synthetic box should load");
Check(session.GetOriginal(party).Species == 133, "synthetic party should load");
Check(PokemonText.Species(133) == "Eevee", "species names should load");

byte[] untouchedSave = (byte[])sav.Data.Clone();
var edited = session.GetCurrent(box);
edited.IV_HP = 31;
edited.EV_HP = 252;
edited.StatNature = 3;
edited.SetMove(0, 33);
session.StoreDraft(box, edited);
Check(session.DraftCount == 1, "one draft should be stored");
Check(session.GetCurrent(box).IV_HP == 31, "draft should contain edited IV");
Check(session.GetOriginal(box).IV_HP == 12, "original slot must be unchanged");
Check(sav.Data.AsSpan().SequenceEqual(untouchedSave), "raw save bytes must never change");

var secondCopy = session.GetCurrent(box);
secondCopy.IV_HP = 1;
Check(session.GetCurrent(box).IV_HP == 31, "draft getters must return clones");
session.Discard(box);
Check(session.GetCurrent(box).IV_HP == 12, "discard must restore original");
Check(session.DraftCount == 0, "discard must clear draft");

if (args.Length > 0)
{
    byte[] realBytes = File.ReadAllBytes(args[0]);
    var realSave = SaveUtil.GetVariantSAV(realBytes) as SAV8BSLuminescent
        ?? throw new Exception("Supplied test file is not a Luminescent save");
    var realSession = new PokemonPreviewSession(realSave);
    var originalBytes = (byte[])realSave.Data.Clone();
    int count = 0;
    for (int b = 0; b < realSave.BoxCount; b++)
    for (int s = 0; s < realSave.BoxSlotCount; s++)
    {
        var location = new PokemonSlot(false, b, s);
        var current = realSession.GetCurrent(location);
        if (current.Species == 0) continue;
        count++;
        var clone = current.Clone();
        clone.IV_HP = (clone.IV_HP + 1) % 32;
        realSession.StoreDraft(location, clone);
        Check(realSession.GetOriginal(location).IV_HP == current.IV_HP, "real save slot mutated");
        break;
    }
    Check(count > 0, "real save should contain a boxed Pokémon");
    Check(realSave.Data.AsSpan().SequenceEqual(originalBytes), "real save bytes changed");
    Check(realBytes.AsSpan().SequenceEqual(File.ReadAllBytes(args[0])), "real file changed");
    Console.WriteLine($"Real save verified: {realSave.BoxCount} boxes, party {realSave.PartyCount}, checksum valid: {realSave.ChecksumsValid}");
}

// Build #7: verify a new exported copy without modifying the loaded save.
var exportSession = new PokemonPreviewSession(sav);
var originalSyntheticBytes = (byte[])sav.Data.Clone();
var syntheticEdit = exportSession.GetCurrent(box);
syntheticEdit.IV_HP = 30;
exportSession.StoreDraft(box, syntheticEdit);
var exportedSynthetic = SaveExportService.BuildValidatedCopy(exportSession);
Check(exportedSynthetic.Bytes.Length == originalSyntheticBytes.Length, "export size must match input");
Check(sav.Data.AsSpan().SequenceEqual(originalSyntheticBytes), "export modified source save");
var loadedSynthetic = SaveUtil.GetVariantSAV(exportedSynthetic.Bytes) as SAV8BSLuminescent;
Check(loadedSynthetic is not null && loadedSynthetic.ChecksumsValid, "exported synthetic MD5 invalid");
Check(loadedSynthetic!.GetBoxSlotAtIndex(0, 0).IV_HP == 30, "edited IV not exported");
Check(loadedSynthetic.GetPartySlotAtIndex(0).IV_HP == 12, "unedited party changed");

if (args.Length > 0)
{
    var input = File.ReadAllBytes(args[0]);
    var realSave = SaveUtil.GetVariantSAV(input) as SAV8BSLuminescent
        ?? throw new Exception("Real save not recognised");
    var realPreview = new PokemonPreviewSession(realSave);
    var loc = new PokemonSlot(false, 0, 0);
    var original = realPreview.GetOriginal(loc);
    var modified = original.Clone();
    modified.IV_HP = (modified.IV_HP + 1) % 32;
    realPreview.StoreDraft(loc, modified);
    var partyLoc = new PokemonSlot(true, 0, 0);
    var partyOriginal = realPreview.GetOriginal(partyLoc);
    var partyEdited = partyOriginal.Clone();
    partyEdited.IV_ATK = (partyEdited.IV_ATK + 1) % 32;
    realPreview.StoreDraft(partyLoc, partyEdited);
    var result = SaveExportService.BuildValidatedCopy(realPreview);
    Check(result.OriginalChecksumValid == realSave.ChecksumsValid, "source checksum status changed");
    var check = SaveUtil.GetVariantSAV(result.Bytes) as SAV8BSLuminescent;
    Check(check is not null && check.ChecksumsValid, "real export MD5 invalid");
    Check(check!.GetBoxSlotAtIndex(0, 0).IV_HP == modified.IV_HP, "real box edit not exported");
    Check(check.GetPartySlotAtIndex(0).IV_ATK == partyEdited.IV_ATK, "real party edit not exported");
    Check(check.PartyCount == realSave.PartyCount, "party count changed unexpectedly");
    Check(input.AsSpan().SequenceEqual(File.ReadAllBytes(args[0])), "original real file changed");
    Console.WriteLine($"Real-save export validated in memory: {result.Bytes.Length} bytes; original checksum valid: {result.OriginalChecksumValid}");
}

Console.WriteLine("Build #7 smoke tests PASSED: preview isolation, exported copy, checksum, slot diff, round-trip.");

// Build #8: shiny conversion on an existing Pokémon, and creating a Pokémon in an empty box slot.
var newSlot = new PokemonSlot(false, 0, 1);
var createSession = new PokemonPreviewSession(sav);
Check(createSession.GetOriginal(newSlot).Species == 0, "new target slot must be empty");
var created = PokemonFactory.CreateBoxPokemon(sav, 25);
Check(created.Species == 25 && created.CurrentLevel == 5, "factory species and level");
Check(created.ID32 == sav.ID32 && !created.IsShiny, "factory trainer info and nonshiny default");
created.SetMove(0, 84); // Thunder Shock
created.HealPPIndex(0);
created.SetIsShiny(true);
Check(created.IsShiny, "shiny ON failed");
created.SetIsShiny(false);
Check(!created.IsShiny, "shiny OFF failed");
created.SetIsShiny(true);
createSession.StoreDraft(newSlot, created);
Check(createSession.GetOriginal(newSlot).Species == 0, "preview created a Pokémon in original box");
Check(createSession.GetCurrent(newSlot).IsShiny, "shiny draft not preserved");
var originalBeforeCreation = (byte[])sav.Data.Clone();
var creationExport = SaveExportService.BuildValidatedCopy(createSession);
Check(sav.Data.AsSpan().SequenceEqual(originalBeforeCreation), "creation mutated original bytes");
var creationReloaded = SaveUtil.GetVariantSAV(creationExport.Bytes) as SAV8BSLuminescent;
Check(creationReloaded is not null && creationReloaded.ChecksumsValid, "creation export checksum invalid");
var imported = creationReloaded!.GetBoxSlotAtIndex(0, 1);
Check(imported.Species == 25 && imported.IsShiny && imported.GetMove(0) == 84, "created Pokémon failed round trip");
createSession.Discard(newSlot);
Check(createSession.GetCurrent(newSlot).Species == 0, "discard new Pokémon failed");

var shinySession = new PokemonPreviewSession(sav);
var shinyPokemon = shinySession.GetCurrent(box);
shinyPokemon.SetIsShiny(true);
Check(shinyPokemon.IsShiny, "existing Pokémon shiny on failed");
shinySession.StoreDraft(box, shinyPokemon);
var shinyExport = SaveExportService.BuildValidatedCopy(shinySession);
var shinyReloaded = SaveUtil.GetVariantSAV(shinyExport.Bytes) as SAV8BSLuminescent;
Check(shinyReloaded is not null && shinyReloaded.GetBoxSlotAtIndex(0, 0).IsShiny, "existing shiny Pokémon did not roundtrip");
Check(sav.Data.AsSpan().SequenceEqual(originalBeforeCreation), "shiny preview changed original save");

if (args.Length > 0)
{
    var real = File.ReadAllBytes(args[0]);
    var realSave = SaveUtil.GetVariantSAV(real) as SAV8BSLuminescent
        ?? throw new Exception("Real save not recognised for creation test");
    var realCreation = new PokemonPreviewSession(realSave);
    var unused = new PokemonSlot(false, realSave.BoxCount - 1, realSave.BoxSlotCount - 1);
    Check(realCreation.GetOriginal(unused).Species == 0, "last real-save PC slot should be empty");
    var newMon = PokemonFactory.CreateBoxPokemon(realSave, 1);
    newMon.SetMove(0, 33);
    newMon.HealPPIndex(0);
    realCreation.StoreDraft(unused, newMon);
    var validCopy = SaveExportService.BuildValidatedCopy(realCreation);
    var loaded = SaveUtil.GetVariantSAV(validCopy.Bytes) as SAV8BSLuminescent;
    Check(loaded is not null && loaded.ChecksumsValid && loaded.GetBoxSlotAtIndex(unused.Box, unused.Slot).Species == 1,
        "real-save empty PC slot creation failed round-trip");
    Check(real.AsSpan().SequenceEqual(File.ReadAllBytes(args[0])), "real save input file changed");
}
Console.WriteLine("Build #8 tests PASSED: empty PC creation, shiny on/off, checksum, reload, original isolation.");

// Build #10 preview-only bag, box layout and individual Pokédex entries.
var metadataSave = args.Length > 0
    ? (SAV8BSLuminescent)(SaveUtil.GetVariantSAV(File.ReadAllBytes(args[0])) ?? throw new Exception("Save not recognised"))
    : new SAV8BSLuminescent();
var metadataBefore = (byte[])metadataSave.Data.Clone();
var metadata = new PokemonPreviewSession(metadataSave);
ushort itemId = 1; // Poké Ball: legal in PKLumiHex bag table.
int oldCount = metadata.GetItemQuantity(itemId);
int newCount = oldCount == 999 ? 998 : oldCount + 1;
metadata.SetItemQuantity(itemId, newCount);
metadata.SetBoxName(39, "PokéLab");
metadata.SetBoxWallpaper(39, 5);
ushort speciesId = 12;
var oldDex = metadata.GetDexState(speciesId);
var newDex = oldDex == ZukanState8b.Caught ? ZukanState8b.Seen : ZukanState8b.Caught;
metadata.SetDexState(speciesId, newDex);
Check(metadata.TotalDraftCount > 0 && metadata.DraftCount == 0, "metadata-only drafts not registered");
Check(metadataSave.Data.AsSpan().SequenceEqual(metadataBefore), "metadata previews changed original SaveFile");
var metadataExport = SaveExportService.BuildValidatedCopy(metadata);
var metaLoaded = SaveUtil.GetVariantSAV(metadataExport.Bytes) as SAV8BSLuminescent;
Check(metaLoaded is not null && metaLoaded.ChecksumsValid, "metadata-only exported checksum invalid");
Check(metaLoaded!.Items.GetItemQuantity(itemId) == newCount, "item quantity did not round trip");
Check(metaLoaded.GetBoxName(39) == "PokéLab", "box rename did not round trip");
Check(metaLoaded.GetBoxWallpaper(39) == 5, "box wallpaper did not round trip");
Check(metaLoaded.Zukan.GetState(speciesId) == newDex, "Dex state did not round trip");
Check(metadataSave.Data.AsSpan().SequenceEqual(metadataBefore), "metadata export modified original SaveFile");
metadata.DiscardAll();
Check(metadata.TotalDraftCount == 0, "discard all did not clear metadata previews");
Console.WriteLine("Build #10 metadata smoke tests PASSED: bag, box name/wallpaper, individual Dex states, MD5, reload, original isolation.");
Check(PokemonText.LumiItem(1836).Contains("Armor", StringComparison.OrdinalIgnoreCase), "Luminescent-specific item labels not loaded");
var customItems = new PokemonPreviewSession(metadataSave);
customItems.SetItemQuantity(1836, 1);
var customExport = SaveExportService.BuildValidatedCopy(customItems);
var customReload = SaveUtil.GetVariantSAV(customExport.Bytes) as SAV8BSLuminescent;
Check(customReload is not null && customReload.Items.GetItemQuantity(1836) == 1, "custom Luminescent item did not survive export");
Check(metadataSave.Data.AsSpan().SequenceEqual(metadataBefore), "custom item preview changed source");
Console.WriteLine("Luminescent custom item test PASSED: custom ID/name, checksum, source isolation.");

// Build #11: reversible PC/party operations, trainer previews, checksum and clone isolation.
{
    var sourceBytes = args.Length > 0 ? File.ReadAllBytes(args[0]) : sav.Write();
    var game = SaveUtil.GetVariantSAV(sourceBytes) as SAV8BSLuminescent
        ?? throw new Exception("Build #11 fixture not recognised");
    var sourceSnapshot = (byte[])game.Data.Clone();
    var realPartyCount = game.PartyCount;
    var partyOne = new PokemonSlot(true, 0, 0);
    var occupiedBox = new PokemonSlot(false, 0, 0);
    var emptyBox = new PokemonSlot(false, 39, 29);
    Check(game.GetBoxSlotAtIndex(39,29).Species == 0, "test destination must be empty");
    var management = new PokemonPreviewSession(game);

    management.ClonePokemon(partyOne, emptyBox);
    Check(management.GetCurrent(emptyBox).Species == management.GetCurrent(partyOne).Species,
        "party-to-box clone failed");
    Check(management.GetCurrent(partyOne).Species != 0, "clone should not move source");
    Check(management.CanUndoManagement, "clone should have undo");
    management.UndoManagement();
    Check(management.GetCurrent(emptyBox).Species == 0, "undo clone failed");
    management.ClonePokemon(occupiedBox, emptyBox);
    var cloneExport = SaveExportService.BuildValidatedCopy(management);
    var cloneReload = SaveUtil.GetVariantSAV(cloneExport.Bytes) as SAV8BSLuminescent;
    Check(cloneReload is not null && cloneReload.GetBoxSlotAtIndex(39,29).Species == management.GetCurrent(occupiedBox).Species,
        "clone did not roundtrip");
    management.UndoManagement();

    // PC swap with party 1 should not change party count.
    ushort sourceSpecies = management.GetCurrent(partyOne).Species;
    ushort boxSpecies = management.GetCurrent(occupiedBox).Species;
    management.MovePokemon(partyOne, occupiedBox);
    Check(management.GetCurrent(partyOne).Species == boxSpecies, "party/box swap did not fill party");
    Check(management.GetCurrent(occupiedBox).Species == sourceSpecies, "party/box swap did not fill box");
    var swapExport = SaveExportService.BuildValidatedCopy(management);
    var swapReload = SaveUtil.GetVariantSAV(swapExport.Bytes) as SAV8BSLuminescent;
    Check(swapReload is not null && swapReload.ChecksumsValid && swapReload.PartyCount == realPartyCount,
        "party/box swap export corrupted party count");
    Check(swapReload!.GetPartySlotAtIndex(0).Species == boxSpecies && swapReload.GetBoxSlotAtIndex(0,0).Species == sourceSpecies,
        "party/box swap failed roundtrip");
    management.UndoManagement();
    Check(management.GetCurrent(partyOne).Species == sourceSpecies, "swap undo failed");

    if (realPartyCount > 1)
    {
        var moved = management.GetCurrent(partyOne).Species;
        var nextBefore = management.GetCurrent(new PokemonSlot(true,0,1)).Species;
        management.MovePokemon(partyOne, emptyBox);
        Check(management.PartyCount == realPartyCount - 1, "party count should shrink");
        Check(management.GetCurrent(partyOne).Species == nextBefore, "party should compact after move");
        Check(management.GetCurrent(emptyBox).Species == moved, "removed party member should enter box");
        var movedExport = SaveExportService.BuildValidatedCopy(management);
        var movedReload = SaveUtil.GetVariantSAV(movedExport.Bytes) as SAV8BSLuminescent;
        Check(movedReload is not null && movedReload.ChecksumsValid && movedReload.PartyCount == realPartyCount - 1,
            "party->box export party count invalid");
        Check(movedReload!.GetPartySlotAtIndex(0).Species == nextBefore && movedReload.GetBoxSlotAtIndex(39,29).Species == moved,
            "party->box export failed");
        management.UndoManagement();
        Check(management.PartyCount == realPartyCount, "party move undo count failed");

        // Move an existing box Pokémon into the party's new last slot.
        management.MovePokemon(partyOne, emptyBox);
        var partyAppend = new PokemonSlot(true, 0, realPartyCount - 1);
        var boxMember = management.GetCurrent(occupiedBox);
        management.MovePokemon(occupiedBox, partyAppend);
        Check(management.PartyCount == realPartyCount &&
              management.GetCurrent(partyAppend).Species == boxMember.Species &&
              management.GetCurrent(occupiedBox).Species == 0, "box to party transfer failed");
        var appendExport = SaveExportService.BuildValidatedCopy(management);
        var appendReload = SaveUtil.GetVariantSAV(appendExport.Bytes) as SAV8BSLuminescent;
        Check(appendReload is not null && appendReload.ChecksumsValid &&
              appendReload.PartyCount == realPartyCount &&
              appendReload.GetPartySlotAtIndex(realPartyCount - 1).Species == boxMember.Species &&
              appendReload.GetBoxSlotAtIndex(0,0).Species == 0, "box-to-party export invalid");
        management.UndoManagement();
        management.UndoManagement();
        Check(management.PartyCount == realPartyCount, "undo chain after box transfer failed");

        // Party delete with explicit undo protection.
        management.DeletePokemon(partyOne);
        Check(management.PartyCount == realPartyCount - 1, "party deletion should compact");
        var deletionExport = SaveExportService.BuildValidatedCopy(management);
        var deletedReload = SaveUtil.GetVariantSAV(deletionExport.Bytes) as SAV8BSLuminescent;
        Check(deletedReload is not null && deletedReload.ChecksumsValid &&
              deletedReload.PartyCount == realPartyCount - 1,
              "deleted party member failed export");
        management.UndoManagement();
        Check(management.PartyCount == realPartyCount && management.GetCurrent(partyOne).Species == moved,
            "undo delete failed");
    }
    // Deleting an occupied PC box slot must clear it without affecting the party.
    management.DeletePokemon(occupiedBox);
    Check(management.GetCurrent(occupiedBox).Species == 0, "PC delete did not clear preview");
    var boxDeleteExport = SaveExportService.BuildValidatedCopy(management);
    var boxDeleteReload = SaveUtil.GetVariantSAV(boxDeleteExport.Bytes) as SAV8BSLuminescent;
    Check(boxDeleteReload is not null && boxDeleteReload.GetBoxSlotAtIndex(0,0).Species == 0,
        "PC delete did not survive export");
    management.UndoManagement();
    Check(management.GetCurrent(occupiedBox).Species != 0, "PC delete undo failed");

    var trainer = management.CurrentTrainer;
    var newMoney = trainer.Money == 999999 ? 999998U : trainer.Money + 1;
    string newName = trainer.Name.Length < 12 ? trainer.Name + "X" : trainer.Name[..11] + "Z";
    management.SetTrainer(trainer with { Name = newName, TID = (ushort)(trainer.TID ^ 1),
        SID = (ushort)(trainer.SID ^ 1), Money = newMoney,
        Hours = (ushort)(trainer.Hours == 65535 ? 65534 : trainer.Hours + 1) });
    Check(management.HasTrainerDraft, "trainer preview missing");
    var trainerExport = SaveExportService.BuildValidatedCopy(management);
    var trainerReload = SaveUtil.GetVariantSAV(trainerExport.Bytes) as SAV8BSLuminescent;
    Check(trainerReload is not null && trainerReload.ChecksumsValid && trainerReload.Money == newMoney,
        "trainer money did not roundtrip");
    Check(trainerReload!.Played.PlayedHours == management.CurrentTrainer.Hours, "trainer playtime did not roundtrip");
    Check(trainerReload.MyStatus.OT == management.CurrentTrainer.Name &&
          trainerReload.MyStatus.TID16 == management.CurrentTrainer.TID &&
          trainerReload.MyStatus.SID16 == management.CurrentTrainer.SID,
        "trainer identity did not roundtrip");
    Check(game.Data.AsSpan().SequenceEqual(sourceSnapshot), "management operations changed original game bytes");
    Console.WriteLine("Build #11 tests PASSED: cloning, undo, swapping, party compaction, delete undo, trainer, export/reload.");
}

// Build #11.5.7: form selection uses real form IDs and preserves existing
// unusual-form Pokémon across moves without allowing cloning or new unsafe forms.
{
    Check(!LumiCompatibility.IsReviewedForm(12, 1), "Butterfree form 1 must be guarded");
    Check(LumiCompatibility.GetFormChoices(12, 0, 2).Count == 1,
        "Butterfree form 1 must not appear as a new choice");
    var rotom = LumiCompatibility.GetFormChoices(479, 0, 6);
    Check(rotom.Count == 6 && rotom[1].Value == 1 && rotom[2].Label == "Wash Rotom" &&
          rotom[5].Value == 5, "Rotom form IDs/labels were shifted");
    var deoxys = LumiCompatibility.GetFormChoices(386, 0, 4);
    Check(deoxys.Count == 4 && deoxys[3].Label == "Deoxys Speed Forme",
        "Deoxys form mappings missing");

    var test = new SAV8BSLuminescent();
    test.MyStatus.OT = "FORMTEST";
    var keepParty = new PB8LUMI { Species = 133, Nature = 0, StatNature = 0 };
    keepParty.CurrentLevel = 10;
    keepParty.SetMove(0, 33);
    keepParty.RefreshChecksum();
    test.SetPartySlotAtIndex(keepParty, 0, PKMImportSetting.Skip, PKMImportSetting.Skip);
    var legacy = new PB8LUMI { Species = 12, Nature = 0, StatNature = 0 };
    legacy.CurrentLevel = 15;
    legacy.Form = 1;
    legacy.SetMove(0, 33);
    legacy.RefreshChecksum();
    test.SetBoxSlotAtIndex(legacy, 0, 2, PKMImportSetting.Skip, PKMImportSetting.Skip);
    var formSession = new PokemonPreviewSession(test);
    var source = new PokemonSlot(false, 0, 2);
    var target = new PokemonSlot(false, 0, 3);
    var originalBytes = (byte[])test.Data.Clone();

    bool cloneBlocked = false;
    try { formSession.ClonePokemon(source, target); }
    catch (InvalidOperationException) { cloneBlocked = true; }
    Check(cloneBlocked && formSession.DraftCount == 0,
        "unverified form cloning must be rejected without leaving drafts");

    // Moving the same PID/EncryptionConstant is not a newly created form.
    formSession.MovePokemon(source, target);
    Check(formSession.GetCurrent(source).Species == 0 && formSession.GetCurrent(target).Form == 1,
        "moving an existing unusual form should preserve it exactly");
    var moveExport = SaveExportService.BuildValidatedCopy(formSession);
    var moveReload = SaveUtil.GetVariantSAV(moveExport.Bytes) as SAV8BSLuminescent;
    Check(moveReload is not null && moveReload.ChecksumsValid &&
          moveReload.GetBoxSlotAtIndex(0, 3).Form == 1 &&
          moveReload.GetBoxSlotAtIndex(0, 2).Species == 0,
          "existing unusual form relocation must survive export");
    Check(test.Data.AsSpan().SequenceEqual(originalBytes),
        "new form validation touched the original save");

    formSession.UndoManagement();
    var unsafeEdit = formSession.GetCurrent(source);
    unsafeEdit.EncryptionConstant ^= 0x1234u;
    formSession.StoreDraft(source, unsafeEdit);
    bool identityChangeBlocked = false;
    try { SaveExportService.BuildValidatedCopy(formSession); }
    catch (InvalidOperationException) { identityChangeBlocked = true; }
    Check(identityChangeBlocked, "altered identity of an unverified form must be blocked");
    Console.WriteLine("Build #11.5.7 form tests PASSED: safe form labels, blocked clone, moved legacy form, rejected mutation.");
}


// Regional form regression: verified against pinned Team Lumi 2.2F data.
// These are data-availability checks, not encounter legality claims.
{
    (ushort Species, string Label, byte Type1, byte Type2, int Index)[] regional =
    [
        (58, "Hisuian Growlithe", 9, 5, 1055),
        (59, "Hisuian Arcanine", 9, 5, 1056),
        (100, "Hisuian Voltorb", 12, 11, 1076),
        (101, "Hisuian Electrode", 12, 11, 1077),
        (157, "Hisuian Typhlosion", 9, 7, 1102),
        (199, "Galarian Slowking", 3, 13, 1106),
        (211, "Hisuian Qwilfish", 16, 3, 1135),
        (215, "Hisuian Sneasel", 1, 3, 1138),
        (222, "Galarian Corsola", 7, 7, 1139),
        (263, "Galarian Zigzagoon", 0, 16, 1145),
        (264, "Galarian Linoone", 0, 16, 1146),
    ];
    var regionalSave = new SAV8BSLuminescent();
    var beforeRegional = (byte[])regionalSave.Data.Clone();
    var regionalSession = new PokemonPreviewSession(regionalSave);
    for (int i = 0; i < regional.Length; i++)
    {
        var (species, label, type1, type2, index) = regional[i];
        var info = PersonalTable.BDSPLUMI.GetFormEntry(species, 1);
        Check(PersonalTable.BDSPLUMI.IsPresentInGame(species, 1) &&
              info.IsPresentInGame && info.Species == species &&
              PersonalTable.BDSPLUMI.GetFormIndex(species, 1) == index &&
              info.Type1 == type1 && info.Type2 == type2,
            $"Lumi regional personal data mismatch: {label}");
        Check(LumiCompatibility.IsReviewedForm(species, 1) &&
              LumiCompatibility.FormWarning(species, 1) is null &&
              LumiCompatibility.LegacyWarning(species, 1) is null &&
              LumiCompatibility.GetFormChoices(species, 0, 2)
                  .Any(c => c.Value == 1 && c.Label == label),
            $"Lumi regional form unavailable: {label}");
        Check(!PersonalTable.BDSP.IsPresentInGame(species, 1),
            $"Lumi regional form leaked into retail BDSP: {label}");

        var pk = PokemonFactory.CreateBoxPokemon(regionalSave, species, 30);
        pk.Form = 1;
        pk.Gender = (byte)LumiCompatibility.AllowedGenders(species, 1)[0];
        pk.RefreshAbility(0);
        var reference = MoveSuggestions.Get(species, 1, 30, regionalSave.MaxMoveID);
        if (reference.DefaultMoves.Length > 0)
            for (int m = 0; m < 4; m++)
                pk.SetMove(m, m < reference.DefaultMoves.Length ? reference.DefaultMoves[m] : (ushort)0);
        if (pk.GetMove(0) == 0) pk.SetMove(0, 33); // Synthetic record only.
        pk.HealPP();
        pk.RefreshChecksum();
        regionalSession.StoreDraft(new PokemonSlot(false, 0, i), pk);
    }
    var regionalExport = SaveExportService.BuildValidatedCopy(regionalSession);
    var regionalReload = SaveUtil.GetVariantSAV(regionalExport.Bytes) as SAV8BSLuminescent;
    Check(regionalReload is not null && regionalReload.ChecksumsValid &&
          regionalSave.Data.AsSpan().SequenceEqual(beforeRegional),
        "Regional form export must preserve source bytes and checksum");
    for (int i = 0; i < regional.Length; i++)
    {
        var pk = regionalReload!.GetBoxSlotAtIndex(0, i);
        Check(pk.Species == regional[i].Species && pk.Form == 1 && pk.ChecksumValid,
            $"Regional form round-trip failed: {regional[i].Label}");
    }
    // Entries marked invalid in the pinned 2.2F data must not become selectable.
    foreach (ushort species in new ushort[] { 503, 549, 554, 555, 562, 570, 571, 618, 628, 705, 706, 713, 724 })
        Check(!LumiCompatibility.IsReviewedForm(species, 1) &&
              !LumiCompatibility.GetFormChoices(species, 0, 2).Any(c => c.Value == 1),
            $"Disabled regional form unexpectedly enabled: {species}");
    // Exact level-up rows checked against the pinned WazaOboeTable record 1102.
    var typhlosion5 = MoveSuggestions.Get(157, 1, 5, regionalSave.MaxMoveID);
    Check(typhlosion5.IsOfficialLumiData &&
          typhlosion5.DefaultMoves.SequenceEqual(new ushort[] { 33, 7, 9, 98 }),
        "Hisuian Typhlosion level 5 defaults must use its own 2.2F form learnset");
    var typhlosion6 = MoveSuggestions.Get(157, 1, 6, regionalSave.MaxMoveID);
    Check(typhlosion6.DefaultMoves.SequenceEqual(new ushort[] { 7, 9, 98, 52 }),
        "Hisuian Typhlosion level 6 defaults must include Ember in learnset order");
    var typhlosion30 = MoveSuggestions.Get(157, 1, 30, regionalSave.MaxMoveID);
    Check(typhlosion30.DefaultMoves.SequenceEqual(new ushort[] { 172, 179, 466, 436 }),
        "Hisuian Typhlosion level 30 defaults must retain form-specific move order");
    foreach (var (species, label, _, _, _) in regional)
        Check(MoveSuggestions.Get(species, 1, 30, regionalSave.MaxMoveID).IsOfficialLumiData,
            $"Missing exact 2.2F move reference for {label}");
    Console.WriteLine("Lumi regional move data and Hisuian Typhlosion defaults PASSED");
    Console.WriteLine("Luminescent 2.2F regional form availability and save round-trip PASSED");
}

// Beedrill regression: exercise the SAME custom Pokémon factory and shiny
// transformation used for cross-generation Mystery Gift adaptations.
// This is a synthetic test, not a real Wonder Card parser or game runtime test.
{
    var giftSave = new SAV8BSLuminescent();
    giftSave.MyStatus.OT = "BEE_TEST";
    var before = (byte[])giftSave.Data.Clone();
    var giftSession = new PokemonPreviewSession(giftSave);
    var target = new PokemonSlot(false, 1, 0); // Box 2, slot 1 (zero-based)
    Check(giftSession.GetOriginal(target).Species == 0, "Beedrill gift target not empty");
    var moves = MoveSuggestions.Get(172, 0, 30, giftSave.MaxMoveID);
    Check(moves.IsOfficialLumiData && moves.DefaultMoves.Length > 0,
        "Pichu must have bundled Luminescent level-up moves");
    var pichu = PokemonFactory.CreateBoxPokemon(giftSave, 172, 30);
    pichu.SetIsShiny(true);
    Check(pichu.Species == 172 && pichu.Form == 0 && pichu.CurrentLevel == 30,
        "Beedrill adapted Pichu identity");
    Check(pichu.IsShiny && !pichu.IsEgg, "Beedrill adapted Pichu shiny and egg flags");
    Check(pichu.GetMove(0) != 0, "Beedrill adapted Pichu must have moves");
    pichu.RefreshChecksum();
    Check(pichu.ChecksumValid, "Beedrill adapted Pichu checksum");
    giftSession.StoreDraft(target, pichu);
    var output = SaveExportService.BuildValidatedCopy(giftSession);
    Check(giftSave.Data.AsSpan().SequenceEqual(before),
        "Beedrill gift staging mutated source save");
    var reloaded = SaveUtil.GetVariantSAV(output.Bytes) as SAV8BSLuminescent;
    Check(reloaded is not null && reloaded.ChecksumsValid,
        "Beedrill adapted Pichu export MD5");
    var roundtrip = reloaded!.GetBoxSlotAtIndex(1, 0);
    Check(roundtrip.Species == 172 && roundtrip.Form == 0 &&
          roundtrip.CurrentLevel == 30 && roundtrip.IsShiny &&
          !roundtrip.IsEgg && roundtrip.GetMove(0) != 0 &&
          roundtrip.ChecksumValid,
        "Beedrill adapted Pichu failed export/import roundtrip");
    Check(giftSession.GetOriginal(target).Species == 0,
        "Beedrill staging changed original slot");
    Console.WriteLine("Beedrill Pichu regression PASSED: custom factory, shiny, moves, checksums, export/import.");
}


// Beedrill 12.5: negative-path regression checks for the adapted Pichu record.
// These checks do not parse or redeem a real Generation 4 Wonder Card.
{
    var safetySave = new SAV8BSLuminescent();
    safetySave.MyStatus.OT = "BEE_SAFE";
    var baseline = (byte[])safetySave.Data.Clone();
    var safetySession = new PokemonPreviewSession(safetySave);
    var destination = new PokemonSlot(false, 1, 0);
    var existing = PokemonFactory.CreateBoxPokemon(safetySave, 133, 5);
    existing.SetMove(0, 33);
    existing.RefreshChecksum();
    safetySession.StoreDraft(destination, existing);
    Check(safetySession.GetCurrent(destination).Species == 133,
        "Beedrill 12.5 occupied-slot fixture");
    var proposed = PokemonFactory.CreateBoxPokemon(safetySave, 172, 30);
    proposed.SetIsShiny(true);
    proposed.RefreshChecksum();
    Check(proposed.IsShiny && proposed.ChecksumValid,
        "Beedrill 12.5 shiny candidate integrity");
    // A gift staging operation must refuse this occupied current slot.
    bool canStageGift = safetySession.GetOriginal(destination).Species == 0 &&
                        safetySession.GetCurrent(destination).Species == 0;
    Check(!canStageGift, "Beedrill 12.5 occupied destination was considered free");
    Check(safetySession.GetCurrent(destination).Species == 133,
        "Beedrill 12.5 occupied Pokémon changed during rejected candidate");
    safetySession.Discard(destination);
    Check(safetySession.GetCurrent(destination).Species == 0,
        "Beedrill 12.5 discard failed to restore empty destination");

    var nonShiny = PokemonFactory.CreateBoxPokemon(safetySave, 172, 30);
    nonShiny.SetIsShiny(false);
    nonShiny.RefreshChecksum();
    Check(!nonShiny.IsShiny && nonShiny.ChecksumValid,
        "Beedrill 12.5 non-shiny adaptation failed");
    var wrongSpecies = PokemonFactory.CreateBoxPokemon(safetySave, 25, 30);
    Check(wrongSpecies.Species != 172,
        "Beedrill 12.5 mismatched species fixture invalid");
    Check(safetySave.Data.AsSpan().SequenceEqual(baseline),
        "Beedrill 12.5 candidate checks changed original save");
    Console.WriteLine("Beedrill 12.5 safety regressions PASSED: occupied-slot precondition, discard, shiny/non-shiny, mismatch fixture, original isolation.");
}


// Beedrill 12.6: the bundled Luminescent table marks form-1 Pichu female-only.
// A male Pichu with this form has a valid checksum but is not form-compatible.
// Prevent staging it, and verify an explicitly corrected female candidate
// survives an export round-trip while never changing the source save.
{
    var pichuFormInfo = PersonalTable.BDSPLUMI.GetFormEntry(172, 1);
    Check(pichuFormInfo.Gender == 254,
        "bundled Luminescent personal data must mark Spiky-Eared Pichu female-only");
    var target = new PokemonSlot(false, 1, 2); // Box 2, slot 3
    var preview = new PokemonPreviewSession(sav);
    Check(preview.GetOriginal(target).Species == 0, "Pichu test target must be empty");
    byte[] before = (byte[])sav.Data.Clone();

    var male = PokemonFactory.CreateBoxPokemon(sav, 172, 30);
    male.Gender = 0;
    male.Form = 1;
    male.RefreshChecksum();
    Check(male.ChecksumValid && !male.IsEgg,
        "male Pichu fixture must be a valid non-egg record");
    Check(LumiCompatibility.FormGenderWarning(male.Species, male.Form, male.Gender) is not null,
        "male Spiky-Eared form must be flagged despite valid checksum");
    bool rejected = false;
    try { preview.StoreDraft(target, male); }
    catch (InvalidOperationException) { rejected = true; }
    Check(rejected && preview.DraftCount == 0,
        "male Spiky-Eared form must not be staged");

    // Normal male Pichu is valid. We must not restrict the base form.
    male.Form = 0;
    male.RefreshChecksum();
    Check(LumiCompatibility.FormGenderWarning(male.Species, male.Form, male.Gender) is null,
        "normal male Pichu must remain permitted");

    // The editor offers this female correction only after confirmation.
    male.Form = 1;
    male.Gender = 1;
    male.RefreshChecksum();
    Check(LumiCompatibility.FormGenderWarning(male.Species, male.Form, male.Gender) is null,
        "female Spiky-Eared form must pass the guard");
    preview.StoreDraft(target, male);
    var output = SaveExportService.BuildValidatedCopy(preview);
    var reloaded = SaveUtil.GetVariantSAV(output.Bytes) as SAV8BSLuminescent;
    Check(reloaded is not null && reloaded.ChecksumsValid,
        "female Spiky-Eared export MD5 is valid");
    var finalPichu = reloaded!.GetBoxSlotAtIndex(1, 2);
    Check(finalPichu.Species == 172 && finalPichu.Form == 1 &&
          finalPichu.Gender == 1 && !finalPichu.IsEgg && finalPichu.ChecksumValid,
        "female Spiky-Eared record must survive save export and reload");
    Check(sav.Data.AsSpan().SequenceEqual(before),
        "Beedrill 12.6 must not mutate the original save");
    Console.WriteLine("Beedrill 12.6 gender/form regression PASSED: male blocked, female round-trip, original isolation.");
}

// Beedrill 12.6+: exercise EVERY bundled Luminescent personal-table form.
// This detects restricted genders on alternate forms, not only Pichu.
// Ratios: 0 male-only, 254 female-only, 255 genderless; others are mixed.
{
    int maleOnly = 0, femaleOnly = 0, genderless = 0, restrictedAltForms = 0;
    for (int species = 1; species <= sav.MaxSpeciesID; species++)
    {
        ushort id = (ushort)species;
        if (!PersonalTable.BDSPLUMI.IsPresentInGame(id, 0)) continue;
        int formCount = Math.Clamp((int)PersonalTable.BDSPLUMI.GetFormEntry(id, 0).FormCount, 1, 256);
        for (int form = 0; form < formCount; form++)
        {
            byte fm = (byte)form;
            if (!PersonalTable.BDSPLUMI.IsPresentInGame(id, fm)) continue;
            int ratio = PersonalTable.BDSPLUMI.GetFormEntry(id, fm).Gender;
            int? expected = ratio switch { 0 => 0, 254 => 1, 255 => 2, _ => null };
            int? actual = LumiCompatibility.RequiredGender(id, fm);
            Check(actual == expected,
                $"personal-table gender rule mismatch for species {id}, form {fm}, ratio {ratio}");
            int[] expectedChoices = expected switch
            {
                0 => [0],
                1 => [1],
                2 => [2],
                _ => [0, 1],
            };
            var choices = LumiCompatibility.AllowedGenders(id, fm);
            Check(choices.SequenceEqual(expectedChoices),
                $"Info gender-picker options mismatch for species {id}, form {fm}");
            Check((choices.Count == 1) == (expected is not null),
                $"Info gender-picker lock state mismatch for species {id}, form {fm}");
            foreach (int candidateGender in new[] { 0, 1, 2 })
            {
                bool warned = LumiCompatibility.FormGenderWarning(id, fm, candidateGender) is not null;
                bool mismatch = expected is int sexLocked
                    ? candidateGender != sexLocked
                    : candidateGender == 2; // mixed-gender species reject genderless
                Check(warned == mismatch,
                    $"incorrect gender warning for species {id}, form {fm}, gender {candidateGender}");
            }
            if (expected is null) continue;
            if (fm != 0) restrictedAltForms++;
            switch (expected.Value)
            {
                case 0: maleOnly++; break;
                case 1: femaleOnly++; break;
                case 2: genderless++; break;
            }
        }
    }
    Check(maleOnly > 0 && femaleOnly > 0 && genderless > 0,
        "expected male-only, female-only and genderless Pokémon entries in Luminescent table");
    Check(restrictedAltForms > 0,
        "expected at least one alternate form with a gender restriction");

    // Stable representative species validate the actual gender encodings.
    Check(LumiCompatibility.RequiredGender(32, 0) == 0, "Nidoran♂ should be male-only");
    Check(LumiCompatibility.RequiredGender(29, 0) == 1, "Nidoran♀ should be female-only");
    Check(LumiCompatibility.RequiredGender(81, 0) == 2, "Magnemite should be genderless");
    Check(LumiCompatibility.RequiredGender(172, 1) == 1, "Spiky-Eared Pichu should be female-only");
    Check(LumiCompatibility.RequiredGender(172, 0) is null,
        "ordinary Pichu must allow both males and females");
    // Same Pokémon, different selected forms: the UI must reconfigure
    // without offering Genderless or an incompatible sex.
    Check(LumiCompatibility.AllowedGenders(172, 0).SequenceEqual(new[] { 0, 1 }),
        "ordinary Pichu Info selector must permit Male and Female");
    Check(LumiCompatibility.AllowedGenders(172, 1).SequenceEqual(new[] { 1 }),
        "Spiky-Eared Pichu Info selector must lock to Female");
    Check(LumiCompatibility.AllowedGenders(81, 0).SequenceEqual(new[] { 2 }),
        "Magnemite Info selector must display only Genderless");
    Check(LumiCompatibility.AllowedGenders(32, 0).SequenceEqual(new[] { 0 }),
        "Nidoran♂ Info selector must lock to Male");

    Console.WriteLine($"Beedrill gender/form matrix PASSED: {maleOnly} male-only, " +
        $"{femaleOnly} female-only, {genderless} genderless entries, " +
        $"{restrictedAltForms} restricted alternate forms checked.");
}


// Gender is a first-class editable Info field, independent of PID and shiny
// status. Verify male -> female edits on ordinary Pichu survive RAM preview and
// export without changing the original or encryption identity.
{
    var location = new PokemonSlot(false, 2, 0); // Box 3, slot 1
    var prepared = PokemonFactory.CreateBoxPokemon(sav, 172, 8);
    prepared.Form = 0;
    prepared.Gender = 0;
    prepared.SetMove(0, 84); // Thunder Shock
    prepared.HealPP();
    prepared.RefreshChecksum();
    var initial = new PokemonPreviewSession(sav);
    var baseSaveBytes = (byte[])sav.Data.Clone();
    initial.StoreDraft(location, prepared);
    var maleCopy = SaveExportService.BuildValidatedCopy(initial);
    var maleSave = SaveUtil.GetVariantSAV(maleCopy.Bytes) as SAV8BSLuminescent;
    Check(maleSave is not null && maleSave.ChecksumsValid, "male Pichu edit fixture failed export");
    var maleLoaded = maleSave!.GetBoxSlotAtIndex(location.Box, location.Slot);
    Check(maleLoaded.Gender == 0 && maleLoaded.Form == 0 && maleLoaded.ChecksumValid,
        "male ordinary Pichu was not retained in save");

    var edit = new PokemonPreviewSession(maleSave);
    var original = edit.GetOriginal(location);
    uint pid = original.PID;
    uint ec = original.EncryptionConstant;
    bool shiny = original.IsShiny;
    byte[] beforeEdit = (byte[])maleSave.Data.Clone();
    var candidate = edit.GetCurrent(location);
    candidate.Gender = 1;
    candidate.RefreshChecksum();
    edit.StoreDraft(location, candidate);
    Check(edit.GetOriginal(location).Gender == 0 && edit.GetCurrent(location).Gender == 1,
        "Info gender edit must change only RAM draft");
    var genderExport = SaveExportService.BuildValidatedCopy(edit);
    var reloaded = SaveUtil.GetVariantSAV(genderExport.Bytes) as SAV8BSLuminescent;
    Check(reloaded is not null && reloaded.ChecksumsValid, "gender edit failed save checksum");
    var changed = reloaded!.GetBoxSlotAtIndex(location.Box, location.Slot);
    Check(changed.Gender == 1 && changed.Form == 0 && !changed.IsEgg && changed.ChecksumValid,
        "Info gender change failed export / reload");
    Check(changed.PID == pid && changed.EncryptionConstant == ec && changed.IsShiny == shiny,
        "gender editing must preserve PID, encryption constant and shiny state");
    Check(maleSave.Data.AsSpan().SequenceEqual(beforeEdit),
        "Info gender edit must not mutate its source save");
    Check(sav.Data.AsSpan().SequenceEqual(baseSaveBytes),
        "Info gender test must not change the original fixture");
    edit.Discard(location);
    Check(edit.GetCurrent(location).Gender == 0, "discard must undo gender changes");

    Check(LumiCompatibility.FormGenderWarning(172, 0, 2) is not null,
        "mixed-gender Pichu must reject Genderless");
    Check(LumiCompatibility.FormGenderWarning(172, 0, 0) is null &&
          LumiCompatibility.FormGenderWarning(172, 0, 1) is null,
        "mixed-gender Pichu must permit both Male and Female");
    var invalid = new PokemonPreviewSession(maleSave);
    candidate = invalid.GetCurrent(location);
    candidate.Gender = 2;
    bool rejected = false;
    try { invalid.StoreDraft(location, candidate); }
    catch (InvalidOperationException) { rejected = true; }
    Check(rejected && invalid.DraftCount == 0,
        "Info gender editor must reject Genderless on mixed-gender species");
    Console.WriteLine("Beedrill Info gender editor PASSED: Male/Female, restricted forms, RAM isolation, checksum, PID, export/reload.");
}


// Pidgey 13.0: scanner must find the same structural Pichu problem that caused
// an in-game crash, without writing to the original or creating hidden drafts.
{
    var source = new SAV8BSLuminescent();
    var wrong = PokemonFactory.CreateBoxPokemon(source, 172, 30);
    wrong.Form = 1; // Spiky-Eared Pichu, female-only in Luminescent
    wrong.Gender = 0; // Intentionally invalid male specimen, synthetic only
    wrong.SetMove(0, 84);
    wrong.HealPP();
    wrong.RefreshChecksum();
    var slot = new PokemonSlot(false, 1, 2);
    source.SetBoxSlotAtIndex(wrong, slot.Box, slot.Slot,
        PKMImportSetting.Skip, PKMImportSetting.Skip);

    // Also check gender-locked base forms and missing-moves review findings.
    var nidoran = PokemonFactory.CreateBoxPokemon(source, 32, 5);
    nidoran.Gender = 1; // Male-only Nidoran♂ written as female
    nidoran.RefreshChecksum();
    source.SetBoxSlotAtIndex(nidoran, 1, 3,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    var magnemite = PokemonFactory.CreateBoxPokemon(source, 81, 5);
    magnemite.Gender = 0; // Genderless species written as male
    magnemite.RefreshChecksum();
    source.SetBoxSlotAtIndex(magnemite, 1, 4,
        PKMImportSetting.Skip, PKMImportSetting.Skip);

    var preview = new PokemonPreviewSession(source);
    byte[] original = (byte[])source.Data.Clone();
    var first = PokemonHealthScanner.Scan(preview);
    Check(first.PokemonChecked == 3,
        "Pidgey scanner should count three occupied synthetic slots");
    Check(first.Findings.Count(x => x.Category == "Gender / form" &&
        x.Level == PokemonHealthScanner.Severity.Incompatible) == 3,
        "Pidgey scanner must detect female-only, male-only and genderless mismatches");
    Check(first.Findings.Any(x => x.Location == slot && x.Category == "Gender / form"),
        "Pidgey scanner did not locate bad Spiky-Eared Pichu at Box 2 slot 3");
    Check(preview.DraftCount == 0 && source.Data.AsSpan().SequenceEqual(original),
        "Pidgey scan must be read-only, even for incompatible records");

    var repaired = preview.GetCurrent(slot);
    repaired.Gender = 1;
    repaired.RefreshChecksum();
    preview.StoreDraft(slot, repaired);
    var current = PokemonHealthScanner.Scan(preview);
    var originals = PokemonHealthScanner.Scan(preview, originalOnly: true);
    Check(!current.Findings.Any(x => x.Location == slot && x.Category == "Gender / form"),
        "Pidgey current scan must see the RAM-only Pichu correction");
    Check(originals.Findings.Any(x => x.Location == slot && x.Category == "Gender / form"),
        "Pidgey original scan must still reveal the untouched source mismatch");
    Check(current.Findings.Any(x => x.Location.Box == 1 && x.Location.Slot == 3
        && x.Category == "Gender / form"),
        "Pidgey scan must preserve other independent findings");
    Check(preview.DraftCount == 1 && source.Data.AsSpan().SequenceEqual(original),
        "Pidgey comparison may not mutate original Pokémon or create extra drafts");
    preview.Discard(slot);
    Check(PokemonHealthScanner.Scan(preview).Findings.Any(x =>
        x.Location == slot && x.Category == "Gender / form"),
        "Pidgey discard must restore the original mismatch");

    Console.WriteLine("Pidgey 13.0 health scan PASSED: full storage, gender restrictions, " +
        "original/current comparison, undo and source isolation.");
}


// Pidgey 13.1: scoped scans must not bleed across party/PC boxes, and
// severity filters must not modify findings or source save bytes.
{
    var source = new SAV8BSLuminescent();
    var wrong = PokemonFactory.CreateBoxPokemon(source, 172, 30);
    wrong.Form = 1;
    wrong.Gender = 0; // intentionally invalid Spiky-Eared Pichu
    wrong.RefreshChecksum();
    source.SetBoxSlotAtIndex(wrong, 1, 2,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    var missingMoves = PokemonFactory.CreateBoxPokemon(source, 25, 5);
    for (int i = 0; i < 4; i++) missingMoves.SetMove(i, 0);
    missingMoves.RefreshChecksum();
    source.SetBoxSlotAtIndex(missingMoves, 2, 0,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    var scopedSession = new PokemonPreviewSession(source);
    var original = (byte[])source.Data.Clone();

    var all = PokemonHealthScanner.Scan(scopedSession);
    var partyScan = PokemonHealthScanner.Scan(scopedSession, scope: PokemonHealthScanner.ScanScope.Party);
    var box2 = PokemonHealthScanner.Scan(scopedSession, scope: PokemonHealthScanner.ScanScope.Box, boxIndex: 1);
    var box3 = PokemonHealthScanner.Scan(scopedSession, scope: PokemonHealthScanner.ScanScope.Box, boxIndex: 2);
    Check(all.PokemonChecked == 2 && all.Incompatible == 1 && all.ToReview == 1,
        "Pidgey 13.1 all-box scan must find independent warnings");
    Check(partyScan.PokemonChecked == 0 && partyScan.Findings.Count == 0,
        "Pidgey 13.1 party scan must not include PC slots");
    Check(box2.PokemonChecked == 1 && box2.Incompatible == 1 && box2.ToReview == 0,
        "Pidgey 13.1 Box 2 scan must only report Pichu");
    Check(box3.PokemonChecked == 1 && box3.Incompatible == 0 && box3.ToReview == 1,
        "Pidgey 13.1 Box 3 scan must only report missing moves");
    Check(PokemonHealthScanner.Filter(all.Findings, PokemonHealthScanner.IssueFilter.Incompatible)
            .Count == 1 &&
          PokemonHealthScanner.Filter(all.Findings, PokemonHealthScanner.IssueFilter.Review)
            .Count == 1,
        "Pidgey 13.1 severity filters must be independent");
    Check(all.Findings.Count == 2,
        "Pidgey 13.1 changing presentation filters must not modify full findings");

    string report = PokemonHealthScanner.FormatReport(box2, "PC Box 2",
        PokemonHealthScanner.IssueFilter.Incompatible);
    Check(report.Contains("Box 2, slot 3") &&
          report.Contains("Pichu") &&
          report.Contains("Original loaded save") == false &&
          report.Contains("Current RAM preview") &&
          report.Contains("\n") &&
          !report.Contains("Trainer ID:") ,
        "Pidgey 13.1 copy report should include only scoped findings, no trainer name");
    bool rejectedInvalidBox = false;
    try
    {
        PokemonHealthScanner.Scan(scopedSession, scope: PokemonHealthScanner.ScanScope.Box,
            boxIndex: source.BoxCount);
    }
    catch (ArgumentOutOfRangeException) { rejectedInvalidBox = true; }
    Check(rejectedInvalidBox, "Pidgey 13.1 invalid PC box must be rejected");
    Check(scopedSession.DraftCount == 0 && source.Data.AsSpan().SequenceEqual(original),
        "Pidgey 13.1 filters/report must be completely read-only");
    Console.WriteLine("Pidgey 13.1 scope/filter/copy report regression PASSED.");
}


// Pidgey 13.2: compare original loaded save vs RAM previews without calling
// a moved, deleted or replaced Pokémon "fixed". Verify both severities,
// box-scoped comparisons, copyable findings and complete source isolation.
{
    var source132 = new SAV8BSLuminescent();
    // Management deletion requires at least one Pokémon in the party.
    // Keep it valid so only the four intentional PC findings appear.
    var partyGuard132 = PokemonFactory.CreateBoxPokemon(source132, 25, 5);
    partyGuard132.SetMove(0, 84);
    partyGuard132.HealPP();
    partyGuard132.RefreshChecksum();
    source132.SetPartySlotAtIndex(partyGuard132, 0,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    var target = new PokemonSlot(false, 1, 2); // Box 2, slot 3
    var still = new PokemonSlot(false, 1, 3); // Box 2, slot 4
    var introduced = new PokemonSlot(false, 2, 0); // Box 3, slot 1
    var removed = new PokemonSlot(false, 2, 1); // Box 3, slot 2

    var pichu = PokemonFactory.CreateBoxPokemon(source132, 172, 30);
    pichu.Form = 1;
    pichu.Gender = 0; // invalid male Spiky-Eared form
    pichu.SetMove(0, 84);
    pichu.HealPP();
    pichu.RefreshChecksum();
    source132.SetBoxSlotAtIndex(pichu, target.Box, target.Slot,
        PKMImportSetting.Skip, PKMImportSetting.Skip);

    var nidoran = PokemonFactory.CreateBoxPokemon(source132, 32, 5);
    nidoran.Gender = 1; // intentionally incompatible Nidoran♂
    nidoran.SetMove(0, 84);
    nidoran.HealPP();
    nidoran.RefreshChecksum();
    source132.SetBoxSlotAtIndex(nidoran, still.Box, still.Slot,
        PKMImportSetting.Skip, PKMImportSetting.Skip);

    var ordinary = PokemonFactory.CreateBoxPokemon(source132, 25, 5);
    ordinary.SetMove(0, 84);
    ordinary.HealPP();
    ordinary.RefreshChecksum();
    source132.SetBoxSlotAtIndex(ordinary, introduced.Box, introduced.Slot,
        PKMImportSetting.Skip, PKMImportSetting.Skip);

    var noMoves = PokemonFactory.CreateBoxPokemon(source132, 25, 5);
    for (int k = 0; k < 4; k++) noMoves.SetMove(k, 0);
    noMoves.RefreshChecksum();
    source132.SetBoxSlotAtIndex(noMoves, removed.Box, removed.Slot,
        PKMImportSetting.Skip, PKMImportSetting.Skip);

    var preview132 = new PokemonPreviewSession(source132);
    byte[] original132 = (byte[])source132.Data.Clone();
    var untouched = PokemonHealthScanner.Compare(preview132);
    Check(untouched.Resolved == 0 && untouched.New == 0 &&
          untouched.CannotVerify == 0 &&
          untouched.Remaining == untouched.Before.Findings.Count,
        "Pidgey 13.2 unedited records should remain, never be called fixed");

    var corrected = preview132.GetCurrent(target);
    corrected.Gender = 1;
    corrected.RefreshChecksum();
    preview132.StoreDraft(target, corrected);
    var newProblem = preview132.GetCurrent(introduced);
    for (int k = 0; k < 4; k++) newProblem.SetMove(k, 0);
    newProblem.RefreshChecksum();
    preview132.StoreDraft(introduced, newProblem);
    preview132.DeletePokemon(removed);

    var comparison = PokemonHealthScanner.Compare(preview132);
    Check(comparison.Resolved == 1 && comparison.Remaining == 1 &&
          comparison.New == 1 && comparison.CannotVerify == 1,
        "Pidgey 13.2 must classify fixed, remaining, newly introduced, and deleted separately");
    Check(comparison.Changes.Any(c => c.Status == PokemonHealthScanner.ChangeStatus.Resolved &&
          c.Issue.Location == target && c.Issue.Category == "Gender / form"),
        "Pidgey 13.2 must show Spiky-Eared Pichu gender correction as resolved");
    Check(comparison.Changes.Any(c => c.Status == PokemonHealthScanner.ChangeStatus.Remaining &&
          c.Issue.Location == still && c.Issue.Category == "Gender / form"),
        "Pidgey 13.2 must show persistent Nidoran gender issue");
    Check(comparison.Changes.Any(c => c.Status == PokemonHealthScanner.ChangeStatus.New &&
          c.Issue.Location == introduced && c.Issue.Category == "No moves"),
        "Pidgey 13.2 must show newly introduced missing moves");
    Check(comparison.Changes.Any(c => c.Status == PokemonHealthScanner.ChangeStatus.CannotVerify &&
          c.Issue.Location == removed && c.Issue.Category == "No moves"),
        "Pidgey 13.2 must NOT call deleted missing-moves Pokémon repaired");

    var boxTwo = PokemonHealthScanner.Compare(preview132,
        PokemonHealthScanner.ScanScope.Box, boxIndex: 1);
    Check(boxTwo.Resolved == 1 && boxTwo.Remaining == 1 &&
          boxTwo.New == 0 && boxTwo.CannotVerify == 0,
        "Pidgey 13.2 Box 2 comparison must exclude Box 3");
    var partyOnly = PokemonHealthScanner.Compare(preview132, PokemonHealthScanner.ScanScope.Party);
    Check(partyOnly.Changes.Count == 0, "Pidgey 13.2 party scope must exclude all PC Pokémon");
    Check(PokemonHealthScanner.FilterChanges(comparison,
        PokemonHealthScanner.IssueFilter.Incompatible).Count == 2 &&
          PokemonHealthScanner.FilterChanges(comparison,
        PokemonHealthScanner.IssueFilter.Review).Count == 2,
        "Pidgey 13.2 issue filters must not mix severities");

    string report132 = PokemonHealthScanner.FormatComparison(boxTwo, "PC Box 2",
        PokemonHealthScanner.IssueFilter.Incompatible);
    Check(report132.Contains("Before vs After") &&
          report132.Contains("resolved") && report132.Contains("remaining") &&
          report132.Contains("Box 2, slot 3") &&
          report132.Contains("Box 2, slot 4") &&
          !report132.Contains("Box 3, slot") &&
          report132.Contains("\n") &&
          !report132.Contains("Trainer ID:"),
        "Pidgey 13.2 report must explain scoped status without disclosing trainer IDs");

    Check(source132.Data.AsSpan().SequenceEqual(original132),
        "Pidgey 13.2 comparisons/copy must not mutate the source save");
    preview132.DiscardAll();
    var reverted = PokemonHealthScanner.Compare(preview132);
    Check(reverted.Resolved == 0 && reverted.New == 0 &&
          reverted.CannotVerify == 0 &&
          reverted.Remaining == reverted.Before.Findings.Count,
        "Pidgey 13.2 discard must restore original findings");
    Check(source132.Data.AsSpan().SequenceEqual(original132),
        "Pidgey 13.2 discard/check must preserve source bytes");
    Console.WriteLine("Pidgey 13.2 before/after PASSED: resolved, remaining, new, unverified, filters, scopes, and source isolation.");
}


// Pidgeotto 14.0: distinguish original BD, original SP and Luminescent
// without relying on a user-editable filename, path or title ID folder.
// Naming is for separate archive copies, never source save mutation.
{
    var oldLumi = new SAV8BSLuminescent { Game = (int)GameVersion.BD };
    var vanillaBD = new SAV8BS { Game = (int)GameVersion.BD };
    var vanillaSP = new SAV8BS { Game = (int)GameVersion.SP };
    var unidentified = new SAV8BS();
    unidentified.MyStatus.ROMCode = 2; // intentionally unsupported on-disk game variant

    Check(SaveExportNaming.ForParsedSave(oldLumi) ==
          SaveExportNaming.GameProfile.LuminescentPlatinum,
        "Pidgeotto must recognise Luminescent by its derived save type before the vanilla BD game ID");
    Check(SaveExportNaming.ForParsedSave(vanillaBD) ==
          SaveExportNaming.GameProfile.BrilliantDiamond,
        "Pidgeotto must recognise original Brilliant Diamond");
    Check(SaveExportNaming.ForParsedSave(vanillaSP) ==
          SaveExportNaming.GameProfile.ShiningPearl,
        "Pidgeotto must recognise original Shining Pearl");
    Check(SaveExportNaming.ForParsedSave(unidentified) ==
          SaveExportNaming.GameProfile.Unknown,
        "Pidgeotto must not guess a game profile when its game ID is absent");

    var fixedDate = new DateTime(2026, 11, 15, 17, 41, 2);
    Check(SaveExportNaming.SuggestedFilename(SaveExportNaming.GameProfile.BrilliantDiamond, fixedDate) ==
          "SaveData-OriginalBD-Edited-20261115-174102.bin",
        "Brilliant Diamond export should carry unambiguous name and timestamp");
    Check(SaveExportNaming.SuggestedFilename(SaveExportNaming.GameProfile.ShiningPearl, fixedDate) ==
          "SaveData-OriginalSP-Edited-20261115-174102.bin",
        "Shining Pearl export should carry unambiguous name and timestamp");
    Check(SaveExportNaming.SuggestedFilename(SaveExportNaming.GameProfile.LuminescentPlatinum, fixedDate) ==
          "SaveData-LuminescentPlatinum-2.2F-Edited-20261115-174102.bin",
        "Luminescent export should carry game and mod version labels");
    Check(SaveExportNaming.SuggestedFolder(SaveExportNaming.GameProfile.LuminescentPlatinum)
          .Contains("Luminescent Platinum"),
        "Pidgeotto must suggest a distinct Luminescent archive folder");
    bool refusedUnknown = false;
    try { _ = SaveExportNaming.SuggestedFilename(SaveExportNaming.GameProfile.Unknown, fixedDate); }
    catch (NotSupportedException) { refusedUnknown = true; }
    Check(refusedUnknown, "Pidgeotto must not label unidentified save contents as a known game");

    Console.WriteLine("Pidgeotto game-aware save archive naming PASSED: BD, SP, Luminescent, unknown blocked.");
}


// Pidgeotto 14.1: package the separately validated save together with an
// explicitly supplied backup, under the exact two names used by the emulator.
// This test uses synthetic bytes ONLY and does not touch real save files.
{
    var sampleSave141 = (byte[])exportedSynthetic.Bytes.Clone();
    var rawSourceBeforeZip141 = (byte[])sav.Data.Clone();
    var sampleBackup141 = new byte[] { 0x42, 0x61, 0x63, 0x6B, 0x75, 0x70, 0x00, 0xFF };
    byte[] saveBeforeZip141 = (byte[])sampleSave141.Clone();
    byte[] backupBeforeZip141 = (byte[])sampleBackup141.Clone();

    PidgeottoEmulatorZip.ValidateBackupName("Backup.bin");
    PidgeottoEmulatorZip.ValidateBackupName("backup.bin");
    bool badNameRejected141 = false;
    try { PidgeottoEmulatorZip.ValidateBackupName("SaveData.bin"); }
    catch (InvalidDataException) { badNameRejected141 = true; }
    Check(badNameRejected141, "Pidgeotto must not accept SaveData.bin as the backup");

    var emulatorZip141 = PidgeottoEmulatorZip.Build(sampleSave141, sampleBackup141);
    PidgeottoEmulatorZip.Verify(emulatorZip141, sampleSave141, sampleBackup141);
    using (var zipStream141 = new MemoryStream(emulatorZip141, writable: false))
    using (var zipped141 = new System.IO.Compression.ZipArchive(zipStream141,
        System.IO.Compression.ZipArchiveMode.Read))
    {
        Check(zipped141.Entries.Count == 2 &&
              zipped141.Entries.Any(e => e.FullName == "SaveData.bin") &&
              zipped141.Entries.Any(e => e.FullName == "Backup.bin") &&
              zipped141.Entries.All(e => !e.FullName.Contains('/')),
              "Pidgeotto emulator ZIP must contain exactly two files at its root");
    }

    bool rejectedWrongSave141 = false;
    try
    {
        var corruptExpected141 = (byte[])sampleSave141.Clone();
        corruptExpected141[0] ^= 1;
        PidgeottoEmulatorZip.Verify(emulatorZip141, corruptExpected141, sampleBackup141);
    }
    catch (InvalidDataException) { rejectedWrongSave141 = true; }
    Check(rejectedWrongSave141, "ZIP verification must reject a mismatched SaveData.bin");

    bool rejectedWrongBackup141 = false;
    try { PidgeottoEmulatorZip.Verify(emulatorZip141, sampleSave141, new byte[] { 42 }); }
    catch (InvalidDataException) { rejectedWrongBackup141 = true; }
    Check(rejectedWrongBackup141, "ZIP verification must reject a mismatched Backup.bin");

    bool rejectedEmptyBackup141 = false;
    try { _ = PidgeottoEmulatorZip.Build(sampleSave141, Array.Empty<byte>()); }
    catch (InvalidDataException) { rejectedEmptyBackup141 = true; }
    Check(rejectedEmptyBackup141, "ZIP builder must reject an empty backup");

    bool rejectedUnknownZip141 = false;
    try
    {
        _ = PidgeottoEmulatorZip.SuggestedFilename(
            SaveExportNaming.GameProfile.Unknown, new DateTime(2026, 11, 15, 18, 0, 1));
    }
    catch (NotSupportedException) { rejectedUnknownZip141 = true; }
    Check(rejectedUnknownZip141, "ZIP builder must not label unidentified game data");
    Check(PidgeottoEmulatorZip.SuggestedFilename(
        SaveExportNaming.GameProfile.LuminescentPlatinum,
        new DateTime(2026, 11, 15, 18, 0, 1)) ==
        "PokeLab-LuminescentPlatinum-2.2F-EmulatorImport-20261115-180001.zip",
        "Game-aware emulator ZIP filename was not generated correctly");
    Check(sampleSave141.AsSpan().SequenceEqual(saveBeforeZip141) &&
          sampleBackup141.AsSpan().SequenceEqual(backupBeforeZip141) &&
          sav.Data.AsSpan().SequenceEqual(rawSourceBeforeZip141),
        "ZIP creation must never mutate the original source or selected backup");

    Console.WriteLine("Pidgeotto 14.1 emulator ZIP PASSED: exact root filenames, byte verification, mismatch rejection and source isolation.");
}


// Pidgeotto 14.3: Send to… and Copy to… must only offer genuinely free
// destinations, never overwrite occupied PC records or move the last party
// Pokémon away. All operations stay in RAM and preserve source bytes.
{
    var source143 = new SAV8BSLuminescent();
    var firstParty143 = PokemonFactory.CreateBoxPokemon(source143, 25, 5);
    firstParty143.SetMove(0, 84);
    firstParty143.HealPP();
    firstParty143.RefreshChecksum();
    source143.SetPartySlotAtIndex(firstParty143, 0,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    var cleffa143 = PokemonFactory.CreateBoxPokemon(source143, 173, 5);
    cleffa143.SetMove(0, 1);
    cleffa143.HealPP();
    cleffa143.RefreshChecksum();
    source143.SetBoxSlotAtIndex(cleffa143, 1, 2,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    var clip143 = new PokemonSlot(false, 1, 2);
    var party143 = new PokemonSlot(true, 0, 0);
    var session143 = new PokemonPreviewSession(source143);
    var sourceBytes143 = (byte[])source143.Data.Clone();

    var valid143 = PokemonSendTo.Available(session143, clip143, copy: false);
    Check(valid143.Any(d => d.Slot.IsParty && d.Slot.Slot == 1),
        "Send to should offer the next free party position");
    Check(valid143.Any(d => !d.Slot.IsParty && d.Slot.Box == 1 &&
          d.Slot.Slot == 0 && d.FreeSlots == source143.BoxSlotCount - 1),
        "Send to should offer Box 2's first empty PC slot, never Cleffa's occupied slot");
    Check(PokemonSendTo.Available(session143, clip143, copy: true)
            .All(d => !d.Slot.IsParty && d.Slot != clip143),
        "Copy to must never include party or the occupied source slot");
    Check(PokemonSendTo.Available(session143, party143, copy: false).Count == 0,
        "Send to must not remove the last Pokémon from the party");
    Check(PokemonSendTo.Available(session143, party143, copy: true).Count > 0,
        "Copy to should still permit a party member to be cloned to PC");

    // Full boxes must be hidden from the picker rather than offering swaps.
    for (int i = 0; i < source143.BoxSlotCount; i++)
        source143.SetBoxSlotAtIndex(firstParty143, 3, i,
            PKMImportSetting.Skip, PKMImportSetting.Skip);
    session143 = new PokemonPreviewSession(source143);
    sourceBytes143 = (byte[])source143.Data.Clone();
    Check(!PokemonSendTo.Available(session143, clip143, copy: false)
        .Any(x => x.Slot.Box == 3 && !x.Slot.IsParty),
        "Send to must hide entirely full PC boxes");

    var cloneTarget143 = PokemonSendTo.Available(session143, clip143, copy: true)
        .First(d => !d.Slot.IsParty && d.Slot.Box == 2);
    session143.ClonePokemon(clip143, cloneTarget143.Slot);
    Check(session143.GetCurrent(clip143).Species == 173 &&
          session143.GetCurrent(cloneTarget143.Slot).Species == 173,
        "Copy to should preserve both the original and copied Pokémon");
    Check(source143.Data.AsSpan().SequenceEqual(sourceBytes143),
        "Copy to must never change the loaded save");
    var toParty143 = PokemonSendTo.Available(session143, clip143, copy: false)
        .First(x => x.Slot.IsParty);
    session143.MovePokemon(clip143, toParty143.Slot);
    Check(session143.PartyCount == 2 &&
          session143.GetCurrent(clip143).Species == 0 &&
          session143.GetCurrent(toParty143.Slot).Species == 173,
        "Send to Party should append in a free party slot and clear PC source");
    Check(source143.Data.AsSpan().SequenceEqual(sourceBytes143),
        "Send to Party must remain RAM-only");
    session143.UndoManagement();
    Check(session143.PartyCount == 1 && session143.GetCurrent(clip143).Species == 173,
        "Undo must restore the original party count and source location");
    Console.WriteLine("Pidgeotto 14.3 Send to/Copy to PASSED: party capacity, full boxes, clones, moves and undo.");
}


// Pidgeotto 14.5 Mirror Move: horizontal box swipes are independent of
// vertical scrolling, stationary holds, native Pokémon dragging and pinch.
{
    var motion145 = new PokemonTouchMotion();
    const float density145 = 2.0f;
    motion145.Begin(600, 500, 1000, startedInsideBox: true);
    Check(!motion145.Move(606, 505, density145) && !motion145.MovedBeyondHold,
        "A stationary hold should stay eligible for the Pokémon menu");
    Check(motion145.Pressed, "Stationary finger should remain pressed");
    motion145.Reset();
    Check(!motion145.Pressed, "Cancel should clear any held gesture");

    motion145.Begin(600, 500, 2000, startedInsideBox: true);
    Check(motion145.Move(520, 504, density145) && motion145.MovedBeyondHold,
        "Real horizontal movement must cancel a pending hold menu");
    Check(motion145.Finish(360, 505, 2250, density145, false, false) == 1,
        "Swipe LEFT on PC grid should navigate to next box");

    motion145.Begin(200, 500, 2400, startedInsideBox: true);
    Check(motion145.Finish(430, 510, 2640, density145, false, false) == -1,
        "Swipe RIGHT should navigate to previous box");

    motion145.Begin(600, 500, 2800, startedInsideBox: true);
    Check(motion145.Finish(585, 110, 3010, density145, false, false) == 0,
        "Vertical ScrollView motion must never change PC box");

    motion145.Begin(600, 500, 3200, startedInsideBox: false);
    Check(motion145.Finish(300, 500, 3400, density145, false, false) == 0,
        "Swipes starting outside PC content must not navigate boxes");

    motion145.Begin(600, 500, 3500, startedInsideBox: true);
    Check(motion145.Finish(300, 500, 3700, density145, true, false) == 0,
        "A native drag to an edge must not be mistaken for a normal swipe");

    motion145.Begin(600, 500, 3800, startedInsideBox: true);
    Check(motion145.Finish(300, 500, 4000, density145, false, true) == 0,
        "A visible Pokémon menu must suppress PC swipe navigation");

    Check(PokemonTouchMotion.ClassifySwipe(-200, 20, 1500, density145) == 0,
        "Long leisurely dragging must not trigger a swipe");
    Check(PokemonTouchMotion.ClassifySwipe(-200, 160, 250, density145) == 0,
        "Diagonal scrolling must not trigger a box switch");
    Check(PokemonTouchMotion.ClassifySwipe(-40, 0, 250, density145) == 0,
        "A small swipe must not trigger a box switch");

    Console.WriteLine("Pidgeotto 14.5 Mirror Move PASSED: hold/drag, swipe directions, scroll, bounds and safety.");
}


// Fearow #022 Fold6 QA8 regression: Android DragStarting is delivered
// when a finger long-presses a card, BEFORE it moves to a drop target.
// If either save profile cancels that event for a stationary finger, the
// current gesture can never restart and drop, exactly as seen on Fold6.
// This independent touch classifier still lets movement and PC-box swipes
// be measured, but does not own whether MAUI is permitted to start dragging.
{
    var held = new PokemonTouchMotion();
    held.Begin(230, 390, 100, startedInsideBox: false);
    Check(held.Pressed && !held.MovedBeyondHold,
        "An Android long-press starts stationary and must not block native drag");
    Check(!held.Move(235, 393, density: 2.0f) && held.Pressed,
        "A normal stationary long-click can initiate the Android drag without pre-motion");
    Check(held.Move(300, 420, density: 2.0f) && held.MovedBeyondHold,
        "Native drag movement is observed after the long-click, not required before it");
    held.Reset();
    Check(!held.Pressed && !held.MovedBeyondHold,
        "Finger release, cancellation and Fold6 reflow must clear gesture state");
    Console.WriteLine("Fearow #022 Android long-click drag/drop intent regression PASSED");
}


// Pidgeot #018 recovery regression: batch Trash and Undo are RAM-only.
// The last Party Pokémon must never be removable. This uses a synthetic save
// and verifies the original bytes remain untouched throughout.
{
    var source018 = new SAV8BSLuminescent();
    var keeper018 = PokemonFactory.CreateBoxPokemon(source018, 25, 5);
    keeper018.SetMove(0, 84);
    keeper018.HealPP();
    keeper018.RefreshChecksum();
    source018.SetPartySlotAtIndex(keeper018, 0,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    var first018 = PokemonFactory.CreateBoxPokemon(source018, 133, 5);
    first018.SetMove(0, 33);
    first018.HealPP();
    first018.RefreshChecksum();
    var second018 = PokemonFactory.CreateBoxPokemon(source018, 172, 5);
    second018.SetMove(0, 84);
    second018.HealPP();
    second018.RefreshChecksum();
    var slotA018 = new PokemonSlot(false, 1, 6);
    var slotB018 = new PokemonSlot(false, 1, 7);
    source018.SetBoxSlotAtIndex(first018, slotA018.Box, slotA018.Slot,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    source018.SetBoxSlotAtIndex(second018, slotB018.Box, slotB018.Slot,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    byte[] before018 = (byte[])source018.Data.Clone();
    var session018 = new PokemonPreviewSession(source018);
    Check(!session018.CanUndoTrash, "fresh Pidgeot session must not offer Trash Undo");
    session018.DeletePokemonBatch(new[] { slotA018, slotB018 });
    Check(session018.GetCurrent(slotA018).Species == 0 &&
          session018.GetCurrent(slotB018).Species == 0 &&
          session018.CanUndoTrash &&
          session018.PartyCount == 1,
        "Pidgeot group Trash must remove both PC Pokémon only in RAM");
    Check(source018.Data.AsSpan().SequenceEqual(before018),
        "Pidgeot group Trash must not mutate the loaded save bytes");
    session018.UndoTrash();
    Check(session018.GetCurrent(slotA018).Species == 133 &&
          session018.GetCurrent(slotB018).Species == 172 &&
          session018.PartyCount == 1 && !session018.CanUndoTrash,
        "Pidgeot group Undo must restore original PC slots and party");
    Check(source018.Data.AsSpan().SequenceEqual(before018),
        "Pidgeot Undo must never mutate the loaded save bytes");
    bool lastPartyRefused018 = false;
    try { session018.DeletePokemonBatch(new[] { new PokemonSlot(true, 0, 0) }); }
    catch (InvalidOperationException) { lastPartyRefused018 = true; }
    Check(lastPartyRefused018 && session018.PartyCount == 1 &&
          session018.GetCurrent(slotA018).Species == 133 &&
          source018.Data.AsSpan().SequenceEqual(before018),
        "Pidgeot must refuse deleting the last Party Pokémon without side effects");
    session018.DeletePokemon(slotA018); // The glass action menu uses single Delete.
    Check(session018.GetCurrent(slotA018).Species == 0 && session018.CanUndoManagement,
        "Pidgeot glass-menu Delete must be undoable in RAM");
    session018.UndoManagement();
    Check(session018.GetCurrent(slotA018).Species == 133 &&
          source018.Data.AsSpan().SequenceEqual(before018),
        "Pidgeot glass-menu Undo must restore the Pokémon and preserve source bytes");
    Console.WriteLine("Pidgeot #018 RAM Trash/Undo PASSED: group remove, exact slots restored, last Party guard, glass-menu delete.");
}


// Pidgeot #018 glass edge-navigation regression. Test the policy used by
// edge DragOver, not merely existence of labels or on-screen arrow assets.
{
    static bool CanEdge018(int boxIndex, int boxCount, int direction,
        int elapsedMs = 550, int cooldownMs = 900) =>
        BoxEdgeNavigationPolicy.CanSwitch(boxIndex, boxCount, direction,
            TimeSpan.FromMilliseconds(elapsedMs),
            TimeSpan.FromMilliseconds(cooldownMs));

    Check(CanEdge018(1, 40, -1) && CanEdge018(1, 40, 1),
        "Glass edge arrows should navigate in both directions from a middle PC box");
    Check(!CanEdge018(0, 40, -1),
        "Glass left edge must not wrap before the first PC box");
    Check(!CanEdge018(39, 40, 1),
        "Glass right edge must not wrap past the final PC box");
    Check(!CanEdge018(-1, 40, 1) && !CanEdge018(40, 40, -1) &&
          !CanEdge018(0, 0, 1),
        "Invalid box index and empty box lists must not switch");
    Check(!CanEdge018(1, 40, 0) && !CanEdge018(1, 40, 2),
        "Only one-box left/right steps can be requested");
    Check(!CanEdge018(1, 40, 1, elapsedMs: 549) &&
          CanEdge018(1, 40, 1, elapsedMs: 550),
        "Glass edge hover must be deliberate, not an accidental brief drag");
    Check(!CanEdge018(1, 40, 1, cooldownMs: 899) &&
          CanEdge018(1, 40, 1, cooldownMs: 900),
        "Glass edge must not rapidly skip boxes before its cooldown");
    Check(!CanEdge018(0, 1, 1) && !CanEdge018(0, 1, -1),
        "No glass edge navigation is possible when only one box exists");
    Console.WriteLine("Pidgeot #018 glass edge navigation PASSED: bounds, both directions, hover and cooldown.");
}


// Pidgeot 18.0.3 unified Undo regression: both the mini-menu and main
// toolbar now expose the same CanUndoManagement history after move/copy/
// single Delete/group Trash. This is synthetic; the loaded save is immutable.
{
    var sourceUndo183 = new SAV8BSLuminescent();
    var partyUndo183 = PokemonFactory.CreateBoxPokemon(sourceUndo183, 25, 5);
    partyUndo183.SetMove(0, 84);
    partyUndo183.HealPP();
    partyUndo183.RefreshChecksum();
    sourceUndo183.SetPartySlotAtIndex(partyUndo183, 0,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    var monUndo183 = PokemonFactory.CreateBoxPokemon(sourceUndo183, 133, 5);
    monUndo183.SetMove(0, 33);
    monUndo183.HealPP();
    monUndo183.RefreshChecksum();
    var originUndo183 = new PokemonSlot(false, 0, 0);
    var destUndo183 = new PokemonSlot(false, 1, 0);
    sourceUndo183.SetBoxSlotAtIndex(monUndo183, originUndo183.Box, originUndo183.Slot,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    byte[] sourceBytesUndo183 = (byte[])sourceUndo183.Data.Clone();
    var previewUndo183 = new PokemonPreviewSession(sourceUndo183);
    Check(!previewUndo183.CanUndoManagement && !previewUndo183.CanUndoTrash,
        "New session must have no available management Undo");

    previewUndo183.MovePokemon(originUndo183, destUndo183);
    Check(previewUndo183.CanUndoManagement && !previewUndo183.CanUndoTrash &&
          previewUndo183.GetCurrent(originUndo183).Species == 0 &&
          previewUndo183.GetCurrent(destUndo183).Species == 133,
        "Moving between PC boxes must enable unified Undo, not only Trash Undo");
    previewUndo183.UndoManagement();
    Check(!previewUndo183.CanUndoManagement &&
          previewUndo183.GetCurrent(originUndo183).Species == 133 &&
          previewUndo183.GetCurrent(destUndo183).Species == 0,
        "Unified Undo must restore a moved Pokémon to its original box");

    previewUndo183.ClonePokemon(originUndo183, destUndo183);
    Check(previewUndo183.CanUndoManagement && !previewUndo183.CanUndoTrash &&
          previewUndo183.GetCurrent(destUndo183).Species == 133,
        "Copy to another PC box must enable unified Undo");
    previewUndo183.UndoManagement();
    Check(previewUndo183.GetCurrent(destUndo183).Species == 0 &&
          previewUndo183.GetCurrent(originUndo183).Species == 133,
        "Unified Undo must remove the copied Pokémon without removing its source");

    previewUndo183.DeletePokemon(originUndo183);
    Check(previewUndo183.CanUndoManagement && !previewUndo183.CanUndoTrash &&
          previewUndo183.GetCurrent(originUndo183).Species == 0,
        "Mini-menu single Delete must enable toolbar Undo");
    previewUndo183.UndoManagement();
    Check(previewUndo183.GetCurrent(originUndo183).Species == 133 &&
          !previewUndo183.CanUndoManagement,
        "Unified Undo must restore a single deleted Pokémon");

    previewUndo183.DeletePokemonBatch(new[] { originUndo183 });
    Check(previewUndo183.CanUndoManagement && previewUndo183.CanUndoTrash,
        "Group Trash must enable the unified Undo button");
    previewUndo183.UndoManagement();
    Check(previewUndo183.GetCurrent(originUndo183).Species == 133 &&
          !previewUndo183.CanUndoManagement && !previewUndo183.CanUndoTrash &&
          sourceUndo183.Data.AsSpan().SequenceEqual(sourceBytesUndo183),
        "Unified Undo must restore group Trash and leave loaded save bytes untouched");
    Console.WriteLine("Pidgeot 18.0.3 unified Undo PASSED: move, copy, single Delete, group Trash, original-byte isolation.");
}


// Pidgeot 18.0.4 title-ID ZIP regression: a Luminescent Platinum 2.2F save
// running on Brilliant Diamond retains its bytes but imports under the BASE
// game's title-ID directory. Also retain explicit flat ZIP for manual use.
{
    const string bd184 = PidgeottoEmulatorZip.BrilliantDiamondTitleId;
    const string sp184 = PidgeottoEmulatorZip.ShiningPearlTitleId;
    Check(bd184 == "0100000011D90000" && sp184 == "010018E011D92000",
        "Pidgeot import title IDs must be known BD and SP IDs");
    Check(PidgeottoEmulatorZip.SuggestTitleId(SaveExportNaming.GameProfile.LuminescentPlatinum) == bd184 &&
          PidgeottoEmulatorZip.SuggestTitleId(SaveExportNaming.GameProfile.BrilliantDiamond) == bd184 &&
          PidgeottoEmulatorZip.SuggestTitleId(SaveExportNaming.GameProfile.ShiningPearl) == sp184,
        "Luminescent mod on Brilliant Diamond must use the underlying game's title ID");

    var save184 = new byte[] { 0xA1, 0x22, 0xFF, 0x3C };
    var backup184 = new byte[] { 0x42, 0x44, 0x00, 0x7A };
    byte[] originalSave184 = (byte[])save184.Clone();
    byte[] originalBackup184 = (byte[])backup184.Clone();
    byte[] import184 = PidgeottoEmulatorZip.BuildTitleIdImport(save184, backup184, bd184);
    PidgeottoEmulatorZip.VerifyTitleIdImport(import184, save184, backup184, bd184);

    using (var ms184 = new MemoryStream(import184, writable: false))
    using (var zip184 = new System.IO.Compression.ZipArchive(ms184,
        System.IO.Compression.ZipArchiveMode.Read))
    {
        Check(zip184.Entries.Count == 2 &&
              zip184.Entries.Any(e => e.FullName == bd184 + "/SaveData.bin") &&
              zip184.Entries.Any(e => e.FullName == bd184 + "/Backup.bin") &&
              zip184.Entries.All(e => e.FullName.StartsWith(bd184 + "/", StringComparison.Ordinal)),
            "Brilliant Diamond ZIP must have exactly two files inside title-ID root folder");
    }

    bool rejectedWrongTitle184 = false;
    try { PidgeottoEmulatorZip.VerifyTitleIdImport(import184, save184, backup184, sp184); }
    catch (InvalidDataException) { rejectedWrongTitle184 = true; }
    Check(rejectedWrongTitle184, "ZIP verification must reject a mismatch with the selected game title");

    bool rejectedFakeTitle184 = false;
    try { _ = PidgeottoEmulatorZip.BuildTitleIdImport(save184, backup184, "../anything"); }
    catch (InvalidDataException) { rejectedFakeTitle184 = true; }
    Check(rejectedFakeTitle184, "ZIP must reject unrecognised/path traversal title IDs");

    var wrongSave184 = (byte[])save184.Clone();
    wrongSave184[0] ^= 1;
    bool rejectedEditedMismatch184 = false;
    try { PidgeottoEmulatorZip.VerifyTitleIdImport(import184, wrongSave184, backup184, bd184); }
    catch (InvalidDataException) { rejectedEditedMismatch184 = true; }
    Check(rejectedEditedMismatch184, "Title-ID ZIP verification must reject changed save bytes");

    byte[] flat184 = PidgeottoEmulatorZip.Build(save184, backup184);
    PidgeottoEmulatorZip.Verify(flat184, save184, backup184);
    Check(!flat184.AsSpan().SequenceEqual(import184),
        "Flat manual archive and title-ID import ZIP must have different layouts");
    Check(save184.AsSpan().SequenceEqual(originalSave184) &&
          backup184.AsSpan().SequenceEqual(originalBackup184),
        "ZIP packaging must not mutate the edited save or selected backup");
    Console.WriteLine("Pidgeot 18.0.4 title-ID ZIP PASSED: Luminescent on BD, strict root, byte validation, safe flat fallback.");
}


// Pidgeot #018 stable baseline: clean-checksum export + Luminescent title-ID ZIP.
// An entirely synthetic checksum-valid source must remain unchanged, and the
// exported copy must survive parsing with an intact edited Pokémon. This is
// distinct from the recorded user's original-MD5-mismatch gameplay test.
{
    var cleanSeed = new SAV8BSLuminescent();
    cleanSeed.MyStatus.OT = "CLEAN_TEST";
    var partyGuard = PokemonFactory.CreateBoxPokemon(cleanSeed, 25, 5);
    partyGuard.SetMove(0, 84);
    partyGuard.HealPP();
    partyGuard.RefreshChecksum();
    cleanSeed.SetPartySlotAtIndex(partyGuard, 0,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    var meowth = PokemonFactory.CreateBoxPokemon(cleanSeed, 52, 12);
    meowth.SetMove(0, 10); // Scratch
    meowth.HealPP();
    meowth.RefreshChecksum();
    var cleanSlot = new PokemonSlot(false, 1, 0); // Box 2, slot 1
    cleanSeed.SetBoxSlotAtIndex(meowth, cleanSlot.Box, cleanSlot.Slot,
        PKMImportSetting.Skip, PKMImportSetting.Skip);

    byte[] cleanInput = cleanSeed.Write();
    var cleanParsed = SaveUtil.GetVariantSAV((byte[])cleanInput.Clone()) as SAV8BSLuminescent;
    Check(cleanParsed is not null && cleanParsed.ChecksumsValid,
        "Synthetic pristine Luminescent source must start with a VALID original MD5");
    var untouched = (byte[])cleanParsed!.Data.Clone();
    var cleanSession = new PokemonPreviewSession(cleanParsed);
    var editedMeowth = cleanSession.GetCurrent(cleanSlot);
    int originalIv = editedMeowth.IV_HP;
    editedMeowth.IV_HP = (originalIv + 1) % 32;
    editedMeowth.RefreshChecksum();
    cleanSession.StoreDraft(cleanSlot, editedMeowth);
    var exported = SaveExportService.BuildValidatedCopy(cleanSession);
    Check(exported.OriginalChecksumValid,
        "Clean-source export must report OriginalChecksumValid=true");
    Check(cleanInput.AsSpan().SequenceEqual(untouched) &&
          cleanParsed.Data.AsSpan().SequenceEqual(untouched),
        "Clean-source export must not mutate the original save or parsed instance");
    var verified = SaveUtil.GetVariantSAV((byte[])exported.Bytes.Clone()) as SAV8BSLuminescent;
    Check(verified is not null && verified.ChecksumsValid &&
          verified.GetBoxSlotAtIndex(cleanSlot.Box, cleanSlot.Slot).Species == 52 &&
          verified.GetBoxSlotAtIndex(cleanSlot.Box, cleanSlot.Slot).IV_HP == editedMeowth.IV_HP,
        "Clean-source edited Meowth must survive checksum validation and reload");

    // A synthetic Backup.bin fixture can verify ZIP structure and byte safety;
    // only a real matching backup can establish compatibility with an emulator.
    byte[] fakeBackup = new byte[] { 0x42, 0x4B, 0x50, 0x01 };
    byte[] pristineBackup = (byte[])fakeBackup.Clone();
    byte[] cleanImportZip018 = PidgeottoEmulatorZip.BuildTitleIdImport(
        exported.Bytes, fakeBackup, PidgeottoEmulatorZip.BrilliantDiamondTitleId);
    PidgeottoEmulatorZip.VerifyTitleIdImport(
        cleanImportZip018, exported.Bytes, fakeBackup, PidgeottoEmulatorZip.BrilliantDiamondTitleId);
    Check(fakeBackup.AsSpan().SequenceEqual(pristineBackup) &&
          cleanParsed.Data.AsSpan().SequenceEqual(untouched),
        "Clean source ZIP packaging must not mutate the original save or selected backup fixture");
    Console.WriteLine("Pidgeot #018 clean-checksum export PASSED: original MD5 valid, edited Meowth roundtrip, title-ID archive, source isolation.");
}


// Rattata #019: sorting is a REAL, undoable PC-slot edit, not merely a UI filter.
// The new exported copy must preserve the order, keep edited Pokémon records
// intact, leave the Party unchanged and never mutate the imported source.
{
    var sortSave = new SAV8BSLuminescent();
    sortSave.MyStatus.OT = "SORT_TEST";
    var guard = PokemonFactory.CreateBoxPokemon(sortSave, 25, 10);
    guard.SetMove(0, 84);
    guard.HealPP();
    guard.RefreshChecksum();
    sortSave.SetPartySlotAtIndex(guard, 0, PKMImportSetting.Skip, PKMImportSetting.Skip);
    var specs = new (int Position, ushort Species, DateOnly Met)[]
    {
        (0, 41, new DateOnly(2022, 4, 1)),  // Zubat
        (2, 133, new DateOnly(2026, 11, 10)), // Eevee
        (4, 25, new DateOnly(2024, 6, 4)),   // Pikachu
        (6, 74, new DateOnly(2020, 5, 2)),   // Geodude
    };
    foreach (var (position, species, met) in specs)
    {
        var pk = PokemonFactory.CreateBoxPokemon(sortSave, species, 12);
        pk.MetDate = met;
        pk.SetMove(0, 33); // Tackle (synthetic movement fixture)
        pk.HealPP();
        pk.RefreshChecksum();
        sortSave.SetBoxSlotAtIndex(pk, 0, position, PKMImportSetting.Skip, PKMImportSetting.Skip);
    }
    byte[] sortSource = sortSave.Write();
    var clean = SaveUtil.GetVariantSAV((byte[])sortSource.Clone()) as SAV8BSLuminescent;
    Check(clean is not null && clean.ChecksumsValid, "sort fixture must begin checksum-valid");
    var sorting = new PokemonPreviewSession(clean!);
    var eeveeSlot = new PokemonSlot(false, 0, 2);
    var draft = sorting.GetCurrent(eeveeSlot);
    draft.IV_HP = 31;
    sorting.StoreDraft(eeveeSlot, draft);
    ushort originalParty = sorting.GetCurrent(new PokemonSlot(true, 0, 0)).Species;

    int alphaChanged = sorting.SortBox(0, PokemonBoxSortOrder.Alphabetical);
    Check(alphaChanged > 0 && sorting.CanUndoManagement, "alphabetical sort should be an undoable edit");
    ushort[] alpha = [133, 74, 25, 41];
    for (int i = 0; i < alpha.Length; i++)
        Check(sorting.GetCurrent(new PokemonSlot(false, 0, i)).Species == alpha[i],
            "A-Z sorting order incorrect");
    Check(sorting.GetCurrent(new PokemonSlot(false, 0, 0)).IV_HP == 31,
        "A-Z sort discarded a previously edited IV");
    Check(sorting.GetCurrent(new PokemonSlot(false, 0, 4)).Species == 0,
        "sorting should compact empty PC slots to the end");
    Check(sorting.SortBox(0, PokemonBoxSortOrder.Alphabetical) == 0,
        "repeated identical sort should be a no-op with no new Undo entry");

    var alphaExport = SaveExportService.BuildValidatedCopy(sorting);
    var alphaReload = SaveUtil.GetVariantSAV((byte[])alphaExport.Bytes.Clone()) as SAV8BSLuminescent;
    Check(alphaReload is not null && alphaReload.ChecksumsValid, "sort export checksum invalid");
    for (int i = 0; i < alpha.Length; i++)
        Check(alphaReload!.GetBoxSlotAtIndex(0, i).Species == alpha[i],
            "A-Z slot positions were not persisted in exported save");
    Check(alphaReload!.GetBoxSlotAtIndex(0, 0).IV_HP == 31,
        "export lost a pre-existing Pokémon draft during sorting");
    Check(alphaReload.GetPartySlotAtIndex(0).Species == originalParty &&
          sorting.PartyCount == 1,
        "PC-only sort must not alter the Party");
    Check(sortSource.AsSpan().SequenceEqual(clean.Data) &&
          clean.Data.AsSpan().SequenceEqual(sortSource),
        "sorting or export modified the original save");

    sorting.UndoManagement();
    for (int i = 0; i < specs.Length; i++)
        Check(sorting.GetCurrent(new PokemonSlot(false, 0, specs[i].Position)).Species == specs[i].Species,
            "Undo did not restore original Pokémon slots");
    Check(sorting.GetCurrent(eeveeSlot).IV_HP == 31,
        "Undo did not preserve edits present before sorting");

    sorting.SortBox(0, PokemonBoxSortOrder.PokedexNumber);
    ushort[] numerical = [25, 41, 74, 133];
    for (int i = 0; i < numerical.Length; i++)
        Check(sorting.GetCurrent(new PokemonSlot(false, 0, i)).Species == numerical[i],
            "numeric sorting order incorrect");
    sorting.UndoManagement();

    sorting.SortBox(0, PokemonBoxSortOrder.RecentlyMet);
    ushort[] recent = [133, 25, 41, 74];
    for (int i = 0; i < recent.Length; i++)
        Check(sorting.GetCurrent(new PokemonSlot(false, 0, i)).Species == recent[i],
            "recently-met sorting order incorrect");
    sorting.UndoManagement();
    Check(sortSource.AsSpan().SequenceEqual(clean.Data),
        "sort/undo must never mutate the source bytes");
    Console.WriteLine("Rattata #019 PC sort PASSED: A-Z, Dex number, recent met, compact slots, one Undo, export/reload and original isolation.");
}


// Experimental Rattata Hinge Hold policy: should never activate on flat
// phones, off-centre gestures, short touches or without a reliable sensor.
// This pure policy cannot mutate Pokémon data or touch the imported save.
{
    var p = PokemonHingeHoldPolicy.RequiredHover;
    Check(p >= TimeSpan.FromMilliseconds(250), "hinge requires a deliberate dwell");
    Check(PokemonHingeHoldPolicy.IsActive(
        true, "book", 85, true, false, false), "half-open Book must permit Hinge Hold");
    Check(PokemonHingeHoldPolicy.IsActive(
        true, "flex", 100, true, false, false), "half-open Flex must permit Hinge Hold");
    foreach (var layout in new[] { "book", "flex" })
    {
        Check(!PokemonHingeHoldPolicy.IsActive(
            false, layout, 90, true, false, false), "opt-out must disable hinge catch");
        Check(!PokemonHingeHoldPolicy.IsActive(
            true, layout, null, true, false, false), "unknown hinge angle must disable");
        Check(!PokemonHingeHoldPolicy.IsActive(
            true, layout, 178, true, false, false), "flat screen must disable");
        Check(!PokemonHingeHoldPolicy.IsActive(
            true, layout, 0, true, false, false), "closed screen must disable");
        Check(!PokemonHingeHoldPolicy.IsActive(
            true, layout, 90, false, false, false), "no save disables");
        Check(!PokemonHingeHoldPolicy.IsActive(
            true, layout, 90, true, true, false), "open drawer disables");
        Check(!PokemonHingeHoldPolicy.IsActive(
            true, layout, 90, true, false, true), "multi-selection disables");
        Check(!PokemonHingeHoldPolicy.CanCatch(
            true, layout, 90, true, false, false, 1, p - TimeSpan.FromMilliseconds(1)),
            "a fast pass across the hinge must not latch a Pokémon");
        Check(!PokemonHingeHoldPolicy.CanCatch(
            true, layout, 90, true, false, false, 2, p),
            "multi-Pokémon hold must be disallowed");
        Check(PokemonHingeHoldPolicy.CanCatch(
            true, layout, 90, true, false, false, 1, p),
            "a deliberate half-folded single-Pokémon hinge dwell should latch");
    }
    Check(!PokemonHingeHoldPolicy.IsActive(
        true, "phone", 85, true, false, false), "phone mode disables hold");
    Check(!PokemonHingeHoldPolicy.IsActive(
        true, "side", 85, true, false, false), "flat side mode disables hold");
    Check(PokemonHingeHoldPolicy.MatchesSource(25, 0, 123, 456, 25, 0, 123, 456),
        "source identity must match exactly");
    Check(!PokemonHingeHoldPolicy.MatchesSource(25, 0, 123, 456, 25, 0, 123, 457),
        "changed encryption constant must refuse a stale source");
    Check(!PokemonHingeHoldPolicy.MatchesSource(25, 0, 123, 456, 25, 1, 123, 456),
        "changed form must refuse a stale source");
    Check(!PokemonHingeHoldPolicy.MatchesSource(0, 0, 123, 456, 0, 0, 123, 456),
        "empty Pokémon slot cannot become held");
    Console.WriteLine("Rattata Hinge Hold policy PASSED: opt-in, sensor, fold, single drag, dwell, source identity.");
}


// Spearow #021 synthetic original Brilliant Diamond: RAM-only IV/EV previews
// and a separate validated copy. Do not commit actual user saves to CI.
{
    var vanillaBD = new SAV8BS { Game = (int)GameVersion.BD };
    var p = new PB8 { Species = 133, Nickname = "Eevee", Nature = 0, StatNature = 0 };
    p.CurrentLevel = 8;
    p.IV_HP = 7;
    p.SetMove(0, 33);
    p.RefreshChecksum();
    vanillaBD.SetBoxSlotAtIndex(p, 0, 0, PKMImportSetting.Skip, PKMImportSetting.Skip);
    var original = vanillaBD.Write();
    var parsed = SaveUtil.GetVariantSAV((byte[])original.Clone()) as SAV8BS;
    Check(parsed is not null && parsed is not SAV8BSLuminescent && parsed.ChecksumsValid,
        "Original Brilliant Diamond bytes must decode as SAV8BS, not Luminescent");
    Check(SaveExportNaming.ForParsedSave(parsed!) == SaveExportNaming.GameProfile.BrilliantDiamond,
        "Profile must come from the save's game ID, not its filename");
    var retailSession = new SpearowVanillaSession(parsed!);
    var slot = new PokemonSlot(false, 0, 0);
    Check(retailSession.SupportedInRetail(retailSession.GetOriginal(slot)),
        "Eevee must be supported in original BDSP");
    byte[] untouched = (byte[])parsed!.Data.Clone();
    retailSession.StoreIvEv(slot, [31, 12, 12, 12, 12, 12], [100, 100, 100, 100, 100, 10]);
    Check(retailSession.GetCurrent(slot).IV_HP == 31 &&
          retailSession.GetOriginal(slot).IV_HP == 7, "RAM and original Pokémon must differ");
    Check(parsed.Data.AsSpan().SequenceEqual(untouched),
        "The original Brilliant Diamond save must not change after preview");
    var editedCopy = retailSession.BuildValidatedCopy();
    var reopened = SaveUtil.GetVariantSAV(editedCopy) as SAV8BS;
    Check(reopened is not null && reopened is not SAV8BSLuminescent && reopened.ChecksumsValid &&
          SaveExportNaming.ForParsedSave(reopened) == SaveExportNaming.GameProfile.BrilliantDiamond,
        "Edited Brilliant Diamond copy failed checksum/profile verification");
    Check(reopened!.GetBoxSlotAtIndex(0, 0).IV_HP == 31 &&
          reopened.GetBoxSlotAtIndex(0, 0).EV_SPE == 10,
        "Edited IVs/EVs did not survive reloading");
    Check(parsed.Data.AsSpan().SequenceEqual(untouched), "Export changed source bytes");
    retailSession.DiscardAll();
    Check(retailSession.DraftCount == 0, "Discard must clear retail RAM previews");
    Console.WriteLine("Spearow #021 original Brilliant Diamond synthetic tests PASSED");
}



// Fearow #022: original BDSP move suggestions may NOT use expanded
// Luminescent 2.2F learnsets, and creation never assigns generic Tackle.
{
    foreach (ushort species in new ushort[] { 25, 133, 174 })
    {
        var native = MoveSuggestions.GetRetail(species, 0, 5, 826);
        Check(native.HasSource && !native.IsOfficialLumiData &&
              native.DefaultMoves.Length > 0 &&
              native.DefaultMoves.All(move => move > 0 && move <= 826),
            $"Missing native level-appropriate move defaults for species {species}");
        Check(native.DefaultMoves.All(move =>
              native.AvailableAtLevel.Contains(move) || native.OtherLearnable.Contains(move)),
            $"Native move defaults not listed by BDSP learnset for {species}");
    }
    Console.WriteLine("Fearow native BDSP default moves and reference-only picker PASSED");
}


// Fearow #022: original Brilliant Diamond's added Extra fields must survive
// the real native PB8 validated-copy/reopen path without touching source bytes.
{
    var baseBD = new SAV8BS { Game = (int)GameVersion.BD };
    var mon = new PB8 { Species = 133, Nature = 0, StatNature = 0 };
    mon.CurrentLevel = 5;
    mon.SetMove(0, 33);
    mon.RefreshChecksum();
    baseBD.SetBoxSlotAtIndex(mon, 0, 0, PKMImportSetting.Skip, PKMImportSetting.Skip);
    var parsed = SaveUtil.GetVariantSAV(baseBD.Write()) as SAV8BS
        ?? throw new Exception("Retail Extra fixture could not be loaded");
    var originalBytes = (byte[])parsed.Data.Clone();
    var extraSession = new SpearowVanillaSession(parsed);
    var slot = new PokemonSlot(false, 0, 0);
    var changed = extraSession.GetCurrent(slot);
    changed.SetMarking(0, 1);
    changed.SetMarking(1, 2);
    changed.PKRS_Strain = 3;
    changed.PKRS_Days = 4;
    changed.MetDate = new DateOnly(2026, 11, 20);
    changed.FatefulEncounter = true;
    extraSession.StorePokemon(slot, changed);
    var reopened = SaveUtil.GetVariantSAV(extraSession.BuildValidatedCopy()) as SAV8BS
        ?? throw new Exception("Retail Extra export failed to reopen");
    var after = (PB8)reopened.GetBoxSlotAtIndex(0, 0);
    Check(after.GetMarking(0) == 1 && after.GetMarking(1) == 2,
        "Retail markings were lost during native PB8 export");
    Check(after.PKRS_Strain == 3 && after.PKRS_Days == 4 &&
          after.FatefulEncounter && after.MetDate == new DateOnly(2026, 11, 20),
        "Retail Pokérus, fateful flag or met date failed native export");
    Check(reopened.ChecksumsValid && parsed.Data.AsSpan().SequenceEqual(originalBytes),
        "Retail Extra edit damaged the original or output checksum");
    Console.WriteLine("Fearow native markings/Pokérus/met-date export roundtrip PASSED");
}


// Fearow #022: native BD's picker must resolve the native Gen8b location
// catalogue, not Luminescent-exclusive Gen8bLumi names. This tests the Core
// table that the Android page reads, without touching real player saves.
{
    var native = new PB8();
    Check(native.Context == EntityContext.Gen8b,
        "Original BD PB8 context unexpectedly changed");
    var catalog = GameInfo.GetLocationList(GameVersion.BD, native.Context, false);
    Check(catalog.Count > 0,
        "The original Brilliant Diamond encounter-location picker has no native entries");
    Check(GameInfo.Strings.balllist.Length > 0,
        "Poké Ball name catalogue is unavailable");
    Console.WriteLine("Fearow native BD encounter location and Poké Ball catalogues PASSED");
}

// Spearow full-port guard: original Shining Pearl remains deferred.
// This test uses synthetic saves only and must not require private player data.
{
    var deferredPearl = new SAV8BS { Game = (int)GameVersion.SP };
    bool pearlRejected = false;
    try { _ = new SpearowVanillaSession(deferredPearl); }
    catch (InvalidOperationException) { pearlRejected = true; }
    Check(pearlRejected, "Spearow must reject original Shining Pearl until explicitly supported");
    Console.WriteLine("Spearow deferred Shining Pearl guard PASSED");
}


// Spearow: identity-preserving native PB8 edits must survive a full retail save
// round-trip without modifying the imported source bytes.
{
    var retail = new SAV8BS { Game = (int)GameVersion.BD };
    var eevee = new PB8 { Species = 133, Nature = 0, StatNature = 0 };
    eevee.CurrentLevel = 5;
    eevee.SetMove(0, 33);
    eevee.RefreshChecksum();
    retail.SetBoxSlotAtIndex(eevee, 0, 0, PKMImportSetting.Skip, PKMImportSetting.Skip);
    var parsed = SaveUtil.GetVariantSAV(retail.Write()) as SAV8BS
        ?? throw new Exception("Synthetic original BD save could not be parsed");
    var untouched = (byte[])parsed.Data.Clone();
    var editSession = new SpearowVanillaSession(parsed);
    var location = new PokemonSlot(false, 0, 0);
    var retailEditedPokemon = editSession.GetCurrent(location);
    retailEditedPokemon.Nature = 3;
    retailEditedPokemon.StatNature = 3;
    retailEditedPokemon.IV_HP = 31;
    editSession.StorePokemon(location, retailEditedPokemon);
    Check(editSession.GetOriginal(location).Nature == 0, "Retail draft must not mutate source");
    var exported = editSession.BuildValidatedCopy();
    var reopened = SaveUtil.GetVariantSAV(exported) as SAV8BS
        ?? throw new Exception("Edited retail save could not be reopened");
    Check(reopened.GetBoxSlotAtIndex(0, 0).Nature == 3 &&
          reopened.GetBoxSlotAtIndex(0, 0).IV_HP == 31,
          "Retail nature and IV edits must survive export");
    Check(parsed.Data.AsSpan().SequenceEqual(untouched), "Retail source bytes must stay untouched");
    Console.WriteLine("Spearow native PB8 broader edit round-trip PASSED");
}


// Spearow IV/EV edits must update the stored native battle stats, preserve the
// imported bytes, and invalidate stale move/swap undo snapshots.
{
    var ivFixture = new SAV8BS { Game = (int)GameVersion.BD };
    var ivEevee = new PB8 { Species = 133, Nature = 0, StatNature = 0 };
    ivEevee.CurrentLevel = 20;
    ivEevee.SetMove(0, 33);
    ivEevee.RefreshChecksum();
    ivFixture.SetBoxSlotAtIndex(ivEevee, 0, 0, PKMImportSetting.Skip, PKMImportSetting.Skip);
    var ivParsed = SaveUtil.GetVariantSAV(ivFixture.Write()) as SAV8BS
        ?? throw new Exception("Retail IV/EV fixture could not be parsed");
    var ivSourceBytes = (byte[])ivParsed.Data.Clone();
    var ivSession = new SpearowVanillaSession(ivParsed);
    var ivStart = new PokemonSlot(false, 0, 0);
    var ivMoved = new PokemonSlot(false, 0, 1);
    ivSession.MoveOrSwapBoxSlots(ivStart, ivMoved);
    Check(ivSession.CanUndoBoxSwap, "Moving Eevee must create a reversible management snapshot");
    ivSession.StoreIvEv(ivMoved,
        new int[] { 31, 30, 29, 28, 27, 26 },
        new int[] { 100, 80, 60, 40, 20, 10 });
    Check(!ivSession.CanUndoBoxSwap, "IV/EV changes must invalidate stale box undo snapshots");
    var ivPreview = ivSession.GetCurrent(ivMoved);
    var ivExpectedStats = ivPreview.GetStats(ivPreview.PersonalInfo);
    Check(ivPreview.IV_HP == 31 && ivPreview.EV_HP == 100 &&
          ivPreview.Stat_HPMax == ivExpectedStats[0] &&
          ivPreview.Stat_ATK == ivExpectedStats[1] &&
          ivPreview.Stat_DEF == ivExpectedStats[2] &&
          ivPreview.Stat_SPE == ivExpectedStats[3] &&
          ivPreview.Stat_SPA == ivExpectedStats[4] &&
          ivPreview.Stat_SPD == ivExpectedStats[5],
          "Retail IV/EV preview must refresh native PB8 stats");
    var ivExported = SaveUtil.GetVariantSAV(ivSession.BuildValidatedCopy()) as SAV8BS
        ?? throw new Exception("Retail IV/EV export did not reopen");
    var ivOutput = ivExported.GetBoxSlotAtIndex(0, 1);
    Check(ivExported.ChecksumsValid &&
          ivExported.GetBoxSlotAtIndex(0, 0).Species == 0 &&
          ivOutput.IV_HP == 31 && ivOutput.EV_HP == 100 &&
          ivOutput.Stat_HPMax == ivExpectedStats[0],
          "Retail IV/EV stats and moved PC slot must survive export");
    Check(ivParsed.Data.AsSpan().SequenceEqual(ivSourceBytes),
          "Retail IV/EV export must preserve the imported save");
    Console.WriteLine("Spearow retail IV/EV stats and stale undo regression PASSED");
}


// Spearow PC management: two occupied retail slots can swap and undo safely.
{
    var bd = new SAV8BS { Game = (int)GameVersion.BD };
    var firstPk = new PB8 { Species = 133, Nature = 0, StatNature = 0 };
    firstPk.CurrentLevel = 5;
    firstPk.SetMove(0, 33);
    firstPk.RefreshChecksum();
    var secondPk = new PB8 { Species = 25, Nature = 0, StatNature = 0 };
    secondPk.CurrentLevel = 5;
    secondPk.SetMove(0, 33);
    secondPk.RefreshChecksum();
    bd.SetBoxSlotAtIndex(firstPk, 0, 0, PKMImportSetting.Skip, PKMImportSetting.Skip);
    bd.SetBoxSlotAtIndex(secondPk, 0, 1, PKMImportSetting.Skip, PKMImportSetting.Skip);
    var loaded = SaveUtil.GetVariantSAV(bd.Write()) as SAV8BS
        ?? throw new Exception("Synthetic Brilliant Diamond swap save failed to parse");
    var raw = (byte[])loaded.Data.Clone();
    var workspace = new SpearowVanillaSession(loaded);
    var a = new PokemonSlot(false, 0, 0);
    var b = new PokemonSlot(false, 0, 1);
    workspace.SwapOccupiedBoxSlots(a, b);
    Check(workspace.GetCurrent(a).Species == 25 && workspace.GetCurrent(b).Species == 133,
          "Retail occupied-PC swap must exchange Pokémon");
    Check(workspace.UndoBoxSwap() && workspace.DraftCount == 0,
          "Undo must restore the unmodified retail workspace");
    workspace.SwapOccupiedBoxSlots(a, b);
    var reopened = SaveUtil.GetVariantSAV(workspace.BuildValidatedCopy()) as SAV8BS
        ?? throw new Exception("Swapped retail save failed to reopen");
    Check(reopened.GetBoxSlotAtIndex(0, 0).Species == 25 &&
          reopened.GetBoxSlotAtIndex(0, 1).Species == 133,
          "Retail PC swap must survive export and re-import");
    Check(loaded.Data.AsSpan().SequenceEqual(raw), "Retail PC swap modified original bytes");
    Console.WriteLine("Spearow occupied-PC swap and undo tests PASSED");
}


// Spearow retail metadata remains separate from Luminescent and must never
// alter the original Brilliant Diamond save or unapproved byte ranges.
{
    var retailMetadataFixture = new SAV8BS { Game = (int)GameVersion.BD };
    var retailMetadataParsed = SaveUtil.GetVariantSAV(retailMetadataFixture.Write()) as SAV8BS
        ?? throw new Exception("Synthetic retail metadata fixture failed to load");
    var retailMetadataUntouched = (byte[])retailMetadataParsed.Data.Clone();
    var retailMetadataSession = new SpearowVanillaSession(retailMetadataParsed);
    retailMetadataSession.SetMoney(123456);
    retailMetadataSession.SetBoxName(0, "Spearow Lab");
    retailMetadataSession.SetBoxWallpaper(0, 7);
    retailMetadataSession.SetItemQuantity(1, 5); // Master Ball, legal BDSP Bag ID.
    retailMetadataSession.SetDexState(25, (ZukanState8b)3); // Pikachu caught.
    Check(retailMetadataSession.DraftCount == 0 &&
          retailMetadataSession.MetadataDraftCount == 5,
          "Retail metadata must be independent of Pokémon slot drafts");
    Check(retailMetadataParsed.MyStatus.Money != 123456 &&
          retailMetadataParsed.GetBoxName(0) != "Spearow Lab",
          "Metadata preview must not change source object");
    var retailMetadataExport = retailMetadataSession.BuildValidatedCopy();
    var retailMetadataReopened = SaveUtil.GetVariantSAV(retailMetadataExport) as SAV8BS
        ?? throw new Exception("Retail metadata export failed to reopen");
    Check(retailMetadataReopened.ChecksumsValid &&
          retailMetadataReopened.MyStatus.Money == 123456 &&
          retailMetadataReopened.GetBoxName(0) == "Spearow Lab" &&
          retailMetadataReopened.GetBoxWallpaper(0) == 7 &&
          retailMetadataReopened.Items.GetItemQuantity(1) == 5 &&
          retailMetadataReopened.Zukan.GetState(25) == (ZukanState8b)3,
          "Retail metadata failed save/export/reload round-trip");
    Check(retailMetadataParsed.Data.AsSpan().SequenceEqual(retailMetadataUntouched),
          "Retail metadata export changed imported original save bytes");
    retailMetadataSession.DiscardAll();
    Check(retailMetadataSession.TotalDraftCount == 0,
          "Discard must clear retail Pokémon and metadata previews");
    Console.WriteLine("Spearow retail BD money, PC box, Bag and Pokédex metadata tests PASSED");
}



// Fearow #022: tapping an empty PC slot must create in that exact slot.
// Previous native logic silently placed new Pokémon in Box 1 instead.
{
    var save = new SAV8BS { Game = (int)GameVersion.BD };
    var decoded = SaveUtil.GetVariantSAV(save.Write()) as SAV8BS
        ?? throw new Exception("Synthetic targeted creation save did not decode");
    byte[] baseline = (byte[])decoded.Data.Clone();
    var creator = new SpearowVanillaSession(decoded);
    var requested = new PokemonSlot(false, 2, 11);
    Check(creator.FindAvailablePcSlot(2) == new PokemonSlot(false, 2, 0),
        "Generic native Add should prefer the current PC box");
    var result = creator.CreateBoxPokemon(133, 50, 31, requested);
    Check(result == requested && creator.GetCurrent(requested).Species == 133 &&
          creator.GetCurrent(requested).CurrentLevel == 50 &&
          creator.GetCurrent(requested).IV_HP == 31 &&
          creator.GetCurrent(new PokemonSlot(false, 0, 0)).Species == 0,
        "Native creation must use the tapped PC slot rather than Box 1");
    Check(creator.GetCurrent(requested).GetMove(0) != 0,
        "Native creation must supply actual BDSP learnset defaults");
    bool rejected = false;
    try { creator.CreateBoxPokemon(25, 5, 20, requested); }
    catch (InvalidOperationException) { rejected = true; }
    Check(rejected && creator.GetCurrent(requested).Species == 133,
        "A now-occupied target must not be overwritten by a second creation");
    var copy = SaveUtil.GetVariantSAV(creator.BuildValidatedCopy()) as SAV8BS;
    Check(copy is not null && copy.ChecksumsValid &&
          copy.GetBoxSlotAtIndex(requested.Box, requested.Slot).Species == 133 &&
          copy.GetBoxSlotAtIndex(0, 0).Species == 0,
        "Targeted creation must survive export while preserving earlier slots");
    Check(decoded.Data.AsSpan().SequenceEqual(baseline),
        "Targeted creation must not mutate the imported original save");
    Check(creator.UndoBoxSwap() && creator.GetCurrent(requested).Species == 0,
        "Undo must restore the targeted empty PC slot");
    Console.WriteLine("Fearow native exact-slot creation, protected/occupied safety and Undo PASSED");
}

// Spearow: retail PB8 creation in an empty PC slot, subsequent edits and
// source-preserving export; there is no assumed encounter legality.
{
    var retailCreationFixture = new SAV8BS { Game = (int)GameVersion.BD };
    var retailCreationParsed = SaveUtil.GetVariantSAV(retailCreationFixture.Write()) as SAV8BS
        ?? throw new Exception("Synthetic retail creation fixture could not be parsed");
    byte[] retailCreationUntouched = (byte[])retailCreationParsed.Data.Clone();
    var retailCreationSession = new SpearowVanillaSession(retailCreationParsed);
    var retailCreatedLocation = retailCreationSession.CreateBoxPokemon(133, 5);
    Check(!retailCreatedLocation.IsParty && retailCreationSession.GetCurrent(retailCreatedLocation).Species == 133,
        "Creation must stage a retail Eevee in an empty PC slot");
    Check(retailCreationSession.CanUndoBoxSwap, "Creation must add an undo snapshot");
    Check(retailCreationSession.UndoBoxSwap() &&
          retailCreationSession.GetCurrent(retailCreatedLocation).Species == 0 &&
          !retailCreationSession.CanUndoBoxSwap,
          "Undoing creation must restore the empty PC slot");
    retailCreatedLocation = retailCreationSession.CreateBoxPokemon(133, 5);
    var retailCreatedEdited = retailCreationSession.GetCurrent(retailCreatedLocation);
    retailCreatedEdited.Nickname = "TEST EEVEE";
    retailCreatedEdited.IsNicknamed = true;
    retailCreationSession.StorePokemon(retailCreatedLocation, retailCreatedEdited);
    byte[] retailCreatedOutput = retailCreationSession.BuildValidatedCopy();
    var retailCreatedReopened = SaveUtil.GetVariantSAV(retailCreatedOutput) as SAV8BS
        ?? throw new Exception("Created retail save could not be reopened");
    Check(retailCreatedReopened.ChecksumsValid &&
        retailCreatedReopened.GetBoxSlotAtIndex(retailCreatedLocation.Box, retailCreatedLocation.Slot).Species == 133 &&
        retailCreatedReopened.GetBoxSlotAtIndex(retailCreatedLocation.Box, retailCreatedLocation.Slot).Nickname == "TEST EEVEE",
        "Created and edited PB8 must survive full BD save export");
    Check(retailCreationParsed.Data.AsSpan().SequenceEqual(retailCreationUntouched),
        "PC creation must not mutate the source retail save");
    bool retailBadSpeciesRejected = false;
    try { retailCreationSession.CreateBoxPokemon(65535, 5); }
    catch (ArgumentException) { retailBadSpeciesRejected = true; }
    Check(retailBadSpeciesRejected, "Creation must reject invalid or absent original BD species");
    Console.WriteLine("Spearow retail PB8 creation/export/identity tests PASSED");
}

// Multi-field metadata apply must not stage partial changes if any field fails.
{
    var retailAtomicFixture = new SAV8BS { Game = (int)GameVersion.BD };
    var retailAtomicParsed = SaveUtil.GetVariantSAV(retailAtomicFixture.Write()) as SAV8BS
        ?? throw new Exception("Synthetic retail atomic metadata fixture failed to parse");
    var retailAtomicSession = new SpearowVanillaSession(retailAtomicParsed);
    bool retailAtomicRejected = false;
    try
    {
        retailAtomicSession.ApplyMetadataBatch(100000, 0, "DO NOT APPLY", 2,
            0, 5, 25, (ZukanState8b)3);
    }
    catch (Exception) { retailAtomicRejected = true; }
    Check(retailAtomicRejected && retailAtomicSession.TotalDraftCount == 0,
        "Failed metadata operation must restore every original RAM preview");

    retailAtomicSession.ApplyMetadataBatch(123456, 0, "Spearow Lab", 7,
        1, 5, 25, (ZukanState8b)3);
    var retailAtomicReload = SaveUtil.GetVariantSAV(retailAtomicSession.BuildValidatedCopy()) as SAV8BS
        ?? throw new Exception("Retail atomic metadata export did not reopen");
    Check(retailAtomicReload.ChecksumsValid &&
          retailAtomicReload.MyStatus.Money == 123456 &&
          retailAtomicReload.GetBoxName(0) == "Spearow Lab" &&
          retailAtomicReload.Items.GetItemQuantity(1) == 5 &&
          retailAtomicReload.Zukan.GetState(25) == (ZukanState8b)3,
          "Valid atomic retail metadata batch must survive immediate save validation");
    retailAtomicSession.DiscardAll();

    // Even a checksum-valid external writer must not cause a half-staged
    // metadata batch. This exercises rollback after all setters succeed.
    var retailAtomicExternal = new SAV8BS((byte[])retailAtomicParsed.Data.Clone());
    retailAtomicExternal.MyStatus.Money = 42;
    byte[] retailAtomicModified = retailAtomicExternal.Write();
    Buffer.BlockCopy(retailAtomicModified, 0, retailAtomicParsed.Data, 0, retailAtomicModified.Length);
    bool retailAtomicExternalBlocked = false;
    try
    {
        retailAtomicSession.ApplyMetadataBatch(98765, 0, "Should Roll Back", 7,
            1, 5, 25, (ZukanState8b)3);
    }
    catch (InvalidOperationException) { retailAtomicExternalBlocked = true; }
    Check(retailAtomicExternalBlocked &&
          retailAtomicSession.TotalDraftCount == 0,
          "Externally modified retail save must reject metadata batch and restore RAM previews");
    Console.WriteLine("Spearow metadata batch validation and rollback tests PASSED");
}


// A second writer must not silently change the imported retail BD save even
// if that writer recalculates a valid MD5 before Spearow exports its own edits.
{
    var retailGuardFixture = new SAV8BS { Game = (int)GameVersion.BD };
    var retailGuardSource = SaveUtil.GetVariantSAV(retailGuardFixture.Write()) as SAV8BS
        ?? throw new Exception("Retail import-baseline fixture failed to parse");
    var retailGuardSession = new SpearowVanillaSession(retailGuardSource);
    retailGuardSession.SetMoney(123456);
    var externalWriter = new SAV8BS((byte[])retailGuardSource.Data.Clone());
    externalWriter.MyStatus.Money = 42;
    byte[] externallyModified = externalWriter.Write();
    Buffer.BlockCopy(externallyModified, 0, retailGuardSource.Data, 0, externallyModified.Length);
    Check(retailGuardSource.ChecksumsValid,
          "The synthetic external edit must have a valid MD5 to exercise the baseline guard");
    bool retailExternalChangeBlocked = false;
    try { _ = retailGuardSession.BuildValidatedCopy(); }
    catch (InvalidOperationException) { retailExternalChangeBlocked = true; }
    Check(retailExternalChangeBlocked,
          "Retail export must reject changes to the original after opening even with a valid MD5");
    Console.WriteLine("Spearow original BD immutable import-baseline guard PASSED");
}


// Spearow retail PC movement: moving into an empty slot must clear the
// original slot, work across boxes, undo cleanly and survive save round-trip.
{
    var retailMoveFixture = new SAV8BS { Game = (int)GameVersion.BD };
    var retailMoveEevee = new PB8 { Species = 133, Nature = 0, StatNature = 0 };
    retailMoveEevee.CurrentLevel = 5;
    retailMoveEevee.SetMove(0, 33);
    retailMoveEevee.RefreshChecksum();
    retailMoveFixture.SetBoxSlotAtIndex(retailMoveEevee, 0, 0, PKMImportSetting.Skip, PKMImportSetting.Skip);
    var retailMoveParsed = SaveUtil.GetVariantSAV(retailMoveFixture.Write()) as SAV8BS
        ?? throw new Exception("Synthetic retail PC transfer fixture could not be parsed");
    byte[] retailMoveOriginal = (byte[])retailMoveParsed.Data.Clone();
    var retailMoveSession = new SpearowVanillaSession(retailMoveParsed);
    var retailMoveSource = new PokemonSlot(false, 0, 0);
    var retailMoveDestination = new PokemonSlot(false, 1, 0);
    retailMoveSession.MoveOrSwapBoxSlots(retailMoveSource, retailMoveDestination);
    Check(retailMoveSession.GetCurrent(retailMoveSource).Species == 0 &&
          retailMoveSession.GetCurrent(retailMoveDestination).Species == 133,
          "Cross-box move must remove source and populate empty destination");
    Check(retailMoveSession.UndoBoxSwap() &&
          retailMoveSession.GetCurrent(retailMoveSource).Species == 133 &&
          retailMoveSession.GetCurrent(retailMoveDestination).Species == 0,
          "Undo must return retail Pokémon to its initial PC slot");
    retailMoveSession.MoveOrSwapBoxSlots(retailMoveSource, retailMoveDestination);
    var retailMoveOutput = retailMoveSession.BuildValidatedCopy();
    var retailMoveReopened = SaveUtil.GetVariantSAV(retailMoveOutput) as SAV8BS
        ?? throw new Exception("Retail PC move export could not be reopened");
    Check(retailMoveReopened.ChecksumsValid &&
          retailMoveReopened.GetBoxSlotAtIndex(0, 0).Species == 0 &&
          retailMoveReopened.GetBoxSlotAtIndex(1, 0).Species == 133,
          "Moving into empty PC slot must survive export without duplication");
    Check(retailMoveParsed.Data.AsSpan().SequenceEqual(retailMoveOriginal),
          "Cross-box move changed original imported save bytes");
    Console.WriteLine("Spearow cross-box move to empty PC slot test PASSED");
}


// Native Brilliant Diamond Party-to-PC transfers must compact the Party,
// preserve at least one member, support undo, and round-trip through a new copy.
{
    var retailPartyFixture = new SAV8BS { Game = (int)GameVersion.BD };
    var retailPartyEevee = new PB8 { Species = 133, Nature = 0, StatNature = 0 };
    retailPartyEevee.CurrentLevel = 5;
    retailPartyEevee.SetMove(0, 33);
    retailPartyEevee.RefreshChecksum();
    var retailPartyPikachu = new PB8 { Species = 25, Nature = 0, StatNature = 0 };
    retailPartyPikachu.CurrentLevel = 5;
    retailPartyPikachu.SetMove(0, 33);
    retailPartyPikachu.RefreshChecksum();
    retailPartyFixture.SetPartySlotAtIndex(retailPartyEevee, 0, PKMImportSetting.Skip, PKMImportSetting.Skip);
    retailPartyFixture.SetPartySlotAtIndex(retailPartyPikachu, 1, PKMImportSetting.Skip, PKMImportSetting.Skip);
    var retailPartyParsed = SaveUtil.GetVariantSAV(retailPartyFixture.Write()) as SAV8BS
        ?? throw new Exception("Synthetic Brilliant Diamond Party fixture did not parse");
    byte[] retailPartyUntouched = (byte[])retailPartyParsed.Data.Clone();
    var retailPartySession = new SpearowVanillaSession(retailPartyParsed);
    var retailPartyFirst = new PokemonSlot(true, 0, 0);
    var retailPartySecond = new PokemonSlot(true, 0, 1);
    var retailPartyDestination = new PokemonSlot(false, 0, 0);
    Check(retailPartySession.PartyCount == 2, "Retail source has two Party Pokémon");
    retailPartySession.MovePokemon(retailPartyFirst, retailPartyDestination);
    Check(retailPartySession.PartyCount == 1 &&
          retailPartySession.GetCurrent(retailPartyFirst).Species == 25 &&
          retailPartySession.GetCurrent(retailPartySecond).Species == 0 &&
          retailPartySession.GetCurrent(retailPartyDestination).Species == 133,
          "Party-to-PC move must compact Party and stage a Pokémon in the PC");
    Check(retailPartySession.UndoBoxSwap() &&
          retailPartySession.PartyCount == 2 &&
          retailPartySession.GetCurrent(retailPartyFirst).Species == 133 &&
          retailPartySession.GetCurrent(retailPartySecond).Species == 25 &&
          retailPartySession.GetCurrent(retailPartyDestination).Species == 0,
          "Undo must restore Party count and all original Party and PC slots");
    retailPartySession.MovePokemon(retailPartyFirst, retailPartyDestination);
    bool retailLastPartyBlocked = false;
    try
    {
        retailPartySession.MovePokemon(retailPartyFirst, new PokemonSlot(false, 0, 1));
    }
    catch (InvalidOperationException) { retailLastPartyBlocked = true; }
    Check(retailLastPartyBlocked && retailPartySession.PartyCount == 1,
          "Moving the final Party member to an empty PC slot must be blocked");
    var retailPartyExport = retailPartySession.BuildValidatedCopy();
    var retailPartyReopened = SaveUtil.GetVariantSAV(retailPartyExport) as SAV8BS
        ?? throw new Exception("Retail Party transfer export did not reopen");
    Check(retailPartyReopened.ChecksumsValid && retailPartyReopened.PartyCount == 1 &&
          retailPartyReopened.GetPartySlotAtIndex(0).Species == 25 &&
          retailPartyReopened.GetBoxSlotAtIndex(0, 0).Species == 133,
          "Party compaction must round-trip with correct Party count and PC destination");
    Check(retailPartyParsed.Data.AsSpan().SequenceEqual(retailPartyUntouched),
          "Party transfer must not modify imported original save");

    var retailPartyAppendSession = new SpearowVanillaSession(retailPartyParsed);
    var retailPartyPcEevee = retailPartyAppendSession.CreateBoxPokemon(133, 5);
    retailPartyAppendSession.MovePokemon(retailPartyPcEevee, new PokemonSlot(true, 0, 2));
    Check(retailPartyAppendSession.PartyCount == 3 &&
          retailPartyAppendSession.GetCurrent(new PokemonSlot(true, 0, 2)).Species == 133 &&
          retailPartyAppendSession.GetCurrent(retailPartyPcEevee).Species == 0,
          "PC-to-Party append must increase Party count without duplicating the Pokémon");
    var retailPartyAppendReopened = SaveUtil.GetVariantSAV(retailPartyAppendSession.BuildValidatedCopy()) as SAV8BS
        ?? throw new Exception("Retail Party append export did not reopen");
    Check(retailPartyAppendReopened.ChecksumsValid &&
          retailPartyAppendReopened.PartyCount == 3 &&
          retailPartyAppendReopened.GetPartySlotAtIndex(2).Species == 133 &&
          retailPartyAppendReopened.GetBoxSlotAtIndex(retailPartyPcEevee.Box, retailPartyPcEevee.Slot).Species == 0,
          "Native PC-to-Party append must survive export without duplicating the Pokémon");
    Check(retailPartyParsed.Data.AsSpan().SequenceEqual(retailPartyUntouched),
          "PC-to-Party append must not mutate original save data");
    Console.WriteLine("Spearow native retail Party compaction, last-member guard, undo and append tests PASSED");
}


// Original Brilliant Diamond batch transfers are atomic, reversible and
// compatible with Party compaction. No real game saves are used in these tests.
{
    var bulkFixture = new SAV8BS { Game = (int)GameVersion.BD };
    ushort[] bulkPartySpecies = [1, 25, 133];
    for (int i = 0; i < bulkPartySpecies.Length; i++)
    {
        var pk = new PB8 { Species = bulkPartySpecies[i], Nature = 0, StatNature = 0 };
        pk.CurrentLevel = 5;
        pk.SetMove(0, 33);
        pk.RefreshChecksum();
        bulkFixture.SetPartySlotAtIndex(pk, i, PKMImportSetting.Skip, PKMImportSetting.Skip);
    }
    ushort[] bulkPcSpecies = [16, 10];
    for (int i = 0; i < bulkPcSpecies.Length; i++)
    {
        var pk = new PB8 { Species = bulkPcSpecies[i], Nature = 0, StatNature = 0 };
        pk.CurrentLevel = 5;
        pk.SetMove(0, 33);
        pk.RefreshChecksum();
        bulkFixture.SetBoxSlotAtIndex(pk, 0, i,
            PKMImportSetting.Skip, PKMImportSetting.Skip);
    }
    var bulkParsed = SaveUtil.GetVariantSAV(bulkFixture.Write()) as SAV8BS
        ?? throw new Exception("Native retail batch fixture did not parse");
    var bulkOriginal = (byte[])bulkParsed.Data.Clone();
    var bulkPcFirst = new PokemonSlot(false, 0, 0);
    var bulkPcSecond = new PokemonSlot(false, 0, 1);
    var bulkSession = new SpearowVanillaSession(bulkParsed);
    var bulkTarget = new PokemonSlot(false, 1, 0);
    bulkSession.MovePokemonBatch([bulkPcFirst, bulkPcSecond], bulkTarget);
    Check(bulkSession.GetCurrent(bulkPcFirst).Species == 0 &&
          bulkSession.GetCurrent(bulkPcSecond).Species == 0 &&
          bulkSession.GetCurrent(bulkTarget).Species == 16 &&
          bulkSession.GetCurrent(new PokemonSlot(false, 1, 1)).Species == 10 &&
          bulkSession.CanUndoBoxSwap,
          "Cross-box multi-Pokémon move must empty sources and create one undo action");
    Check(bulkSession.UndoBoxSwap() &&
          !bulkSession.CanUndoBoxSwap &&
          bulkSession.GetCurrent(bulkPcFirst).Species == 16 &&
          bulkSession.GetCurrent(bulkPcSecond).Species == 10 &&
          bulkSession.GetCurrent(bulkTarget).Species == 0,
          "Batch undo must restore all PC Pokémon as one operation");
    bulkSession.MovePokemonBatch([bulkPcFirst, bulkPcSecond], bulkTarget);
    var bulkReopened = SaveUtil.GetVariantSAV(bulkSession.BuildValidatedCopy()) as SAV8BS
        ?? throw new Exception("BD batch PC move save could not reopen");
    Check(bulkReopened.ChecksumsValid &&
          bulkReopened.GetBoxSlotAtIndex(0, 0).Species == 0 &&
          bulkReopened.GetBoxSlotAtIndex(0, 1).Species == 0 &&
          bulkReopened.GetBoxSlotAtIndex(1, 0).Species == 16 &&
          bulkReopened.GetBoxSlotAtIndex(1, 1).Species == 10,
          "Retail PC batch must survive export without duplicate Pokémon");

    var bulkPartySession = new SpearowVanillaSession(bulkParsed);
    var bulkPartyFirst = new PokemonSlot(true, 0, 0);
    var bulkPartyLast = new PokemonSlot(true, 0, 2);
    bulkPartySession.MovePokemonBatch(
        [bulkPartyFirst, bulkPartyLast], new PokemonSlot(false, 2, 0));
    Check(bulkPartySession.PartyCount == 1 &&
          bulkPartySession.GetCurrent(new PokemonSlot(true, 0, 0)).Species == 25 &&
          bulkPartySession.GetCurrent(new PokemonSlot(false, 2, 0)).Species == 1 &&
          bulkPartySession.GetCurrent(new PokemonSlot(false, 2, 1)).Species == 133,
          "Batch Party-to-PC move must compact Party and keep order");
    var bulkPartySaved = SaveUtil.GetVariantSAV(bulkPartySession.BuildValidatedCopy()) as SAV8BS
        ?? throw new Exception("BD batch Party save failed to reopen");
    Check(bulkPartySaved.ChecksumsValid && bulkPartySaved.PartyCount == 1 &&
          bulkPartySaved.GetPartySlotAtIndex(0).Species == 25 &&
          bulkPartySaved.GetBoxSlotAtIndex(2, 0).Species == 1 &&
          bulkPartySaved.GetBoxSlotAtIndex(2, 1).Species == 133,
          "Batch Party compaction must survive save round-trip");
    Check(bulkPartySession.UndoBoxSwap() && bulkPartySession.PartyCount == 3,
          "One undo must restore all original Party members");

    var bulkAppendSession = new SpearowVanillaSession(bulkParsed);
    bulkAppendSession.MovePokemonBatch(
        [bulkPcFirst, bulkPcSecond], new PokemonSlot(true, 0, 3));
    var bulkAppendReopened = SaveUtil.GetVariantSAV(bulkAppendSession.BuildValidatedCopy()) as SAV8BS
        ?? throw new Exception("BD batch PC-to-Party save failed to reopen");
    Check(bulkAppendSession.PartyCount == 5 &&
          bulkAppendReopened.PartyCount == 5 &&
          bulkAppendReopened.GetPartySlotAtIndex(3).Species == 16 &&
          bulkAppendReopened.GetPartySlotAtIndex(4).Species == 10 &&
          bulkAppendReopened.GetBoxSlotAtIndex(0, 0).Species == 0 &&
          bulkAppendReopened.GetBoxSlotAtIndex(0, 1).Species == 0,
          "Batch PC-to-Party append must preserve five contiguous party members");

    var bulkTrashSession = new SpearowVanillaSession(bulkParsed);
    bulkTrashSession.DeletePokemonBatch([bulkPartyFirst, bulkPcFirst]);
    Check(bulkTrashSession.PartyCount == 2 &&
          bulkTrashSession.GetCurrent(new PokemonSlot(true, 0, 0)).Species == 25 &&
          bulkTrashSession.GetCurrent(bulkPcFirst).Species == 0 &&
          bulkTrashSession.CanUndoBoxSwap,
          "Mixed batch Trash must compact Party and remove PC entries");
    Check(bulkTrashSession.UndoBoxSwap() &&
          bulkTrashSession.PartyCount == 3 &&
          bulkTrashSession.GetCurrent(bulkPcFirst).Species == 16,
          "Mixed batch Trash must undo in one action");
    bool bulkLastMemberRejected = false;
    try
    {
        bulkTrashSession.DeletePokemonBatch(
            [new PokemonSlot(true, 0, 0), new PokemonSlot(true, 0, 1), bulkPartyLast]);
    }
    catch (InvalidOperationException) { bulkLastMemberRejected = true; }
    Check(bulkLastMemberRejected && bulkTrashSession.PartyCount == 3 &&
          !bulkTrashSession.CanUndoBoxSwap,
          "Deleting the entire Party must fail before any preview/history change");
    Check(bulkParsed.Data.AsSpan().SequenceEqual(bulkOriginal),
          "Batch moves, Trash and export must never modify original BD save bytes");
    Console.WriteLine("Spearow retail batch move, Party compaction, Trash, undo and export tests PASSED");
}


// Spearow retail shiny/PP/ability/gender edits use native PB8 records and
// separate encounter-legality feedback, never modify the imported save.
{
    var retailAttributeFixture = new SAV8BS { Game = (int)GameVersion.BD };
    var retailAttributeEevee = new PB8 { Species = 133, Nature = 0, StatNature = 0 };
    retailAttributeEevee.CurrentLevel = 5;
    retailAttributeEevee.SetMove(0, 33);
    retailAttributeEevee.RefreshChecksum();
    retailAttributeFixture.SetBoxSlotAtIndex(retailAttributeEevee, 0, 0,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    var retailAttributeParsed = SaveUtil.GetVariantSAV(retailAttributeFixture.Write()) as SAV8BS
        ?? throw new Exception("Original BD retail attribute fixture failed to parse");
    byte[] retailAttributeUntouched = (byte[])retailAttributeParsed.Data.Clone();
    var retailAttributeSession = new SpearowVanillaSession(retailAttributeParsed);
    var retailAttributeSlot = new PokemonSlot(false, 0, 0);
    var retailAttributeEdited = retailAttributeSession.GetCurrent(retailAttributeSlot);
    retailAttributeEdited.Gender = 1;
    retailAttributeEdited.RefreshAbility(0);
    retailAttributeEdited.Move1_PPUps = 3;
    retailAttributeEdited.Move1_PP = retailAttributeEdited.GetMovePP(33, 3);
    retailAttributeSession.StorePokemon(retailAttributeSlot, retailAttributeEdited);
    retailAttributeSession.SetPokemonShiny(retailAttributeSlot, true);
    Check(retailAttributeSession.GetCurrent(retailAttributeSlot).IsShiny,
        "Retail shiny preview must use a shiny PID");
    Check(!string.IsNullOrWhiteSpace(retailAttributeSession.GetLegalityReport(retailAttributeSlot)),
        "Native original BD legality analysis should give status or an explicit unavailability message");
    var retailAttributeReopened = SaveUtil.GetVariantSAV(retailAttributeSession.BuildValidatedCopy()) as SAV8BS
        ?? throw new Exception("Original BD retail attribute export failed to reopen");
    var retailAttributeOutput = retailAttributeReopened.GetBoxSlotAtIndex(0, 0);
    Check(retailAttributeReopened.ChecksumsValid &&
          retailAttributeOutput.IsShiny && retailAttributeOutput.Gender == 1 &&
          retailAttributeOutput.Move1_PPUps == 3 &&
          retailAttributeOutput.Move1_PP == retailAttributeEdited.GetMovePP(33, 3),
          "Shiny, gender, ability and PP Ups must survive original BD save round-trip");
    Check(retailAttributeParsed.Data.AsSpan().SequenceEqual(retailAttributeUntouched),
          "Retail shiny/PP edits must not change imported save bytes");
    Console.WriteLine("Spearow original BD shiny, gender, PP Ups and legality report tests PASSED");
}


// Original BD: PC Copy, reversible Trash, and per-box sorting preserve
// source Pokémon bytes, battle-team guards and Party compaction.
{
    var retailManagementFixture = new SAV8BS { Game = (int)GameVersion.BD };
    var retailManagementEevee = new PB8 { Species = 133, Nature = 0, StatNature = 0 };
    retailManagementEevee.CurrentLevel = 5;
    retailManagementEevee.SetMove(0, 33);
    retailManagementEevee.RefreshChecksum();
    var retailManagementPikachu = new PB8 { Species = 25, Nature = 0, StatNature = 0 };
    retailManagementPikachu.CurrentLevel = 5;
    retailManagementPikachu.SetMove(0, 33);
    retailManagementPikachu.RefreshChecksum();
    retailManagementFixture.SetPartySlotAtIndex(retailManagementEevee, 0,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    retailManagementFixture.SetPartySlotAtIndex(retailManagementPikachu, 1,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    retailManagementFixture.SetBoxSlotAtIndex(retailManagementEevee, 0, 0,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    retailManagementFixture.SetBoxSlotAtIndex(retailManagementPikachu, 0, 1,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    var retailManagementParsed = SaveUtil.GetVariantSAV(retailManagementFixture.Write()) as SAV8BS
        ?? throw new Exception("Retail PC management fixture failed to parse");
    var retailManagementRaw = (byte[])retailManagementParsed.Data.Clone();
    var retailManagementSession = new SpearowVanillaSession(retailManagementParsed);
    var retailCopyTarget = new PokemonSlot(false, 0, 2);
    retailManagementSession.CopyPokemonToEmptyBox(new PokemonSlot(true, 0, 0), retailCopyTarget);
    Check(retailManagementSession.GetCurrent(retailCopyTarget).Species == 133 &&
          retailManagementSession.PartyCount == 2,
          "Copying a Party Pokémon to empty PC must preserve the source Party");
    retailManagementSession.DeletePokemon(retailCopyTarget);
    Check(retailManagementSession.GetCurrent(retailCopyTarget).Species == 0,
          "Retail Trash must clear its selected PC preview");
    Check(retailManagementSession.UndoBoxSwap() &&
          retailManagementSession.GetCurrent(retailCopyTarget).Species == 133,
          "Trash undo must restore the recently copied retail Pokémon");
    Check(retailManagementSession.SortBox(0, PokemonBoxSortOrder.PokedexNumber) > 0 &&
          retailManagementSession.GetCurrent(new PokemonSlot(false, 0, 0)).Species == 25,
          "Pokédex sorting should put Pikachu before Eevee");
    Check(retailManagementSession.UndoBoxSwap() &&
          retailManagementSession.GetCurrent(new PokemonSlot(false, 0, 0)).Species == 133,
          "Sort undo must restore original PC order");
    retailManagementSession.DeletePokemon(new PokemonSlot(true, 0, 0));
    Check(retailManagementSession.PartyCount == 1 &&
          retailManagementSession.GetCurrent(new PokemonSlot(true, 0, 0)).Species == 25,
          "Retail Party Trash must compact the Party");
    var retailManagementReloaded = SaveUtil.GetVariantSAV(retailManagementSession.BuildValidatedCopy()) as SAV8BS
        ?? throw new Exception("Retail management exported save failed to reopen");
    Check(retailManagementReloaded.ChecksumsValid &&
          retailManagementReloaded.PartyCount == 1 &&
          retailManagementReloaded.GetPartySlotAtIndex(0).Species == 25 &&
          retailManagementReloaded.GetBoxSlotAtIndex(0, 2).Species == 133,
          "Retail Copy and Party Trash must survive an original BD save round-trip");
    Check(retailManagementParsed.Data.AsSpan().SequenceEqual(retailManagementRaw),
          "Retail Copy, Trash and Sort must never modify the source save");

    // Force export validation to fail after a valid sort is staged. The
    // management snapshot must be rolled back instead of leaving a broken
    // sorted preview and a misleading Undo entry.
    var retailSortDamagedSource = SaveUtil.GetVariantSAV((byte[])retailManagementRaw.Clone()) as SAV8BS
        ?? throw new Exception("Retail sort rollback fixture could not reopen");
    var retailSortRollback = new SpearowVanillaSession(retailSortDamagedSource);
    retailSortDamagedSource.Data[2048] ^= 1;
    bool retailSortRejected = false;
    try { _ = retailSortRollback.SortBox(0, PokemonBoxSortOrder.PokedexNumber); }
    catch (InvalidOperationException) { retailSortRejected = true; }
    Check(retailSortRejected &&
          retailSortRollback.DraftCount == 0 &&
          !retailSortRollback.CanUndoBoxSwap &&
          retailSortRollback.GetCurrent(new PokemonSlot(false, 0, 0)).Species == 133,
          "Failed retail PC sort must atomically restore the original preview and undo history");

    // External modification after session import must never leave a partial
    // Move, Copy or Trash edit in RAM or add a misleading Undo entry.
    foreach (string operation in new[] { "move", "copy", "trash" })
    {
        var changedSource = SaveUtil.GetVariantSAV((byte[])retailManagementRaw.Clone()) as SAV8BS
            ?? throw new Exception("Retail single-action rollback fixture could not reopen");
        var changedSession = new SpearowVanillaSession(changedSource);
        changedSource.Data[2048] ^= 1;
        bool rejected = false;
        try
        {
            switch (operation)
            {
                case "move":
                    changedSession.MovePokemon(new PokemonSlot(false, 0, 0),
                        new PokemonSlot(false, 0, 2));
                    break;
                case "copy":
                    changedSession.CopyPokemonToEmptyBox(new PokemonSlot(false, 0, 0),
                        new PokemonSlot(false, 0, 2));
                    break;
                case "trash":
                    changedSession.DeletePokemon(new PokemonSlot(false, 0, 0));
                    break;
            }
        }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected && changedSession.DraftCount == 0 &&
              !changedSession.CanUndoBoxSwap &&
              changedSession.GetCurrent(new PokemonSlot(false, 0, 0)).Species == 133 &&
              changedSession.GetCurrent(new PokemonSlot(false, 0, 2)).Species == 0,
              $"Failed original BD single-Pokémon {operation} must restore preview and Undo");
    }
    Console.WriteLine("Spearow retail single Move/Copy/Trash atomic rollback tests PASSED");
    Console.WriteLine("Spearow retail PC Copy, Trash, sort, undo and Party compaction tests PASSED");
}


// Retail BD trainer profile previews should edit only documented trainer
// fields and ensure newly created Pokémon carry the staged trainer identity.
{
    var retailTrainerFixture = new SAV8BS { Game = (int)GameVersion.BD };
    retailTrainerFixture.MyStatus.OT = "ORIGINAL";
    retailTrainerFixture.MyStatus.TID16 = 1111;
    retailTrainerFixture.MyStatus.SID16 = 2222;
    retailTrainerFixture.MyStatus.Male = true;
    retailTrainerFixture.MyStatus.BadgeCount = 2;
    retailTrainerFixture.Played.PlayedHours = 34;
    retailTrainerFixture.Played.PlayedMinutes = 12;
    retailTrainerFixture.Played.PlayedSeconds = 30;
    var retailTrainerParsed = SaveUtil.GetVariantSAV(retailTrainerFixture.Write()) as SAV8BS
        ?? throw new Exception("Synthetic retail trainer fixture failed to parse");
    byte[] retailTrainerUntouched = (byte[])retailTrainerParsed.Data.Clone();
    var retailTrainerSession = new SpearowVanillaSession(retailTrainerParsed);
    var retailTrainerDraft = new SpearowVanillaSession.TrainerPreview(
        "NEW TRAINER", 54321, 65432, false, 5, 123, 45, 56);
    retailTrainerSession.SetTrainer(retailTrainerDraft);
    var retailTrainerCreated = retailTrainerSession.CreateBoxPokemon(133, 5);
    var retailTrainerPk = retailTrainerSession.GetCurrent(retailTrainerCreated);
    Check(retailTrainerPk.OT_Name == "NEW TRAINER" &&
          retailTrainerPk.TID16 == 54321 && retailTrainerPk.SID16 == 65432,
          "Retail creator must use staged trainer identity");
    var retailTrainerReopened = SaveUtil.GetVariantSAV(retailTrainerSession.BuildValidatedCopy()) as SAV8BS
        ?? throw new Exception("Retail trainer edited save failed to reopen");
    Check(retailTrainerReopened.ChecksumsValid &&
          retailTrainerReopened.MyStatus.OT == "NEW TRAINER" &&
          retailTrainerReopened.MyStatus.TID16 == 54321 &&
          retailTrainerReopened.MyStatus.SID16 == 65432 &&
          !retailTrainerReopened.MyStatus.Male &&
          retailTrainerReopened.MyStatus.BadgeCount == 5 &&
          retailTrainerReopened.Played.PlayedHours == 123 &&
          retailTrainerReopened.Played.PlayedMinutes == 45 &&
          retailTrainerReopened.Played.PlayedSeconds == 56 &&
          retailTrainerReopened.GetBoxSlotAtIndex(retailTrainerCreated.Box, retailTrainerCreated.Slot).Species == 133,
          "Trainer profile, playtime and created Pokémon must survive retail BD round-trip");
    Check(retailTrainerParsed.Data.AsSpan().SequenceEqual(retailTrainerUntouched),
          "Trainer metadata preview must not change imported original save bytes");
    retailTrainerSession.DiscardAll();
    Check(retailTrainerSession.TotalDraftCount == 0, "Discard must remove trainer profile previews");
    Console.WriteLine("Spearow original BD trainer profile and identity-aware creation tests PASSED");
}


// Retail Wonder Card smoke: reject non-WB8 input and, when a compatible
// bundled event is available, stage a native event into a synthetic BD copy.
{
    var retailGiftFixture = new SAV8BS { Game = (int)GameVersion.BD };
    retailGiftFixture.MyStatus.OT = "TEST";
    var retailGiftParsed = SaveUtil.GetVariantSAV(retailGiftFixture.Write()) as SAV8BS
        ?? throw new Exception("Retail gift fixture failed to parse");
    var retailGiftOriginal = (byte[])retailGiftParsed.Data.Clone();
    var retailGiftSession = new SpearowVanillaSession(retailGiftParsed);
    bool rejectedMissingGift = false;
    try { retailGiftSession.StageRetailWonderCard(null!); }
    catch (InvalidOperationException) { rejectedMissingGift = true; }
    Check(rejectedMissingGift && retailGiftSession.DraftCount == 0,
          "Retail gift staging must reject missing/non-native event data safely");
    if (!EncounterEvent.Initialized) EncounterEvent.RefreshMGDB();
    var bundledRetailGifts = EncounterEvent.MGDB_G8B.OfType<WB8>()
        .Where(card => card.IsEntity && card.Species > 0 && !card.IsEgg &&
            card.Level is >= 1 and <= 100 && card.Moves.Move1 != 0 &&
            PersonalTable.BDSP.IsPresentInGame(card.Species, card.Form))
        .Take(50).ToArray();
    Check(!retailGiftSession.CanPreviewRetailWonderCard(null),
        "Native WB8 gallery must not mark missing card data stageable");
    var nonRetailEvent = EncounterEvent.MGDB_G7.FirstOrDefault();
    if (nonRetailEvent is not null)
        Check(!retailGiftSession.CanPreviewRetailWonderCard(nonRetailEvent),
            "Original BD must not stage a non-WB8 bundled gift");
    foreach (var nativeCard in bundledRetailGifts)
    {
        bool eligible = retailGiftSession.CanPreviewRetailWonderCard(nativeCard);
        if (eligible)
            Check(nativeCard.IsEntity && !nativeCard.IsEgg &&
                  nativeCard.Level is >= 1 and <= 100 &&
                  nativeCard.Species <= retailGiftParsed.MaxSpeciesID &&
                  nativeCard.Moves.Move1 != 0,
                "Native gift gallery preflight accepted an invalid WB8");
    }
    Check(retailGiftSession.DraftCount == 0 &&
          retailGiftParsed.Data.AsSpan().SequenceEqual(retailGiftOriginal),
        "Read-only WB8 gallery preflight must not mutate RAM or imported save");
    int stagedGiftCount = 0;
    foreach (var card in bundledRetailGifts)
    {
        try
        {
            var stagedAt = retailGiftSession.StageRetailWonderCard(card);
            var giftExport = retailGiftSession.BuildValidatedCopy();
            var giftReopened = SaveUtil.GetVariantSAV(giftExport) as SAV8BS;
            Check(giftReopened is not null && giftReopened.ChecksumsValid &&
                  giftReopened.GetBoxSlotAtIndex(stagedAt.Box, stagedAt.Slot).Species == card.Species,
                  "Compatible native WB8 event failed original BD export");
            stagedGiftCount++;
            break;
        }
        catch (InvalidOperationException)
        {
            // Some native BDSP cards require a distribution language/trainer
            // not present in this synthetic fixture; they must remain blocked.
        }
    }
    Check(retailGiftParsed.Data.AsSpan().SequenceEqual(retailGiftOriginal),
          "WB8 conversion or staging mutated the source Brilliant Diamond save");
    Console.WriteLine($"Spearow native WB8 staging checked {bundledRetailGifts.Length} bundled templates; " +
        $"{stagedGiftCount} compatible synthetic event(s) staged");
}


// Retail BD Eden ZIP export: the validated saved copy and a separately
// supplied matching backup must remain byte-identical under BD title-ID.
{
    var retailZipFixture = new SAV8BS { Game = (int)GameVersion.BD };
    var retailZipEevee = new PB8 { Species = 133, Nature = 0, StatNature = 0 };
    retailZipEevee.CurrentLevel = 5;
    retailZipEevee.SetMove(0, 33);
    retailZipEevee.RefreshChecksum();
    retailZipFixture.SetBoxSlotAtIndex(retailZipEevee, 0, 0,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    var retailZipParsed = SaveUtil.GetVariantSAV(retailZipFixture.Write()) as SAV8BS
        ?? throw new Exception("Original BD ZIP fixture failed to parse");
    byte[] retailZipSource = (byte[])retailZipParsed.Data.Clone();
    var retailZipSession = new SpearowVanillaSession(retailZipParsed);
    var retailZipSlot = new PokemonSlot(false, 0, 0);
    var retailZipIVs = new[] { 31, 20, 20, 20, 20, 20 };
    var retailZipEVs = new[] { 10, 0, 0, 0, 0, 0 };
    retailZipSession.StoreIvEv(retailZipSlot, retailZipIVs, retailZipEVs);
    byte[] retailZipValidatedCopy = retailZipSession.BuildValidatedCopy();
    byte[] retailZipBackup = [0x42, 0x61, 0x63, 0x6B, 0x75, 0x70];
    byte[] retailZip = PidgeottoEmulatorZip.BuildTitleIdImport(retailZipValidatedCopy,
        retailZipBackup, PidgeottoEmulatorZip.BrilliantDiamondTitleId);
    PidgeottoEmulatorZip.VerifyTitleIdImport(retailZip, retailZipValidatedCopy,
        retailZipBackup, PidgeottoEmulatorZip.BrilliantDiamondTitleId);
    Check(retailZipParsed.Data.AsSpan().SequenceEqual(retailZipSource) &&
          retailZipSession.GetOriginal(retailZipSlot).IV_HP != 31,
          "Eden ZIP packaging must not mutate the source original BD save");
    Console.WriteLine("Spearow native Brilliant Diamond Eden title-ID ZIP export test PASSED");
}


// Spearow: native retail form/size/encounter/shiny previews must survive
// a complete BD export while invalid alternate forms roll back atomically.
{
    var retailFormFixture = new SAV8BS { Game = (int)GameVersion.BD };
    var retailRotom = new PB8 { Species = 479, Nature = 0, StatNature = 0 };
    retailRotom.CurrentLevel = 25;
    retailRotom.Gender = 2;
    retailRotom.RefreshAbility(0);
    retailRotom.SetMove(0, 33);
    retailRotom.RefreshChecksum();
    retailFormFixture.SetBoxSlotAtIndex(retailRotom, 0, 0,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    var retailFormParsed = SaveUtil.GetVariantSAV(retailFormFixture.Write()) as SAV8BS
        ?? throw new Exception("Native retail form fixture failed to parse");
    byte[] retailFormUntouched = (byte[])retailFormParsed.Data.Clone();
    var retailFormSession = new SpearowVanillaSession(retailFormParsed);
    var retailFormSlot = new PokemonSlot(false, 0, 0);
    byte[] retailForms = retailFormSession.GetRetailForms(retailFormSlot);
    Check(retailForms.Contains((byte)0), "Rotom base form must be available in retail BDSP");
    byte nextForm = retailForms.FirstOrDefault(f => f != 0);
    var retailFormEdited = retailFormSession.GetCurrent(retailFormSlot);
    retailFormEdited.HeightScalar = 200;
    retailFormEdited.WeightScalar = 150;
    retailFormEdited.CurrentFriendship = 80;
    retailFormEdited.Met_Level = 25;
    retailFormEdited.Met_Location = 1;
    retailFormEdited.Ball = 4;
    var targetFormAbilities = retailFormSession.GetRetailAbilitySlots(retailFormSlot, nextForm);
    Check(targetFormAbilities.Length > 0 &&
          targetFormAbilities.All(choice => choice.Slot is >= 0 and < 3 &&
            choice.Ability == PersonalTable.BDSP.GetFormEntry(479, nextForm)
                .GetAbilityAtIndex(choice.Slot)),
        "Original BD ability choices must reflect the selected target form.");
    Check(retailFormSession.GetRetailAbilitySlots(retailFormSlot, 255).Length == 0,
        "The native ability picker must never offer slots for unavailable forms.");
    int requestedFormAbilitySlot = targetFormAbilities[^1].Slot;
    retailFormSession.ApplyPokemonEdit(retailFormSlot, retailFormEdited, nextForm, true,
        requestedFormAbilitySlot);
    var retailFormSaved = SaveUtil.GetVariantSAV(retailFormSession.BuildValidatedCopy()) as SAV8BS
        ?? throw new Exception("Retail form/size edited save failed to reopen");
    var retailFormReopened = retailFormSaved.GetBoxSlotAtIndex(0, 0) as PB8
        ?? throw new Exception("Form test expected a native PB8 retail Pokémon");
    Check(retailFormSaved.ChecksumsValid &&
          retailFormReopened.Species == 479 &&
          retailFormReopened.Form == nextForm &&
          retailFormReopened.Ability ==
              targetFormAbilities[^1].Ability &&
          retailFormReopened.IsShiny &&
          retailFormReopened.HeightScalar == 200 &&
          retailFormReopened.WeightScalar == 150 &&
          retailFormReopened.CurrentFriendship == 80 &&
          retailFormReopened.Met_Level == 25 &&
          retailFormReopened.Ball == 4,
          "Native retail form, shiny, met data and size must survive a save round-trip");
    Check(retailFormParsed.Data.AsSpan().SequenceEqual(retailFormUntouched),
          "Retail form edit must not mutate imported Brilliant Diamond bytes");

    var retailRollbackSession = new SpearowVanillaSession(retailFormParsed);
    var retailRollbackCandidate = retailRollbackSession.GetCurrent(retailFormSlot);
    retailRollbackCandidate.Nature = 4;
    bool retailInvalidFormBlocked = false;
    try { retailRollbackSession.ApplyPokemonEdit(retailFormSlot, retailRollbackCandidate, 255, true); }
    catch (InvalidOperationException) { retailInvalidFormBlocked = true; }
    Check(retailInvalidFormBlocked && retailRollbackSession.DraftCount == 0 &&
          retailRollbackSession.GetCurrent(retailFormSlot).Nature == 0,
          "Invalid retail form must roll back all staged changes atomically");
    // The atomic editor must also roll back valid form/IV/nature changes if
    // the ability slot is not valid for the target form.
    bool retailInvalidAbilityBlocked = false;
    try
    {
        retailRollbackSession.ApplyPokemonEdit(retailFormSlot,
            retailRollbackCandidate, nextForm, false, requestedAbilitySlot: 9);
    }
    catch (InvalidOperationException) { retailInvalidAbilityBlocked = true; }
    Check(retailInvalidAbilityBlocked && retailRollbackSession.DraftCount == 0 &&
          !retailRollbackSession.CanUndoBoxSwap &&
          retailRollbackSession.GetCurrent(retailFormSlot).Nature == 0 &&
          retailFormParsed.Data.AsSpan().SequenceEqual(retailFormUntouched),
          "Unsupported target-form ability slot must roll back the entire native PB8 edit.");
    Console.WriteLine("Spearow original BD form, size, met data and atomic rollback tests PASSED");
}

// One app's shared Pokédex picker must use each save format's
// original species eligibility and type rules.
Check(PokemonSpeciesPickerPolicy.IsAvailable(25, 493, true) &&
      PokemonSpeciesPickerPolicy.IsAvailable(25, 1010, false),
    "Pikachu must be selectable in both original BD and Luminescent");
Check(!PokemonSpeciesPickerPolicy.IsAvailable(0, 493, true) &&
      !PokemonSpeciesPickerPolicy.IsAvailable(906, 493, true) &&
      !PokemonSpeciesPickerPolicy.IsAvailable(0, 1010, false),
    "Shared Pokédex picker must reject empty IDs and out-of-range species");
var retailElectric = PokemonSpeciesPickerPolicy.GetTypes(25, true);
var lumiElectric = PokemonSpeciesPickerPolicy.GetTypes(25, false);
Check((retailElectric.First == 12 || retailElectric.Second == 12) &&
      (lumiElectric.First == 12 || lumiElectric.Second == 12),
    "Pikachu's Electric type filter must work in both save profiles");
Console.WriteLine("Unified Pokédex picker profile filters PASSED");

// Spearow original BD responsive layout policy: Fold6 spanning geometry
// must override flat-window size heuristics, without changing save contents.
Check(!SpearowRetailLayoutPolicy.UseSideBySide(390, 840, null),
    "Narrow portrait window must keep Party above PC");
Check(SpearowRetailLayoutPolicy.UseSideBySide(1250, 820, null),
    "Wide flat landscape should show Party and PC side-by-side");
Check(SpearowRetailLayoutPolicy.UseSideBySide(590, 920, "Tall"),
    "Book hinge must select side-by-side even for a narrow window");
Check(!SpearowRetailLayoutPolicy.UseSideBySide(1190, 720, "Wide"),
    "Tabletop hinge must use top/bottom panes even in landscape");
Check(!SpearowRetailLayoutPolicy.UseSideBySide(0, 0, "Tall"),
    "Unmeasured Fold6 window must not force an invalid pane layout");
Console.WriteLine("Spearow Fold6 book/tabletop/phone pure layout policy PASSED");
Check(SpearowRetailLayoutPolicy.GetLayout(390, 840, null, false, "Automatic") == "phone",
    "Flat portrait must use one Party/PC tab");
Check(SpearowRetailLayoutPolicy.GetLayout(850, 1000, 87, true, "Automatic") == "book",
    "Partially folded portrait must show Party left and PC right");
Check(SpearowRetailLayoutPolicy.GetLayout(1000, 750, 87, true, "Automatic") == "flex",
    "Partially folded landscape must show Party above PC");
Check(SpearowRetailLayoutPolicy.GetLayout(1000, 750, 179, false, "Automatic") == "side",
    "Unfolded landscape must show a two-column workspace");
Check(SpearowRetailLayoutPolicy.GetLayout(850, 1000, 180, true, "Automatic") == "phone",
    "Flat hinge angle must override stale spanning hints");
Check(SpearowRetailLayoutPolicy.GetLayout(1000, 750, 80, true, "Single column") == "phone" &&
      SpearowRetailLayoutPolicy.GetLayout(400, 780, 80, true, "Flex (top/bottom)") == "flex",
    "User layout preferences must override automatic posture");
Check(SpearowRetailLayoutPolicy.StorageColumns(750) == 4 &&
      SpearowRetailLayoutPolicy.StorageColumns(340) == 2 &&
      SpearowRetailLayoutPolicy.StorageColumns(240) == 1,
    "Original BD must use the same responsive card column sizes");
Console.WriteLine("Fearow shared Fold6 posture/card policy PASSED");

// Fearow #022: the real Fold6 reports Tall/Wide spanning orientation.
// That physical hint must win even when the window aspect ratio suggests
// the opposite posture. Automatic layouts never override explicit settings.
Check(SpearowRetailLayoutPolicy.GetLayout(1000, 750, 87, "Tall", "Automatic") == "book",
    "A Tall Fold6 book hinge must not become tabletop just because the window is landscape");
Check(SpearowRetailLayoutPolicy.GetLayout(850, 1000, 87, "Wide", "Automatic") == "flex",
    "A Wide tabletop hinge must not become book just because the window is portrait");
Check(SpearowRetailLayoutPolicy.GetLayout(590, 920, 87, "Tall", "Automatic") == "book",
    "A narrow spanning Tall hinge must still retain the two book panes");
Check(SpearowRetailLayoutPolicy.GetLayout(1000, 750, 180, "Tall", "Automatic") == "side",
    "Stale hinge orientation at a flat 180-degree angle must not force book");
Check(SpearowRetailLayoutPolicy.GetLayout(1000, 750, null, "Wide", "Automatic") == "flex",
    "A genuine Wide spanning region remains useful when hinge-angle APIs are unavailable");
Check(SpearowRetailLayoutPolicy.GetLayout(1000, 750, 87, "Wide", "Single column") == "phone",
    "Explicit one-column preference must override physical spanning orientation");
Check(SpearowRetailLayoutPolicy.GetLayout(1000, 750, 87, "Tall", "Flex (top/bottom)") == "flex",
    "Explicit tabletop preference must override automatic Tall hinge orientation");
Console.WriteLine("Fearow physical Fold6 Tall/Wide posture parity PASSED");


// Fearow #022 retail per-Pokémon preview discard: parity with Luminescent
// editor's Discard action without deleting metadata, adjacent drafts or
// group-managed Party/PC records. Synthetic only, no private player saves.
{
    var source = new SAV8BS { Game = (int)GameVersion.BD };
    var eevee = new PB8 { Species = 133, Nature = 0, StatNature = 0 };
    eevee.CurrentLevel = 5;
    eevee.SetMove(0, 33);
    eevee.RefreshChecksum();
    source.SetBoxSlotAtIndex(eevee, 0, 0, PKMImportSetting.Skip, PKMImportSetting.Skip);
    var parsed = SaveUtil.GetVariantSAV(source.Write()) as SAV8BS
        ?? throw new Exception("Retail Discard synthetic save could not be parsed.");
    byte[] untouched = (byte[])parsed.Data.Clone();
    var retailDiscardSession = new SpearowVanillaSession(parsed);
    var slot = new PokemonSlot(false, 0, 0);
    uint money = retailDiscardSession.CurrentMoney == 0 ? 123u : 0u;
    retailDiscardSession.SetMoney(money);
    retailDiscardSession.StoreIvEv(slot, [31, 12, 12, 12, 12, 12], [0, 0, 0, 0, 0, 0]);
    Check(retailDiscardSession.HasDraft(slot) && retailDiscardSession.GetCurrent(slot).IV_HP == 31,
        "Native Pokémon editor must have a draft before individual Discard");
    Check(retailDiscardSession.DiscardPokemonPreview(slot) &&
          !retailDiscardSession.HasDraft(slot) &&
          retailDiscardSession.GetCurrent(slot).IV_HP == eevee.IV_HP,
        "Discard must remove only the selected Pokémon preview");
    Check(retailDiscardSession.CurrentMoney == money && retailDiscardSession.MetadataDraftCount == 1,
        "Discard must not erase the trainer/Bag/metadata preview");
    Check(!retailDiscardSession.DiscardPokemonPreview(slot),
        "Discard on an already clean Pokémon must be idempotent");
    Check(parsed.Data.AsSpan().SequenceEqual(untouched),
        "Individual Discard must never modify the original retail save bytes");

    var retailDiscardCreated = retailDiscardSession.CreateBoxPokemon(25, 5);
    bool blocked = false;
    try { retailDiscardSession.DiscardPokemonPreview(retailDiscardCreated); }
    catch (InvalidOperationException) { blocked = true; }
    Check(blocked && retailDiscardSession.GetCurrent(retailDiscardCreated).Species == 25 &&
          retailDiscardSession.CanUndoBoxSwap,
        "Discard must refuse a retailDiscardCreated/managed Pokémon without losing grouped Undo");
    // Opening an unrelated Pokémon editor and tapping Apply without changing
    // any field must not erase Undo for the previous PC creation.
    var unchangedEevee = retailDiscardSession.GetCurrent(slot);
    retailDiscardSession.ApplyPokemonEdit(slot, unchangedEevee,
        unchangedEevee.Form, unchangedEevee.IsShiny);
    Check(retailDiscardSession.CanUndoBoxSwap &&
          retailDiscardSession.GetCurrent(retailDiscardCreated).Species == 25 &&
          !retailDiscardSession.HasDraft(slot) &&
          parsed.Data.AsSpan().SequenceEqual(untouched),
        "No-op native Pokémon Apply must preserve unrelated creation Undo");
    Check(retailDiscardSession.UndoBoxSwap() &&
          retailDiscardSession.GetCurrent(retailDiscardCreated).Species == 0 &&
          retailDiscardSession.CurrentMoney == money &&
          parsed.Data.AsSpan().SequenceEqual(untouched),
        "Whole-group Undo must restore creation while preserving metadata and original bytes");
    // A separate Pokémon edit must remain discarded even when Undo rolls
    // back a later, unrelated PC creation. Earlier implementations cleared
    // the whole boxUndo stack, silently disabling Undo for that creation.
    var historySession022 = new SpearowVanillaSession(parsed);
    historySession022.StoreIvEv(slot, [31, 12, 12, 12, 12, 12], [0, 0, 0, 0, 0, 0]);
    var createdOther022 = historySession022.CreateBoxPokemon(25, 5);
    Check(historySession022.CanUndoBoxSwap &&
          historySession022.GetCurrent(createdOther022).Species == 25,
        "Synthetic PC creation must leave a management Undo available");
    Check(historySession022.DiscardPokemonPreview(slot) &&
          historySession022.CanUndoBoxSwap &&
          historySession022.GetCurrent(slot).IV_HP == eevee.IV_HP,
        "Discarding unrelated Eevee editor draft must preserve PC creation Undo");
    Check(historySession022.UndoBoxSwap() &&
          historySession022.GetCurrent(createdOther022).Species == 0 &&
          historySession022.GetCurrent(slot).IV_HP == eevee.IV_HP &&
          !historySession022.HasDraft(slot) &&
          parsed.Data.AsSpan().SequenceEqual(untouched),
        "Undoing creation must neither resurrect discarded Eevee changes nor mutate source");
    Console.WriteLine("Fearow #022 retail editor Discard/Undo isolation PASSED");
}


// Fearow #022 stat parity: the shared Hidden Power editor must use PKHeX
// Core's HP/Atk/Def/Spe/SpA/SpD order while the mobile fields show
// HP/Atk/Def/SpA/SpD/Spe. A chooser or IV preset cannot touch source bytes.
{
    var nativeStatFixture = new SAV8BS { Game = (int)GameVersion.BD };
    var nativeStatEevee = new PB8 { Species = 133, Nature = 0, StatNature = 0 };
    nativeStatEevee.CurrentLevel = 5;
    nativeStatEevee.SetMove(0, 33);
    nativeStatEevee.RefreshChecksum();
    nativeStatFixture.SetBoxSlotAtIndex(nativeStatEevee, 0, 0,
        PKMImportSetting.Skip, PKMImportSetting.Skip);
    var nativeStatSave = SaveUtil.GetVariantSAV(nativeStatFixture.Write()) as SAV8BS
        ?? throw new Exception("Native Hidden Power fixture failed to parse");
    byte[] nativeStatOriginal = (byte[])nativeStatSave.Data.Clone();
    var nativeStatSlot = new PokemonSlot(false, 0, 0);
    var nativeStatSession = new SpearowVanillaSession(nativeStatSave);
    for (int desiredType = 0; desiredType < 16; desiredType++)
    {
        // Same ordering as the native editor, not PKHeX.Core's order.
        int[] uiIVs = [31, 30, 27, 18, 9, 12];
        HiddenPowerIVEditor.Apply(uiIVs, desiredType);
        Check(uiIVs.All(value => value is >= 0 and <= 31),
            "Hidden Power type adjustment created an out-of-range IV");
        int computedType = HiddenPower.GetType(
            [uiIVs[0], uiIVs[1], uiIVs[2], uiIVs[5], uiIVs[3], uiIVs[4]]);
        Check(computedType == desiredType,
            $"Native Hidden Power UI/Core stat ordering mismatch for type {desiredType}");
        Check(!nativeStatSession.HasDraft(nativeStatSlot) &&
              nativeStatSave.Data.AsSpan().SequenceEqual(nativeStatOriginal),
            "Hidden Power chooser must edit only in-memory UI fields until Apply");
    }
    int[] nativeDarkIVs = [31, 30, 27, 18, 9, 12];
    HiddenPowerIVEditor.Apply(nativeDarkIVs, 15);
    nativeStatSession.StoreIvEv(nativeStatSlot, nativeDarkIVs, [0, 0, 0, 0, 0, 0]);
    byte[] validatedNativeStatCopy = nativeStatSession.BuildValidatedCopy();
    var reopenedNativeStat = SaveUtil.GetVariantSAV(validatedNativeStatCopy) as SAV8BS
        ?? throw new Exception("Native Hidden Power IV preview failed to reopen");
    var nativeSavedEevee = reopenedNativeStat.GetBoxSlotAtIndex(0, 0);
    Check(reopenedNativeStat.ChecksumsValid &&
          nativeSavedEevee.IV_HP == nativeDarkIVs[0] &&
          nativeSavedEevee.IV_ATK == nativeDarkIVs[1] &&
          nativeSavedEevee.IV_DEF == nativeDarkIVs[2] &&
          nativeSavedEevee.IV_SPA == nativeDarkIVs[3] &&
          nativeSavedEevee.IV_SPD == nativeDarkIVs[4] &&
          nativeSavedEevee.IV_SPE == nativeDarkIVs[5],
        "Native IV preset/Hidden Power edits must survive validated original BD export");
    Check(nativeStatSave.Data.AsSpan().SequenceEqual(nativeStatOriginal),
        "Native IV/Hidden Power preview must never mutate the imported SaveData.bin");
    Console.WriteLine("Fearow #022 native IV/EV/Hidden Power chooser parity PASSED");
}


// Fearow #022 retail gender-ratio picker policy: only offer valid native
// male/female/genderless choices before staging a Pokémon edit. Form-specific
// validation is still enforced by SpearowVanillaSession on save export.
Check(SpearowVanillaSession.AllowedGenderValues(0).SequenceEqual([0]),
    "A male-only original BD species must not offer female or genderless");
Check(SpearowVanillaSession.AllowedGenderValues(254).SequenceEqual([1]),
    "A female-only original BD species/form must not offer male or genderless");
Check(SpearowVanillaSession.AllowedGenderValues(255).SequenceEqual([2]),
    "A genderless original BD species must not offer male or female");
Check(SpearowVanillaSession.AllowedGenderValues(31).SequenceEqual([0, 1]) &&
      SpearowVanillaSession.AllowedGenderValues(127).SequenceEqual([0, 1]) &&
      SpearowVanillaSession.AllowedGenderValues(253).SequenceEqual([0, 1]),
    "Mixed-gender original BD species must retain both legal options");
Check(SpearowVanillaSession.AllowedGenderValues(-1).Length == 0 &&
      SpearowVanillaSession.AllowedGenderValues(256).Length == 0,
    "Invalid native gender ratios must not enable arbitrary gender edits");
Console.WriteLine("Fearow #022 retail gender-ratio picker policy PASSED");
