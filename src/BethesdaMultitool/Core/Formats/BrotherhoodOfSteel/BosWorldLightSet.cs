using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     A light one retail level's start-up script creates on a first visit and keeps for the level's life, which the
///     static light set constructs after every placement (<see cref="BosWorldLightSet" />).
/// </summary>
/// <param name="LongName">The level's long name (its record's key is the name hash).</param>
/// <param name="RecordName">The light (or light-bearing effect) record the script creates.</param>
/// <param name="X">World x.</param>
/// <param name="Y">World y.</param>
/// <param name="GroundOffset">Units above the ground height under (x, y) (the ground query 0x001A92A8).</param>
/// <param name="Evidence">The calls, condition and sites, read.</param>
internal sealed record BosWorldStartLight(
    string LongName,
    string RecordName,
    float X,
    float Y,
    float GroundOffset,
    string Evidence)
{
    /// <summary>The level record key the entry applies to.</summary>
    public uint Key => BosNameHash.Compute(LongName);

    /// <summary>The created record's key.</summary>
    public uint RecordKey => BosNameHash.Compute(RecordName);
}

/// <summary>Placements a retail level's start-up script hides on a first visit, by their <c>callName</c> property.</summary>
/// <param name="LongName">The level's long name.</param>
/// <param name="CallNames">The hidden placements' <c>callName</c> values.</param>
/// <param name="Evidence">The calls, condition and sites, read.</param>
internal sealed record BosWorldStartHide(string LongName, IReadOnlyList<string> CallNames, string Evidence)
{
    /// <summary>The level record key the entry applies to.</summary>
    public uint Key => BosNameHash.Compute(LongName);
}

/// <summary>
///     The static world light set of one Fallout: Brotherhood of Steel level (slice S11, V-LIGHT 2026-10-12/13, the
///     verifier's rule 1 binding): every light the level constructs, in construction order, each with what the settled
///     first-visit, single-player state does with it.
/// </summary>
/// <remarks>
///     <para>
///         ⚑ Read (SLUS_205.39): the level load 0x001719A8 walks the placement list in order (0x001517B8) and dispatches
///         each name through 0x00150FF0, which handles the special names first (compared by name hash) and otherwise finds
///         the level <c>.DDF</c> record keyed by the name hash (0x0012FD20): a class-10 record constructs a light at the
///         placement position (0x001708E0), a class-6 effect (0x0019BBE0) dispatches each of its children, the s32 count
///         at <c>+0x100</c> and the u32 name hashes from <c>+0x104</c>, at the EFFECT's position, recursively
///         (0x0019BE88..0x0019BF70). Lights register in that order (<see cref="BosWorldLightGrid" />).
///     </para>
///     <para>
///         ⚑ The static set keeps a light that is persistent (lifetime <c>+0xD8</c> below 0), has a radius, is in group 0
///         and lands inside the grid, unless the level's start-up script hides its placement
///         (<see cref="StartHides" />), and adds the lights a start-up script creates (<see cref="StartLights" />) after
///         every placement. Retail (both discs, S11 census_s11.py): 986 constructed lights, 6 direct class-10 placements,
///         979 from effect placements and DOCKS_1's start light; 977 kept; 3 expiring (BRDG_2), 2 outside the grid
///         (LAB_2a), 4 hidden (LAB_4); none of radius 0 or another group. The V-LIGHT verifier's census, which leaves
///         DOCKS_1's start light out, counts 985 and 982 persistent (982 - 2 - 4 + 1 = 977).
///     </para>
///     <para>
///         ⚠ Excluded as dynamic (V-LIGHT): the world spot light (registered at the start of each world walk and removed
///         at its end, 0x001AF114 / 0x001AF584), the lights a script creates on events or in loops (RINS_2's strobe, the
///         TUTOR markers), muzzle flashes and explosions, and with two live players the effect-child lights 0x0019BF24
///         destroys (the static state is single player). State A (the constructed state) of every flickering light.
///     </para>
/// </remarks>
internal sealed class BosWorldLightSet
{
    /// <summary>The DDF class of an effect record.</summary>
    public const uint EffectClass = 6;

    /// <summary>Offset of an effect's s32 child count.</summary>
    public const int ChildCountOffset = 0x100;

    /// <summary>Offset of an effect's first child name hash.</summary>
    public const int ChildHashesOffset = 0x104;

    /// <summary>The deepest effect nesting followed (retail nests one level; a deeper chain is counted, not followed).</summary>
    public const int MaximumDepth = 8;

    /// <summary>The placement property naming a placement for the scripts.</summary>
    public const string CallNameProperty = "callName=";

