using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>What a <see cref="BosWorldRegion" /> holds.</summary>
internal enum BosWorldRegionKind
{
    /// <summary>The <c>0xB8</c>-byte header area.</summary>
    Header,

    /// <summary>The region at <c>0xB8</c> (spec 13.3 [U], raw): no size is stored, so it runs to the next region.</summary>
    RegionB8,

    /// <summary>The u16 neighbour-mask grid (empty on every retail world, so never present there).</summary>
    NeighbourMask,

    /// <summary>The shadow mask, width x height / 8 bytes (spec 13.1).</summary>
    ShadowMask,

    /// <summary>The automap texture (spec 13.4).</summary>
    Automap,

    /// <summary>One ground patch.</summary>
    GroundPatch,

    /// <summary>The ground records.</summary>
    GroundRecords,

    /// <summary>One ground cell's record-index list.</summary>
    GroundCellList,

    /// <summary>The ground cell table.</summary>
    GroundCellTable,

    /// <summary>The kd-tree, from its lowest to its highest node.</summary>
    KdTree,

    /// <summary>The element array.</summary>
    Elements,

    /// <summary>The element-group records (count 0 on every retail world, so never present there).</summary>
    Groups,

    /// <summary>One PS2 VIF packet.</summary>
    Ps2Packet,

    /// <summary>One water record.</summary>
    WaterRecord,

    /// <summary>One Xbox mesh record.</summary>
    XboxMeshRecord,

    /// <summary>One Xbox index buffer.</summary>
    XboxIndexBuffer,

    /// <summary>One Xbox vertex block, its u32 length included.</summary>
    XboxVertexBlock,

    /// <summary>The texture cell table.</summary>
    TextureCellTable
}

/// <summary>One byte range of a world section.</summary>
/// <param name="Kind">What it holds.</param>
/// <param name="Start">First byte.</param>
/// <param name="End">One past the last byte; for an open-ended region, the next region's start once checked.</param>
/// <param name="OpenEnded">True for a region whose size is stored nowhere (only the region at <c>0xB8</c>).</param>
internal readonly record struct BosWorldRegion(BosWorldRegionKind Kind, int Start, int End, bool OpenEnded)
{
    /// <summary>Bytes in the region.</summary>
    public int Length => End - Start;
}

/// <summary>Bytes between two regions, or after the last one.</summary>
/// <param name="Start">First byte of the gap.</param>
/// <param name="End">One past its last byte.</param>
/// <param name="IsZero">True when every byte of the gap is zero (alignment padding).</param>
internal readonly record struct BosWorldRegionGap(int Start, int End, bool IsZero);

/// <summary>Two regions that share bytes.</summary>
/// <param name="Earlier">The region that ends last among those before <paramref name="Later" />.</param>
/// <param name="Later">The region that starts inside it.</param>
internal readonly record struct BosWorldRegionOverlap(BosWorldRegion Earlier, BosWorldRegion Later);

/// <summary>
///     The region census of one world section: every structure the reader found, by byte range, checked for
///     overlaps and for gaps that are not zero padding (plan S1; spec 3.2).
///     <para>
///         ⚑ Measured (census_worlds.py and census_regions_mirror.py, 2026-10-11): on all 54 PS2 and 53 Xbox worlds no
///         region overlaps another, every gap is zero (9,787 PS2 and 10,334 Xbox runs of padding), the regions end
///         exactly at the section end, and they come in the order spec 3.2 gives. ⚠ Tiling is a CONSISTENCY check only
///         (spec 3.2): the evidence that settles each structure is cited where the structure is defined. The census can
///         fail on real data: an Xbox world read as PS2 leaves its vertex and index buffers outside every region, which
///         shows as non-zero gaps on 53 of 53.
///     </para>
///     <para>
///         How the regions are formed, which the measured gap counts depend on: one region per distinct payload,
///         patch and cell list; one each for the header area, the shadow mask, the automap, the ground records, the
///         ground cell table, the kd-tree (lowest to highest node), the elements and the texture cell table; nothing for
///         an empty table; the region at <c>0xB8</c> open-ended, closed at the next region's start.
///     </para>
/// </summary>
internal sealed class BosWorldRegionCensus
{
    private BosWorldRegionCensus(IReadOnlyList<BosWorldRegion> regions, IReadOnlyList<BosWorldRegionGap> gaps,
        IReadOnlyList<BosWorldRegionOverlap> overlaps, int sectionLength, int coveredEnd)
    {
        Regions = regions;
        Gaps = gaps;
        Overlaps = overlaps;
        SectionLength = sectionLength;
        CoveredEnd = coveredEnd;
    }

