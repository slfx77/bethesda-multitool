using System.Globalization;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The object serials FALL.EXE gives a dungeon's objects as it loads them (B5, read from FALL.EXE 1.07 and verified on
///     the Privateer's Hold capture: <see cref="Evidence" />), so the scene can name the serial of every marker (and of
///     every other object it keeps) the way the game's own records and save files do.
/// </summary>
/// <remarks>
///     <para>
///         The order: a serial is the dungeon root's serial (its record's u32 at object header +0x1F, whose high word is the
///         location id) plus a counter. Counter A starts at 2, counter B at 0xFA00. Slot by slot in table order, the block's
///         four cells (j, i in {0, 1}) take four A serials; then the objects of the lists j x width + i, j outer and i inner,
///         in chain order: every model (deleted or not), light and flat takes the next A serial, except a TEXTURE.199
///         record-10 flat outside the start slot (no object) and a record-11 or record-18 flat, which takes the next B
///         serial; then the block's RDI object takes one A serial. A block placed in two slots is walked twice.
///     </para>
///     <para>
///         The serials are known only when every used slot's block resolved (a missing block would shift every later
///         serial) and every placed block has at least two lists across and down (the four walked lists are then distinct
///         and inside the root table; every retail block is 4 x 4 or 8 x 8). Otherwise <see cref="Reason" /> says why and no
///         serial is given.
///     </para>
/// </remarks>
internal sealed class DaggerfallDungeonSerials
{
    /// <summary>The serial rule.</summary>
    public const string RuleId = "bmt.daggerfall.dungeon.serials/1";

    /// <summary>The first value of counter A (sub_1e0c6 0x1E1AE).</summary>
    public const uint FirstCounterA = 2;

    /// <summary>The first value of counter B (sub_1e1f1 0x1E1BA).</summary>
    public const uint FirstCounterB = 0xFA00;

    /// <summary>The cells load_dungeon_block creates per block before its objects (j, i in {0, 1}).</summary>
    public const int CellsPerBlock = 4;

    /// <summary>The evidence of <see cref="RuleId" />.</summary>
    public const string Evidence =
        "read from FALL.EXE 1.07 and independently verified (B5, 2026-10-09): sub_844fb gives an object the root's serial " +
        "plus [[0x195BDC]+0x25]++ (counter A) or, for TEXTURE.199 records 11 and 18, plus [[0x195BDC]+0x27]++ (counter B) " +
        "(0x8458E..0x845D3); sub_1e0c6 and sub_1e1f1 start them at 2 and 0xFA00 (0x1E1AE, 0x1E1BA); the order is each " +
        "slot's four cells, then its lists j x width + i (j outer, i inner) in chain order, then its RDI object; " +
        "measured on the Privateer's Hold capture: all 647 predicted serials resident, the counters ending at A 647 and " +
        "B 0xFA02 as RAM holds them, 633 of 633 unchanged objects matching (the near misses: i outer 311, cells and lists " +
        "interleaved 139, records 11 and 18 on counter A 208, the RDI object first 2)";

    private readonly Dictionary<(int Slot, int Ordinal), (uint Serial, char Counter)> _serials;

    private DaggerfallDungeonSerials(uint rootSerial, Dictionary<(int Slot, int Ordinal), (uint Serial, char Counter)> serials,
        uint nextA, uint nextB, string? reason)
    {
        RootSerial = rootSerial;
        _serials = serials;
        NextCounterA = nextA;
        NextCounterB = nextB;
        Reason = reason;
    }

    /// <summary>The dungeon root's serial (the record's u32 at object header +0x1F).</summary>
    public uint RootSerial { get; }

    /// <summary>Why no serial is given, or null when they are known.</summary>
    public string? Reason { get; }

    /// <summary>Whether the serials are known (see the type remarks).</summary>
    public bool IsKnown => Reason is null;

    /// <summary>Counter A after the last object (the next serial's counter), 0 when unknown.</summary>
    public uint NextCounterA { get; }

    /// <summary>Counter B after the last object, 0 when unknown.</summary>
    public uint NextCounterB { get; }

    /// <summary>Assigns the serials of a dungeon's placed blocks (see the type remarks).</summary>
    /// <param name="rootSerial">The dungeon root's serial.</param>
    /// <param name="blocks">The dungeon's block table as the scene resolved it.</param>
    /// <returns>The serials, or the reason they are not known.</returns>
    public static DaggerfallDungeonSerials Assign(uint rootSerial, DaggerfallSceneDungeonBlocks blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        var culture = CultureInfo.InvariantCulture;
        if (blocks.Placed.Count != blocks.Slots.Count)
        {
            return Unknown(rootSerial, string.Create(culture,
                $"{blocks.Slots.Count - blocks.Placed.Count} of the dungeon's {blocks.Slots.Count} used slot(s) place no " +
                $"block, and every block's objects shift the serials after it"));
        }

        foreach (var placed in blocks.Placed)
        {
            if (placed.Block.Block.Width < 2 || placed.Block.Block.Height < 2)
            {
                return Unknown(rootSerial, string.Create(culture,
                    $"{placed.Block.Name} has {placed.Block.Block.Width} x {placed.Block.Block.Height} object lists, so " +
                    $"the four lists load_dungeon_block walks are not four distinct lists of its table"));
            }
        }

        var serials = new Dictionary<(int Slot, int Ordinal), (uint Serial, char Counter)>();
        var a = FirstCounterA;
        var b = FirstCounterB;
        foreach (var placed in blocks.Placed)
        {
            var slot = placed.Slot ?? -1;
            a += CellsPerBlock;
            foreach (var entry in placed.Block.Objects)
            {
                if (!placed.Block.IsLoaded(entry))
                {
                    continue;
                }

                if (entry.Object.Flat is { } flat && DaggerfallRdbMarkers.IsMarker(flat))
                {
                    var role = DaggerfallRdbMarkers.RoleOf(flat.TextureRecord);
                    if (role == DaggerfallRdbMarkerRole.Start && !placed.IsStartBlock)
                    {
                        continue;
                    }

                    if (role == DaggerfallRdbMarkerRole.Quest)
                    {
                        serials.Add((slot, entry.Ordinal), (unchecked(rootSerial + b), 'B'));
                        b++;
                        continue;
                    }
                }

                serials.Add((slot, entry.Ordinal), (unchecked(rootSerial + a), 'A'));
                a++;
            }

            // The block's RDI object.
            a++;
        }

        return new DaggerfallDungeonSerials(rootSerial, serials, a, b, null);
    }

    /// <summary>The serials of a dungeon whose serials cannot be given, with the reason.</summary>
    /// <param name="rootSerial">The dungeon root's serial.</param>
    /// <param name="reason">Why.</param>
    /// <returns>The unknown serials.</returns>
    public static DaggerfallDungeonSerials Unknown(uint rootSerial, string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        return new DaggerfallDungeonSerials(rootSerial, [], 0, 0, reason);
    }

    /// <summary>The serial FALL.EXE gives an object of a slot, if it creates one and the serials are known.</summary>
    /// <param name="slot">The dungeon slot.</param>
    /// <param name="ordinal">The object's ordinal in its block.</param>
    /// <param name="serial">The serial.</param>
    /// <param name="counter">The counter it came from, <c>A</c> or <c>B</c>.</param>
    /// <returns>True when the object has a known serial.</returns>
    public bool TryGet(int slot, int ordinal, out uint serial, out char counter)
    {
        if (_serials.TryGetValue((slot, ordinal), out var value))
        {
            (serial, counter) = value;
            return true;
        }

        serial = 0;
        counter = ' ';
        return false;
    }
}
