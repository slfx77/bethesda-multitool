using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>A Brotherhood of Steel level's map, the level it was built from and its decoded automap.</summary>
/// <param name="Document">The map document.</param>
/// <param name="Level">The loaded level (its inspection reads the placements back).</param>
/// <param name="Automap">The decoded automap.</param>
/// <param name="Placement">Where the automap lies in the world.</param>
/// <param name="Start">The start the level's scene opens at (<see cref="BosLevelWorldSceneBuilder.Start" />).</param>
internal sealed record BosLevelWorldMapResult(
    MapDocument Document,
    BosLevelWorldLevel Level,
    BosAutomap Automap,
    BosAutomapPlacement Placement,
    BosLevelWorldStart Start);

/// <summary>
///     Builds the map document of one Brotherhood of Steel level: the game's own automap (<see cref="BosAutomap" />, world
///     header <c>+0x6C</c>, PS2 and Xbox) as one raster placed where the game draws it (<see cref="BosAutomapPlacement" />),
///     and the level's <c>Player1</c> placements as markers, in the frame the level's scene shares
///     (<see cref="BosLevelWorldFrame" />), so a focus carries between the 2D and 3D views and the start the 3D view opens at
///     stands on the map where the game's own map arrow would.
/// </summary>
/// <remarks>
///     <para>
///         <b>Raster.</b> The automap's <see cref="BosAutomap.Rgba" />: the palette's RGB as the game draws it (on the Xbox
///         through the loader's saturation boost, <see cref="BosAutomap.IsSaturationBoosted" />), the alpha of the FULLY
///         REVEALED map (<see cref="BosAutomap.LayerAlpha" />). The game reveals the map cell by cell as the player comes near
///         (a byte per 32-texel cell vertex) and fades its edges; both are run-time state, which the layer label says
///         (<see cref="StaticNote" />). Placement: texel column k spans world x from West + k / 0.12, stored row r world y from
///         South + r / 0.12; the stored rows go bottom-up (row 0 south), so the image is the stored rows REVERSED (the map's
///         top is north, as the frame's), and it covers the map rectangle (West, -North, w / 0.12, h / 0.12)
///         (<see cref="BosLevelWorldFrame.AutomapBounds" />).
///     </para>
///     <para>
///         <b>Markers.</b> One per <c>Player1</c> placement with a position (spec 14.3): the start the 3D view opens at
///         (<see cref="BosLevelWorldSceneBuilder.Start" />, the one with a <c>default</c> property on every retail level) in
///         its own category, the others (the starts a previous level's <c>from</c> property selects) in a second, each
///         turned to its placement's heading. Identities: <see cref="StartElement" />, the placement's index under
///         <see cref="StartFamily" />, distinct from the scene's one geometry instance. Labels: <c>Player1</c>, with the
///         <c>from</c> property's level when it has one.
///     </para>
///     <para>
///         <b>Bounds.</b> The automap's rectangle and every marker. The automap already frames the level with a margin (64
///         texels a side on retail, 533 world units), so no padding is added.
///     </para>
///     <para>
///         <b>Inspection domain.</b> Source: the world source; generation: the source's; catalog identity: the level's
///         identity; provider and granularity: this builder's; target count: the markers.
///     </para>
/// </remarks>
internal static class BosLevelWorldMapBuilder
{
    /// <summary>The automap layer.</summary>
    public const string AutomapLayerId = "bos.automap";

    /// <summary>The start marker layer.</summary>
    public const string StartsLayerId = "bos.starts";

    /// <summary>The inspection granularity: one target per marker.</summary>
    public const string MarkerGranularity = "bos.start";

    /// <summary>The legend category of the start the 3D view opens at.</summary>
    public const int OpeningStartCategory = 0;

    /// <summary>The legend category of every other <c>Player1</c> placement.</summary>
    public const int OtherStartCategory = 1;

    /// <summary>The top byte of a start marker's identity (the scene's geometry instance is 0x40).</summary>
    public const ulong StartFamily = 0x0100_0000_0000_0000UL;

    /// <summary>The start marker layer's label.</summary>
    public const string StartsLabel = "Player starts (Player1)";

    /// <summary>What the static layer shows and what it cannot.</summary>
    public const string StaticNote =
        "the fully revealed map: the game reveals it cell by cell as the player comes near and fades its edges, " +
        "both at run time, so this layer shows every texel the game can draw";

    private const ulong OrdinalMask = 0x00FF_FFFF_FFFF_FFFFUL;

