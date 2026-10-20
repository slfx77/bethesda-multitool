using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Imaging;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Builds a level's collision layer (BoS level plan, slice S7): the ground patches (spec 12) as height-field meshes, one
///     ground document the composition places once at identity (<see cref="BosLevelSceneComposition" />), whose root is
///     the one member of the default-off <c>scene.collision</c> layer set.
/// </summary>
/// <remarks>
///     <para>
///         The surface is the point query's (<see cref="BosGroundQuery" />, read from SLUS_205.39 0x001A92A8): a record
///         answers, over the whole cell [4 i, 4 i + 4) x [4 j, 4 j + 4) of its local frame (the query's floor(u x 0.25),
///         so the cell's centre is 4 i + 2), the height (sample &gt;&gt; 4) + base, and nothing between cells. Each sample
///         is therefore a flat square at its height: a TERRACED height field, which is the query's answer at every point of
///         the record, not a surface interpolated between samples. (Measured, slice S7 scripts/census_ground.py: an
///         interpolated field with its vertices at the sample centres 4 i + 2 puts 17,355 to 17,372 of the 33,645 PS2
///         placements within 0.5 of their stored z, against the query's 17,774; the terraced field reproduces the query's
///         answer at all but 7 placements, which the drawn extent explains, <see cref="BosLevelSceneFormat.GroundExtentRuleId" />.)
///     </para>
///     <para>
///         Document: node 0, <c>collision</c>, the root; under it, in record order, one node per drawn record
///         (<c>ground:&lt;index&gt;</c>) placing its patch's mesh with <see cref="RecordMatrix" />, the exact inverse of
///         the query's local frame: the stored cosine and sine applied as stored (18 retail records are more than 1% off a
///         unit vector) and a mirrored record (flag bit 0) keeping its negative determinant (every material is
///         double-sided). One mesh per distinct patch (<c>patch:&lt;offset&gt;</c>, built once, shared by every record
///         placing it: 69,938 PS2 records over 4,359 patches), in the patch's local frame: each terraced rectangle
///         (<see cref="Terraces" />) a quad at its height without the base, four vertices and two triangles wound
///         counter-clockwise seen from +Z, flat normals; one primitive and one shared material per sample class
///         (<see cref="BosLevelSceneGroundClass" />: walkable, obstruction (bit 0), floor-search skip (bit 1)), every
///         class drawn at its height because the query answers all three alike. No riser joins two terraces: the layer is
///         the query's surface, which has none.
///     </para>
///     <para>
///         Presentation (assets preview rework B0b, design v2 section 8.2): the game never draws these terraces, so how
///         the layer looks is a viewer choice, made to keep the floor in sight and the layer in front of it. Every
///         class material is MASK at <see cref="OutlineCutoff" /> under a white base color over its class's generated
///         image (<see cref="OutlinePixels" />: <see cref="OutlineSize" /> x <see cref="OutlineSize" /> texels, a
///         one-texel border in the class color at alpha 255, the interior at alpha 0), sampled nearest with repeat
///         (<see cref="OutlineSampler" />) at UV = local (u, v) / 4, so every sample cell
///         [4 i, 4 i + 4) x [4 j, 4 j + 4) shows one outline with the floor inside it, however many cells its rectangle
///         merges. Its only render state is <see cref="OutlineRenderState" />, a view-depth offset: a perspective view
///         tests the forward view distance d as <see cref="ViewDepthScale" /> x d - <see cref="ViewDepthPull" />, an
///         orthographic one adds <see cref="OrthographicDepthOffset" /> to the normalized depth, so an outline stays in
///         front of a floor that lies within about two units of it (and 0.1% of the view distance). The rule is the
///         census's (<see cref="BosLevelSceneGroundDepthCensus" />, package B0a,
///         TestOutput/bos-collision-depth-census-20261019): pooled over PS2 BAR, PS2 T_GAZ and Xbox BAR, 49.2% of the
///         25,085 terraces with a surface within 64 units lie within 0.5 of it and 15.8% from 0.5 to 2, too spread for
///         opaque terraces with a small pull (rule P1 needs at least 90% and at most 2%), so rule P2, whose pull is
///         min(2, the smallest power of two at least the 99th percentile of |d| below 2, 1.80) = 2. The images are
///         encoded once per process, and every read, an inspection read included, binds the same bytes: no source pixel
///         goes into them.
///     </para>
///     <para>
///         Not drawn, with the reason: a record whose flag bit 1 is set (the query skips it; none on disk), whose patch is
///         empty (135 PS2 records over 70 patches), whose cosine and sine are both 0 (none), or whose patch mesh would pass
///         the level's vertex budget (<see cref="BosLevelSceneFormat.MaximumVertices" />, charged once per built patch after
///         the world and the objects, as slice S9 charges a document). Retail (slice S7 scripts/census_terrace.py): PS2
///         69,803 drawn records, 4,289 built patches, 538,598 rectangles (337,197 walkable, 187,685 obstruction, 13,716
///         bit 1), 2,154,392 vertices and 1,077,196 triangles over 54 levels, at most 160,232 vertices (CRTR_2) and
///         3,066 composer rows (LAB_2B) in one level, as slice S7 counted them (B0b's outline images and sampler add at
///         most 4 rows); Xbox 66,953 records, 4,198 patches, 2,103,176 vertices over 53 levels. With the world, objects
///         and actors a level keeps at most 0.715 vertex per four level-clump bytes (PS2 BRDG_2; Xbox 0.605), inside
///         the bound the memory pre-pass charges (<see cref="BosLevelSceneMemory" />).
///     </para>
/// </remarks>
internal static class BosLevelSceneGround
{
    /// <summary>The root node's name: the member of <c>scene.collision</c>.</summary>
    public const string RootNodeName = "collision";

