using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Redguard;

/// <summary>
///     The Redguard <c>.3DC</c> source census and its classifications (cut-1c plan section 4, "Coverage"). The element
///     list comes from the file's own header counts (+8 planes, +16 frames), its frame-table width and the tiling of its
///     declared byte areas, independently of what the reader builds: <c>header</c>, <c>frame-block</c> (the six-dword
///     preamble), <c>frame-table</c>, <c>frame-table:fourth-dwords</c> on a four-dword table, one <c>plane:{k}</c> per
///     plane, per frame <c>frame:{i}:points</c>, <c>frame:{i}:normals</c> and <c>frame:{i}:plane-data</c>, and
///     <c>cell-index</c> when the tiling leaves the one declared region (the face query's cell index, C5). No element is
///     Dropped.
/// </summary>
/// <remarks>
///     Classifications: the header, the frame table (its three offsets per frame) and every frame's point block are
///     Typed (frame 0 is the base geometry, later blocks the morph targets, or for a still its one frame; when a point
///     reaches no vertex, every point block's classification says so and names the
///     <c>bmt.redguard.3dc.unreferenced-points</c> row that keeps their stored values, <see cref="UnreferencedPointsReason" />);
///     a plane is Typed unless it yields no triangle (none on retail), then NativeOnly with the <c>.3D</c> reason; every
///     normal block is Typed (decoded, R3; the morphing document's primitives are Flat, decision D4, and a still lights
///     with its frame's normals); a plane-data block is Typed when the recovered UV words reproduce some textured plane
///     on it (R5), else NativeOnly; the preamble, the stale fourth frame-table dword (C4) and the cell index are
///     NativeOnly, carried by the <c>bmt.redguard.3dc.*</c> rows. The largest retail file (228 frames, 881 planes at
///     most) stays far below <see cref="ModelSourceCoverage.MaximumElements" />.
/// </remarks>
internal static class Redguard3DcModelCoverage
{
    /// <summary>The header element.</summary>
    public const string HeaderElement = "header";

    /// <summary>The frame-block (preamble) element.</summary>
    public const string FrameBlockElement = "frame-block";

    /// <summary>The frame-table element.</summary>
    public const string FrameTableElement = "frame-table";

    /// <summary>The fourth frame-table dwords of a four-dword table.</summary>
    public const string FourthDwordsElement = "frame-table:fourth-dwords";

    /// <summary>The cell index: the one region the tiling leaves (C5; the "unaccounted" region until RG-3DC).</summary>
    public const string CellIndexElement = "cell-index";

    /// <summary>The element kind of the header.</summary>
    public const string HeaderKind = "redguard.3dc.header";

    /// <summary>The element kind of the preamble.</summary>
    public const string FrameBlockKind = "redguard.3dc.frame-block";

    /// <summary>The element kind of the frame table.</summary>
    public const string FrameTableKind = "redguard.3dc.frame-table";

    /// <summary>The element kind of the fourth frame-table dwords.</summary>
    public const string FourthDwordsKind = "redguard.3dc.frame-table-fourth-dwords";

    /// <summary>The element kind of a plane.</summary>
    public const string PlaneKind = "redguard.3dc.plane";

    /// <summary>The element kind of a frame's point block.</summary>
    public const string FramePointsKind = "redguard.3dc.frame-points";

    /// <summary>The element kind of a frame's normal block.</summary>
    public const string FrameNormalsKind = "redguard.3dc.frame-normals";

    /// <summary>The element kind of a frame's plane-data block.</summary>
    public const string FramePlaneDataKind = "redguard.3dc.frame-plane-data";

    /// <summary>The element kind of the cell index.</summary>
    public const string CellIndexKind = "redguard.3dc.cell-index";

    /// <summary>The reason of the preamble.</summary>
    public const string FrameBlockReason =
        "the frame-block preamble (C1: table offset, plane-list length, cell-index length, flags, key frame, the " +
        "largest delta, the compressed byte and the delta shift; dword 5's low word undecoded); kept in " +
        "bmt.redguard.3dc.preamble";

    /// <summary>The reason of the fourth frame-table dwords.</summary>
    public const string FourthDwordsReason =
        "stale (C4): no reader RG.EXE runs on a .3DC reads a wide record's fourth dword, and 0x36D130 never writes it; " +
        "kept in bmt.redguard.3dc.frames";

    /// <summary>The reason of a wide file's normal block.</summary>
    public const string WideNormalsReason =
        "decoded per-pose plane normals (R3: int32 triples verbatim); the morphing document's primitives are Flat " +
        "(decision D4) and a still lights with its frame's normals rescaled to unit length";

    /// <summary>The reason of a narrow file's normal block.</summary>
    public const string NarrowNormalsReason =
        "decoded per-pose plane normals (R3: one u32 a plane of three sign-extended 10-bit fields, x bits 20..29); the " +
        "morphing document's primitives are Flat (decision D4) and a still lights with its frame's normals rescaled to " +
        "unit length";

