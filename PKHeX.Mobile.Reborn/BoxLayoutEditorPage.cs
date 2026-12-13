using Microsoft.Maui.Controls;

namespace PKHeX.Mobile.Reborn;

/// <summary>Safe box metadata edits; does NOT move Pokémon or rearrange save blocks.</summary>
public sealed class BoxLayoutEditorPage : ContentPage
{
    private readonly PokemonPreviewSession session;
    private readonly Picker box = new() { Title = "PC box" };
    private readonly Entry name = new() { Placeholder = "Box name", MaxLength = 16 };
    private readonly Picker wallpaper = new() { Title = "Wallpaper number" };
    private readonly Label status = PokemonTheme.Hint("");

    public BoxLayoutEditorPage(PokemonPreviewSession session)
    {
        this.session = session;
        Title = "PokéLab • Box layout";
        BackgroundColor = PokemonTheme.Background;
        for (int i = 0; i < session.Save.BoxCount; i++) box.Items.Add($"Box {i + 1}");
        for (int i = 0; i < 32; i++) wallpaper.Items.Add($"Wallpaper {i + 1} (ID {i})");
        box.SelectedIndexChanged += (_, _) => LoadBox();

        var apply = PokemonTheme.PrimaryButton("✓  Apply box preview");
        apply.BackgroundColor = SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum);
        apply.Clicked += async (_, _) =>
        {
            if (box.SelectedIndex < 0) return;
            try
            {
                int idx = box.SelectedIndex;
                session.SetBoxName(idx, name.Text?.Trim() ?? "");
                if (wallpaper.SelectedIndex >= 0)
                    session.SetBoxWallpaper(idx, wallpaper.SelectedIndex);
                status.Text = $"Box {idx + 1} preview saved in RAM. Export a separate copy from the main screen.";
            }
            catch (Exception ex) { await DisplayAlert("Box edit blocked", ex.Message, "OK"); }
        };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 15, Spacing = 14,
                Children =
                {
                    PokemonTheme.Panel(new VerticalStackLayout
                    {
                        Spacing = 5,
                        Children =
                        {
                            PokemonTheme.Eyebrow("Box Layout Editor"),
                            PokemonTheme.Hint("Rename PC boxes and preview wallpaper choices. Does not reorganise Pokémon or battle teams. Wallpaper IDs are experimental: verify in-game before trusting them."),
                        },
                    }, SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum), SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum)),
                    box,
                    PokemonTheme.Panel(new VerticalStackLayout
                    {
                        Spacing = 12,
                        Children =
                        {
                            PokemonTheme.Eyebrow("Selected box"),
                            PokemonTheme.Hint("Box name (up to 16 characters)"),
                            name,
                            PokemonTheme.Hint("Background wallpaper"),
                            wallpaper,
                            apply,
                            status,
                        },
                    }),
                },
            },
        };
        box.SelectedIndex = 0;
    }

    private void LoadBox()
    {
        if (box.SelectedIndex < 0) return;
        int idx = box.SelectedIndex;
        name.Text = session.GetBoxName(idx);
        int value = session.GetBoxWallpaper(idx);
        wallpaper.SelectedIndex = value is >= 0 and < 32 ? value : -1;
        status.Text = $"Box {idx + 1} • {session.Save.BoxSlotCount} storage slots";
    }
}
