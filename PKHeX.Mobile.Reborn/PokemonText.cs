using PKHeX.Core;

namespace PKHeX.Mobile.Reborn;

public static class PokemonText
{
    private static string Lookup(IReadOnlyList<string> names, int id, string fallback)
    {
        if (id >= 0 && id < names.Count && !string.IsNullOrWhiteSpace(names[id]))
            return names[id];
        return $"{fallback} #{id}";
    }

    public static string Species(ushort id) => Lookup(GameInfo.Strings.Species, id, "Species");
    public static string Move(ushort id) => id == 0 ? "(None)" : Lookup(GameInfo.Strings.Move, id, "Move");
    public static string Item(int id) => id == 0 ? "(None)" : Lookup(GameInfo.Strings.Item, id, "Item");
    // PKLumiHex provides a separate list with Luminescent's custom items.
    public static string LumiItem(int id) => id == 0 ? "(None)" :
        Lookup(GameInfo.Strings.GetItemStrings(EntityContext.Gen8bLumi), id, "Luminescent item");
    public static string Ability(int id) => Lookup(GameInfo.Strings.Ability, id, "Ability");
    public static string Nature(int id) => Lookup(GameInfo.Strings.Natures, id, "Nature");

    public static string Name(PKM pk)
    {
        var species = Species(pk.Species);
        var nickname = pk.Nickname;
        return string.IsNullOrWhiteSpace(nickname) || string.Equals(nickname, species, StringComparison.OrdinalIgnoreCase)
            ? species : $"{nickname} ({species})";
    }

    public static string Summary(PKM pk) =>
        $"{Name(pk)}  •  Lv. {pk.CurrentLevel}" + (pk.IsShiny ? "  ✨" : "");
}