    /// <summary>The walkable samples' material and primitive name.</summary>
    public const string WalkableMaterialName = "ground";

    /// <summary>The obstruction samples' material and primitive name.</summary>
    public const string ObstructionMaterialName = "ground-obstruction";

    /// <summary>The floor-search-skip samples' material and primitive name.</summary>
    public const string FloorSearchSkipMaterialName = "ground-bit1";

    /// <summary>The sample classes, in <see cref="BosLevelSceneGroundClass" /> order.</summary>
    public const int ClassCount = 3;

    /// <summary>
    ///     The reach past a rectangle below which a footprint counts as inside it (world units): a rotated frame's corners
    ///     are irrational, so a footprint that touches its rectangle can miss it by rounding alone.
    /// </summary>
    public const double ExtentTolerance = 1e-6;

    /// <summary>The side of a class's outline image in texels (<see cref="OutlinePixels" />).</summary>
    public const int OutlineSize = 16;

    /// <summary>
    ///     The class materials' MASK cutoff: the outline border's alpha 255 passes it, the interior's 0 does not.
    /// </summary>
    public const float OutlineCutoff = 0.5f;

    /// <summary>
    ///     The view-depth offset's perspective scale A = 1 - 2^-10, exact in float32: an outline is depth-tested as if
    ///     0.1% of its view distance nearer.
    /// </summary>
    public const double ViewDepthScale = 0.9990234375;

    /// <summary>
    ///     The view-depth offset's pull p in world units (its perspective term is -p): census B0a's rule P2, min(2, the
    ///     smallest power of two at least the 99th percentile of |d| below 2, 1.80 pooled).
    /// </summary>
    public const double ViewDepthPull = 2;

    /// <summary>The view-depth offset's orthographic term: -2^-16 of the normalized depth, exact in float32.</summary>
    public const double OrthographicDepthOffset = -0.0000152587890625;

    /// <summary>The material names, in <see cref="BosLevelSceneGroundClass" /> order.</summary>
    private static readonly string[] ClassNames =
        [WalkableMaterialName, ObstructionMaterialName, FloorSearchSkipMaterialName];

