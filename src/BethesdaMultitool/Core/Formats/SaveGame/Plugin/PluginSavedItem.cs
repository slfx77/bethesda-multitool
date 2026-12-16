using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>An entry of an inventory.</summary>
/// <param name="Record">The item's record.</param>
/// <param name="Count">
///     Fallout 4: how many there are. Skyrim: the change against the inventory the plugins give, so it can be below 0.
/// </param>
/// <param name="Stacks">
///     Fallout 4: every stack of it. Skyrim: the items that something sets apart (worn, improved, named, stolen);
///     alike ones without such a mark have no stack.
/// </param>
internal sealed record PluginSavedItem(SaveRefId Record, int Count, IReadOnlyList<PluginSavedStack> Stacks)
{
    /// <summary>The slots of a Fallout 4 stack's flags that say it is equipped (<c>Stack::IsEquipped</c>).</summary>
    private const ushort EquippedSlots = 0x7;

    public bool IsEquipped => Stacks.Any(stack => stack.IsEquipped);

    /// <summary>Reads an entry into <paramref name="items" />; gives the extra that ends the reading, if one does.</summary>
    internal static byte? Read(PluginSaveReader reader, BethesdaGame game, List<PluginSavedItem> items)
    {
        var isSkyrim = game == BethesdaGame.Skyrim;
        var record = reader.Record();
        var change = isSkyrim ? reader.Int32() : 0;
        var stacks = new List<PluginSavedStack>();
        for (long left = isSkyrim ? reader.Count() : reader.UInt32(); left > 0; left--)
        {
            var extras = new List<PluginSaveExtra>();
            if (PluginSaveExtraLayouts.Read(reader, game, extras) is { } unread)
            {
                return unread;
            }

            stacks.Add(isSkyrim
                ? new PluginSavedStack(extras.Find(extra => extra.Type == PluginSaveExtra.Count)?.First<short>() ?? 1,
                    extras.Exists(extra => extra.Type is PluginSaveExtra.Worn or PluginSaveExtra.WornLeft), extras)
                : new PluginSavedStack(reader.Int32(), (reader.UInt16() & EquippedSlots) != 0, extras));
        }

        items.Add(new PluginSavedItem(record, isSkyrim ? change : stacks.Sum(stack => stack.Count), stacks));
        return null;
    }
}