    private static readonly BosWorldStartLight[] KnownStartLights =
    [
        new("DOCKS_1", "LIGHT_orange_large", 2343f, 1254f, 20f,
            "DCKS_1: start calls initLights at once (callScript(\"initLights\", 0), SYSREQ.C at 0x0A218), which calls " +
            "createObjectParam (native 0x00123E38) with LIGHT_orange_large, 2343, 1254, 20: the object stands at the " +
            "ground height under (2343, 1254) (0x001A92A8) + 20; a persistent, flickering light (state A 255, 193, 132, " +
            "radius 200); unconditional on a first visit (V-LIGHT verifier createscan.txt and claim 7)")
    ];

    private static readonly BosWorldStartHide[] KnownStartHides =
    [
        new("LAB_4", ["eLight1", "eLight2", "eLight3", "eLight4"],
            "LAB_4: start queues callStart, which hides the placements eLight1..4 at its run counter 10, unconditionally " +
            "(V-LIGHT verifier hidescan.txt); hide sets object flag 0x100 (0x0017FBD8) and the generic hide 0x00184788 calls " +
            "+0xE0 on each child carrying it, a light's +0xE0 (0x00170A90) unregistering it through 0x0016F138; callNuke " +
            "unhides them later, an event")
    ];

    private BosWorldLightSet(IReadOnlyList<BosWorldLight> lights, Counts counts, BosWorldStartLight? startLight,
        BosWorldStartHide? startHide, float? startGround)
    {
        Lights = lights;
        Kept = [.. lights.Where(static light => light.Disposition == BosWorldLightDisposition.Kept)];
        Misses = counts.Misses;
        Specials = counts.Specials;
        ShortRecords = counts.ShortRecords;
        TooDeep = counts.TooDeep;
        StartLight = startLight;
        StartHide = startHide;
        StartGround = startGround;
    }

    /// <summary>The start-up lights of every retail level that creates one (see the type remarks).</summary>
    public static IReadOnlyList<BosWorldStartLight> StartLights => KnownStartLights;

    /// <summary>The start-up hides of every retail level that hides a light-bearing placement.</summary>
    public static IReadOnlyList<BosWorldStartHide> StartHides => KnownStartHides;

    /// <summary>Every constructed light, in construction order, with its disposition.</summary>
    public IReadOnlyList<BosWorldLight> Lights { get; }

    /// <summary>The kept lights, in construction order: the lights the grid registers.</summary>
    public IReadOnlyList<BosWorldLight> Kept { get; }

    /// <summary>Effect children whose hash keys no record of the level <c>.DDF</c>.</summary>
    public int Misses { get; }

    /// <summary>Effect children whose hash is a special name's (handled before the record lookup).</summary>
    public int Specials { get; }

    /// <summary>Class-10 or class-6 records too short for the fields read (none on retail).</summary>
    public int ShortRecords { get; }

    /// <summary>Effect children past <see cref="MaximumDepth" /> (none on retail).</summary>
    public int TooDeep { get; }

    /// <summary>The level's start-up light entry, or null.</summary>
    public BosWorldStartLight? StartLight { get; }

    /// <summary>The level's start-up hide entry, or null.</summary>
    public BosWorldStartHide? StartHide { get; }

    /// <summary>The ground height the start-up light stands on (the engine's 0.0 where no record answers), or null.</summary>
    public float? StartGround { get; }

    /// <summary>Builds a level's static light set (see the type remarks).</summary>
    /// <param name="levelFile">The level <c>.DDF</c>.</param>
    /// <param name="levelBytes">Its bytes (read, not kept).</param>
    /// <param name="placements">The placement list, or null when it does not read (no placement light).</param>
    /// <param name="levelKey">The level record's key.</param>
    /// <param name="ground">The ground height at (x, y): the engine's answer, 0.0 where no record answers.</param>
    /// <returns>The set.</returns>
    public static BosWorldLightSet Build(BosDataFile levelFile, byte[] levelBytes, BosPlacementList? placements,
        uint levelKey, Func<float, float, float> ground)
    {
        ArgumentNullException.ThrowIfNull(levelFile);
        ArgumentNullException.ThrowIfNull(levelBytes);
        ArgumentNullException.ThrowIfNull(ground);
        var builder = new Builder(levelFile, levelBytes);
        foreach (var placement in placements?.Entries ?? [])
        {
            if (placement.Kind != BosPlacementKind.Record || placement.Record is not { } record)
            {
                continue;
            }

            var origin = new BosWorldLightOrigin(placement.Index, placement.Name!, CallName(placement), record.Index, 0,
                false);
            builder.Dispatch(record, origin, (placement.X, placement.Y, placement.Z));
        }

        var start = KnownStartLights.FirstOrDefault(entry => entry.Key == levelKey);
        float? startGround = null;
        if (start is not null)
        {
            if (builder.Find(start.RecordKey) is { } created)
            {
                startGround = ground(start.X, start.Y);
                var z = startGround.Value + start.GroundOffset;
                builder.Dispatch(created, new BosWorldLightOrigin(-1, start.RecordName, null, created.Index, 0, true),
                    (start.X, start.Y, z));
            }
            else
            {
                builder.Counts.Misses++;
            }
        }

        var hide = KnownStartHides.FirstOrDefault(entry => entry.Key == levelKey);
        var lights = builder.Lights.Select(light => light.With(Disposition(light, hide))).ToList();
        return new BosWorldLightSet(lights, builder.Counts, start, hide, startGround);
    }

