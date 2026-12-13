using System.Globalization;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Local sanity checks for the LIVE editor fields. This is deliberately NOT a
/// LegalityAnalysis replacement: PKHeX.Core bypasses almost all legality
/// checks for PB8LUMI. Never report a green legality verdict from this audit.
/// </summary>
public static class PreviewAudit
{
    public sealed record Finding(
        bool NeedsAttention, string Category, string Description,
        string SuggestedAction = "", bool MayAutoFix = false);

    public static List<Finding> Check(
        PB8LUMI pokemon, byte selectedForm, IReadOnlyList<ushort> moves,
        IReadOnlyList<string?> ivTexts, IReadOnlyList<string?> evTexts,
        string? levelText, string? metLevelText, int maxMoveId,
        int selectedBall, int originVersion, int metLocation,
        bool egg, DateOnly? metDate,
        IReadOnlyList<string?> ppTexts, IReadOnlyList<string?> ppUpsTexts,
        IReadOnlyList<ushort> relearnMoves,
        int eggLocation, DateOnly? eggDate, bool fatefulEncounter)
    {
        var findings = new List<Finding>();

        void Warn(string category, string message, string suggestion = "Review the affected value manually.", bool auto = false) =>
            findings.Add(new Finding(true, category, message, suggestion, auto));
        void Note(string category, string message) => findings.Add(new Finding(false, category, message));

        if (!PersonalTable.BDSPLUMI.IsPresentInGame(pokemon.Species, selectedForm))
            Warn("Species / form", "This species/form is not marked as available in the bundled Luminescent table.", "Check the species and form against the game’s Pokédex and the desktop editor. Do not auto-change the form.");
        else
        {
            string? caution = LumiCompatibility.FormWarning(pokemon.Species, selectedForm);
            if (caution is not null)
                Warn("Species / form", caution, "Review the form against the Luminescent compatibility table before exporting.");
            else
                Note("Species / form", "Species/form is present in the bundled compatibility table. This does not prove encounter legality.");
        }

        string? genderWarning = LumiCompatibility.FormGenderWarning(pokemon.Species, selectedForm, pokemon.Gender);
        if (genderWarning is not null)
            Warn("Species / form / gender", genderWarning,
                "Apply a RAM-only preview and explicitly approve the form's required gender, then rerun the audit.");

        int knownMoves = 0;
        bool foundEmpty = false;
        var seen = new HashSet<ushort>();
        for (int i = 0; i < moves.Count; i++)
        {
            ushort move = moves[i];
            if (move == 0)
            {
                foundEmpty = true;
                continue;
            }
            knownMoves++;
            if (move > maxMoveId)
                Warn("Moves", $"Move slot {i + 1} uses move #{move}, beyond this save's max move ID #{maxMoveId}.", "Select a supported move manually. Auto-Fix does not replace unsupported move IDs.");
            if (!seen.Add(move))
                Warn("Moves", $"Move slot {i + 1} repeats {PokemonText.Move(move)}. Review duplicate moves.", "Optionally clear this later duplicate using the opt-in Auto-Fix category, or choose a different move.", true);
            if (foundEmpty)
                Warn("Moves", $"Move slot {i + 1} follows an empty slot; consider moving known moves to the front.", "Use the existing Compact moves button if you want to close the gap.");
        }
        if (knownMoves == 0)
            Warn("Moves", "No moves are selected. Newly created Pokémon need at least one move before export.", "Choose at least one move in the Moves tab. This cannot be safely guessed.");
        else if (knownMoves > 0 && findings.All(x => x.Category != "Moves" || !x.NeedsAttention))
            Note("Moves", $"{knownMoves} selected move(s). This audit cannot verify Luminescent learnsets or encounter moves.");

        // These checks use the live PP text, including unapplied edits. In
        // Gen 8, 0 PP is valid for an exhausted move, and 3 PP Ups is maximum.
        if (ppTexts.Count != 4 || ppUpsTexts.Count != 4)
        {
            Warn("Move PP", "Expected four PP values and four PP Ups values.");
        }
        else
        {
            for (int i = 0; i < 4; i++)
            {
                ushort move = i < moves.Count ? moves[i] : (ushort)0;
                if (!int.TryParse(ppUpsTexts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int ups) || ups is < 0 or > 3)
                {
                    Warn("Move PP", $"Move {i + 1}: PP Ups must be from 0 to 3.", "Enter a whole number from 0 to 3; Auto-Fix can clamp numeric values outside the range.", true);
                    continue;
                }
                if (!int.TryParse(ppTexts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int pp) || pp < 0)
                {
                    Warn("Move PP", $"Move {i + 1}: remaining PP must be a non-negative integer.", "Enter a number from 0 to the move’s maximum; Auto-Fix corrects parseable numeric values only.", true);
                    continue;
                }
                if (move == 0)
                {
                    if (pp != 0 || ups != 0)
                        Warn("Move PP", $"Move {i + 1} is empty but still has PP or PP Ups.", "Set both values to 0, or review the PP Auto-Fix proposal.", true);
                }
                else if (move <= maxMoveId)
                {
                    int maximum = pokemon.GetMovePP(move, ups);
                    if (pp > maximum)
                        Warn("Move PP", $"Move {i + 1} has {pp} PP, above the {maximum} maximum for {ups} PP Ups.", "Lower PP to the allowed maximum, or review the PP Auto-Fix proposal.", true);
                }
            }
        }

        if (relearnMoves.Count != 4)
        {
            Warn("Relearn moves", "Expected four relearn move slots.");
        }
        else
        {
            var relearnSeen = new HashSet<ushort>();
            bool emptySeen = false;
            for (int i = 0; i < relearnMoves.Count; i++)
            {
                ushort move = relearnMoves[i];
                if (move == 0) { emptySeen = true; continue; }
                if (move > maxMoveId)
                    Warn("Relearn moves", $"Relearn slot {i + 1} uses unsupported move #{move}.", "Review this relearn move manually; encounter data is never auto-corrected.");
                if (!relearnSeen.Add(move))
                    Warn("Relearn moves", $"Relearn slot {i + 1} repeats {PokemonText.Move(move)}.", "Compare against the real encounter or trusted source; do not auto-clear relearn moves.");
                if (emptySeen)
                    Note("Relearn moves", $"Relearn move in slot {i + 1} follows an empty slot. Review its intended order.");
            }
            Note("Relearn moves", "These values are stored in the Pokémon record. This check cannot confirm that the moves match its encounter or species learnset.");
        }

        CheckStats("IV", ivTexts, 31, 186);
        CheckStats("EV", evTexts, 252, 510);

        if (!int.TryParse(levelText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int level) || level is < 1 or > 100)
            Warn("Level", "Current level must be a whole number from 1 to 100.", "Enter a valid level; level is not guessed by Auto-Fix.");
        if (!int.TryParse(metLevelText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int metLevel) || metLevel is < 0 or > 100)
            Warn("Encounter", "Met level must be a whole number from 0 to 100.", "Check encounter information before changing it; no automatic edits are offered.");
        else if (int.TryParse(levelText, out int currentLevel) && metLevel > currentLevel)
            Warn("Encounter", "Met level is higher than current level. Review whether this is intentional.", "Compare the met level and current level with the game’s encounter history.");

        if (selectedBall > pokemon.MaxBallID && selectedBall != pokemon.Ball)
            Warn("Encounter", $"Chosen Poké Ball ID #{selectedBall} is outside this Pokémon format's supported range.", "Choose a supported Poké Ball manually only after reviewing the encounter.");
        if (metDate.HasValue && metDate.Value > DateOnly.FromDateTime(DateTime.Today))
            Warn("Encounter", "Met date is in the future relative to this device's date.", "Review the device date and actual met date; never guess encounter dates.");
        if (metLocation == 0)
            Note("Encounter", "Met location is zero. This may be normal for some encounter types; verify the origin and location together.");
        if (egg)
        {
            Note("Egg", "Egg status is selected. Review egg origin, location, dates and hatch state manually.");
            if (eggLocation == 0)
                Note("Egg", "Egg location is zero. Confirm that this is expected for this egg's source.");
        }
        if (eggDate.HasValue && eggDate.Value > DateOnly.FromDateTime(DateTime.Today))
            Warn("Egg", "Egg date is in the future relative to this device's date.", "Check the egg received date manually.");
        if (metDate.HasValue && eggDate.HasValue && eggDate.Value > metDate.Value && !egg)
            Warn("Egg", "Egg received date is later than met/hatch date. Review both dates.", "Review both dates against the Pokémon’s history.");
        if (fatefulEncounter)
            Note("Encounter", "Fateful encounter is enabled. Verify the corresponding event data in desktop PKHeX.");
        Note("Origin", $"Origin game ID #{originVersion} • egg location ID #{eggLocation}. No Luminescent-specific encounter database was consulted.");
        return findings;

        void CheckStats(string name, IReadOnlyList<string?> values, int perStatMax, int totalMax)
        {
            if (values.Count != 6)
            {
                Warn(name, "Expected exactly six stat values.", "The editor must contain six stat entries.");
                return;
            }
            int sum = 0;
            for (int i = 0; i < 6; i++)
            {
                if (!int.TryParse(values[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                    || value < 0 || value > perStatMax)
                {
                    Warn(name, $"Stat {i + 1} must be between 0 and {perStatMax}.", name == "EV" ? "Enter a numeric EV; Auto-Fix clamps numeric out-of-range EVs when all six values are parseable." : "Enter an IV between 0 and 31; IVs affect Hidden Power and are never auto-changed.", name == "EV");
                    return;
                }
                sum += value;
            }
            if (sum > totalMax)
                Warn(name, $"Total {name} value {sum} exceeds {totalMax}.", name == "EV" ? "Use the optional EV Auto-Fix preview to reduce the total to 510." : "Review the values manually.", name == "EV");
            else
                Note(name, $"Values are within editable limits ({sum} total). This does not verify encounter-derived stats.");
        }
    }
}