    /// <summary>
    ///     The outline colors (a presentation choice, not a format fact), in <see cref="BosLevelSceneGroundClass" />
    ///     order, as sRGB bytes: the IEC 61966-2-1 encoding, rounded half up, of the linear colors (0.35, 0.8, 0.45),
    ///     (0.85, 0.3, 0.25) and (0.95, 0.75, 0.2) the layer was drawn in before its outlines, so each class keeps its
    ///     color.
    /// </summary>
    private static readonly (byte Red, byte Green, byte Blue)[] OutlineColors =
    [
        (160, 231, 179),
        (237, 149, 137),
        (249, 225, 124)
    ];

    /// <summary>Each class's outline image as a PNG (color type 6), encoded once, in class order.</summary>
    private static readonly byte[][] OutlinePngs =
    [
        .. Enumerable.Range(0, ClassCount).Select(static sampleClass => TruecolorPngEncoder.Encode(OutlineSize,
            OutlineSize, OutlinePixels((BosLevelSceneGroundClass)sampleClass), true))
    ];

    /// <summary>
    ///     The outline images' sampler: nearest in both directions, repeating, so each sample cell shows one whole
    ///     outline and no texel blends across its border.
    /// </summary>
    public static SceneSampler OutlineSampler { get; } = new(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat,
        SceneTextureFilter.Nearest, SceneTextureFilter.Nearest);

    /// <summary>
    ///     Every class material's only render state (see the type remarks): the view-depth offset
    ///     (<see cref="ViewDepthScale" />, -<see cref="ViewDepthPull" />, <see cref="OrthographicDepthOffset" />) and
    ///     nothing else, the presentation-only state the native renderer admits on an opaque or masked surface.
    /// </summary>
    public static SceneRenderState OutlineRenderState { get; } =
        new(viewDepthOffset: new SceneViewDepthOffset(ViewDepthScale, -ViewDepthPull, OrthographicDepthOffset));