    /// <summary>The reason of a frame's plane-data block no recovered word reproduces.</summary>
    public const string PlaneDataReason =
        "the frame's u and v gradients (R3), which the recovered UV words reproduce on none of its textured planes; kept " +
        "in bmt.redguard.3dc.frames";

    /// <summary>The reason of the cell index.</summary>
    public const string CellIndexReason =
        "the face query's cell index (C5, header +0x1C), decoded in bmt.redguard.3dc.cell-index; never drawn";

    /// <summary>The reason of a plane-data block the recovered words reproduce (R5).</summary>
    public static string PlaneDataTypedReason(int reproduced, int valid)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"the frame's u and v gradients (R3), reproduced by the recovered UV words on {reproduced} of {valid} " +
            $"textured planes with a basis; they give the UVs (R6)");
    }

    /// <summary>
    ///     The reason every Typed point block carries when <paramref name="count" /> points reach no vertex (slice-6 review
    ///     finding 2): their stored values are in no vertex or morph target, only in the unreferenced-points row.
    /// </summary>
    public static string UnreferencedPointsReason(int count)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"typed for the points a primitive vertex names (the keyframe block as vertex positions, a later block as " +
            $"morph targets); the {count} point(s) no vertex names (no plane corner, or only planes that yield no " +
            $"triangle) are kept with their stored values in {Redguard3DcModelNativeState.UnreferencedPointsKind}");
    }

    /// <summary>The elements besides the planes and the frames: header, preamble, table, fourth dwords, cell index.</summary>
    public const int FixedElements = 5;

    /// <summary>The elements per frame: points, normals, plane data.</summary>
    public const int ElementsPerFrame = 3;

    /// <summary>The element identity of frame <paramref name="frame" />'s point block.</summary>
    public static string FramePointsElement(int frame)
    {
        return string.Create(CultureInfo.InvariantCulture, $"frame:{frame}:points");
    }

    /// <summary>The element identity of frame <paramref name="frame" />'s normal block.</summary>
    public static string FrameNormalsElement(int frame)
    {
        return string.Create(CultureInfo.InvariantCulture, $"frame:{frame}:normals");
    }

    /// <summary>The element identity of frame <paramref name="frame" />'s plane-data block.</summary>
    public static string FramePlaneDataElement(int frame)
    {
        return string.Create(CultureInfo.InvariantCulture, $"frame:{frame}:plane-data");
    }

    /// <summary>
    ///     The independent census of a file: <paramref name="bytes" /> is the whole file (its header supplies the plane
    ///     and frame counts, its frame table the record width), <paramref name="tiling" /> the tiling of its declared
    ///     areas, whose one gap is the cell index.
    /// </summary>
    public static IReadOnlyList<ModelSourceElement> Census(ReadOnlySpan<byte> bytes, ByteAreaTiling tiling)
    {
        ArgumentNullException.ThrowIfNull(tiling);
        var planeCount = Math.Max(BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]), 0);
        var frameCount = Math.Max(BinaryPrimitives.ReadInt32LittleEndian(bytes[16..]), 0);
        var frameBlock = BinaryPrimitives.ReadInt32LittleEndian(bytes[20..]);
        var table = BinaryPrimitives.ReadInt32LittleEndian(bytes[frameBlock..]);
        var planeList = BinaryPrimitives.ReadInt32LittleEndian(bytes[60..]);
        var recordDwords = frameCount == 0 ? 0 : (planeList - table) / (4 * frameCount);
        var elements = new List<ModelSourceElement>(FixedElements + planeCount + ElementsPerFrame * frameCount)
        {
            new(HeaderElement, HeaderKind),
            new(FrameBlockElement, FrameBlockKind),
            new(FrameTableElement, FrameTableKind)
        };
        if (recordDwords == 4)
        {
            elements.Add(new ModelSourceElement(FourthDwordsElement, FourthDwordsKind));
        }

        for (var k = 0; k < planeCount; k++)
        {
            elements.Add(new ModelSourceElement(XnGineModelCoverage.PlaneElement(k), PlaneKind));
        }

        for (var frame = 0; frame < frameCount; frame++)
        {
            elements.Add(new ModelSourceElement(FramePointsElement(frame), FramePointsKind));
            elements.Add(new ModelSourceElement(FrameNormalsElement(frame), FrameNormalsKind));
            elements.Add(new ModelSourceElement(FramePlaneDataElement(frame), FramePlaneDataKind));
        }

        if (tiling.Gaps.Count > 0)
        {
            elements.Add(new ModelSourceElement(CellIndexElement, CellIndexKind));
        }

        return elements;
    }

    /// <summary>
    ///     Classifies every element of <paramref name="census" />: a plane by <paramref name="planes" /> (one entry per
    ///     plane), a normal block by the frame width, a plane-data block by the recovered words' reproduction on its frame
    ///     (<paramref name="words" />), a point block with <see cref="UnreferencedPointsReason" /> when
    ///     <paramref name="unreferencedPoints" /> is positive, everything else by its kind (see the type remarks).
    /// </summary>
    /// <exception cref="InvalidDataException">The census names a plane the triangulation does not describe.</exception>
    public static IReadOnlyList<ModelSourceClassification> Classify(IReadOnlyList<ModelSourceElement> census,
        IReadOnlyList<XnGineTriangulatedPlane> planes, Redguard3DcFile file, Redguard3DcUvWords words,
        int unreferencedPoints)
    {
        ArgumentNullException.ThrowIfNull(census);
        ArgumentNullException.ThrowIfNull(planes);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(words);
        var rows = new List<ModelSourceClassification>(census.Count);
        var ordinal = 0;
        var planeDataFrame = 0;
        var pointsReason = unreferencedPoints > 0 ? UnreferencedPointsReason(unreferencedPoints) : null;
        foreach (var element in census)
        {
            rows.Add(element.Kind switch
            {
                HeaderKind or FrameTableKind => new ModelSourceClassification(element.Identity,
                    ModelSourceCoverageKind.Typed),
                FramePointsKind => new ModelSourceClassification(element.Identity, ModelSourceCoverageKind.Typed,
                    pointsReason),
                FrameBlockKind => NativeOnly(element, FrameBlockReason),
                FourthDwordsKind => NativeOnly(element, FourthDwordsReason),
                FrameNormalsKind => new ModelSourceClassification(element.Identity, ModelSourceCoverageKind.Typed,
                    file.WideFrames ? WideNormalsReason : NarrowNormalsReason),
                FramePlaneDataKind => ClassifyPlaneData(element, words, planeDataFrame),
                PlaneKind => ClassifyPlane(element, ordinal < planes.Count ? planes[ordinal] : null),
                _ => NativeOnly(element, CellIndexReason)
            });
            if (element.Kind == PlaneKind)
            {
                ordinal++;
            }
            else if (element.Kind == FramePlaneDataKind)
            {
                planeDataFrame++;
            }
        }

        return rows;
    }

    /// <summary>
    ///     Builds the coverage of one file: its census and classifications (<paramref name="unreferencedPoints" />, the
    ///     count of points no primitive vertex names, only shapes the point blocks' reason; <paramref name="stillFrame" />
    ///     names the frame a still draws, recorded in the evidence).
    /// </summary>
    public static ModelSourceCoverage Build(AssetReference source, ReadOnlySpan<byte> bytes, ByteAreaTiling tiling,
        IReadOnlyList<XnGineTriangulatedPlane> planes, Redguard3DcFile file, Redguard3DcUvWords words,
        int unreferencedPoints, int? stillFrame, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var census = Census(bytes, tiling);
        var drawn = stillFrame is { } frame
            ? string.Create(CultureInfo.InvariantCulture, $"; frame {frame} drawn as a still")
            : string.Empty;
        var evidence = string.Create(CultureInfo.InvariantCulture,
            $"Redguard .3DC census: the 64-byte header, the frame-block preamble, the frame table (and its fourth dwords " +
            $"on a four-dword table), one element per plane of the header's plane count ({planes.Count}), three blocks " +
            $"per frame of the header's frame count, and the one region the tiling of the {tiling.Length}-byte file " +
            $"leaves ({tiling.Gaps.Count} range(s)), the face query's cell index{drawn}");
        return new ModelSourceCoverage(source, evidence, census, Classify(census, planes, file, words, unreferencedPoints),
            cancellationToken);
    }

    /// <summary>A plane-data block's classification: Typed when the recovered words reproduce a textured plane on it.</summary>
    private static ModelSourceClassification ClassifyPlaneData(ModelSourceElement element, Redguard3DcUvWords words,
        int frame)
    {
        var valid = frame < words.ValidByFrame.Count ? words.ValidByFrame[frame] : 0;
        var reproduced = frame < words.ReproducedByFrame.Count ? words.ReproducedByFrame[frame] : 0;
        return reproduced > 0
            ? new ModelSourceClassification(element.Identity, ModelSourceCoverageKind.Typed,
                PlaneDataTypedReason(reproduced, valid))
            : NativeOnly(element, PlaneDataReason);
    }

    /// <summary>A NativeOnly classification with its reason.</summary>
    private static ModelSourceClassification NativeOnly(ModelSourceElement element, string reason)
    {
        return new ModelSourceClassification(element.Identity, ModelSourceCoverageKind.NativeOnly, reason);
    }

    /// <summary>A plane's classification: Typed when it reaches the geometry, NativeOnly with its reason otherwise.</summary>
    private static ModelSourceClassification ClassifyPlane(ModelSourceElement element, XnGineTriangulatedPlane? plane)
    {
        if (plane is null)
        {
            throw new InvalidDataException($"The census names {element.Identity}, which the triangulation does not describe.");
        }

        return plane.IsOmitted
            ? NativeOnly(element, XnGineModelCoverage.ReasonFor(plane.Omission))
            : new ModelSourceClassification(element.Identity, ModelSourceCoverageKind.Typed);
    }
}
