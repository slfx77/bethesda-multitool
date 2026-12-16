using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>Items of one entry that are alike, and what sets them apart from the others.</summary>
internal sealed record PluginSavedStack(int Count, bool IsEquipped, IReadOnlyList<PluginSaveExtra> Extras)
{
    /// <summary>The name the player gave it.</summary>
    public string? Name => Find(PluginSaveExtra.DisplayName)?.Values.OfType<string>().FirstOrDefault();

    public SaveRefId? Enchantment => Find(PluginSaveExtra.Enchantment)?.First<SaveRefId>();

    public SaveRefId? Poison => Find(PluginSaveExtra.Poison)?.First<SaveRefId>();

    /// <summary>Whose it is, for a stolen or lent item.</summary>
    public SaveRefId? Owner => Find(PluginSaveExtra.Ownership)?.First<SaveRefId>();

    /// <summary>Skyrim: 1 as made, more when improved. Fallout 4: the share that is left, from 0 to 1.</summary>
    public float? Health => Find(PluginSaveExtra.Health)?.First<float>();

    public float? Charge => Find(PluginSaveExtra.Charge)?.First<float>();

    /// <summary>The size of the soul in a gem, from 1 (petty) to 5 (grand).</summary>
    public byte? Soul => Find(PluginSaveExtra.Soul)?.First<byte>();

    /// <summary>The favorite slot counted from 0; -1 marks a favorite without a slot.</summary>
    public sbyte? FavoriteSlot => Find(PluginSaveExtra.Favorite)?.First<sbyte>();

    /// <summary>The object modifications of a Fallout 4 weapon or armor piece.</summary>
    public IEnumerable<SaveRefId> Mods => Find(PluginSaveExtra.ObjectInstance) is { Values: [_, List<object?> mods] }
        ? mods.OfType<List<object?>>().Select(mod => mod[0]).OfType<SaveRefId>()
        : [];

    private PluginSaveExtra? Find(byte type) => Extras.FirstOrDefault(extra => extra.Type == type);
}
