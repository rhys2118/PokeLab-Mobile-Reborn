using Microsoft.Maui.Controls;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>Gift preflight explanations, staged-RAM review, and targeted undo.</summary>
public sealed class MysteryGiftWorkshopPage : ContentPage
{
    private readonly PokemonPreviewSession? session;
    private readonly SpearowVanillaSession? retailSession;
    private readonly MysteryGift? gift;
    private readonly VerticalStackLayout pending = new() { Spacing = 11 };
    private readonly Label summary = PokemonTheme.Hint("");

    public MysteryGiftWorkshopPage(SpearowVanillaSession nativeSession, MysteryGift? gift = null)
        : this(null, gift, nativeSession) { }

    public MysteryGiftWorkshopPage(PokemonPreviewSession? session,
        MysteryGift? gift = null, SpearowVanillaSession? nativeSession = null)
    {
        this.session = session;
        retailSession = nativeSession;
        this.gift = gift;
        Title = "Mystery Gift Workshop";
        BackgroundColor = PokemonTheme.Background;
        var content = new VerticalStackLayout { Spacing = 13, Padding = new Thickness(15, 18, 15, 24) };
        var profileAccent = retailSession is null ? SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum) : SpearowGameTheme.Banner(SaveExportNaming.GameProfile.BrilliantDiamond);
        content.Children.Add(PokemonTheme.Panel(new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                PokemonTheme.Eyebrow("🎁 Gift Workshop"),
                PokemonTheme.Heading("Preview · Review · Undo", 23),
                PokemonTheme.Hint("No Wonder Card is marked redeemed. All actions change RAM previews only and require separately exporting a validated COPY."),
            },
        }, profileAccent, profileAccent));
        if (gift is not null)
        {
            var availability = MysteryGiftStageService.Evaluate(gift, session);
            var preview = new VerticalStackLayout { Spacing = 9 };
            preview.Children.Add(PokemonTheme.Eyebrow("Selected event"));
            preview.Children.Add(PokemonTheme.Heading(gift.IsEntity
                ? PokemonText.Species(gift.Species) : gift.IsItem ? "Item gift" : "Event card", 19));
            preview.Children.Add(PokemonTheme.Hint($"Origin Gen {gift.Generation} · {gift.Version} · Card #{gift.CardID}\n{gift.CardTitle}"));
            bool nativeEligible = retailSession?.CanPreviewRetailWonderCard(gift) == true;
            preview.Children.Add(PokemonTheme.Hint(retailSession is null
                ? availability.Reason
                : "Only original BDSP native WB8 Pokémon events may be staged; the full format, legality and PC-slot checks run before staging."));
            if (gift.IsItem && MysteryGiftStageService.TryReadItemBundle(gift, out var items, out _))
                foreach (var item in items)
                    preview.Children.Add(PokemonTheme.Hint($"• {PokemonText.LumiItem(item.Id)} × {item.Quantity}"));
            if (gift.IsEntity && (retailSession is null ? availability.Enabled : nativeEligible))
            {
                preview.Children.Add(PokemonTheme.Hint(retailSession is null
                    ? "Staging confirmation shows the prepared Pokémon before changing a slot."
                    : "The native WB8 event must pass additional original BD checks before a PC preview is staged."));
            }
            var stage = PokemonTheme.PrimaryButton(retailSession is null
                ? availability.ButtonLabel
                : nativeEligible ? "Stage native BDSP gift in empty PC slot"
                    : "Not available for Brilliant Diamond");
            stage.MinimumHeightRequest = 64;
            stage.IsEnabled = retailSession is null ? availability.Enabled : nativeEligible;
            stage.BackgroundColor = (retailSession is null ? availability.Enabled : nativeEligible)
                ? profileAccent : PokemonTheme.PanelColor;
            stage.Clicked += async (_, _) =>
            {
                if (retailSession is null)
                    await MysteryGiftStageUI.StageAsync(this, session, gift);
                else
                {
                    try
                    {
                        if (gift is not WB8 card)
                            throw new InvalidOperationException("The event must be an original BDSP WB8 Pokémon.");
                        var slot = retailSession.StageRetailWonderCard(card);
                        await DisplayAlert("Original BD gift staged",
                            $"{PokemonText.Species(card.Species)} was staged at {slot.Description}. The imported save remains unchanged.", "OK");
                    }
                    catch (Exception ex)
                    {
                        await DisplayAlert("Original BD gift blocked", ex.Message, "OK");
                    }
                }
                Refresh();
            };
            preview.Children.Add(stage);
            content.Children.Add(PokemonTheme.Panel(preview));
        }
        content.Children.Add(PokemonTheme.Eyebrow("Staged gifts in RAM"));
        content.Children.Add(summary);
        content.Children.Add(pending);
        var validate = PokemonTheme.SecondaryButton("✓ Validate current RAM preview");
        validate.MinimumHeightRequest = 62;
        validate.IsEnabled = session is not null || retailSession?.CanExport == true;
        validate.Clicked += async (_, _) =>
        {
            if (session is null && retailSession is null) return;
            try
            {
                if (retailSession is not null)
                    _ = retailSession.BuildValidatedCopy();
                else if (session is not null)
                    _ = SaveExportService.BuildValidatedCopy(session);
                await DisplayAlert("Preview validation passed",
                    "The RAM edits passed this profile's save-copy validator. This does not redeem a Wonder Card or certify in-game legality.", "OK");
            }
            catch (Exception ex) { await DisplayAlert("Preview validation failed", ex.Message, "OK"); }
        };
        content.Children.Add(validate);
        Content = new ScrollView { Content = content };
        Refresh();
    }

    protected override void OnAppearing() { base.OnAppearing(); Refresh(); }

    private void Refresh()
    {
        pending.Children.Clear();
        if (retailSession is not null)
        {
            summary.Text = $"{retailSession.TotalDraftCount} native BDSP RAM preview change(s). " +
                "The imported SaveData.bin is unchanged; use a separately validated export.";
            if (!retailSession.CanUndoBoxSwap)
            {
                pending.Children.Add(PokemonTheme.Hint(
                    "There is no undoable native PC operation. Editor-only previews use their own Discard action."));
                return;
            }
            var info = PokemonTheme.Panel(new VerticalStackLayout
            {
                Spacing = 7,
                Children =
                {
                    PokemonTheme.Heading("Native BDSP management history", 17),
                    PokemonTheme.Hint("Native Undo restores the last complete Party/PC management operation. " +
                        "This may be a gift, move, creation, copy or deletion. It does not target an older gift."),
                },
            });
            pending.Children.Add(info);
            var undo = PokemonTheme.SecondaryButton("↶ Undo last native PC operation");
            undo.MinimumHeightRequest = 62;
            undo.Clicked += async (_, _) =>
            {
                if (!await TouchConfirmPage.ConfirmAsync(this, "Undo last native PC action?",
                    "This restores the most recent Party/PC management snapshot. It may not be the selected gift. Continue?", "Undo last action")) return;
                if (retailSession.UndoBoxSwap())
                {
                    Refresh();
                    await DisplayAlert("Native Undo completed",
                        "The last management action was reverted in RAM; the imported save was not changed.", "OK");
                }
            };
            pending.Children.Add(undo);
            return;
        }
        if (session is null)
        {
            summary.Text = "Load a save to review staged gifts.";
            return;
        }
        var active = GiftStageHistory.Active(session);
        summary.Text = $"{active.Count} gift operation(s) available for targeted undo · {session.TotalDraftCount} total preview changes";
        if (active.Count == 0)
        {
            pending.Children.Add(PokemonTheme.Hint("No undoable gift staging operations. Other editor drafts remain untouched."));
            return;
        }
        foreach (var entry in active.Reverse())
        {
            var item = entry;
            var column = new VerticalStackLayout { Spacing = 7 };
            column.Children.Add(PokemonTheme.Heading(item.Title, 16));
            if (item.Items.Length > 0)
                column.Children.Add(PokemonTheme.Hint(string.Join(" · ", item.Items.Select(i => $"{PokemonText.LumiItem(i.Id)} {i.Before} → {i.After}"))));
            column.Children.Add(PokemonTheme.Hint("Undo affects only this gift's RAM changes, and only if they have not been edited since staging."));
            var undo = PokemonTheme.SecondaryButton("↶ Undo this staged gift");
            undo.MinimumHeightRequest = 62;
            undo.IsEnabled = GiftStageHistory.CanUndo(session, item);
            undo.Clicked += async (_, _) =>
            {
                if (!await TouchConfirmPage.ConfirmAsync(this, "Undo staged gift?",
                    $"{item.Title}\n\nRestore just this gift's previous RAM state? Other Pokémon and Bag edits remain unchanged.", "Undo this gift")) return;
                try { GiftStageHistory.Undo(session, item); Refresh(); }
                catch (Exception ex) { await DisplayAlert("Cannot undo gift", ex.Message, "OK"); Refresh(); }
            };
            column.Children.Add(undo);
            pending.Children.Add(PokemonTheme.Panel(column));
        }
    }
}
