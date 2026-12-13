using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Applies a Hidden Power type to IVs in the mobile editor's stat order:
/// HP, Attack, Defense, Sp. Attack, Sp. Defense, Speed.
/// Uses PKHeX.Core's desktop adjustment first, then selects the closest
/// parity configuration when it preserves more existing IVs.
/// This changes IVs only; it does not add a Hidden Power move.
/// </summary>
internal static class HiddenPowerIVEditor
{
    public static void Apply(Span<int> uiIVs, int type)
    {
        if (uiIVs.Length != 6)
            throw new ArgumentException("Expected six IVs.", nameof(uiIVs));
        if (type is < 0 or > 15)
            throw new ArgumentOutOfRangeException(nameof(type));

        // Core order is HP, Atk, Def, Speed, SpA, SpD.
        Span<int> coreIVs = stackalloc int[6]
        {
            uiIVs[0], uiIVs[1], uiIVs[2], uiIVs[5], uiIVs[3], uiIVs[4]
        };
        // Let the desktop routine supply a candidate first, then improve it if
        // another compatible spread preserves more of the user's original IVs.
        Span<int> candidate = stackalloc int[6];
        coreIVs.CopyTo(candidate);
        bool coreSucceeded = HiddenPower.SetIVsForType(type, candidate) && HiddenPower.GetType(candidate) == type;
        int bestMask = -1;
        int bestChanges = int.MaxValue;
        int bestLoss = int.MaxValue;
        for (int mask = 0; mask < 64; mask++)
        {
            Span<int> trial = stackalloc int[6];
            int changes = 0;
            int loss = 0;
            for (int i = 0; i < 6; i++)
            {
                trial[i] = (coreIVs[i] & ~1) | ((mask >> i) & 1);
                if (trial[i] != coreIVs[i])
                    changes++;
                loss += coreIVs[i] - trial[i];
            }
            if (HiddenPower.GetType(trial) != type)
                continue;
            if (changes < bestChanges || (changes == bestChanges && loss < bestLoss))
            {
                bestChanges = changes;
                bestLoss = loss;
                bestMask = mask;
            }
        }
        if (bestMask < 0)
            throw new InvalidOperationException("No IV spread matches that Hidden Power type.");

        if (coreSucceeded)
        {
            int coreChanges = 0;
            int coreLoss = 0;
            for (int i = 0; i < 6; i++)
            {
                if (candidate[i] != coreIVs[i])
                    coreChanges++;
                coreLoss += coreIVs[i] - candidate[i];
            }
            // Keep PKHeX.Core's result on an equal score for consistency.
            if (coreChanges < bestChanges || (coreChanges == bestChanges && coreLoss <= bestLoss))
                bestMask = -1;
        }
        if (bestMask >= 0)
        {
            for (int i = 0; i < 6; i++)
                candidate[i] = (coreIVs[i] & ~1) | ((bestMask >> i) & 1);
        }

        uiIVs[0] = candidate[0];
        uiIVs[1] = candidate[1];
        uiIVs[2] = candidate[2];
        uiIVs[3] = candidate[4];
        uiIVs[4] = candidate[5];
        uiIVs[5] = candidate[3];
    }
}
