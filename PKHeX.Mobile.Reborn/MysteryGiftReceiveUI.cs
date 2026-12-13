using Microsoft.Maui.Controls;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>Native dialog flow stays usable in Book/Flex/Flat orientations.</summary>
internal static class MysteryGiftReceiveUI
{
    public static async Task ReceiveAsync(Page owner, PokemonPreviewSession? session, MysteryGift gift)
    {
        string reason = MysteryGiftRedemption.Check(gift, session);
        if (reason.Length > 0 || session is null)
        {
            await owner.DisplayAlert("Mystery Gift not available", reason, "OK");
            return;
        }

        var boxes = Enumerable.Range(0, session.Save.BoxCount)
            .Select(box => new
            {
                Number = box,
                Empty = Enumerable.Range(0, session.Save.BoxSlotCount)
                    .Where(slot =>
                    {
                        var loc = new PokemonSlot(false, box, slot);
                        return session.GetOriginal(loc).Species == 0 && session.GetCurrent(loc).Species == 0;
                    }).ToArray(),
            })
            .Where(x => x.Empty.Length > 0).ToArray();
        if (boxes.Length == 0)
        {
            await owner.DisplayAlert("No empty slots", "Every PC slot is occupied. No Pokémon was changed.", "OK");
            return;
        }

        // Confirm availability before displaying a receiver UI.
        try { _ = MysteryGiftRedemption.Prepare(gift, session); }
        catch (Exception ex)
        {
            await owner.DisplayAlert("Cannot prepare gift", ex.Message, "OK");
            return;
        }

        string[] options = boxes.Select(x => $"Box {x.Number + 1} · {x.Empty.Length} empty slots").ToArray();
        string chosen = await owner.DisplayActionSheet("Select destination box", "Cancel", null, options);
        int boxIndex = Array.IndexOf(options, chosen);
        if (boxIndex < 0) return;
        var boxChoice = boxes[boxIndex];
        string[] slots = boxChoice.Empty.Select(i => $"Slot {i + 1}").ToArray();
        string chosenSlot = await owner.DisplayActionSheet("Choose an empty PC slot", "Cancel", null, slots);
        int slotIndex = Array.IndexOf(slots, chosenSlot);
        if (slotIndex < 0) return;
        var destination = new PokemonSlot(false, boxChoice.Number, boxChoice.Empty[slotIndex]);

        string species = PokemonText.Species(gift.Species);
        bool confirmed = await owner.DisplayAlert("Stage native BDSP gift?",
            $"{species} · {gift.CardTitle}\n\nDestination: {destination.Description}\n\n" +
            "This creates a Pokémon in the RAM preview only. It does NOT redeem " +
            "the event in-game, mark its Wonder Card received, or certify Luminescent legality. " +
            "Export an edited COPY and keep your original save backed up.",
            "Stage in RAM", "Cancel");
        if (!confirmed) return;
        try
        {
            MysteryGiftRedemption.Stage(session, gift, destination);
            await owner.DisplayAlert("Gift staged 🎁",
                $"{species} was added to the RAM preview in {destination.Description}.\n\n" +
                "Return to the dashboard to review the PC box and use Export edited COPY when ready.", "OK");
        }
        catch (Exception ex)
        {
            await owner.DisplayAlert("Gift not staged", ex.Message + "\n\nNo slot was overwritten.", "OK");
        }
    }
}
