using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Pidgey 13.0: read-only structural health scan for party and PC Pokémon.
/// This is deliberately NOT a PKHeX legality verdict or an encounter validator.
/// Results cover the current RAM preview or the untouched loaded save.
/// </summary>
public static class PokemonHealthScanner
{
    public enum Severity { Review, Incompatible }
    public enum ScanScope { All, Party, Box }
    public enum IssueFilter { All, Incompatible, Review }
    public enum ChangeStatus { Resolved, Remaining, New, CannotVerify }

    public sealed record Change(Finding Issue, ChangeStatus Status);

    public sealed record Comparison(Report Before, Report After, IReadOnlyList<Change> Changes)
    {
        public int Resolved => Changes.Count(c => c.Status == ChangeStatus.Resolved);
        public int Remaining => Changes.Count(c => c.Status == ChangeStatus.Remaining);
        public int New => Changes.Count(c => c.Status == ChangeStatus.New);
        public int CannotVerify => Changes.Count(c => c.Status == ChangeStatus.CannotVerify);
    }


    public sealed record Finding(PokemonSlot Location, ushort Species, byte Form,
        Severity Level, string Category, string Message, bool Draft)
    {
        public string SpeciesLabel => PokemonText.Species(Species);
        public string Summary => $"{Location.Description} · {SpeciesLabel}" +
            (Form == 0 ? "" : $" (form {Form})") +
            (Draft ? " · RAM preview" : "");
    }

    public sealed record Report(int PokemonChecked, IReadOnlyList<Finding> Findings,
        bool OriginalOnly)
    {
        public int Incompatible => Findings.Count(f => f.Level == Severity.Incompatible);
        public int ToReview => Findings.Count(f => f.Level == Severity.Review);
    }

    /// <summary>
    /// Checks every occupied party/PC slot without mutating SaveFile, drafts,
    /// source bytes, trainer data or file contents. OriginalOnly permits a
    /// before/after comparison when a RAM preview corrects a problem.
    /// </summary>
    public static Report Scan(PokemonPreviewSession session, bool originalOnly = false,
        ScanScope scope = ScanScope.All, int boxIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (scope == ScanScope.Box && (boxIndex < 0 || boxIndex >= session.Save.BoxCount))
            throw new ArgumentOutOfRangeException(nameof(boxIndex));

        int checkedCount = 0;
        var findings = new List<Finding>();
        void Inspect(PokemonSlot location)
        {
            PB8LUMI pk = originalOnly ? session.GetOriginal(location) : session.GetCurrent(location);
            if (pk.Species == 0) return;
            checkedCount++;

            bool draft = !originalOnly && session.HasDraft(location);
            void Add(Severity severity, string category, string message) =>
                findings.Add(new Finding(location, pk.Species, pk.Form, severity, category, message, draft));

            if (!pk.ChecksumValid)
                Add(Severity.Incompatible, "Record checksum",
                    "The Pokémon record checksum is invalid. Do not export this record without investigating.");

            if (!PersonalTable.BDSPLUMI.IsPresentInGame(pk.Species, pk.Form))
            {
                Add(Severity.Incompatible, "Species / form",
                    "The bundled Luminescent personal table does not mark this species/form as supported.");
            }
            else
            {
                string? genderMismatch = LumiCompatibility.FormGenderWarning(pk.Species, pk.Form, pk.Gender);
                if (genderMismatch is not null)
                    Add(Severity.Incompatible, "Gender / form", genderMismatch);

                string? unknownForm = LumiCompatibility.FormWarning(pk.Species, pk.Form);
                if (unknownForm is not null)
                    Add(Severity.Review, "Form needs review", unknownForm);
            }

            if (!pk.IsEgg && pk.GetMove(0) == 0 && pk.GetMove(1) == 0 &&
                pk.GetMove(2) == 0 && pk.GetMove(3) == 0)
                Add(Severity.Review, "No moves",
                    "Non-egg Pokémon has no moves. Check this against the intended encounter.");

            if (pk.IsEgg)
                Add(Severity.Review, "Egg status",
                    "This is marked as an egg. Confirm the egg location and hatch information if unexpected.");
        }

        if (scope != ScanScope.Box)
            for (int slot = 0; slot < 6; slot++)
                Inspect(new PokemonSlot(true, 0, slot));
        if (scope != ScanScope.Party)
        {
            int from = scope == ScanScope.Box ? boxIndex : 0;
            int to = scope == ScanScope.Box ? boxIndex + 1 : session.Save.BoxCount;
            for (int box = from; box < to; box++)
            for (int slot = 0; slot < session.Save.BoxSlotCount; slot++)
                Inspect(new PokemonSlot(false, box, slot));
        }

        return new Report(checkedCount, findings, originalOnly);
    }

