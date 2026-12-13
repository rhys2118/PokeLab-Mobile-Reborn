using System.Globalization;
using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

/// <summary>
/// Creates a minimal, clearly labelled *experimental* Pokémon for an empty PC slot.
/// This is save-format-compatible, NOT a legality or encounter generator.
/// The player must review its moves, provenance and game compatibility.
/// </summary>
public static class PokemonFactory
{
    public static PB8LUMI CreateBoxPokemon(SAV8BSLuminescent save, ushort species, int startingLevel = 5, int startingIV = 20)
    {
        if (startingLevel is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(startingLevel), "Starting level must be 1–100.");
        if (startingIV is < 0 or > 31)
            throw new ArgumentOutOfRangeException(nameof(startingIV), "Starting IV must be 0–31.");
        if (species is 0 || species > save.MaxSpeciesID ||
            !PersonalTable.BDSPLUMI.IsPresentInGame(species, 0))
            throw new ArgumentOutOfRangeException(nameof(species), "Species is not supported by the bundled Luminescent personal table.");

        var now = DateTime.Today;
        var pk = new PB8LUMI
        {
            Species = species,
            ID32 = save.ID32,
            OT_Name = save.OT,
            OT_Gender = save.Gender,
            Language = save.Language,
            Version = save.Version == GameVersion.Invalid ? (int)GameVersion.BD : (int)save.Version,
            Ball = 4, // Poké Ball
            Met_Level = startingLevel,
            Met_Location = 1, // Placeholder; NOT an encounter-legality assertion
            Met_Year = now.Year % 100,
            Met_Month = now.Month,
            Met_Day = now.Day,
            Nature = 0,
            StatNature = 0,
        };
        pk.EncryptionConstant = Util.Rand32();
        pk.PID = Util.Rand32();
        pk.Gender = pk.PersonalInfo.RandomGender();
        pk.RefreshAbility(0);
        pk.CurrentLevel = startingLevel;
        pk.CurrentFriendship = pk.PersonalInfo.BaseFriendship;
        // Midpoint size values for NEW Pokémon only. Existing Pokémon are untouched.
        pk.HeightScalar = 128;
        pk.WeightScalar = 128;
        pk.Nickname = PokemonText.Species(species);
        pk.IsNicknamed = false;
        pk.SetIsShiny(false);
        pk.IV_HP = pk.IV_ATK = pk.IV_DEF = pk.IV_SPA = pk.IV_SPD = pk.IV_SPE = startingIV;
        ushort[] stats = pk.GetStats(pk.PersonalInfo); // HP, Attack, Defense, Speed, SpA, SpD
        pk.Stat_HPMax = pk.Stat_HPCurrent = stats[0];
        pk.Stat_ATK = stats[1];
        pk.Stat_DEF = stats[2];
        pk.Stat_SPE = stats[3];
        pk.Stat_SPA = stats[4];
        pk.Stat_SPD = stats[5];
        pk.Stat_Level = pk.CurrentLevel;
        // Suggest up to four level-appropriate moves from bundled reference
        // learnsets. Luminescent 2.2F expands move availability, so
        // these defaults are editable suggestions, never a legality claim.
        var suggested = MoveSuggestions.Get(species, 0, startingLevel, save.MaxMoveID);
        for (int i = 0; i < suggested.DefaultMoves.Length; i++)
            pk.SetMove(i, suggested.DefaultMoves[i]);
        pk.HealPP();
        pk.RefreshChecksum();
        return pk;
    }
}

/// <summary>Bundled Luminescent move suggestions. Kept in the same compilation unit as PokemonFactory.</summary>
public static class MoveSuggestions
{
    public sealed class Reference
    {
        public readonly HashSet<ushort> AvailableAtLevel = [];
        public readonly HashSet<ushort> OtherLearnable = [];
        public ushort[] DefaultMoves { get; internal set; } = [];
        public bool HasSource { get; internal set; }
        public bool IsOfficialLumiData { get; internal set; }
        public string SourceName { get; internal set; } = "";

        public int Rank(ushort move) =>
            AvailableAtLevel.Contains(move) ? 0 : OtherLearnable.Contains(move) ? 1 : 2;
    }

    private readonly record struct KnownMove(byte Method, byte Level, ushort Move);
    // Deliberately lazy: opening the app does not parse the data until moves are needed.
    private static readonly Lazy<Dictionary<int, List<KnownMove>>> Official = new(LoadOfficial);

