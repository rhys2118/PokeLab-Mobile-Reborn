using System.Runtime.CompilerServices;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>Tracks only gift-induced RAM changes; never manipulates source save bytes.</summary>
internal static class GiftStageHistory
{
    internal sealed record Line(ushort Id, int Before, int After);
    internal sealed record Entry(string Title, PokemonSlot? Slot, byte[]? Fingerprint, Line[] Items)
    {
        public bool IsPokemon => Slot.HasValue;
    }
    private sealed class State { public readonly List<Entry> Entries = new(); }
    private static readonly ConditionalWeakTable<PokemonPreviewSession, State> States = new();

    public static IReadOnlyList<Entry> Active(PokemonPreviewSession session)
    {
        var state = States.GetValue(session, _ => new State());
        // Keep older entries: an earlier Bag bundle can become undoable again
        // once a newer overlapping bundle has been reversed.
        return state.Entries.ToArray();
    }

    public static void RecordPokemon(PokemonPreviewSession session, MysteryGift gift, PokemonSlot slot)
    {
        var staged = session.GetCurrent(slot);
        var title = $"{PokemonText.Species(gift.Species)} · {slot.Description}";
        States.GetValue(session, _ => new State()).Entries.Add(new Entry(title, slot, (byte[])staged.Data.Clone(), []));
    }

    public static void RecordItems(PokemonPreviewSession session, MysteryGift gift, IEnumerable<Line> items)
    {
        States.GetValue(session, _ => new State()).Entries.Add(new Entry($"Items · card #{gift.CardID}", null, null, items.ToArray()));
    }

    public static bool CanUndo(PokemonPreviewSession session, Entry entry)
    {
        if (entry.Slot is { } slot)
        {
            if (!session.HasDraft(slot)) return false;
            return entry.Fingerprint is { } bytes && session.GetCurrent(slot).Data.SequenceEqual(bytes);
        }
        return entry.Items.Length > 0 && entry.Items.All(i => session.GetItemQuantity(i.Id) == i.After);
    }

    public static void Undo(PokemonPreviewSession session, Entry entry)
    {
        var state = States.GetValue(session, _ => new State());
        if (!state.Entries.Contains(entry) || !CanUndo(session, entry))
            throw new InvalidOperationException("This staged gift has changed since creation. Review the slot or Bag before undoing.");
        if (entry.Slot is { } slot)
        {
            session.Discard(slot); // Original was checked empty at staging time.
            try { _ = SaveExportService.BuildValidatedCopy(session); }
            catch
            {
                // Recover the precise staged draft if validation unexpectedly fails.
                var restored = new PB8LUMI((byte[])entry.Fingerprint!.Clone());
                session.StoreDraft(slot, restored);
                throw;
            }
        }
        else
        {
            foreach (var item in entry.Items) session.SetItemQuantity(item.Id, item.Before);
            try { _ = SaveExportService.BuildValidatedCopy(session); }
            catch
            {
                foreach (var item in entry.Items) session.SetItemQuantity(item.Id, item.After);
                throw;
            }
        }
        state.Entries.Remove(entry);
    }
}
