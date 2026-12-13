using Microsoft.Maui.Controls;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>Large touch targets, preview of exact generated data, and explicit RAM-only confirmations.</summary>
internal static class MysteryGiftStageUI
{
    public static async Task StageAsync(Page owner, PokemonPreviewSession? session, MysteryGift gift)
    {
        var availability = MysteryGiftStageService.Evaluate(gift, session);
        if (!availability.Enabled || session is null)
        {
            await owner.DisplayAlert("Gift unavailable", availability.Reason, "OK");
            return;
        }

        if (availability.Kind == MysteryGiftStageService.StageKind.BagItem)
        {
            if (!MysteryGiftStageService.TryReadItemBundle(gift, out var bundle, out var error))
            {
                await owner.DisplayAlert("Item gift unavailable", error, "OK");
                return;
            }
            string summary = string.Join("\n", bundle.Select(item =>
                $"{PokemonText.LumiItem(item.Id)} × {item.Quantity} (currently {session.GetItemQuantity(item.Id)})"));
            if (!await TouchConfirmPage.ConfirmAsync(owner, "Stage entire item bundle?",
                summary + "\n\nAll quantities must fit. The edit is RAM-only, with no Wonder Card received flags or changes to the source save.",
                "Stage complete bundle in RAM")) return;
            try
            {
                MysteryGiftStageService.StageItem(session, gift);
                await owner.DisplayAlert("Bag preview updated 🎒", "All eligible items were staged together. Review the Bag and export a validated edited COPY when ready.\n\nYou can undo this in Gift Workshop.", "OK");
            }
            catch (Exception ex)
            {
                await owner.DisplayAlert("Item bundle not staged", ex.Message + "\n\nAny partial RAM edits have been rolled back.", "OK");
            }
            return;
        }

        PB8LUMI prepared;
        try { prepared = MysteryGiftStageService.PreparePokemon(session, gift, availability.Kind); }
        catch (Exception ex)
        {
            await owner.DisplayAlert("Cannot prepare gift", ex.Message, "OK");
            return;
        }
        var boxes = Enumerable.Range(0, session.Save.BoxCount)
            .Select(box => new
            {
                Number = box,
                Empty = Enumerable.Range(0, session.Save.BoxSlotCount)
                    .Where(slot =>
                    {
                        var location = new PokemonSlot(false, box, slot);
                        return session.GetOriginal(location).Species == 0 && session.GetCurrent(location).Species == 0;
                    }).ToArray(),
            }).Where(x => x.Empty.Length > 0).ToArray();
        if (boxes.Length == 0)
        {
            await owner.DisplayAlert("No empty PC slots", "All boxes are occupied. Nothing changed.", "OK");
            return;
        }

        string[] boxNames = boxes.Select(x => $"Box {x.Number + 1} · {session.GetBoxName(x.Number)} · {x.Empty.Length} free").ToArray();
        var boxIndex = await TouchChoicePage.ChooseAsync(owner, "Choose destination box", boxNames);
        if (boxIndex is null) return;
        var targetBox = boxes[boxIndex.Value];
        string[] slotNames = targetBox.Empty.Select(slot => $"Slot {slot + 1} · Empty").ToArray();
        var slotIndex = await TouchChoicePage.ChooseAsync(owner, "Choose empty PC slot", slotNames);
        if (slotIndex is null) return;
        var target = new PokemonSlot(false, targetBox.Number, targetBox.Empty[slotIndex.Value]);
        bool native = availability.Kind == MysteryGiftStageService.StageKind.NativeBDSP;
        string moves = string.Join(" · ", Enumerable.Range(0, 4).Select(prepared.GetMove)
            .Where(id => id != 0).Select(PokemonText.Move));
        string preview = $"{PokemonText.Species(prepared.Species)} · Level {prepared.CurrentLevel}\n" +
                         $"Nature: {PokemonText.Nature(prepared.Nature)}\n" +
                         $"Ability: {PokemonText.Ability(prepared.Ability)}\n" +
                         $"Shiny: {(prepared.IsShiny ? "Yes" : "No")}\n" +
                         $"Trainer: {prepared.OT_Name}\n" +
                         $"Moves: {moves}\n\nDestination: {target.Description}\n\n" +
                         (native ? "Native BDSP conversion" : "CUSTOM ADAPTATION; event OT/ribbons/location are not preserved") +
                         ". RAM preview only. Original save unchanged; no official gift redemption or legality certification.";
        if (!await TouchConfirmPage.ConfirmAsync(owner,
            native ? "Preview native BDSP gift" : "Preview custom Pokémon", preview,
            native ? "Stage this exact Pokémon" : "Create this custom Pokémon")) return;
        try
        {
            MysteryGiftStageService.StagePreparedPokemon(session, gift, target, availability.Kind, prepared);
            await owner.DisplayAlert(native ? "BDSP gift staged 🎁" : "Custom Pokémon staged 🧬",
                $"{PokemonText.Species(prepared.Species)} is now in {target.Description} (RAM preview).\nReview it in PC Boxes, or undo it in Gift Workshop before export.", "OK");
        }
        catch (Exception ex)
        {
            await owner.DisplayAlert("Pokémon not staged", ex.Message + "\nNo occupied slot was replaced.", "OK");
        }
    }
}
