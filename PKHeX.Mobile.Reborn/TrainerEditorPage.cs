using Microsoft.Maui.Controls;

namespace PKHeX.Mobile.Reborn;

/// <summary>Experimental trainer previews. Never edits the open SaveFile.</summary>
public sealed class TrainerEditorPage : ContentPage
{
    private readonly PokemonPreviewSession session;
    private readonly Entry trainerName = new() { MaxLength = 12 };
    private readonly Entry tid = new() { Keyboard = Keyboard.Numeric };
    private readonly Entry sid = new() { Keyboard = Keyboard.Numeric };
    private readonly Entry money = new() { Keyboard = Keyboard.Numeric };
    private readonly Entry hours = new() { Keyboard = Keyboard.Numeric };
    private readonly Entry minutes = new() { Keyboard = Keyboard.Numeric };
    private readonly Entry seconds = new() { Keyboard = Keyboard.Numeric };

    public TrainerEditorPage(PokemonPreviewSession session)
    {
        this.session = session;
        Title = "Trainer editor";
        BackgroundColor = PokemonTheme.Background;
        var save = PokemonTheme.PrimaryButton("✓ Apply trainer preview");
        save.BackgroundColor = SpearowGameTheme.Banner(SaveExportNaming.GameProfile.LuminescentPlatinum);
        save.Clicked += async (_, _) => await Apply();
        var discard = PokemonTheme.SecondaryButton("Reset trainer fields");
        discard.Clicked += (_, _) => Fill(session.OriginalTrainer);

        var controls = new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                PokemonTheme.Eyebrow("Trainer card"),
                PokemonTheme.Hint("Trainer edits stay in RAM until you export a separate copy. IDs and trainer names can change how ownership is shown; they do NOT rewrite every Pokémon's Original Trainer."),
                PokemonTheme.Hint("Name (1–12 characters)"), trainerName,
                PokemonTheme.Hint("Trainer ID (0–65535)"), tid,
                PokemonTheme.Hint("Secret ID (0–65535)"), sid,
                PokemonTheme.Hint("Money (0–999999)"), money,
                PokemonTheme.Eyebrow("Playtime"),
                PokemonTheme.Hint("Hours"), hours,
                PokemonTheme.Hint("Minutes (0–59)"), minutes,
                PokemonTheme.Hint("Seconds (0–59)"), seconds,
                save, discard,
            },
        };
        Content = new ScrollView { Content = new VerticalStackLayout
        {
            Padding = new Thickness(14),
            Children = { PokemonTheme.Panel(controls) },
        } };
        Fill(session.CurrentTrainer);
    }

    private void Fill(PokemonPreviewSession.TrainerPreview data)
    {
        trainerName.Text = data.Name;
        tid.Text = data.TID.ToString(); sid.Text = data.SID.ToString(); money.Text = data.Money.ToString();
        hours.Text = data.Hours.ToString(); minutes.Text = data.Minutes.ToString(); seconds.Text = data.Seconds.ToString();
    }

    private async Task Apply()
    {
        if (!ushort.TryParse(tid.Text, out var t) || !ushort.TryParse(sid.Text, out var s) ||
            !uint.TryParse(money.Text, out var m) || !ushort.TryParse(hours.Text, out var h) ||
            !byte.TryParse(minutes.Text, out var min) || !byte.TryParse(seconds.Text, out var sec))
        {
            await DisplayAlert("Invalid number", "Check trainer IDs, money and playtime values.", "OK");
            return;
        }
        var next = new PokemonPreviewSession.TrainerPreview(trainerName.Text?.Trim() ?? "", t, s, m, h, min, sec);
        var before = session.OriginalTrainer;
        if ((next.Name != before.Name || next.TID != before.TID || next.SID != before.SID) &&
            !await DisplayAlert("Trainer identity warning",
                "Changing trainer name or IDs can make existing Pokémon appear traded or change ownership-related behaviour. " +
                "Use a backed-up save and test an exported copy carefully. Proceed?", "Apply in RAM", "Cancel")) return;
        try
        {
            session.SetTrainer(next);
            await DisplayAlert("Trainer preview applied", "Trainer changes are stored in RAM. Export creates a separate save copy.", "OK");
            await Navigation.PopAsync();
        }
        catch (Exception ex) { await DisplayAlert("Trainer edit rejected", ex.Message, "OK"); }
    }
}