    /// <summary>What the static set does with a constructed light (the first reason that applies, in this order).</summary>
    /// <param name="light">The light.</param>
    /// <param name="hide">The level's start-up hide entry, or null.</param>
    /// <returns>The disposition.</returns>
    internal static BosWorldLightDisposition Disposition(BosWorldLight light, BosWorldStartHide? hide)
    {
        ArgumentNullException.ThrowIfNull(light);
        if (!light.IsPersistent)
        {
            return BosWorldLightDisposition.Expiring;
        }

        if (light.Radius.CompareTo(0f) == 0)
        {
            return BosWorldLightDisposition.RadiusZero;
        }

        if (light.Group != 0)
        {
            return BosWorldLightDisposition.Group;
        }

        if (light.Cell is null)
        {
            return BosWorldLightDisposition.OutsideGrid;
        }

        return hide is not null && light.Origin.CallName is { } name && hide.CallNames.Contains(name, StringComparer.Ordinal)
            ? BosWorldLightDisposition.HiddenAtStart
            : BosWorldLightDisposition.Kept;
    }

    /// <summary>A placement's <c>callName=</c> value, or null.</summary>
    private static string? CallName(BosPlacement placement)
    {
        foreach (var property in placement.Properties)
        {
            if (property.StartsWith(CallNameProperty, StringComparison.Ordinal))
            {
                return property[CallNameProperty.Length..];
            }
        }

        return null;
    }

    /// <summary>The counts a build keeps beside the lights.</summary>
    private sealed class Counts
    {
        public int Misses { get; set; }

        public int Specials { get; set; }

        public int ShortRecords { get; set; }

        public int TooDeep { get; set; }
    }

    /// <summary>Walks records and effects, constructing lights in order.</summary>
    private sealed class Builder
    {
        private static readonly HashSet<uint> SpecialHashes =
        [
            .. BosPlacementList.SpecialNames.Concat(BosPlacementList.LightNames).Select(BosNameHash.Compute)
        ];

        private readonly byte[] _bytes;
        private readonly Dictionary<uint, BosDataRecord> _byKey = new();

        public Builder(BosDataFile levelFile, byte[] bytes)
        {
            _bytes = bytes;
            foreach (var record in levelFile.Records)
            {
                _byKey.TryAdd(record.Hash, record);
            }
        }

        public List<BosWorldLight> Lights { get; } = [];

        public Counts Counts { get; } = new();

        /// <summary>The first record (directory order) keyed by <paramref name="key" />, or null.</summary>
        public BosDataRecord? Find(uint key)
        {
            return _byKey.TryGetValue(key, out var record) ? record : null;
        }

        /// <summary>Constructs what one record dispatched at a position makes: a light, or an effect's children.</summary>
        public void Dispatch(BosDataRecord record, BosWorldLightOrigin origin, (float X, float Y, float Z) position)
        {
            var payload = BosDataFile.Read(_bytes, record);
            if (record.Type == BosWorldLight.LightClass)
            {
                if (payload.Length < BosWorldLight.RecordLength)
                {
                    Counts.ShortRecords++;
                    return;
                }

                Lights.Add(BosWorldLight.Read(payload, record.Hash, Lights.Count, origin with { RecordIndex = record.Index },
                    position));
                return;
            }

            if (record.Type != EffectClass)
            {
                return;
            }

            if (payload.Length < ChildHashesOffset)
            {
                Counts.ShortRecords++;
                return;
            }

            if (origin.Depth >= MaximumDepth)
            {
                Counts.TooDeep++;
                return;
            }

            var count = BinaryPrimitives.ReadInt32LittleEndian(payload[ChildCountOffset..]);
            var fits = (payload.Length - ChildHashesOffset) / 4;
            if (count > fits)
            {
                Counts.ShortRecords++;
                count = fits;
            }

            for (var k = 0; k < count; k++)
            {
                var hash = BinaryPrimitives.ReadUInt32LittleEndian(payload[(ChildHashesOffset + 4 * k)..]);
                if (SpecialHashes.Contains(hash))
                {
                    Counts.Specials++;
                    continue;
                }

                if (Find(hash) is not { } child)
                {
                    Counts.Misses++;
                    continue;
                }

                Dispatch(child, origin with { Depth = origin.Depth + 1 }, position);
            }
        }
    }
}