    private static Dictionary<int, List<KnownMove>> LoadOfficial()
    {
        var result = new Dictionary<int, List<KnownMove>>();
        using var stream = typeof(MoveSuggestions).Assembly.GetManifestResourceStream("PokeLab.Luminescent22FMoves");
        if (stream is null)
            return result;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#')
                continue;
            string[] values = line.Split('\t');
            if (values.Length != 5 ||
                !ushort.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out ushort species) ||
                !byte.TryParse(values[1], NumberStyles.None, CultureInfo.InvariantCulture, out byte form) ||
                values[2].Length != 1 ||
                !byte.TryParse(values[3], NumberStyles.None, CultureInfo.InvariantCulture, out byte level) ||
                !ushort.TryParse(values[4], NumberStyles.None, CultureInfo.InvariantCulture, out ushort move) ||
                species == 0 || move == 0)
                continue;
            int key = species << 8 | form;
            if (!result.TryGetValue(key, out var moves))
                result[key] = moves = [];
            moves.Add(new KnownMove((byte)values[2][0], level, move));
        }
        return result;
    }


    /// <summary>
    /// Original Brilliant Diamond reference moves, intentionally isolated
    /// from the Luminescent 2.2F learnset. The labels describe in-game
    /// level-up/TM/egg sources, NOT encounter legality or event availability.
    /// </summary>
    public static Reference GetRetail(ushort species, byte form, int currentLevel, int maxMove)
    {
        var result = new Reference { SourceName = "original Brilliant Diamond" };
        if (species == 0 || !PersonalTable.BDSP.IsPresentInGame(species, form))
            return result;

        var learn = LearnSource8BDSP.Instance.GetLearnset(species, form);
        int level = Math.Clamp(currentLevel, 1, 100);
        result.HasSource = true;
        foreach (ushort move in learn.GetMoveRange(level))
            if (move != 0 && move <= maxMove)
                result.AvailableAtLevel.Add(move);
        foreach (ushort move in learn.GetAllMoves())
            if (move != 0 && move <= maxMove)
                result.OtherLearnable.Add(move);
        foreach (ushort move in LearnSource8BDSP.Instance.GetEggMoves(species, form))
            if (move != 0 && move <= maxMove)
                result.OtherLearnable.Add(move);
        var personal = PersonalTable.BDSP.GetFormEntry(species, form);
        var machines = LearnSource8BDSP.TMHM_BDSP;
        for (int i = 0; i < machines.Length; i++)
        {
            ushort move = machines[i];
            if (move != 0 && move <= maxMove && personal.GetIsLearnTM(i))
                result.OtherLearnable.Add(move);
        }
        Span<ushort> moves = stackalloc ushort[4];
        learn.SetEncounterMoves(level, moves);
        result.DefaultMoves = moves.ToArray()
            .Where(move => move != 0 && move <= maxMove)
            .Distinct().Take(4).ToArray();
        return result;
    }

    public static Reference Get(ushort species, byte form, int currentLevel, int maxMove)
    {
        var result = new Reference();
        int level = Math.Clamp(currentLevel, 1, 100);
        // A form-specific official table is important: ordinary base-form
        // learnsets can be incorrect for regional and special forms.
        if (Official.Value.TryGetValue(species << 8 | form, out var officialMoves))
        {
            var defaults = new List<ushort>();
            foreach (var entry in officialMoves)
            {
                if (entry.Move > maxMove)
                    continue;
                if (entry.Method == 'L' && entry.Level <= level)
                {
                    result.AvailableAtLevel.Add(entry.Move);
                    defaults.Remove(entry.Move);
                    defaults.Add(entry.Move);
                }
                else
                {
                    result.OtherLearnable.Add(entry.Move);
                }
            }
            result.DefaultMoves = defaults.TakeLast(4).ToArray();
            result.HasSource = true;
            result.IsOfficialLumiData = true;
            result.SourceName = "Luminescent 2.2F";
            return result;
        }

        // Fallback, shown as reference suggestions only. Never call these
        // verified 2.2F learnsets or use them as a legality verdict.
        Learnset? learn = null;
        ushort[] egg = [];
        if (species != 0 && PersonalTable.BDSP.IsPresentInGame(species, form))
        {
            learn = LearnSource8BDSP.Instance.GetLearnset(species, form);
            egg = LearnSource8BDSP.Instance.GetEggMoves(species, form).ToArray();
            result.SourceName = "BDSP fallback";
        }
        else if (species != 0 && PersonalTable.SWSH.IsPresentInGame(species, form))
        {
            learn = LearnSource8SWSH.Instance.GetLearnset(species, form);
            egg = LearnSource8SWSH.Instance.GetEggMoves(species, form).ToArray();
            result.SourceName = "Sword/Shield fallback";
        }
        else if (species != 0 && PersonalTable.SV.IsPresentInGame(species, form))
        {
            learn = LearnSource9SV.Instance.GetLearnset(species, form);
            egg = LearnSource9SV.Instance.GetEggMoves(species, form).ToArray();
            result.SourceName = "Scarlet/Violet fallback";
        }
        if (learn is null)
            return result;
        result.HasSource = true;
        foreach (ushort move in learn.GetMoveRange(level))
            if (move != 0 && move <= maxMove) result.AvailableAtLevel.Add(move);
        foreach (ushort move in learn.GetAllMoves())
            if (move != 0 && move <= maxMove) result.OtherLearnable.Add(move);
        foreach (ushort move in egg)
            if (move != 0 && move <= maxMove) result.OtherLearnable.Add(move);
        if (result.SourceName == "BDSP fallback")
        {
            var info = PersonalTable.BDSP[species, form];
            var machines = LearnSource8BDSP.TMHM_BDSP;
            for (int i = 0; i < machines.Length; i++)
            {
                ushort move = machines[i];
                if (move != 0 && move <= maxMove && info.GetIsLearnTM(i))
                    result.OtherLearnable.Add(move);
            }
        }
        Span<ushort> fallback = stackalloc ushort[4];
        learn.SetEncounterMoves(level, fallback);
        result.DefaultMoves = fallback.ToArray().Where(move => move != 0 && move <= maxMove)
            .Distinct().Take(4).ToArray();
        return result;
    }
}
