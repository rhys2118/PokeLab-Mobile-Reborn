using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Foldable;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>Event preview and guarded native-BDSP RAM import.</summary>
public sealed class MysteryGiftDetailPage : ContentPage
{
    private readonly MysteryGiftFoldCoordinator foldCoordinator;

    public MysteryGiftDetailPage(MysteryGift gift, SpearowVanillaSession retailSession)
        : this(gift, null, retailSession) { }

    public MysteryGiftDetailPage(MysteryGift gift,
        PokemonPreviewSession? session = null, SpearowVanillaSession? retailSession = null)
    {
        Title = "Gift preview";
        BackgroundColor = PokemonTheme.Background;
        bool pokemon = gift.IsEntity && gift.Species > 0;
        string speciesName = pokemon ? PokemonText.Species(gift.Species) : "Event gift";
        var content = new VerticalStackLayout { Spacing = 13, Padding = new Thickness(14, 15, 14, 25) };

        var heading = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                PokemonTheme.Eyebrow("🎁 Mystery Gift • preview"),
                PokemonTheme.Heading(pokemon ? speciesName : gift.IsItem ? "Item gift" : "Event card", 24),
                PokemonTheme.Hint(gift.CardTitle),
            },
        };
        var accent = retailSession is null ? SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum) :
            SpearowGameTheme.Banner(SaveExportNaming.GameProfile.BrilliantDiamond);
        content.Children.Add(PokemonTheme.Panel(heading, accent, accent));
        var foldStatus = PokemonTheme.Hint("Mystery Gift layout: detecting hinge…");
        content.Children.Add(foldStatus);

        if (pokemon)
        {
            var art = MysteryGiftArtwork.Resolve(gift);
            if (art.Source is not null)
            {
                content.Children.Add(PokemonTheme.Panel(new Image
                {
                    Source = art.Source,
                    WidthRequest = 150,
                    HeightRequest = 150,
                    Aspect = Aspect.AspectFit,
                    HorizontalOptions = LayoutOptions.Center,
                }));
                if (!art.Exact) content.Children.Add(PokemonTheme.Hint(art.Caption));
            }
            else
            {
                content.Children.Add(PokemonTheme.Hint(art.Caption));
            }
        }

        var singleOnly = new VerticalStackLayout { Spacing = 12 };
        singleOnly.Children.Add(PokemonTheme.Panel(CreateFacts(gift, pokemon, speciesName)));
        content.Children.Add(singleOnly);
        singleOnly.Children.Add(PokemonTheme.Hint(retailSession is null
            ? "This is a bundled template, not necessarily a Luminescent Platinum 2.2F distribution. Card metadata alone cannot prove legality."
            : "Native Brilliant Diamond WB8 staging is only a RAM preview, not a redemption. Every card is checked against the original save format before a separate validated export."));
        var availability = MysteryGiftStageService.Evaluate(gift, session);
        bool nativeGiftAllowed = retailSession?.CanPreviewRetailWonderCard(gift) == true;
        string stageLabel = retailSession is null ? availability.ButtonLabel :
            nativeGiftAllowed
                ? "Stage original BDSP gift in an empty PC slot"
                : "Not available for Brilliant Diamond";
        string stageReason = retailSession is null ? availability.Reason :
            nativeGiftAllowed
                ? "Native WB8 only. Encounter legality, protected slots and save checks are verified again when staging."
                : "This card cannot be staged into original Brilliant Diamond. Browse it without changing any save.";
        async Task StageForProfileAsync()
        {
            if (retailSession is null)
            {
                await MysteryGiftStageUI.StageAsync(this, session, gift);
                return;
            }
            try
            {
                if (gift is not WB8 nativeCard || !nativeGiftAllowed)
                    throw new InvalidOperationException("Only compatible native WB8 Pokémon event cards can be staged.");
                var target = retailSession.StageRetailWonderCard(nativeCard);
                await DisplayAlert("Original BD gift preview staged",
                    $"{PokemonText.Species(nativeCard.Species)} is staged at {target.Description}. " +
                    "The source save was not modified. This does not redeem a Wonder Card.", "OK");
                await Navigation.PopAsync();
            }
            catch (Exception ex)
            {
                await DisplayAlert("Original BD gift blocked", ex.Message, "OK");
            }
        }
        var receive = PokemonTheme.PrimaryButton(stageLabel);
        receive.IsEnabled = retailSession is null ? availability.Enabled : nativeGiftAllowed;
        receive.BackgroundColor = (retailSession is null ? availability.Enabled : nativeGiftAllowed)
            ? accent : PokemonTheme.PanelColor;
        receive.Clicked += async (_, _) => await StageForProfileAsync();
        singleOnly.Children.Add(receive);
        var review = PokemonTheme.SecondaryButton("🔎 Gift Workshop · Preview & Undo");
        review.MinimumHeightRequest = 62;
        review.Clicked += async (_, _) => await Navigation.PushAsync(
            retailSession is null ? new MysteryGiftWorkshopPage(session, gift) :
                new MysteryGiftWorkshopPage(retailSession, gift));
        singleOnly.Children.Add(review);
        singleOnly.Children.Add(PokemonTheme.Hint(stageReason));

        var dualFacts = new VerticalStackLayout
        {
            Spacing = 12,
            Padding = new Thickness(12, 12, 12, 25),
            Children =
            {
                PokemonTheme.Eyebrow("🎁 Event card details"),
                PokemonTheme.Panel(CreateFacts(gift, pokemon, speciesName)),
                PokemonTheme.Hint(retailSession is null
                    ? "Bundled event template; distribution and legality are not guaranteed."
                    : "Original BDSP only: native WB8 staging creates a validated RAM preview."),
                PokemonTheme.Hint(stageReason),
            }
        };
        var dualReceive = PokemonTheme.PrimaryButton(stageLabel);
        dualReceive.IsEnabled = retailSession is null ? availability.Enabled : nativeGiftAllowed;
        dualReceive.BackgroundColor = (retailSession is null ? availability.Enabled : nativeGiftAllowed)
            ? accent : PokemonTheme.PanelColor;
        dualReceive.Clicked += async (_, _) => await StageForProfileAsync();
        dualFacts.Children.Add(dualReceive);
        var dualReview = PokemonTheme.SecondaryButton("🔎 Gift Workshop · Preview & Undo");
        dualReview.MinimumHeightRequest = 62;
        dualReview.Clicked += async (_, _) => await Navigation.PushAsync(
            retailSession is null ? new MysteryGiftWorkshopPage(session, gift) :
                new MysteryGiftWorkshopPage(retailSession, gift));
        dualFacts.Children.Add(dualReview);
        var panes = new TwoPaneView
        {
            MinWideModeWidth = 760,
            MinTallModeHeight = 1150,
            Pane1 = new ScrollView { Content = content },
            Pane2 = new ScrollView { Content = dualFacts },
        };
        panes.ModeChanged += (_, _) => singleOnly.IsVisible = panes.Mode == TwoPaneViewMode.SinglePane;
        Content = panes;
        foldCoordinator = new MysteryGiftFoldCoordinator(panes, this, status => foldStatus.Text = status);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        foldCoordinator.Start();
    }

    protected override void OnDisappearing()
    {
        foldCoordinator.Stop();
        base.OnDisappearing();
    }

    private static VerticalStackLayout CreateFacts(MysteryGift gift, bool pokemon, string speciesName)
    {
        var facts = new VerticalStackLayout { Spacing = 10 };
        Add(facts, "Card", $"#{gift.CardID} · {gift.Type}");
        Add(facts, "Origin", $"Generation {gift.Generation} · {gift.Version}");
        Add(facts, "Gift type", gift.IsItem ? "Item" : gift.IsEntity ? "Pokémon" : "Other / unknown");
        if (pokemon)
        {
            Add(facts, "Species", $"{speciesName} (#{gift.Species}) · form {gift.Form}");
            Add(facts, "Level", gift.Level.ToString());
            Add(facts, "Egg", gift.IsEgg ? "Yes" : "No");
            Add(facts, "Shiny", gift.IsShiny ? "Flagged shiny" : $"{gift.Shiny} (not guaranteed shiny)");
            Add(facts, "Ball ID", gift.Ball.ToString());
            Add(facts, "Original trainer", string.IsNullOrWhiteSpace(gift.OT_Name) ? "Not specified" : gift.OT_Name);
            Add(facts, "Trainer IDs", $"TID {gift.TID16} · SID {gift.SID16}");
            ushort[] moves = [gift.Moves.Move1, gift.Moves.Move2, gift.Moves.Move3, gift.Moves.Move4];
            var names = moves.Where(id => id > 0).Select(PokemonText.Move).ToArray();
            Add(facts, "Moves", names.Length == 0 ? "Not specified" : string.Join(" · ", names));
        }
        if (gift.IsItem)
        {
            Add(facts, "Primary item", $"{PokemonText.Item(gift.ItemID)} (#{gift.ItemID})");
            Add(facts, "Quantity", gift.Quantity.ToString());
        }
        return facts;
    }

    private static void Add(VerticalStackLayout stack, string label, string value)
    {
        var column = new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                PokemonTheme.Eyebrow(label),
                new Label { Text = value, FontSize = 15, TextColor = PokemonTheme.Cream, LineBreakMode = LineBreakMode.WordWrap },
            },
        };
        stack.Children.Add(column);
    }
}
