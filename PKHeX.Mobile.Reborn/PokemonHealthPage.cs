using Microsoft.Maui.Controls;
using Microsoft.Maui.ApplicationModel.DataTransfer;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Pidgey 13.0: a non-mutating collection preflight. Open a finding in the
/// normal editor to make an explicit RAM draft; scanning never edits Pokémon.
/// </summary>
public sealed class PokemonHealthPage : ContentPage
{
    private readonly PokemonPreviewSession session;
    private readonly Picker mode = new() { Title = "Records to inspect" };
    private readonly Picker scanScope = new() { Title = "Scan location" };
    private readonly Picker boxChoice = new() { Title = "Choose PC box", IsVisible = false };
    private readonly Picker issueFilter = new() { Title = "Filter findings" };
    private PokemonHealthScanner.Report? lastReport;
    private PokemonHealthScanner.Comparison? lastComparison;
    private readonly Label overview = PokemonTheme.Hint("");
    private readonly Label explanation = PokemonTheme.Hint(
        "Structural checks only. A clean scan is NOT a Pokémon legality certificate " +
        "or a guarantee that every form will work in-game. No save data is changed.");
    private readonly VerticalStackLayout findings = new() { Spacing = 10 };

    public PokemonHealthPage(PokemonPreviewSession session)
    {
        this.session = session;
        Title = "Pidgey 13.2 · Pokémon Health Scan";
        BackgroundColor = PokemonTheme.Background;

        mode.Items.Add("Current Pokémon (includes RAM previews)");
        mode.Items.Add("Original loaded save (no edits)");
        mode.Items.Add("Before vs After (RAM previews)");
        mode.SelectedIndex = 0;
        mode.SelectedIndexChanged += (_, _) => RefreshReport();

        scanScope.Items.Add("All Party & PC boxes");
        scanScope.Items.Add("Party only");
        scanScope.Items.Add("Selected PC box only");
        scanScope.SelectedIndex = 0;
        scanScope.SelectedIndexChanged += (_, _) =>
        {
            boxChoice.IsVisible = scanScope.SelectedIndex == 2;
            RefreshReport();
        };
        for (int i = 0; i < session.Save.BoxCount; i++)
            boxChoice.Items.Add($"Box {i + 1}");
        if (boxChoice.Items.Count > 0) boxChoice.SelectedIndex = 0;
        boxChoice.SelectedIndexChanged += (_, _) => RefreshReport();

        issueFilter.Items.Add("All findings");
        issueFilter.Items.Add("Incompatible only");
        issueFilter.Items.Add("Review only");
        issueFilter.SelectedIndex = 0;
        issueFilter.SelectedIndexChanged += (_, _) => RefreshReport();

        var copyReport = PokemonTheme.SecondaryButton("⧉ Copy scan report");
        copyReport.Clicked += async (_, _) =>
        {
            try
            {
                if (lastReport is null && lastComparison is null) RefreshReport();
                if (lastReport is null && lastComparison is null) return;
                string text = lastComparison is { } comparison
                    ? PokemonHealthScanner.FormatComparison(comparison, SelectedScopeLabel, SelectedIssueFilter)
                    : PokemonHealthScanner.FormatReport(lastReport!, SelectedScopeLabel, SelectedIssueFilter);
                await Clipboard.Default.SetTextAsync(text);
                await DisplayAlert("Report copied",
                    "The text report is on your clipboard. It contains Pokémon species, " +
                    "forms, slot locations and findings, but no trainer IDs or raw save data.", "OK");
            }
            catch (Exception ex)
            {
                await DisplayAlert("Copy failed", ex.Message, "OK");
            }
        };

        var rescan = PokemonTheme.SecondaryButton("↻ Scan again");
        rescan.Clicked += (_, _) => RefreshReport();

        var top = new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                PokemonTheme.Eyebrow("Pidgey 13.2 · read-only"),
                PokemonTheme.Heading("Party & PC Health Scan", 23),
                PokemonTheme.Hint("Scan every occupied slot for form/gender mismatches, " +
                    "bad Pokémon checksums, unreviewed forms, unusual egg flags and missing moves."),
                mode,
                scanScope,
                boxChoice,
                issueFilter,
                rescan,
                copyReport,
                overview,
                explanation,
            },
        };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(12, 14, 12, 28),
                Spacing = 12,
                Children = { PokemonTheme.Panel(top), findings },
            },
        };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        RefreshReport(); // Rerun after returning from the Pokémon editor.
    }

    private PokemonHealthScanner.ScanScope SelectedScope => scanScope.SelectedIndex switch
    {
        1 => PokemonHealthScanner.ScanScope.Party,
        2 => PokemonHealthScanner.ScanScope.Box,
        _ => PokemonHealthScanner.ScanScope.All,
    };

    private PokemonHealthScanner.IssueFilter SelectedIssueFilter => issueFilter.SelectedIndex switch
    {
        1 => PokemonHealthScanner.IssueFilter.Incompatible,
        2 => PokemonHealthScanner.IssueFilter.Review,
        _ => PokemonHealthScanner.IssueFilter.All,
    };

    private string SelectedScopeLabel => SelectedScope switch
    {
        PokemonHealthScanner.ScanScope.Party => "Party only",
        PokemonHealthScanner.ScanScope.Box => $"PC Box {Math.Max(0, boxChoice.SelectedIndex) + 1}",
        _ => "All party and PC boxes",
    };

    private void RefreshReport()
    {
        findings.Children.Clear();
        lastReport = null;
        lastComparison = null;
        try
        {
            if (mode.SelectedIndex == 2)
            {
                RefreshComparisonReport();
                return;
            }

            var report = PokemonHealthScanner.Scan(session, mode.SelectedIndex == 1,
                SelectedScope, Math.Max(0, boxChoice.SelectedIndex));
            lastReport = report;
            var visible = PokemonHealthScanner.Filter(report.Findings, SelectedIssueFilter);
            overview.Text = $"{report.PokemonChecked} occupied Pokémon checked · " +
                $"{report.Incompatible} incompatible finding(s) · {report.ToReview} item(s) to review. " +
                $"{visible.Count} shown by filter.";
            overview.TextColor = report.Incompatible != 0 ? PokemonTheme.Yellow :
                report.ToReview != 0 ? PokemonTheme.Cream : PokemonTheme.Green;

            if (visible.Count == 0)
            {
                findings.Children.Add(PokemonTheme.Panel(new VerticalStackLayout
                {
                    Spacing = 6,
                    Children =
                    {
                        PokemonTheme.Heading(report.Findings.Count == 0
                            ? "✓ No structural problems found" : "No findings match this filter", 18),
                        PokemonTheme.Hint("Filtering only changes what you see. The full scan " +
                            "counts remain above. This does not replace encounter checks or backups."),
                    },
                }));
                return;
            }

            findings.Children.Add(PokemonTheme.Eyebrow(
                "Inspect findings · tap to open a Pokémon in the editor"));
            const int maxDisplayed = 100;
            foreach (var issue in visible.Take(maxDisplayed))
            {
                var severity = issue.Level == PokemonHealthScanner.Severity.Incompatible;
                var heading = PokemonTheme.Heading(
                    (severity ? "⚠ " : "◇ ") + issue.Summary, 15);
                heading.TextColor = severity ? PokemonTheme.Yellow : PokemonTheme.Cream;

                var text = new Label
                {
                    Text = issue.Message,
                    FontSize = 13,
                    LineBreakMode = LineBreakMode.WordWrap,
                    TextColor = PokemonTheme.Muted,
                };
                var action = PokemonTheme.SecondaryButton("Open Pokémon editor");
                action.MinimumHeightRequest = 50;
                action.Clicked += async (_, _) =>
                {
                    try
                    {
                        await Navigation.PushAsync(new PokemonDetailPage(session, issue.Location));
                    }
                    catch (Exception ex)
                    {
                        await DisplayAlert("Could not open editor", ex.Message, "OK");
                    }
                };
                var card = new VerticalStackLayout
                {
                    Spacing = 7,
                    Children =
                    {
                        PokemonTheme.Eyebrow(severity ? "Incompatible · " + issue.Category :
                            "Review · " + issue.Category),
                        heading,
                        text,
                        action,
                    },
                };
                findings.Children.Add(PokemonTheme.Panel(card, PokemonTheme.PanelColor,
                    severity ? PokemonTheme.Scarlet : PokemonTheme.BorderColor));
            }
            if (visible.Count > maxDisplayed)
                findings.Children.Add(PokemonTheme.Hint(
                    $"Showing the first {maxDisplayed} findings of {visible.Count}. " +
                    "Review your save before making further edits."));
            findings.Children.Add(PokemonTheme.Hint(
                report.OriginalOnly
                    ? "Viewing original records. Opening the editor starts from the current RAM preview, " +
                      "not from an overwritten copy of the original."
                    : "Viewing current Pokémon including any unsaved RAM previews. " +
                      "Switch to Original to compare before applying a correction."));
        }
        catch (Exception ex)
        {
            overview.Text = "Scan could not be completed.";
            overview.TextColor = PokemonTheme.Yellow;
            findings.Children.Add(PokemonTheme.Hint(ex.Message));
        }
    }
    /// <summary>Render a side-by-side logical comparison without editing either record.</summary>
    private void RefreshComparisonReport()
    {
        var comparison = PokemonHealthScanner.Compare(session, SelectedScope,
            Math.Max(0, boxChoice.SelectedIndex));
        lastComparison = comparison;
        var changes = PokemonHealthScanner.FilterChanges(comparison, SelectedIssueFilter);

        overview.Text = $"Before: {comparison.Before.PokemonChecked} Pokémon, " +
            $"{comparison.Before.Incompatible} incompatible, {comparison.Before.ToReview} review.\n" +
            $"After: {comparison.After.PokemonChecked} Pokémon, " +
            $"{comparison.After.Incompatible} incompatible, {comparison.After.ToReview} review.";
        overview.TextColor = comparison.After.Incompatible != 0 ? PokemonTheme.Yellow :
            comparison.After.ToReview != 0 ? PokemonTheme.Cream : PokemonTheme.Green;

        var totals = new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                PokemonTheme.Eyebrow("Original save → current RAM preview"),
                PokemonTheme.Heading(
                    $"✓ {comparison.Resolved} resolved   •   " +
                    $"{comparison.Remaining} remaining   •   " +
                    $"{comparison.New} new", 17),
                PokemonTheme.Hint(
                    $"{comparison.CannotVerify} could not be verified due to moved, " +
                    "deleted or replaced records. These are NOT counted as repairs."),
                PokemonTheme.Hint(
                    "Only matching Pokémon (same species and encryption constant in " +
                    "the same slot) can be marked resolved. Nothing is changed by this scan."),
                PokemonTheme.Hint($"{changes.Count} change(s) shown by the issue filter."),
            },
        };
        findings.Children.Add(PokemonTheme.Panel(totals));

        if (changes.Count == 0)
        {
            findings.Children.Add(PokemonTheme.Panel(new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    PokemonTheme.Heading("No matching changes or issues", 17),
                    PokemonTheme.Hint("If there are no RAM previews, the same original " +
                        "findings will appear as remaining. Filtering changes only the display."),
                },
            }));
            return;
        }

        foreach (var group in new[]
        {
            (Status: PokemonHealthScanner.ChangeStatus.Resolved,
             Header: "Resolved in RAM preview",
             Context: "The original finding is absent from the same Pokémon record in the current preview."),
            (Status: PokemonHealthScanner.ChangeStatus.Remaining,
             Header: "Still needs attention",
             Context: "The issue exists in both versions of the same Pokémon record."),
            (Status: PokemonHealthScanner.ChangeStatus.New,
             Header: "New or changed-slot findings",
             Context: "This finding appears in the current preview, but not on a matching original record."),
            (Status: PokemonHealthScanner.ChangeStatus.CannotVerify,
             Header: "Not verified as fixed",
             Context: "The original Pokémon is no longer identifiable in the same slot. It may have moved, been removed or been replaced."),
        })
        {
            var items = changes.Where(c => c.Status == group.Status).ToArray();
            if (items.Length == 0) continue;
            findings.Children.Add(PokemonTheme.Eyebrow(
                $"{group.Header} ({items.Length})"));
            findings.Children.Add(PokemonTheme.Hint(group.Context));
            foreach (var change in items.Take(100))
            {
                var issue = change.Issue;
                bool issueDanger = issue.Level == PokemonHealthScanner.Severity.Incompatible;
                var summary = PokemonTheme.Heading(issue.Summary, 15);
                summary.TextColor = issueDanger ? PokemonTheme.Yellow : PokemonTheme.Cream;
                var card = new VerticalStackLayout
                {
                    Spacing = 7,
                    Children =
                    {
                        PokemonTheme.Eyebrow(issue.Category),
                        summary,
                        new Label
                        {
                            Text = issue.Message,
                            TextColor = PokemonTheme.Muted,
                            FontSize = 13,
                            LineBreakMode = LineBreakMode.WordWrap,
                        },
                    },
                };
                if (change.Status != PokemonHealthScanner.ChangeStatus.CannotVerify &&
                    session.GetCurrent(issue.Location).Species != 0)
                {
                    var open = PokemonTheme.SecondaryButton("Open current Pokémon editor");
                    open.MinimumHeightRequest = 50;
                    open.Clicked += async (_, _) =>
                    {
                        try
                        {
                            await Navigation.PushAsync(new PokemonDetailPage(session, issue.Location));
                        }
                        catch (Exception ex)
                        {
                            await DisplayAlert("Could not open editor", ex.Message, "OK");
                        }
                    };
                    card.Children.Add(open);
                }
                findings.Children.Add(PokemonTheme.Panel(card, PokemonTheme.PanelColor,
                    issueDanger && change.Status != PokemonHealthScanner.ChangeStatus.Resolved
                        ? PokemonTheme.Scarlet : PokemonTheme.BorderColor));
            }
            if (items.Length > 100)
                findings.Children.Add(PokemonTheme.Hint(
                    $"Showing 100 of {items.Length} findings in this group. " +
                    "Copy the report for the full list."));
        }
        findings.Children.Add(PokemonTheme.Hint(
            "Resolved means a diagnostic finding has disappeared in RAM, not that " +
            "an exported save is confirmed safe in-game. Test a separate copy."));
    }

}