    /// <summary>
    /// Compare original versus current records within the same scan scope.
    /// Findings are matched by slot, category and severity ONLY when the
    /// species and encryption constant still identify the same record in
    /// that slot. Changed, moved or deleted records are NOT marked repaired.
    /// No save data or RAM preview is modified.
    /// </summary>
    public static Comparison Compare(PokemonPreviewSession session,
        ScanScope scope = ScanScope.All, int boxIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(session);
        var before = Scan(session, originalOnly: true, scope: scope, boxIndex: boxIndex);
        var after = Scan(session, originalOnly: false, scope: scope, boxIndex: boxIndex);
        var beforeBySlot = before.Findings.GroupBy(f => f.Location)
            .ToDictionary(g => g.Key, g => g.ToArray());
        var afterBySlot = after.Findings.GroupBy(f => f.Location)
            .ToDictionary(g => g.Key, g => g.ToArray());
        var result = new List<Change>();

        foreach (PokemonSlot slot in beforeBySlot.Keys.Concat(afterBySlot.Keys).Distinct())
        {
            beforeBySlot.TryGetValue(slot, out var previous);
            afterBySlot.TryGetValue(slot, out var current);
            previous ??= [];
            current ??= [];

            var oldRecord = session.GetOriginal(slot);
            var newRecord = session.GetCurrent(slot);
            // PID may change when editing shiny, but EC and species normally
            // remain stable. If the identity changes, do not claim a repair.
            bool sameRecord = oldRecord.Species != 0 &&
                newRecord.Species == oldRecord.Species &&
                newRecord.EncryptionConstant == oldRecord.EncryptionConstant;

            if (!sameRecord)
            {
                foreach (var issue in previous)
                    result.Add(new Change(issue, ChangeStatus.CannotVerify));
                foreach (var issue in current)
                    result.Add(new Change(issue, ChangeStatus.New));
                continue;
            }

            var oldKeys = previous.Select(f => (f.Category, f.Level)).ToHashSet();
            var newKeys = current.Select(f => (f.Category, f.Level)).ToHashSet();
            foreach (var issue in previous)
                if (!newKeys.Contains((issue.Category, issue.Level)))
                    result.Add(new Change(issue, ChangeStatus.Resolved));
            foreach (var issue in current)
                result.Add(new Change(issue, oldKeys.Contains((issue.Category, issue.Level))
                    ? ChangeStatus.Remaining : ChangeStatus.New));
        }
        return new Comparison(before, after, result);
    }

    public static IReadOnlyList<Change> FilterChanges(Comparison comparison, IssueFilter filter) =>
        filter switch
        {
            IssueFilter.Incompatible => comparison.Changes
                .Where(c => c.Issue.Level == Severity.Incompatible).ToArray(),
            IssueFilter.Review => comparison.Changes
                .Where(c => c.Issue.Level == Severity.Review).ToArray(),
            _ => comparison.Changes.ToArray(),
        };

    /// <summary>Text summary excludes trainer names, IDs, nicknames and save bytes.</summary>
    public static string FormatComparison(Comparison comparison, string scopeLabel,
        IssueFilter filter = IssueFilter.All)
    {
        var shown = FilterChanges(comparison, filter);
        var lines = new List<string>
        {
            "PokéLab Pidgey 13.2 - Before vs After Health Report",
            "Scope: " + scopeLabel,
            "Issue filter: " + filter,
            $"Before: {comparison.Before.PokemonChecked} Pokémon; " +
                $"{comparison.Before.Incompatible} incompatible, {comparison.Before.ToReview} review",
            $"After (RAM previews): {comparison.After.PokemonChecked} Pokémon; " +
                $"{comparison.After.Incompatible} incompatible, {comparison.After.ToReview} review",
            $"Changes (all severities): {comparison.Resolved} resolved, " +
                $"{comparison.Remaining} remaining, {comparison.New} new, " +
                $"{comparison.CannotVerify} not verified",
            $"Changes shown by filter: {shown.Count}",
            "",
            "Resolved requires the same species and encryption constant in the same slot.",
            "Moved, removed, or replaced records are NOT counted as repaired.",
            "Structural scan only; no encounter legality or in-game guarantee.",
            "No save file or trainer identifiers are included.",
            "",
        };
        foreach (var item in shown)
        {
            lines.Add($"[{item.Status}] {item.Issue.Summary} - {item.Issue.Category}");
            lines.Add(item.Issue.Message);
            lines.Add("");
        }
        if (shown.Count == 0)
            lines.Add("No issues or status changes match the current scope and filter.");
        return string.Join("\n", lines);
    }

    /// <summary>Filtering changes only the presentation, never the scan result.</summary>
    public static IReadOnlyList<Finding> Filter(IReadOnlyList<Finding> findings, IssueFilter filter) =>
        filter switch
        {
            IssueFilter.Incompatible => findings.Where(f => f.Level == Severity.Incompatible).ToArray(),
            IssueFilter.Review => findings.Where(f => f.Level == Severity.Review).ToArray(),
            _ => findings.ToArray(),
        };

    /// <summary>
    /// Plain-text on-device report. Excludes trainer identifiers, save bytes,
    /// encryption constants and Pokémon nicknames; copying is opt-in.
    /// </summary>
    public static string FormatReport(Report report, string scopeLabel,
        IssueFilter filter = IssueFilter.All)
    {
        var selected = Filter(report.Findings, filter);
        var lines = new List<string>
        {
            "PokéLab Pidgey 13.1 - Pokémon Structural Health Report",
            "Source: " + (report.OriginalOnly ? "Original loaded save" : "Current RAM preview"),
            "Scope: " + scopeLabel,
            "Issue filter: " + filter,
            $"Occupied Pokémon checked: {report.PokemonChecked}",
            $"All detected issues: {report.Incompatible} incompatible, {report.ToReview} review",
            $"Issues shown in report: {selected.Count}",
            "",
            "Structural checks only, NOT a Pokémon legality certificate or in-game guarantee.",
            "No save file or trainer identifiers are included.",
            "",
        };
        foreach (var issue in selected)
        {
            lines.Add($"[{issue.Level}] {issue.Summary} - {issue.Category}");
            lines.Add(issue.Message);
            lines.Add("");
        }
        if (selected.Count == 0)
            lines.Add("No findings match this scope/filter.");
        return string.Join("\n", lines);
    }

}
