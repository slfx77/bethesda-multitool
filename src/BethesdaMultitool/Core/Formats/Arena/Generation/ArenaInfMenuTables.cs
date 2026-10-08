namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The two directive tables generation reads from a loaded .INF, as the game's .INF loader
///     (0000:EC03) builds them.
///     <list type="bullet">
///         <item>
///             MENU (DGROUP:C917, 16 bytes, 0xFF = none): <c>*MENU n</c> sets entry n to the texture
///             SLOT of the texture line that follows. Slots number @FLOORS then @WALLS from 1
///             (DGROUP:A86A starts at 1), a <c>.SET #k</c> line taking k slots. This is the index
///             <see cref="ArenaInfVoxelTextures" /> already builds (zero-based), plus one.
///         </item>
///         <item>
///             ITEM (DGROUP:C934, 96 bytes, 0xFF = none): <c>*ITEM n</c> sets entry n to the index of
///             the @FLATS entry that follows, flats numbered from 0 in file order (DGROUP:A86C).
///         </item>
///     </list>
///     Validated 2026-10-07 against the emulated loader on every city and wilderness .INF
///     (20 of 20). On those files <see cref="ArenaInfFile" />'s rules (a blank line drops a pending
///     directive; the last directive before a line wins) and the loader's agree: none of them has
///     a blank line or a second directive between a directive and its line.
/// </summary>
internal sealed class ArenaInfMenuTables
{
    /// <summary>MENU entries.</summary>
    public const int MenuCount = 16;

    /// <summary>ITEM entries.</summary>
    public const int ItemCount = 96;

    /// <summary>The value of an entry no directive set.</summary>
    public const byte None = 0xFF;

    /// <summary>
    ///     The ITEM entries 1194:05A9 compares a snow-time flat against (DGROUP:C945..C948 and
    ///     DGROUP:C951, ITEM base DGROUP:C934).
    /// </summary>
    public static IReadOnlyList<int> SnowRemovableItemIds { get; } = [17, 18, 19, 20, 29];

    private ArenaInfMenuTables(byte[] menu, byte[] items)
    {
        Menu = menu;
        Items = items;
    }

    /// <summary>The 16 MENU bytes.</summary>
    public IReadOnlyList<byte> Menu { get; }

    /// <summary>The 96 ITEM bytes.</summary>
    public IReadOnlyList<byte> Items { get; }

    /// <summary>The five ITEM bytes the snow pass of 1194:05A9 removes when this .INF was loaded last.</summary>
    public byte[] SnowRemovableFlats => [.. SnowRemovableItemIds.Select(id => Items[id])];

    /// <summary>Builds both tables from a parsed .INF.</summary>
    public static ArenaInfMenuTables FromInf(ArenaInfFile inf)
    {
        ArgumentNullException.ThrowIfNull(inf);

        var textures = ArenaInfVoxelTextures.FromInf(inf);
        var menu = new byte[MenuCount];
        for (var id = 0; id < MenuCount; id++)
        {
            menu[id] = textures.Menu(id) is { } slot ? (byte)(slot + 1) : None;
        }

        var items = new byte[ItemCount];
        Array.Fill(items, None);
        for (var flat = 0; flat < inf.Flats.Count; flat++)
        {
            if (inf.Flats[flat].ItemId is { } id && id is >= 0 and < ItemCount)
            {
                items[id] = (byte)flat;
            }
        }

        return new ArenaInfMenuTables(menu, items);
    }
}
