using System.Numerics;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>Where something stands: the worldspace or cell, the position and the rotation in radians.</summary>
internal readonly record struct PluginSavedPlace(SaveRefId WorldOrCell, Vector3 Position, Vector3 Rotation);

/// <summary>
///     The parts of a placed reference that a Skyrim or Fallout 4 save changed.
///     <para>
///         The order comes from the games' own writers (<c>TESObjectREFR::SaveGame</c> and <c>Actor::SaveGame</c> in
///         TESV.exe and the Fallout 4 beta of the symbol files). An actor's record goes on behind the inventory with
///         its AI state, which is not read.
///     </para>
/// </summary>
internal sealed record PluginSavedReference
{
    private const uint FormPart = 0x1;
    private const uint MovedParts = 0x2000008;
    private const uint PlacedParts = 0x6;
    private const uint PhysicsPart = 0x4;
    private const uint ScalePart = 0x10;
    private const uint BasePart = 0x80;
    private const uint InventoryParts = 0x8000020;
    private const int ActorStateBytes = 8;

    /// <summary>The place; null when the save leaves it as the plugins have it.</summary>
    public PluginSavedPlace? Place { get; private init; }

    /// <summary>The record this is one of, where the save changed or created it.</summary>
    public SaveRefId? Base { get; private init; }

    public float? Scale { get; private init; }

    public IReadOnlyList<PluginSaveExtra> Extras { get; private init; } = [];

    /// <summary>
    ///     What it carries; null when the save does not state it or the reading ended before. Skyrim states the change
    ///     against the plugins' own inventory, Fallout 4 the whole inventory.
    /// </summary>
    public IReadOnlyList<PluginSavedItem>? Items { get; private init; }

    /// <summary>The extra that ended the reading, because its layout is not known.</summary>
    public byte? UnreadExtra { get; private init; }

    internal static PluginSavedReference Read(PluginSaveReader reader, PluginSaveForm form, bool isCreated,
        BethesdaGame game)
    {
        var flags = form.Flags;
        var isActor = form.Type == PluginSaveForm.Actor;
        var reference = ReadPlace(reader, flags, isCreated);
        if ((flags & PhysicsPart) != 0)
        {
            SkipCounted(reader, game);
        }

        reader.Take((isActor ? ActorStateBytes : 0) + ((flags & FormPart) != 0 ? 6 : 0));
        if ((flags & BasePart) != 0)
        {
            reference = reference with { Base = reader.Record() };
        }

        if ((flags & ScalePart) != 0)
        {
            reference = reference with { Scale = reader.Single() };
        }

        if ((flags & ExtraParts(isActor, game)) != 0)
        {
            var extras = new List<PluginSaveExtra>();
            var unread = PluginSaveExtraLayouts.Read(reader, game, extras);
            reference = reference with { Extras = extras, UnreadExtra = unread };
        }

        return (flags & InventoryParts) != 0 && reference.UnreadExtra is null
            ? ReadItems(reader, game, reference)
            : reference;
    }

    /// <summary>The flags that say that the reference has a list of extras.</summary>
    private static uint ExtraParts(bool isActor, BethesdaGame game) => (game, isActor) switch
    {
        (BethesdaGame.Skyrim, false) => 0xA6021C40,
        (BethesdaGame.Skyrim, true) => 0xA6061840,
        (_, false) => 0xA6021F40,
        _ => 0xA6061B40
    };

    private static PluginSavedReference ReadPlace(PluginSaveReader reader, uint flags, bool isCreated)
    {
        var moved = (flags & MovedParts) != 0;
        if (!isCreated && !moved && (flags & PlacedParts) == 0)
        {
            return new PluginSavedReference();
        }

        var reference = new PluginSavedReference
        {
            Place = new PluginSavedPlace(reader.Record(), reader.Vector(), reader.Vector())
        };
        if (isCreated)
        {
            reader.Byte();
            return reference with { Base = reader.Record() };
        }

        // Behind a moved place stands the cell the reference came from, with its grid.
        reader.Take(moved ? 7 : 0);
        return reference;
    }

    private static void SkipCounted(PluginSaveReader reader, BethesdaGame game)
    {
        // Fallout 4 puts the version the state was written with in front of its size.
        reader.Take(game == BethesdaGame.Skyrim ? 0 : 1);
        reader.Take(reader.Count());
    }

    private static PluginSavedReference ReadItems(PluginSaveReader reader, BethesdaGame game,
        PluginSavedReference reference)
    {
        var items = new List<PluginSavedItem>();
        for (long left = game == BethesdaGame.Skyrim ? reader.Count() : reader.UInt32(); left > 0; left--)
        {
            var unread = PluginSavedItem.Read(reader, game, items);
            if (unread is not null)
            {
                return reference with { UnreadExtra = unread };
            }
        }

        return reference with { Items = items };
    }
}
