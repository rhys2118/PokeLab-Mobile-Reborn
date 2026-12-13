using Microsoft.Maui.Controls;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Original Brilliant Diamond-only gallery. Displays bundled native WB8 event
/// templates and stages one validated native PB8 record into an empty PC slot.
/// It never redeems a Wonder Card or changes the Luminescent gift pipeline.
/// </summary>
public sealed class SpearowRetailGiftPage : ContentPage
{
    private readonly SpearowVanillaSession session;
    private readonly SearchBar search = new() { Placeholder = "Search BDSP event, Pokémon or card number" };
    private readonly Label status = PokemonTheme.Hint("Loading original BDSP event cards...");
    private readonly VerticalStackLayout cardsView = new() { Spacing = 9 };
    private readonly Button more = PokemonTheme.SecondaryButton("Show more events");
    private WB8[] gifts = [];
    private bool loaded;
    private bool loading;
    private int visibleCount = 30;

    public SpearowRetailGiftPage(SpearowVanillaSession session)
    {
        this.session = session;
        Title = "Spearow · Original BDSP gifts";
        BackgroundColor = PokemonTheme.Background;
        var body = new VerticalStackLayout { Padding = new Thickness(14, 16, 14, 40), Spacing = 12 };
        body.Children.Add(PokemonTheme.Heading("Original BD Mystery Gifts", 22));
        body.Children.Add(PokemonTheme.Hint(
            "Only native BDSP WB8 Pokémon events are eligible. Eggs, items, unsupported species/forms, and cards failing available encounter checks are blocked. " +
            "Staging creates a PC preview only: it does NOT set redemption flags, and no original save is modified."));
        body.Children.Add(search);
        body.Children.Add(status);
        body.Children.Add(cardsView);
        body.Children.Add(more);
        Content = new ScrollView { Content = body };
        search.TextChanged += (_, _) => { visibleCount = 30; Render(); };
        more.Clicked += (_, _) => { visibleCount += 30; Render(); };
        more.IsVisible = false;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (loaded || loading) return;
        loading = true;
        try
        {
            gifts = await Task.Run(() =>
            {
                if (!EncounterEvent.Initialized)
                    EncounterEvent.RefreshMGDB();
                return EncounterEvent.MGDB_G8B.OfType<WB8>()
                    .Where(gift => gift.IsEntity && gift.Species != 0 && !gift.IsEgg &&
                                   gift.Level is >= 1 and <= 100 &&
                                   gift.Moves.Move1 != 0 &&
                                   gift.Species <= session.Source.MaxSpeciesID &&
                                   PersonalTable.BDSP.IsPresentInGame(gift.Species, gift.Form))
                    .OrderBy(gift => PokemonText.Species(gift.Species))
                    .ThenBy(gift => gift.CardID)
                    .ToArray();
            });
            loaded = true;
            Render();
        }
        catch (Exception ex)
        {
            status.Text = "The bundled BDSP event database could not be loaded.";
            await DisplayAlert("Event database unavailable", ex.Message, "OK");
        }
        finally
        {
            loading = false;
        }
    }

    private void Render()
    {
        if (!loaded) return;
        string query = (search.Text ?? "").Trim();
        var filtered = gifts.Where(gift =>
                query.Length == 0 ||
                PokemonText.Species(gift.Species).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                gift.CardTitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                gift.CardID.ToString().Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        cardsView.Children.Clear();
        status.Text = $"{filtered.Length} bundled native BDSP Pokémon events available to review. " +
            "Each card must pass additional original BD checks before staging.";
        if (filtered.Length == 0)
            cardsView.Children.Add(PokemonTheme.Hint("No matching native BDSP Pokémon gift cards."));
        foreach (var gift in filtered.Take(visibleCount))
        {
            var art = MysteryGiftArtwork.Resolve(gift);
            var row = new HorizontalStackLayout { Spacing = 10 };
            if (art.Source is not null)
                row.Children.Add(new Image
                {
                    Source = art.Source, WidthRequest = 65, HeightRequest = 65,
                    Aspect = Aspect.AspectFit,
                });
            var button = PokemonTheme.SecondaryButton(
                $"{PokemonText.Species(gift.Species)} · Lv.{gift.Level}" +
                (gift.Form == 0 ? "" : $" · Form {gift.Form}") +
                (gift.IsShiny ? " ✨" : "") +
                $"\n#{gift.CardID} · {gift.CardTitle}\nReview and stage in empty PC slot");
            button.FontSize = 12;
            button.IsEnabled = session.CanExport;
            button.Clicked += async (_, _) =>
            {
                try
                {
                    var destination = session.StageRetailWonderCard(gift);
                    await DisplayAlert("Original BD gift preview staged",
                        $"{PokemonText.Species(gift.Species)} was staged at {destination.Description}. " +
                        "The original save remains untouched. This does not redeem a Wonder Card or guarantee in-game event behaviour.", "OK");
                    await Navigation.PopAsync();
                }
                catch (Exception ex)
                {
                    await DisplayAlert("Gift blocked for original BD", ex.Message, "OK");
                }
            };
            row.Children.Add(button);
            cardsView.Children.Add(row);
        }
        more.IsVisible = filtered.Length > visibleCount;
    }
}