    /// <summary>The legend: the opening start, then the other starts.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("bos.start.opening", "Start the 3D view opens at", Swatch(145)),
        new MapCategory("bos.start.other", "Other Player1 starts (entered from another level)", Swatch(60))
    ]);

    /// <summary>Starts: 9-DIP dots, labeled above 0.1 DIP per world unit.</summary>
    public static MapMarkerStyle StartStyle { get; } = new()
    {
        Diameter = 9,
        HitRadius = 12,
        MinimumHitRadius = 10,
        LabelMinimumScale = 0.1,
        HitPriority = 1
    };

    /// <summary>The automap layer's label for an automap of a console (see the type remarks).</summary>
    /// <param name="platform">The console the automap was read as.</param>
    /// <returns>The label.</returns>
    public static string AutomapLabel(BosPlatform platform)
    {
        return platform == BosPlatform.Ps2
            ? "Automap, fully revealed (the game reveals it and fades its edges at run time)"
            : "Automap, fully revealed (the game reveals it and fades its edges at run time; Xbox alpha scale assumed)";
    }

    /// <summary>Builds the map of a loaded level.</summary>
    /// <param name="level">The loaded level.</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="cancellationToken">Checked between the raster and the markers.</param>
    /// <returns>The map.</returns>
    /// <exception cref="NotSupportedException">The automap does not decode (the decoder's reason).</exception>
    public static BosLevelWorldMapResult Build(BosLevelWorldLevel level, object sourceIdentity, long generation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        if (!BosAutomap.TryRead(level.World, out var automap, out var error))
        {
            throw new NotSupportedException(error);
        }

        var placement = BosAutomapPlacement.For(level.World, automap.Width, automap.Height);
        var bounds = BosLevelWorldFrame.AutomapBounds(placement);
        var raster = new MapRaster(new DecodedImage(automap.Width, automap.Height, NorthUp(automap)), bounds);
        cancellationToken.ThrowIfCancellationRequested();
        var start = BosLevelWorldSceneBuilder.Start(level.World, level.Placements);
        var starts = Starts(level.Placements, start);
        var layers = new List<MapLayer>(2)
        {
            new(AutomapLayerId, AutomapLabel(automap.Platform), [raster], []),
            new(StartsLayerId, StartsLabel, [], [])
            {
                Markers = starts,
                MarkerStyle = StartStyle
            }
        };
        var domain = new InspectionDomain(sourceIdentity, generation, level.Summary.Id,
            typeof(BosLevelWorldMapBuilder), MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, BosLevelWorldFrame.Coordinates(level.Summary.Id),
            Bounds(bounds, starts), layers, Legend);
        return new BosLevelWorldMapResult(document, level, automap, placement, start);
    }

    /// <summary>The automap's RGBA with its stored rows reversed: the first row is the stored top row, the north edge.</summary>
    /// <param name="automap">The automap.</param>
    /// <returns>The image rows, north first.</returns>
    public static byte[] NorthUp(BosAutomap automap)
    {
        ArgumentNullException.ThrowIfNull(automap);
        var stride = automap.Width * 4;
        var flipped = new byte[automap.Rgba.Length];
        for (var row = 0; row < automap.Height; row++)
        {
            Buffer.BlockCopy(automap.Rgba, row * stride, flipped, (automap.Height - 1 - row) * stride, stride);
        }

        return flipped;
    }

    /// <summary>The start markers (see the type remarks), in placement order.</summary>
    /// <param name="placements">The level's placement list, or null when it does not read.</param>
    /// <param name="start">The start the level's scene opens at.</param>
    /// <returns>The markers.</returns>
    public static IReadOnlyList<MapMarker> Starts(BosPlacementList? placements, BosLevelWorldStart start)
    {
        var markers = new List<MapMarker>();
        foreach (var placement in placements?.Entries ?? [])
        {
            if (placement.Kind != BosPlacementKind.Special ||
                !string.Equals(placement.Name, BosLevelWorldSceneBuilder.PlayerName, StringComparison.Ordinal) ||
                !float.IsFinite(placement.X) || !float.IsFinite(placement.Y))
            {
                continue;
            }

            var opening = (start.Kind is BosLevelWorldStartKind.DefaultPlayer or BosLevelWorldStartKind.FirstPlayer) &&
                          start.Placement == placement.Index;
            markers.Add(new MapMarker(StartElement(placement.Index), BosLevelWorldFrame.ToMap(placement.X, placement.Y),
                Label(placement), opening ? OpeningStartCategory : OtherStartCategory,
                BosLevelWorldFrame.MapHeading(placement.Angle)));
        }

        return markers;
    }

    /// <summary>The identity of the start marker of a placement.</summary>
    /// <param name="placementIndex">The placement's index in its list.</param>
    /// <returns>The identity.</returns>
    public static ulong StartElement(int placementIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(placementIndex);
        return StartFamily | (uint)placementIndex;
    }

    /// <summary>The placement index a start marker's identity carries, or false for any other identity.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="placementIndex">The index on success.</param>
    /// <returns>True for a start marker identity.</returns>
    public static bool TryDecodeStart(ulong elementId, out int placementIndex)
    {
        placementIndex = -1;
        var ordinal = elementId & OrdinalMask;
        if ((elementId & ~OrdinalMask) != StartFamily || ordinal > int.MaxValue)
        {
            return false;
        }

        placementIndex = (int)ordinal;
        return true;
    }

    /// <summary>A start's label: <c>Player1</c>, and the level its <c>from</c> property names.</summary>
    private static string Label(BosPlacement placement)
    {
        foreach (var property in placement.Properties)
        {
            if (property.StartsWith("from=", StringComparison.Ordinal) && property.Length > 5)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"{BosLevelWorldSceneBuilder.PlayerName} from {property[5..]}");
            }
        }

        return BosLevelWorldSceneBuilder.PlayerName;
    }

    /// <summary>The automap's rectangle widened to hold every marker.</summary>
    private static MapRectangle Bounds(MapRectangle automap, IReadOnlyList<MapMarker> markers)
    {
        double left = automap.X, top = automap.Y, right = automap.X + automap.Width, bottom = automap.Y + automap.Height;
        foreach (var marker in markers)
        {
            left = Math.Min(left, marker.Position.X);
            top = Math.Min(top, marker.Position.Y);
            right = Math.Max(right, marker.Position.X);
            bottom = Math.Max(bottom, marker.Position.Y);
        }

        return new MapRectangle(left, top, right - left, bottom - top);
    }

    /// <summary>A straight-alpha swatch at the World tab's category lightness and chroma.</summary>
    private static Vector4 Swatch(double hue)
    {
        var argb = FormatRegistry.OklchToArgb(0.72, 0.22, hue);
        return new Vector4(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, 1f);
    }
}