    /// <summary>The name of a record's node.</summary>
    /// <param name="index">The record index.</param>
    /// <returns><c>ground:&lt;index&gt;</c>.</returns>
    public static string RecordName(int index)
    {
        return "ground:" + index.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The name of a patch's mesh.</summary>
    /// <param name="offset">The patch offset in the world section.</param>
    /// <returns><c>patch:&lt;offset&gt;</c>.</returns>
    public static string PatchName(int offset)
    {
        return "patch:" + offset.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The material and primitive name of a sample class.</summary>
    /// <param name="sampleClass">The class.</param>
    /// <returns>The name.</returns>
    public static string MaterialName(BosLevelSceneGroundClass sampleClass)
    {
        return ClassNames[(int)sampleClass];
    }

    /// <summary>The name of a class's outline image.</summary>
    /// <param name="sampleClass">The class.</param>
    /// <returns>The class's material name followed by <c>-outline</c>.</returns>
    public static string OutlineImageName(BosLevelSceneGroundClass sampleClass)
    {
        return MaterialName(sampleClass) + "-outline";
    }

    /// <summary>
    ///     A class's outline image as RGBA bytes, row by row (see the type remarks): <see cref="OutlineSize" /> x
    ///     <see cref="OutlineSize" /> texels, every one in the class's color, alpha 255 on the one-texel border (the
    ///     first and last rows and columns) and 0 inside. The interior keeps the color, so an output that ignores the
    ///     alpha shows the class's solid color, as the layer looked before its outlines.
    /// </summary>
    /// <param name="sampleClass">The class.</param>
    /// <returns>A new array of <see cref="OutlineSize" /> x <see cref="OutlineSize" /> x 4 bytes.</returns>
    public static byte[] OutlinePixels(BosLevelSceneGroundClass sampleClass)
    {
        const int last = OutlineSize - 1;
        var (red, green, blue) = OutlineColors[(int)sampleClass];
        var pixels = new byte[OutlineSize * OutlineSize * 4];
        for (var row = 0; row < OutlineSize; row++)
        {
            for (var column = 0; column < OutlineSize; column++)
            {
                var at = 4 * (row * OutlineSize + column);
                pixels[at] = red;
                pixels[at + 1] = green;
                pixels[at + 2] = blue;
                pixels[at + 3] = row is 0 or last || column is 0 or last ? byte.MaxValue : byte.MinValue;
            }
        }

        return pixels;
    }

    /// <summary>The class of a stored sample by its flag bits 0 and 1.</summary>
    /// <param name="sample">The stored s16 sample.</param>
    /// <returns>Obstruction when bit 0 is set, else floor-search skip when bit 1 is, else walkable.</returns>
    public static BosLevelSceneGroundClass ClassOf(short sample)
    {
        if ((sample & BosGroundQuery.ObstructionBit) != 0)
        {
            return BosLevelSceneGroundClass.Obstruction;
        }

        return (sample & BosGroundQuery.FloorSearchSkipBit) != 0
            ? BosLevelSceneGroundClass.FloorSearchSkip
            : BosLevelSceneGroundClass.Walkable;
    }

    /// <summary>
    ///     The terraced rectangles of a patch: scanning rows 0, 1, ... and in each row columns 0, 1, ..., an unused sample
    ///     starts a rectangle that extends right while the next sample is unused and has the same height and class, then
    ///     down while every sample of the next row's span is unused and has them; its samples are then used. Every sample
    ///     lies in exactly one rectangle.
    /// </summary>
    /// <param name="patch">The patch.</param>
    /// <returns>The rectangles, in creation order.</returns>
    public static List<BosLevelSceneGroundRectangle> Terraces(BosGroundPatch patch)
    {
        ArgumentNullException.ThrowIfNull(patch);
        var width = patch.Width;
        var height = patch.Height;
        var count = width * height;
        var heights = new int[count];
        var classes = new BosLevelSceneGroundClass[count];
        var span = patch.Samples.Span;
        for (var k = 0; k < count; k++)
        {
            var sample = BinaryPrimitives.ReadInt16LittleEndian(span[(2 * k)..]);
            heights[k] = BosGroundQuery.SampleHeight(sample);
            classes[k] = ClassOf(sample);
        }

        var used = new bool[count];
        var rectangles = new List<BosLevelSceneGroundRectangle>();
        for (var row = 0; row < height; row++)
        {
            var column = 0;
            while (column < width)
            {
                if (used[row * width + column])
                {
                    column++;
                    continue;
                }

                var rectangle = Grow(used, heights, classes, width, height, column, row);
                rectangles.Add(rectangle);
                column = rectangle.Column1 + 1;
            }
        }

        return rectangles;
    }

    /// <summary>
    ///     A record's node transform, the exact inverse of the query's local frame as a row-vector matrix: local (u, v, h)
    ///     maps to (ox, oy, base) + (A (u, v), h), with c, s the stored cosine and sine over 32767, d = c^2 + s^2, A = [[c,
    ///     -s], [s, c]] / d (flag bit 0 clear: the query's u = dx c + dy s, v = -dx s + dy c) or [[c, s], [s, -c]] / d
    ///     (bit 0 set: v = dx s - dy c), a reflection with determinant -1 / d.
    /// </summary>
    /// <param name="record">The record (its cosine and sine not both 0).</param>
    /// <returns>The transform from the patch mesh's local frame into the ground document.</returns>
    public static Matrix4x4 RecordMatrix(BosGroundRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var (a11, a12, a21, a22) = Inverse(record);
        return new Matrix4x4(
            (float)a11, (float)a21, 0f, 0f,
            (float)a12, (float)a22, 0f, 0f,
            0f, 0f, 1f, 0f,
            record.OriginX, record.OriginY, record.BaseHeight, 1f);
    }

    /// <summary>
    ///     A local point of a record mapped to the world in double: (ox, oy) + A (u, v) (<see cref="RecordMatrix" />).
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="u">Local u.</param>
    /// <param name="v">Local v.</param>
    /// <returns>World x and y.</returns>
    public static (double X, double Y) ToWorld(BosGroundRecord record, double u, double v)
    {
        ArgumentNullException.ThrowIfNull(record);
        var (a11, a12, a21, a22) = Inverse(record);
        return (record.OriginX + a11 * u + a12 * v, record.OriginY + a21 * u + a22 * v);
    }

    /// <summary>Builds the collision layer of one level (see the type remarks).</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="levelVertices">The vertices the world and the objects already hold (the budget's running total).</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The ground document and what went into it.</returns>
    public static BosLevelSceneGroundResult Build(BosLevelSceneInputs inputs, long levelVertices,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var ground = inputs.Level.World.Ground;
        var lists = new int[ground.Records.Count];
        foreach (var list in ground.CellLists)
        {
            foreach (var index in list)
            {
                lists[index]++;
            }
        }

        var state = new BuildState(levelVertices);
        state.Nodes.Add(new SceneNode(RootNodeName, Matrix4x4.Identity));
        var records = new List<BosLevelSceneGroundRecord>(ground.Records.Count);
        foreach (var record in ground.Records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            records.Add(Place(state, ground.PatchAt(record.PatchOffset), record, lists[record.Index],
                cancellationToken));
        }

        var patches = ground.Patches.Select(state.Outcome).ToList();
        ModelDocument? document = null;
        if (state.RootChildren.Count > 0)
        {
            state.Nodes[0] = new SceneNode(RootNodeName, Matrix4x4.Identity, state.RootChildren)
            {
                Role = SceneNodeRole.Transform
            };
            document = new ModelDocument(BosLevelSceneFormat.GroundFormatId, RootNodeName,
                [new SceneDefinition(RootNodeName, [0])], state.Nodes, state.Meshes, state.Materials, state.Images,
                [OutlineSampler], units: BosLevelSceneUnits.Units, sourceBasis: BosLevelSceneUnits.Basis);
        }

        return new BosLevelSceneGroundResult
        {
            Document = document,
            Records = records,
            Patches = patches,
            Materials = state.MaterialClasses,
            Vertices = state.Vertices
        };
    }

    /// <summary>One record: its node, or why it has none.</summary>
    private static BosLevelSceneGroundRecord Place(BuildState state, BosGroundPatch patch, BosGroundRecord record,
        int lists, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.InvariantCulture;
        var c = record.Cosine / BosElementRotation.TrigScale;
        var s = record.Sine / BosElementRotation.TrigScale;
        var squared = c * c + s * s;
        var degenerate = record.Cosine == 0 && record.Sine == 0;
        var sign = (record.Flags & BosGroundRecord.MirroredFlag) != 0 ? -1 : 1;
        var determinant = degenerate ? 0 : sign / squared;
        BosLevelSceneGroundRecordKind? refused = null;
        string? reason = null;
        if ((record.Flags & BosGroundRecord.DisabledFlag) != 0)
        {
            refused = BosLevelSceneGroundRecordKind.Disabled;
            reason = "flag bit 1 is set: the point query skips the record";
        }
        else if (patch.Width == 0 || patch.Height == 0)
        {
            refused = BosLevelSceneGroundRecordKind.EmptyPatch;
            reason = string.Create(culture,
                $"its patch at {patch.Offset} holds no sample ({patch.Width} x {patch.Height})");
        }
        else if (degenerate)
        {
            refused = BosLevelSceneGroundRecordKind.DegenerateFrame;
            reason = "its cosine and sine are both 0: the local frame has no inverse";
        }

        var built = refused is null ? state.Patch(patch, cancellationToken) : null;
        if (built is { Mesh: null })
        {
            refused = BosLevelSceneGroundRecordKind.OverBudget;
            reason = built.Problem;
        }

        if (refused is { } kind)
        {
            return new BosLevelSceneGroundRecord
            {
                Record = record,
                Kind = kind,
                Lists = lists,
                Determinant = determinant,
                FrameScale = Math.Sqrt(squared),
                Reason = reason
            };
        }

        built!.DrawnBy++;
        var node = state.Nodes.Count;
        state.Nodes.Add(new SceneNode(RecordName(record.Index), RecordMatrix(record), meshIndex: built.Mesh)
        {
            Role = SceneNodeRole.Transform
        });
        state.RootChildren.Add(node);
        var (extent, outside) = Extent(record, patch, cancellationToken);
        return new BosLevelSceneGroundRecord
        {
            Record = record,
            Kind = BosLevelSceneGroundRecordKind.Drawn,
            Node = node,
            Lists = lists,
            Determinant = determinant,
            FrameScale = Math.Sqrt(squared),
            ExtentPastRectangle = extent,
            SamplesOutsideRectangle = outside
        };
    }

    /// <summary>
    ///     How far the patch's footprint reaches past the record's rectangle, and how many sample-cell centres map outside
    ///     it (the query never answers there through this record).
    /// </summary>
    private static (double Extent, int Outside) Extent(BosGroundRecord record, BosGroundPatch patch,
        CancellationToken cancellationToken)
    {
        const int size = BosGroundQuery.SampleSize;
        double u0 = (long)size * patch.X0;
        double u1 = (long)size * ((long)patch.X0 + patch.Width);
        double v0 = (long)size * patch.Y0;
        double v1 = (long)size * ((long)patch.Y0 + patch.Height);
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var (u, v) in new[] { (u0, v0), (u1, v0), (u1, v1), (u0, v1) })
        {
            var (x, y) = ToWorld(record, u, v);
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        var extent = Math.Max(Math.Max(record.X0 - minX, record.Y0 - minY),
            Math.Max(maxX - record.X1, maxY - record.Y1));
        if (!(extent > ExtentTolerance))
        {
            return (0, 0);
        }

        var outside = 0;
        for (var row = 0; row < patch.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var column = 0; column < patch.Width; column++)
            {
                var (x, y) = ToWorld(record, (long)size * ((long)patch.X0 + column) + size / 2.0,
                    (long)size * ((long)patch.Y0 + row) + size / 2.0);
                if (!(record.X0 <= x && x <= record.X1 && record.Y0 <= y && y <= record.Y1))
                {
                    outside++;
                }
            }
        }

        return (extent, outside);
    }

    /// <summary>
    ///     The rectangle an unused sample starts (see <see cref="Terraces" />): right while the next sample matches, then down
    ///     while the next row's span does; its samples are marked used.
    /// </summary>
    private static BosLevelSceneGroundRectangle Grow(bool[] used, int[] heights, BosLevelSceneGroundClass[] classes,
        int width, int height, int column, int row)
    {
        var at = row * width + column;
        var end = column;
        while (end + 1 < width && Matches(used, heights, classes, at, row * width + end + 1))
        {
            end++;
        }

        var bottom = row;
        while (bottom + 1 < height && RowMatches(used, heights, classes, at, (bottom + 1) * width, column, end))
        {
            bottom++;
        }

        for (var r = row; r <= bottom; r++)
        {
            Array.Fill(used, true, r * width + column, end - column + 1);
        }

        return new BosLevelSceneGroundRectangle(column, row, end, bottom, heights[at], classes[at]);
    }

    /// <summary>
    ///     Whether sample <paramref name="other" /> is unused and shares sample <paramref name="key" />'s height and
    ///     class.
    /// </summary>
    private static bool Matches(bool[] used, int[] heights, BosLevelSceneGroundClass[] classes, int key, int other)
    {
        return !used[other] && heights[other] == heights[key] && classes[other] == classes[key];
    }

    /// <summary>
    ///     Whether every sample of a row's span <paramref name="first" /> to <paramref name="last" /> matches
    ///     <paramref name="key" />.
    /// </summary>
    private static bool RowMatches(bool[] used, int[] heights, BosLevelSceneGroundClass[] classes, int key,
        int rowStart, int first, int last)
    {
        for (var column = first; column <= last; column++)
        {
            if (!Matches(used, heights, classes, key, rowStart + column))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The 2 x 2 map from local (u, v) to (dx, dy) (see <see cref="RecordMatrix" />).</summary>
    private static (double A11, double A12, double A21, double A22) Inverse(BosGroundRecord record)
    {
        if (record.Cosine == 0 && record.Sine == 0)
        {
            throw new ArgumentException("The record's cosine and sine are both 0: its frame has no inverse.",
                nameof(record));
        }

        var c = record.Cosine / BosElementRotation.TrigScale;
        var s = record.Sine / BosElementRotation.TrigScale;
        var squared = c * c + s * s;
        return (record.Flags & BosGroundRecord.MirroredFlag) == 0
            ? (c / squared, -s / squared, s / squared, c / squared)
            : (c / squared, s / squared, s / squared, -c / squared);
    }

    /// <summary>A patch's mesh as it is being built, and how many drawn records place it.</summary>
    private sealed class PatchBuild
    {
        public int? Mesh { get; init; }

        public required int[] Rectangles { get; init; }

        public int Vertices { get; init; }

        public int Triangles { get; init; }

        public string? Problem { get; init; }

        public int DrawnBy { get; set; }
    }

    /// <summary>The collections one build fills and the shared rows it creates on first need.</summary>
    private sealed class BuildState(long levelVertices)
    {
        private readonly Dictionary<int, PatchBuild> _patches = new();
        private readonly int?[] _materials = new int?[ClassCount];

        public List<SceneNode> Nodes { get; } = [];

        public List<SceneMesh> Meshes { get; } = [];

        public List<SceneMaterial> Materials { get; } = [];

        public List<SceneImage> Images { get; } = [];

        public List<BosLevelSceneGroundClass> MaterialClasses { get; } = [];

        public List<int> RootChildren { get; } = [];

        /// <summary>The level's vertices so far, within <see cref="BosLevelSceneFormat.MaximumVertices" />.</summary>
        public long Vertices { get; private set; } = levelVertices;

        /// <summary>A patch's mesh, built and charged once; a mesh past the budget is not built and says why.</summary>
        public PatchBuild Patch(BosGroundPatch patch, CancellationToken cancellationToken)
        {
            if (_patches.TryGetValue(patch.Offset, out var known))
            {
                return known;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var rectangles = Terraces(patch);
            var byClass = new int[ClassCount];
            foreach (var rectangle in rectangles)
            {
                byClass[(int)rectangle.Class]++;
            }

            var vertices = 4 * rectangles.Count;
            PatchBuild build;
            if (Vertices + vertices > BosLevelSceneFormat.MaximumVertices)
            {
                build = new PatchBuild
                {
                    Rectangles = byClass,
                    Problem = string.Create(CultureInfo.InvariantCulture,
                        $"its patch mesh's {vertices} vertices would pass the level's " +
                        $"{BosLevelSceneFormat.MaximumVertices}-vertex budget ({Vertices} held)")
                };
            }
            else
            {
                Vertices += vertices;
                Meshes.Add(new SceneMesh(PatchName(patch.Offset), Primitives(patch, rectangles)));
                build = new PatchBuild
                {
                    Mesh = Meshes.Count - 1,
                    Rectangles = byClass,
                    Vertices = vertices,
                    Triangles = 2 * rectangles.Count
                };
            }

            _patches.Add(patch.Offset, build);
            return build;
        }

        /// <summary>A patch's outcome after every record has been placed.</summary>
        public BosLevelSceneGroundPatch Outcome(BosGroundPatch patch)
        {
            var samples = new int[ClassCount];
            var both = 0;
            int? lowest = null;
            int? highest = null;
            var span = patch.Samples.Span;
            for (var k = 0; k < patch.Width * patch.Height; k++)
            {
                var sample = BinaryPrimitives.ReadInt16LittleEndian(span[(2 * k)..]);
                samples[(int)ClassOf(sample)]++;
                if ((sample & (BosGroundQuery.ObstructionBit | BosGroundQuery.FloorSearchSkipBit)) ==
                    (BosGroundQuery.ObstructionBit | BosGroundQuery.FloorSearchSkipBit))
                {
                    both++;
                }

                var height = BosGroundQuery.SampleHeight(sample);
                lowest = lowest is { } low ? Math.Min(low, height) : height;
                highest = highest is { } high ? Math.Max(high, height) : height;
            }

            _patches.TryGetValue(patch.Offset, out var build);
            return new BosLevelSceneGroundPatch
            {
                Patch = patch,
                Mesh = build?.Mesh,
                Rectangles = build?.Rectangles ?? (patch.Width * patch.Height == 0
                    ? new int[ClassCount]
                    : Count(Terraces(patch))),
                Samples = samples,
                BothFlagBits = both,
                LowestHeight = lowest,
                HighestHeight = highest,
                Vertices = build?.Vertices ?? 0,
                Triangles = build?.Triangles ?? 0,
                DrawnBy = build?.DrawnBy ?? 0,
                Problem = build?.Problem
            };
        }

        /// <summary>One primitive per class present, in class order: four vertices and two triangles per rectangle.</summary>
        private List<ScenePrimitive> Primitives(BosGroundPatch patch, List<BosLevelSceneGroundRectangle> rectangles)
        {
            const int size = BosGroundQuery.SampleSize;
            var primitives = new List<ScenePrimitive>();
            for (var sampleClass = 0; sampleClass < ClassCount; sampleClass++)
            {
                var vertices = new List<SceneVertex>();
                var indices = new List<int>();
                foreach (var rectangle in rectangles)
                {
                    if ((int)rectangle.Class != sampleClass)
                    {
                        continue;
                    }

                    var u0 = (float)((long)size * ((long)patch.X0 + rectangle.Column0));
                    var u1 = (float)((long)size * ((long)patch.X0 + rectangle.Column1 + 1));
                    var v0 = (float)((long)size * ((long)patch.Y0 + rectangle.Row0));
                    var v1 = (float)((long)size * ((long)patch.Y0 + rectangle.Row1 + 1));
                    var z = (float)rectangle.Height;
                    var first = vertices.Count;
                    vertices.Add(Corner(u0, v0, z));
                    vertices.Add(Corner(u1, v0, z));
                    vertices.Add(Corner(u1, v1, z));
                    vertices.Add(Corner(u0, v1, z));
                    indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
                }

                if (vertices.Count == 0)
                {
                    continue;
                }

                var name = MaterialName((BosLevelSceneGroundClass)sampleClass);
                primitives.Add(new ScenePrimitive(name, vertices, indices,
                    MaterialIndex((BosLevelSceneGroundClass)sampleClass), normalMode: SceneNormalMode.Flat)
                {
                    NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
                });
            }

            return primitives;
        }

        /// <summary>The shared material of a class and its outline image, created together on first need.</summary>
        private int MaterialIndex(BosLevelSceneGroundClass sampleClass)
        {
            if (_materials[(int)sampleClass] is not { } index)
            {
                Images.Add(new SceneImage(OutlineImageName(sampleClass), OutlinePngs[(int)sampleClass]));
                Materials.Add(Material(sampleClass, Images.Count - 1));
                MaterialClasses.Add(sampleClass);
                index = Materials.Count - 1;
                _materials[(int)sampleClass] = index;
            }

            return index;
        }

        /// <summary>
        ///     A class's material (see the type remarks): double-sided and lit (metallic 0, roughness 1), MASK at
        ///     <see cref="OutlineCutoff" /> under a white base color over its outline image through the document's one
        ///     sampler, with <see cref="OutlineRenderState" /> as its only render state.
        /// </summary>
        private static SceneMaterial Material(BosLevelSceneGroundClass sampleClass, int image)
        {
            return new SceneMaterial(MaterialName(sampleClass), Vector4.One, new SceneTextureBinding(image, 0),
                SceneAlphaMode.Mask, OutlineCutoff, doubleSided: true, unlit: false)
            {
                LightingModel = SceneLightingModel.MetallicRoughness,
                MetallicFactor = 0f,
                RoughnessFactor = 1f,
                RenderState = OutlineRenderState
            };
        }

        /// <summary>
        ///     A terrace corner at local (u, v, z): the flat +Z normal, white, and UV = (u, v) / 4, one outline repeat
        ///     per sample cell.
        /// </summary>
        private static SceneVertex Corner(float u, float v, float z)
        {
            const float sampleSize = BosGroundQuery.SampleSize;
            return new SceneVertex(new Vector3(u, v, z), Vector3.UnitZ, Vector4.One,
                new Vector2(u / sampleSize, v / sampleSize));
        }

        private static int[] Count(List<BosLevelSceneGroundRectangle> rectangles)
        {
            var byClass = new int[ClassCount];
            foreach (var rectangle in rectangles)
            {
                byClass[(int)rectangle.Class]++;
            }

            return byClass;
        }
    }
}