    /// <summary>The regions sorted by start (then end), open-ended ones closed.</summary>
    public IReadOnlyList<BosWorldRegion> Regions { get; }

    /// <summary>Every gap, including any bytes after the last region.</summary>
    public IReadOnlyList<BosWorldRegionGap> Gaps { get; }

    /// <summary>Every overlap.</summary>
    public IReadOnlyList<BosWorldRegionOverlap> Overlaps { get; }

    /// <summary>The section's length.</summary>
    public int SectionLength { get; }

    /// <summary>One past the furthest byte any region covers.</summary>
    public int CoveredEnd { get; }

    /// <summary>Gaps holding a non-zero byte.</summary>
    public int NonZeroGapCount
    {
        get
        {
            var count = 0;
            foreach (var gap in Gaps)
            {
                if (!gap.IsZero)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>True when the regions reach exactly the end of the section.</summary>
    public bool EndsAtSectionEnd => CoveredEnd == SectionLength;

    /// <summary>True when nothing overlaps, every gap is zero and the regions reach the section end.</summary>
    public bool IsClean => Overlaps.Count == 0 && NonZeroGapCount == 0 && EndsAtSectionEnd;

    /// <summary>
    ///     Checks <paramref name="regions" /> against <paramref name="section" />: closes each open-ended region at the
    ///     smallest start beyond its own (or the section end), sorts by start then end, and walks them recording
    ///     overlaps and gaps (a gap is zero when all its bytes are). Regions with no bytes are left out.
    /// </summary>
    public static BosWorldRegionCensus Check(ReadOnlySpan<byte> section, IEnumerable<BosWorldRegion> regions)
    {
        ArgumentNullException.ThrowIfNull(regions);
        var list = new List<BosWorldRegion>();
        foreach (var region in regions)
        {
            if (region.OpenEnded || region.End > region.Start)
            {
                list.Add(region);
            }
        }

        var closed = new List<BosWorldRegion>(list.Count);
        foreach (var region in list)
        {
            if (!region.OpenEnded)
            {
                closed.Add(region);
                continue;
            }

            var next = section.Length;
            foreach (var other in list)
            {
                if (other.Start > region.Start && other.Start < next)
                {
                    next = other.Start;
                }
            }

            closed.Add(region with { End = next });
        }

        closed.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.End.CompareTo(b.End));
        var gaps = new List<BosWorldRegionGap>();
        var overlaps = new List<BosWorldRegionOverlap>();
        var end = 0;
        BosWorldRegion? furthest = null;
        foreach (var region in closed)
        {
            if (region.Start < end && furthest is { } earlier)
            {
                overlaps.Add(new BosWorldRegionOverlap(earlier, region));
            }
            else if (region.Start > end)
            {
                gaps.Add(Gap(section, end, region.Start));
            }

            if (region.End > end)
            {
                end = region.End;
                furthest = region;
            }
        }

        if (end < section.Length)
        {
            gaps.Add(Gap(section, end, section.Length));
        }

        return new BosWorldRegionCensus(closed, gaps, overlaps, section.Length, end);
    }

    /// <summary>A one-line summary for messages and native rows.</summary>
    public string Describe()
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{Regions.Count} regions, {Overlaps.Count} overlaps, {Gaps.Count} gaps ({NonZeroGapCount} not zero), covered to {CoveredEnd} of {SectionLength}");
    }

    private static BosWorldRegionGap Gap(ReadOnlySpan<byte> section, int start, int end)
    {
        // Clamped so a region set changed by hand (the census controls) can never index outside the section.
        var from = Math.Max(start, 0);
        var to = Math.Min(end, section.Length);
        var zero = from >= to || !section[from..to].ContainsAnyExcept((byte)0);
        return new BosWorldRegionGap(start, end, zero);
    }
}
