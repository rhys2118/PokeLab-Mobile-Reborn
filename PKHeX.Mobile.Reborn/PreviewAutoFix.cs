using System.Globalization;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Proposes conservative corrections to LIVE editor fields. This helper never
/// mutates the PKM or save. In particular it never edits encounter, trainer,
/// PID, encryption, relearn, IV or species/form data.
/// </summary>
public static class PreviewAutoFix
{
    public enum Kind { EV, PP, PPUps, DuplicateMove }

    public sealed record ProposedChange(Kind Category, int Slot, string Before, string After, string Why)
    {
        public string Label => Category switch
        {
            Kind.EV => $"EV stat {Slot + 1}",
            Kind.PP => $"Move {Slot + 1} PP",
            Kind.PPUps => $"Move {Slot + 1} PP Ups",
            Kind.DuplicateMove => $"Move {Slot + 1} (repeated attack)",
            _ => "Field",
        };
    }

    public static IReadOnlyList<ProposedChange> Plan(
        PB8LUMI pokemon,
        IReadOnlyList<string?> evTexts,
        IReadOnlyList<ushort> moves,
        IReadOnlyList<string?> ppTexts,
        IReadOnlyList<string?> ppUpsTexts,
        int maxMoveId)
    {
        var changes = new List<ProposedChange>();

        // EVs: clamp parseable out-of-range entries, then reduce any excess
        // above the total cap. The largest EV is reduced first, minimizing the
        // number of separate fields that change. Unparseable text is left alone.
        if (evTexts.Count == 6)
        {
            var finalEvs = new int[6];
            bool allNumeric = true;
            for (int i = 0; i < 6; i++)
            {
                if (!TryParse(evTexts[i], out int value))
                {
                    allNumeric = false;
                    break;
                }
                finalEvs[i] = Math.Clamp(value, 0, 252);
            }
            if (allNumeric)
            {
                int over = Math.Max(0, finalEvs.Sum() - 510);
                while (over > 0)
                {
                    int largest = 0;
                    for (int i = 1; i < finalEvs.Length; i++)
                        if (finalEvs[i] > finalEvs[largest])
                            largest = i;
                    int reduction = Math.Min(finalEvs[largest], over);
                    finalEvs[largest] -= reduction;
                    over -= reduction;
                }
                for (int i = 0; i < finalEvs.Length; i++)
                {
                    if (TryParse(evTexts[i], out int oldValue) && oldValue != finalEvs[i])
                        changes.Add(new(Kind.EV, i, evTexts[i] ?? "", finalEvs[i].ToString(CultureInfo.InvariantCulture),
                            "Adjust to the per-stat 0–252 and combined 510 EV limits."));
                }
            }
        }

        // PP: exhausted moves are valid (0 PP). We only correct numeric
        // out-of-bounds entries. Blank/non-numeric fields must be reviewed by
        // the user, not silently assigned fabricated values.
        if (moves.Count == 4 && ppTexts.Count == 4 && ppUpsTexts.Count == 4)
        {
            for (int i = 0; i < 4; i++)
            {
                ushort move = moves[i];
                if (move > maxMoveId)
                    continue; // an unknown move needs manual review

                int? correctedUps = null;
                if (TryParse(ppUpsTexts[i], out int rawUps))
                {
                    int ups = move == 0 ? 0 : Math.Clamp(rawUps, 0, 3);
                    correctedUps = ups;
                    if (rawUps != ups)
                        changes.Add(new(Kind.PPUps, i, ppUpsTexts[i] ?? "", ups.ToString(CultureInfo.InvariantCulture),
                            "PP Ups must be 0–3; empty moves must have zero PP Ups."));
                }

                if (!TryParse(ppTexts[i], out int rawPP))
                    continue;
                // Empty slots can always be set to 0. Occupied slots require
                // valid PP Ups in order to determine the real max PP.
                if (move != 0 && correctedUps is null)
                    continue;
                int maxPP;
                try { maxPP = move == 0 ? 0 : pokemon.GetMovePP(move, correctedUps!.Value); }
                catch (Exception) { continue; }
                int pp = Math.Clamp(rawPP, 0, maxPP);
                if (rawPP != pp)
                    changes.Add(new(Kind.PP, i, ppTexts[i] ?? "", pp.ToString(CultureInfo.InvariantCulture),
                        $"Keep remaining PP within 0–{maxPP} for the selected move and PP Ups."));
            }

            // Clearing a repeated battle move changes the move set, so this is
            // an explicit opt-in category, NEVER enabled by default.
            var seen = new HashSet<ushort>();
            for (int i = 0; i < 4; i++)
            {
                ushort move = moves[i];
                if (move != 0 && !seen.Add(move))
                    changes.Add(new(Kind.DuplicateMove, i, PokemonText.Move(move), "Empty",
                        "Remove the later repeated battle move and zero its PP/PP Ups. No replacement is invented."));
            }
        }
        return changes;
    }

    private static bool TryParse(string? text, out int value) =>
        int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
}
