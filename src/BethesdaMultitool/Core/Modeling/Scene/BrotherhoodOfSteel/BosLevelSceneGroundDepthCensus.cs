using System.Globalization;
using System.Numerics;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The collision-depth census (assets preview rework, design v2 section 8.1, package B0a): for every drawn terrace
///     rectangle of a composed level document's collision layer (<see cref="BosLevelSceneGround" />), how far the nearest
///     other surface lies above or below its center, so that the presentation which keeps the layer from z-fighting the
///     floor (section 8.2) is chosen from measurement. A headless measurement: it changes no drawing and no output.
/// </summary>
/// <remarks>
///     <para>
///         Frame: heights are measured along the document's declared up, which must be +Z. A <c>bmt.bos.level</c>
///         document declares <see cref="BosLevelSceneUnits.Basis" />, +Z up and not normalized by the reader, so its
///         coordinates are the game's own. From the default scene's roots, each drawn node's world matrix is its local
///         transform times its parent's world matrix, the System.Numerics row-vector product Shared's pose evaluator uses
///         for a standard node; a hidden node hides its subtree. Points go through those matrices in double arithmetic.
///     </para>
///     <para>
///         Terraces: every quad under the one node named <see cref="BosLevelSceneGround.RootNodeName" />, four vertices
///         and two triangles each as the ground builder writes them, of the sample class its primitive's name gives
///         (<see cref="BosLevelSceneGround.MaterialName" />). Its center is the mean of its four corners through its node's
///         world matrix: the record's frame (<see cref="BosLevelSceneGround.RecordMatrix" />) and base height applied.
///     </para>
///     <para>
///         Surfaces: every other drawn triangle (world elements and water, placed objects and actors, held weapons). A
///         triangle without XY area (a vertical wall) has no height: it is counted and never searched. The terrace centers
///         are binned in a <see cref="GridSize" />-unit XY grid, and each triangle visits the cells its XY bounds cover. A
///         triangle whose XY projection holds a center (no barycentric weight below -<see cref="BarycentricTolerance" />,
///         so a point on an edge two triangles share is never lost to rounding) gives the height there by barycentric
///         interpolation, and d = that height - the terrace's height. The nearest surface by |d| within
///         <see cref="SearchRange" /> is kept, the higher one when two are equally near; with none within it the rectangle
///         has none. Layer sets are not consulted: the collision layer is measured as if turned on, and every other drawn
///         triangle counts whatever set holds it (a BoS level's only other non-empty set, <c>scene.markers</c>, holds
///         markers that draw nothing).
///     </para>
///     <para>
///         Summary (<see cref="Summarize" />): counts per sample class in the bins (-inf,-8] (-8,-2] (-2,-0.5]
///         (-0.5,-2^-10) [-2^-10,2^-10] (2^-10,0.5) [0.5,2) [2,8) [8,64] and none (<see cref="Bin" />); the 99th
///         percentile of |d| over the measured rectangles with |d| below 0.5 and over those with |d| below 2, by nearest
///         rank (<see cref="NearestRank" />); section 8.2's shares C (|d| below 0.5) and S (|d| from 0.5 up to 2) over the
///         measured rectangles, none excluded; and the presentation section 8.2's rule gives, with its view-depth pull p.
///     </para>
/// </remarks>
internal static class BosLevelSceneGroundDepthCensus
{
    /// <summary>How far above or below a terrace a surface may lie and still count (world units, inclusive).</summary>
    public const double SearchRange = 64;

    /// <summary>The side of the XY grid cells the census bins by (world units).</summary>
    public const double GridSize = 64;

    /// <summary>The coplanar bin's half-width, 2^-10, exact in binary.</summary>
    public const double CoplanarTolerance = 0.0009765625;

    /// <summary>Section 8.2's coplanar bound: C counts the measured rectangles with |d| below it.</summary>
    public const double CoplanarBound = 0.5;

    /// <summary>Section 8.2's spread bound: S counts the measured rectangles with |d| from 0.5 up to below it.</summary>
    public const double SpreadBound = 2;

    /// <summary>The bound between the two outer bins on either side (world units).</summary>
    public const double FarBound = 8;

    /// <summary>The number of bins: nine signed depth ranges, then none.</summary>
    public const int BinCount = 10;

    /// <summary>The bin of a rectangle with no surface within <see cref="SearchRange" />.</summary>
    public const int NoneBin = BinCount - 1;

    /// <summary>The percentile the summary reports, by nearest rank.</summary>
    public const int Percentile = 99;

    /// <summary>Rule P1 holds when C is at least this and S at most <see cref="SpreadShareCeiling" />.</summary>
    public const double CoplanarShareFloor = 0.9;

    /// <summary>Rule P1 holds when S is at most this and C at least <see cref="CoplanarShareFloor" />.</summary>
    public const double SpreadShareCeiling = 0.02;

    /// <summary>Rule P1's least pull p, 1/8 (world units).</summary>
    public const double CoplanarOffsetFloor = 0.125;

    /// <summary>Rule P2's greatest pull p (world units).</summary>
    public const double SpreadOffsetCeiling = 2;

    /// <summary>How far below zero a barycentric weight may fall with the point still inside its triangle.</summary>
    public const double BarycentricTolerance = 1e-9;

    /// <summary>The largest grid cell index either way (2^30 cells of 64 units).</summary>
    private const int MaximumCell = 1 << 30;

    /// <summary>One terrace quad's six indices relative to its first vertex, as the ground builder writes them.</summary>
    private static readonly int[] QuadCorners = [0, 1, 2, 0, 2, 3];

    /// <summary>The bins' labels, in bin order.</summary>
    private static readonly string[] BinLabels =
    [
        "(-inf,-8]", "(-8,-2]", "(-2,-0.5]", "(-0.5,-2^-10)", "[-2^-10,2^-10]", "(2^-10,0.5)", "[0.5,2)", "[2,8)",
        "[8,64]", "none"
    ];

    /// <summary>Measures every drawn terrace rectangle of a composed level document (see the type remarks).</summary>
    /// <param name="document">
    ///     The composed document: a <c>bmt.bos.level</c> read, or any composition holding the collision root.
    /// </param>
    /// <param name="cancellationToken">Cancels the census.</param>
    /// <returns>The rectangles in scene order with their depths, and the triangles searched.</returns>
    /// <exception cref="NotSupportedException">
    ///     The document's declared up is not +Z, or a drawn node or primitive is skinned, morphed, camera-dependent or
    ///     composed otherwise than as the standard row-vector product.
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     The default scene is not a forest of valid nodes, two drawn nodes are named
    ///     <see cref="BosLevelSceneGround.RootNodeName" />, an index is out of range, or a primitive under the collision
    ///     root is not the ground builder's quads of a known class.
    /// </exception>
    /// <exception cref="ArithmeticException">A composed world matrix is not finite affine.</exception>
    public static BosLevelSceneGroundDepthMeasurement Measure(ModelDocument document,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.SourceBasis?.Up != Vector3.UnitZ)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{document.Name}' declares up {Describe(document.SourceBasis?.Up)}; the census measures heights " +
                $"along +Z, the up a BoS level document declares."));
        }

        var (visits, root) = Walk(document, cancellationToken);
        var search = new DepthSearch(Terraces(document, visits, cancellationToken));
        foreach (var visit in visits)
        {
            if (visit.Collision || document.Nodes[visit.Node].MeshIndex is not { } meshIndex)
            {
                continue;
            }

            foreach (var primitive in MeshOf(document, visit.Node, meshIndex).Primitives)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RequireRigid(document, visit.Node, primitive);
                var positions = WorldPositions(primitive, visit.World);
                var indices = primitive.Indices;
                for (var first = 0; first + 2 < indices.Count; first += 3)
                {
                    search.Offer(visit.Node,
                        new Triangle(positions, indices[first], indices[first + 1], indices[first + 2]));
                }
            }
        }

        return new BosLevelSceneGroundDepthMeasurement
        {
            Root = root,
            Samples = search.Results(),
            SurfaceTriangles = search.SurfaceTriangles,
            VerticalTriangles = search.VerticalTriangles
        };
    }

    /// <summary>
    ///     The census of a set of rectangles, one document's or several documents' pooled: bins per class, percentiles,
    ///     section 8.2's shares and the presentation its rule gives (see the type remarks).
    /// </summary>
    /// <param name="samples">The rectangles.</param>
    /// <returns>The summary.</returns>
    /// <exception cref="ArgumentException">A rectangle names no sample class.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A depth lies outside the search range.</exception>
    public static BosLevelSceneGroundDepthSummary Summarize(IEnumerable<BosLevelSceneGroundDepthSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var byClass = new long[BosLevelSceneGround.ClassCount][];
        for (var k = 0; k < byClass.Length; k++)
        {
            byClass[k] = new long[BinCount];
        }

        var totals = new long[BinCount];
        var belowCoplanar = new List<double>();
        var belowSpread = new List<double>();
        long rectangles = 0;
        long measured = 0;
        foreach (var sample in samples)
        {
            var classIndex = (int)sample.Class;
            if ((uint)classIndex >= (uint)byClass.Length)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"A rectangle of node {sample.Node} names no ground sample class ({classIndex})."), nameof(samples));
            }

            var bin = Bin(sample.Depth);
            byClass[classIndex][bin]++;
            totals[bin]++;
            rectangles++;
            if (sample.Depth is not { } depth)
            {
                continue;
            }

            measured++;
            var magnitude = Math.Abs(depth);
            if (magnitude < SpreadBound)
            {
                belowSpread.Add(magnitude);
            }

            if (magnitude < CoplanarBound)
            {
                belowCoplanar.Add(magnitude);
            }
        }

        belowCoplanar.Sort();
        belowSpread.Sort();
        var coplanarPercentile = NearestRank(belowCoplanar, Percentile);
        var spreadPercentile = NearestRank(belowSpread, Percentile);
        double? coplanarShare = measured == 0 ? null : (double)belowCoplanar.Count / measured;
        double? spreadShare = measured == 0 ? null : (double)(belowSpread.Count - belowCoplanar.Count) / measured;
        var (rule, offset, reason) = Decide(coplanarShare, spreadShare, coplanarPercentile, spreadPercentile);
        return new BosLevelSceneGroundDepthSummary
        {
            Rectangles = rectangles,
            Measured = measured,
            ByClass = byClass,
            Totals = totals,
            PercentileBelowHalf = coplanarPercentile,
            PercentileBelowTwo = spreadPercentile,
            CoplanarShare = coplanarShare,
            SpreadShare = spreadShare,
            Rule = rule,
            Offset = offset,
            Reason = reason
        };
    }

    /// <summary>
    ///     The bin of a depth, in the order (-inf,-8] (-8,-2] (-2,-0.5] (-0.5,-2^-10) [-2^-10,2^-10] (2^-10,0.5) [0.5,2)
    ///     [2,8) [8,64], then none (<see cref="NoneBin" />) for no depth.
    /// </summary>
    /// <param name="depth">The surface's height minus the terrace's, or null for none.</param>
    /// <returns>The bin index.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The depth is not finite or lies outside the search range.</exception>
    public static int Bin(double? depth)
    {
        if (depth is not { } d)
        {
            return NoneBin;
        }

        if (!double.IsFinite(d) || Math.Abs(d) > SearchRange)
        {
            throw new ArgumentOutOfRangeException(nameof(depth), depth,
                "A measured depth lies within the census's 64-unit search range.");
        }

        return d switch
        {
            <= -FarBound => 0,
            <= -SpreadBound => 1,
            <= -CoplanarBound => 2,
            < -CoplanarTolerance => 3,
            <= CoplanarTolerance => 4,
            < CoplanarBound => 5,
            < SpreadBound => 6,
            < FarBound => 7,
            _ => 8
        };
    }

    /// <summary>The label of a bin, in interval notation (<c>none</c> for <see cref="NoneBin" />).</summary>
    /// <param name="bin">The bin index.</param>
    /// <returns>The label.</returns>
    public static string BinLabel(int bin)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bin);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(bin, BinCount);
        return BinLabels[bin];
    }

    /// <summary>
    ///     A percentile by nearest rank: of n values in ascending order, the value of 1-based rank ceil(percent x n / 100),
    ///     the rank computed in integers; null for no value.
    /// </summary>
    /// <param name="ascending">The values, sorted ascending.</param>
    /// <param name="percent">The percentile, 1 to 100.</param>
    /// <returns>The value, or null when there is none.</returns>
    public static double? NearestRank(IReadOnlyList<double> ascending, int percent)
    {
        ArgumentNullException.ThrowIfNull(ascending);
        ArgumentOutOfRangeException.ThrowIfLessThan(percent, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(percent, 100);
        if (ascending.Count == 0)
        {
            return null;
        }

        var rank = (int)(((long)percent * ascending.Count + 99) / 100);
        return ascending[rank - 1];
    }

    /// <summary>The smallest power of two at least a positive finite value, exact (for values up to 2^1023).</summary>
    /// <param name="value">The value.</param>
    /// <returns>2^ceil(log2 value).</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not positive and finite.</exception>
    public static double SmallestPowerOfTwoAtLeast(double value)
    {
        if (!double.IsFinite(value) || value <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value,
                "Only a positive finite value has a smallest power of two at least it.");
        }

        var power = Math.ScaleB(1.0, Math.ILogB(value));
        return power >= value ? power : 2 * power;
    }

    /// <summary>
    ///     Every drawn node of the default scene in depth-first order (children in order) with its world matrix and whether
    ///     it lies under the collision root, and that root.
    /// </summary>
    private static (List<Visit> Visits, int? Root) Walk(ModelDocument document, CancellationToken cancellationToken)
    {
        var nodes = document.Nodes;
        if ((uint)document.DefaultSceneIndex >= (uint)document.Scenes.Count)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{document.Name}': its default scene {document.DefaultSceneIndex} is not one of its " +
                $"{document.Scenes.Count} scenes."));
        }

        var roots = document.Scenes[document.DefaultSceneIndex].RootNodeIndices;
        var pending = new Stack<(int Node, Matrix4x4? Parent, bool Collision)>();
        for (var k = roots.Count - 1; k >= 0; k--)
        {
            pending.Push((roots[k], null, false));
        }

        var reached = new bool[nodes.Count];
        var visits = new List<Visit>();
        int? root = null;
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (index, parent, underRoot) = pending.Pop();
            if ((uint)index >= (uint)nodes.Count || reached[index])
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{document.Name}': node {index} is out of range or reached twice; the census walks a forest."));
            }

            reached[index] = true;
            var node = nodes[index];
            if (!node.Visible)
            {
                continue;
            }

            RequireRest(document, index);
            var world = parent is { } parentWorld ? node.LocalTransform * parentWorld : node.LocalTransform;
            if (!SceneAffineTransform.IsFiniteAffine(world))
            {
                throw new ArithmeticException(string.Create(CultureInfo.InvariantCulture,
                    $"'{document.Name}': node {index}'s world matrix is not finite affine."));
            }

            var collision = underRoot;
            if (string.Equals(node.Name, BosLevelSceneGround.RootNodeName, StringComparison.Ordinal))
            {
                if (root is { } first)
                {
                    throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                        $"'{document.Name}': nodes {first} and {index} are both named " +
                        $"'{BosLevelSceneGround.RootNodeName}'; the census needs one collision root."));
                }

                root = index;
                collision = true;
            }

            visits.Add(new Visit(index, world, collision));
            for (var k = node.Children.Count - 1; k >= 0; k--)
            {
                pending.Push((node.Children[k], world, collision));
            }
        }

        return (visits, root);
    }

    /// <summary>
    ///     Refuses a node whose drawn geometry its rest transform does not place: a skinned node, a node composed otherwise
    ///     than as the standard row-vector product, and a camera-dependent one.
    /// </summary>
    private static void RequireRest(ModelDocument document, int index)
    {
        var node = document.Nodes[index];
        string? reason = null;
        if (node.SkinIndex is not null || node.RigidSkinBinding is not null)
        {
            reason = "it is skinned";
        }
        else if (node.Granny2Transform is not null || node.WorldComposition != SceneWorldComposition.Standard)
        {
            reason = "its world matrix is not the standard row-vector product";
        }
        else if (node.Presentation is not null || node.Billboard is not null)
        {
            reason = "its presentation depends on the camera";
        }

        if (reason is not null)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{document.Name}': node {index} ('{node.Name}') cannot be measured at rest: {reason}."));
        }
    }

    /// <summary>Refuses a skinned or morphed primitive: its stored positions are not the drawn ones.</summary>
    private static void RequireRigid(ModelDocument document, int node, ScenePrimitive primitive)
    {
        if (primitive.SkinInfluences is not null || primitive.MorphTargets.Count > 0)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{document.Name}': primitive '{primitive.Name}' of node {node} is skinned or morphed; the census " +
                $"measures rigid geometry at rest."));
        }
    }

    /// <summary>Every quad under the collision root as a rectangle without a depth yet, in scene order.</summary>
    private static List<BosLevelSceneGroundDepthSample> Terraces(ModelDocument document, List<Visit> visits,
        CancellationToken cancellationToken)
    {
        var terraces = new List<BosLevelSceneGroundDepthSample>();
        foreach (var visit in visits)
        {
            if (!visit.Collision || document.Nodes[visit.Node].MeshIndex is not { } meshIndex)
            {
                continue;
            }

            foreach (var primitive in MeshOf(document, visit.Node, meshIndex).Primitives)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RequireRigid(document, visit.Node, primitive);
                var sampleClass = ClassOf(document, visit.Node, primitive);
                RequireQuads(document, visit.Node, primitive);
                var vertices = primitive.Vertices;
                for (var first = 0; first < vertices.Count; first += 4)
                {
                    double x = 0;
                    double y = 0;
                    double z = 0;
                    for (var corner = first; corner < first + 4; corner++)
                    {
                        var position = vertices[corner].Position;
                        x += position.X;
                        y += position.Y;
                        z += position.Z;
                    }

                    var center = Apply(visit.World, x / 4, y / 4, z / 4);
                    terraces.Add(new BosLevelSceneGroundDepthSample(visit.Node, sampleClass, center.X, center.Y,
                        center.Z, null, null));
                }
            }
        }

        return terraces;
    }

    /// <summary>The mesh a node draws, its index checked.</summary>
    private static SceneMesh MeshOf(ModelDocument document, int node, int meshIndex)
    {
        if ((uint)meshIndex >= (uint)document.Meshes.Count)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{document.Name}': node {node} draws mesh {meshIndex} of {document.Meshes.Count}."));
        }

        return document.Meshes[meshIndex];
    }

    /// <summary>The sample class a terrace primitive's name gives (<see cref="BosLevelSceneGround.MaterialName" />).</summary>
    private static BosLevelSceneGroundClass ClassOf(ModelDocument document, int node, ScenePrimitive primitive)
    {
        for (var k = 0; k < BosLevelSceneGround.ClassCount; k++)
        {
            var sampleClass = (BosLevelSceneGroundClass)k;
            if (string.Equals(primitive.Name, BosLevelSceneGround.MaterialName(sampleClass), StringComparison.Ordinal))
            {
                return sampleClass;
            }
        }

        throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"'{document.Name}': primitive '{primitive.Name}' of node {node} under the collision root names no " +
            $"ground sample class."));
    }

    /// <summary>
    ///     Refuses a terrace primitive that is not the ground builder's quads: four vertices per rectangle, the triangles
    ///     (0, 1, 2) and (0, 2, 3) of each.
    /// </summary>
    private static void RequireQuads(ModelDocument document, int node, ScenePrimitive primitive)
    {
        var vertices = primitive.Vertices.Count;
        var indices = primitive.Indices;
        var quads = vertices / 4;
        var matches = vertices % 4 == 0 && indices.Count == QuadCorners.Length * quads;
        for (var quad = 0; matches && quad < quads; quad++)
        {
            for (var k = 0; matches && k < QuadCorners.Length; k++)
            {
                matches = indices[QuadCorners.Length * quad + k] == 4 * quad + QuadCorners[k];
            }
        }

        if (!matches)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{document.Name}': primitive '{primitive.Name}' of node {node} under the collision root is not the " +
                $"ground builder's quads (four vertices and two triangles each)."));
        }
    }

    /// <summary>A primitive's vertex positions through a world matrix, x, y, z per vertex.</summary>
    private static double[] WorldPositions(ScenePrimitive primitive, Matrix4x4 world)
    {
        var vertices = primitive.Vertices;
        var positions = new double[3 * vertices.Count];
        for (var i = 0; i < vertices.Count; i++)
        {
            var position = vertices[i].Position;
            var placed = Apply(world, position.X, position.Y, position.Z);
            positions[3 * i] = placed.X;
            positions[3 * i + 1] = placed.Y;
            positions[3 * i + 2] = placed.Z;
        }

        return positions;
    }

    /// <summary>A point through a row-vector affine matrix, in double over the matrix's stored float32 entries.</summary>
    private static (double X, double Y, double Z) Apply(Matrix4x4 world, double x, double y, double z)
    {
        return (x * world.M11 + y * world.M21 + z * world.M31 + world.M41,
            x * world.M12 + y * world.M22 + z * world.M32 + world.M42,
            x * world.M13 + y * world.M23 + z * world.M33 + world.M43);
    }

    /// <summary>Section 8.2's rule over the shares and percentiles (see the type remarks).</summary>
    private static (BosLevelSceneGroundDepthRule? Rule, double? Offset, string Reason) Decide(double? coplanarShare,
        double? spreadShare, double? coplanarPercentile, double? spreadPercentile)
    {
        var culture = CultureInfo.InvariantCulture;
        if (coplanarShare is not { } c || spreadShare is not { } s)
        {
            return (null, null,
                "no rectangle has a surface within 64 units, so section 8.2's shares C and S are undefined");
        }

        if (c >= CoplanarShareFloor && s <= SpreadShareCeiling)
        {
            var p = coplanarPercentile is { } half && half > 0
                ? Math.Max(CoplanarOffsetFloor, SmallestPowerOfTwoAtLeast(half))
                : CoplanarOffsetFloor;
            return (BosLevelSceneGroundDepthRule.Coplanar, p, string.Create(culture,
                $"P1 coplanar: C = {c} >= 0.9 and S = {s} <= 0.02; p = max(1/8, the smallest power of two at least " +
                $"the 99th percentile of |d| below 0.5, {Figure(coplanarPercentile)}) = {p}"));
        }

        var shares = string.Create(culture, $"P2 spread: C = {c} and S = {s} (P1 needs C >= 0.9 and S <= 0.02)");
        if (spreadPercentile is not { } two || two <= 0)
        {
            return (BosLevelSceneGroundDepthRule.Spread, null, string.Create(culture,
                $"{shares}; the 99th percentile of |d| below 2 is {Figure(spreadPercentile)}, so no power of two " +
                $"bounds it and the rule gives no p"));
        }

        var q = Math.Min(SpreadOffsetCeiling, SmallestPowerOfTwoAtLeast(two));
        return (BosLevelSceneGroundDepthRule.Spread, q, string.Create(culture,
            $"{shares}; p = min(2, the smallest power of two at least the 99th percentile of |d| below 2, {two}) = {q}"));
    }

    /// <summary>A figure in the reason text, or <c>none</c>.</summary>
    private static string Figure(double? value)
    {
        return value is { } known ? known.ToString("R", CultureInfo.InvariantCulture) : "none";
    }

    /// <summary>A declared up direction in a message.</summary>
    private static string Describe(Vector3? up)
    {
        return up is { } v ? string.Create(CultureInfo.InvariantCulture, $"({v.X}, {v.Y}, {v.Z})") : "no direction";
    }

    /// <summary>One reached, drawn node: its world matrix and whether it lies under the collision root.</summary>
    private readonly record struct Visit(int Node, Matrix4x4 World, bool Collision);

    /// <summary>One surface triangle in world space, set up for barycentric heights over its XY projection.</summary>
    private readonly struct Triangle
    {
        private readonly double _area;
        private readonly double _ux;
        private readonly double _uy;
        private readonly double _uz;
        private readonly double _vx;
        private readonly double _vy;
        private readonly double _vz;
        private readonly double _x0;
        private readonly double _y0;
        private readonly double _z0;

        /// <summary>The triangle of corners <paramref name="a" />, <paramref name="b" />, <paramref name="c" />.</summary>
        /// <param name="positions">World positions, x, y, z per vertex.</param>
        /// <param name="a">The first corner's vertex.</param>
        /// <param name="b">The second corner's vertex.</param>
        /// <param name="c">The third corner's vertex.</param>
        public Triangle(double[] positions, int a, int b, int c)
        {
            var count = (uint)(positions.Length / 3);
            if ((uint)a >= count || (uint)b >= count || (uint)c >= count)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The triangle ({a}, {b}, {c}) names a vertex outside its primitive's {count}."));
            }

            _x0 = positions[3 * a];
            _y0 = positions[3 * a + 1];
            _z0 = positions[3 * a + 2];
            _ux = positions[3 * b] - _x0;
            _uy = positions[3 * b + 1] - _y0;
            _uz = positions[3 * b + 2] - _z0;
            _vx = positions[3 * c] - _x0;
            _vy = positions[3 * c + 1] - _y0;
            _vz = positions[3 * c + 2] - _z0;
            _area = _ux * _vy - _vx * _uy;
            MinX = Math.Min(_x0, Math.Min(positions[3 * b], positions[3 * c]));
            MaxX = Math.Max(_x0, Math.Max(positions[3 * b], positions[3 * c]));
            MinY = Math.Min(_y0, Math.Min(positions[3 * b + 1], positions[3 * c + 1]));
            MaxY = Math.Max(_y0, Math.Max(positions[3 * b + 1], positions[3 * c + 1]));
        }

        /// <summary>The least x of the corners.</summary>
        public double MinX { get; }

        /// <summary>The greatest x of the corners.</summary>
        public double MaxX { get; }

        /// <summary>The least y of the corners.</summary>
        public double MinY { get; }

        /// <summary>The greatest y of the corners.</summary>
        public double MaxY { get; }

#pragma warning disable S1244 // Exactly zero: the XY projection is a line (a vertical or degenerate triangle).
        /// <summary>Whether the XY projection has no area: no height anywhere.</summary>
        public bool IsVertical => _area == 0;
#pragma warning restore S1244

        /// <summary>
        ///     The height at (x, y) by barycentric interpolation when the XY projection holds the point, an edge included
        ///     (see <see cref="BarycentricTolerance" />).
        /// </summary>
        /// <param name="x">World x.</param>
        /// <param name="y">World y.</param>
        /// <param name="height">The height, or 0 when the point lies outside.</param>
        /// <returns>Whether the point lies inside.</returns>
        public bool TryHeight(double x, double y, out double height)
        {
            var px = x - _x0;
            var py = y - _y0;
            var s = (px * _vy - _vx * py) / _area;
            var t = (_ux * py - px * _uy) / _area;
            if (s >= -BarycentricTolerance && t >= -BarycentricTolerance && 1 - s - t >= -BarycentricTolerance)
            {
                height = _z0 + s * _uz + t * _vz;
                return true;
            }

            height = 0;
            return false;
        }
    }

    /// <summary>The terraces binned by cell, and the nearest surface each has met so far.</summary>
    private sealed class DepthSearch
    {
        private readonly Dictionary<(int X, int Y), List<int>> _cells = new();
        private readonly double[] _depth;
        private readonly int[] _surface;
        private readonly List<BosLevelSceneGroundDepthSample> _terraces;

        /// <summary>Bins <paramref name="terraces" /> by the grid cell of their centers.</summary>
        /// <param name="terraces">The rectangles, without depths.</param>
        public DepthSearch(List<BosLevelSceneGroundDepthSample> terraces)
        {
            _terraces = terraces;
            _depth = new double[terraces.Count];
            Array.Fill(_depth, double.NaN);
            _surface = new int[terraces.Count];
            for (var t = 0; t < terraces.Count; t++)
            {
                var key = (Cell(terraces[t].X), Cell(terraces[t].Y));
                if (!_cells.TryGetValue(key, out var members))
                {
                    members = [];
                    _cells.Add(key, members);
                }

                members.Add(t);
            }
        }

        /// <summary>The triangles with an XY area offered so far.</summary>
        public long SurfaceTriangles { get; private set; }

        /// <summary>The triangles without one offered so far.</summary>
        public long VerticalTriangles { get; private set; }

        /// <summary>
        ///     Offers one triangle of node <paramref name="node" /> to every terrace in the cells its XY bounds cover: the
        ///     covered cells one by one when they are no more than the occupied cells, else the occupied cells.
        /// </summary>
        /// <param name="node">The composed index of the node drawing the triangle.</param>
        /// <param name="triangle">The triangle, in world space.</param>
        public void Offer(int node, in Triangle triangle)
        {
            if (triangle.IsVertical)
            {
                VerticalTriangles++;
                return;
            }

            SurfaceTriangles++;
            var x0 = Cell(triangle.MinX);
            var x1 = Cell(triangle.MaxX);
            var y0 = Cell(triangle.MinY);
            var y1 = Cell(triangle.MaxY);
            if ((x1 - (long)x0 + 1) * (y1 - (long)y0 + 1) <= _cells.Count)
            {
                for (var x = x0; x <= x1; x++)
                {
                    for (var y = y0; y <= y1; y++)
                    {
                        if (_cells.TryGetValue((x, y), out var members))
                        {
                            Evaluate(node, triangle, members);
                        }
                    }
                }

                return;
            }

            foreach (var (cell, members) in _cells)
            {
                if (cell.X >= x0 && cell.X <= x1 && cell.Y >= y0 && cell.Y <= y1)
                {
                    Evaluate(node, triangle, members);
                }
            }
        }

        /// <summary>Every rectangle with the nearest surface it met, or none.</summary>
        /// <returns>The rectangles, in their original order.</returns>
        public List<BosLevelSceneGroundDepthSample> Results()
        {
            var samples = new List<BosLevelSceneGroundDepthSample>(_terraces.Count);
            for (var t = 0; t < _terraces.Count; t++)
            {
                samples.Add(double.IsNaN(_depth[t])
                    ? _terraces[t]
                    : _terraces[t] with { Depth = _depth[t], SurfaceNode = _surface[t] });
            }

            return samples;
        }

        /// <summary>Whether a depth beats the best so far: none yet, nearer, or as near and higher.</summary>
        private static bool Beats(double depth, double best)
        {
            if (double.IsNaN(best))
            {
                return true;
            }

            var magnitude = Math.Abs(depth);
            var bestMagnitude = Math.Abs(best);
            return magnitude < bestMagnitude || (magnitude <= bestMagnitude && depth > best);
        }

        /// <summary>The grid cell of a coordinate.</summary>
        private static int Cell(double coordinate)
        {
            var cell = Math.Floor(coordinate / GridSize);
            if (double.IsNaN(cell) || cell < -MaximumCell || cell > MaximumCell)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The coordinate {coordinate} lies outside the census grid ({MaximumCell} cells of {GridSize} " +
                    $"units either way)."));
            }

            return (int)cell;
        }

        /// <summary>The triangle's height at each member's center, kept where it is within range and beats the best.</summary>
        private void Evaluate(int node, in Triangle triangle, List<int> members)
        {
            foreach (var t in members)
            {
                var terrace = _terraces[t];
                if (!triangle.TryHeight(terrace.X, terrace.Y, out var height))
                {
                    continue;
                }

                var depth = height - terrace.Z;
                if (Math.Abs(depth) <= SearchRange && Beats(depth, _depth[t]))
                {
                    _depth[t] = depth;
                    _surface[t] = node;
                }
            }
        }
    }
}

/// <summary>
///     One drawn terrace rectangle the census measured (<see cref="BosLevelSceneGroundDepthCensus.Measure" />).
/// </summary>
/// <param name="Node">
///     The composed index of the node placing it (a ground record's node, <c>ground:&lt;index&gt;</c>).
/// </param>
/// <param name="Class">Its sample class, from its primitive's name.</param>
/// <param name="X">Its center's world x.</param>
/// <param name="Y">Its center's world y.</param>
/// <param name="Z">Its height: its center's world z.</param>
/// <param name="Depth">The nearest surface's height at its center minus <paramref name="Z" />, or null for none.</param>
/// <param name="SurfaceNode">The composed index of the node whose triangle gave the depth, or null for none.</param>
internal readonly record struct BosLevelSceneGroundDepthSample(int Node, BosLevelSceneGroundClass Class, double X,
    double Y, double Z, double? Depth, int? SurfaceNode);

/// <summary>
///     What the census measured in one composed document (<see cref="BosLevelSceneGroundDepthCensus.Measure" />).
/// </summary>
internal sealed class BosLevelSceneGroundDepthMeasurement
{
    /// <summary>The composed index of the collision root, or null when the document draws none (no ground record).</summary>
    public int? Root { get; init; }

    /// <summary>Every drawn terrace rectangle, in the scene's depth-first node order, then primitive and quad order.</summary>
    public required IReadOnlyList<BosLevelSceneGroundDepthSample> Samples { get; init; }

    /// <summary>The drawn triangles outside the collision root with an XY area: the surfaces searched.</summary>
    public required long SurfaceTriangles { get; init; }

    /// <summary>The drawn triangles outside the collision root without one (vertical): no height, never searched.</summary>
    public required long VerticalTriangles { get; init; }
}

/// <summary>The census of a set of rectangles (<see cref="BosLevelSceneGroundDepthCensus.Summarize" />).</summary>
internal sealed class BosLevelSceneGroundDepthSummary
{
    /// <summary>The rectangles summarized.</summary>
    public required long Rectangles { get; init; }

    /// <summary>The rectangles with a surface within the search range: every bin but none.</summary>
    public required long Measured { get; init; }

    /// <summary>The rectangles with no surface within the search range.</summary>
    public long None => Rectangles - Measured;

    /// <summary>
    ///     Counts per sample class (<see cref="BosLevelSceneGroundClass" /> order) and bin
    ///     (<see cref="BosLevelSceneGroundDepthCensus.Bin" /> order).
    /// </summary>
    public required IReadOnlyList<IReadOnlyList<long>> ByClass { get; init; }

    /// <summary>Counts per bin over every class.</summary>
    public required IReadOnlyList<long> Totals { get; init; }

    /// <summary>The 99th percentile (nearest rank) of |d| over the measured rectangles with |d| below 0.5, or null.</summary>
    public double? PercentileBelowHalf { get; init; }

    /// <summary>The 99th percentile (nearest rank) of |d| over the measured rectangles with |d| below 2, or null.</summary>
    public double? PercentileBelowTwo { get; init; }

    /// <summary>Section 8.2's C: the share of measured rectangles with |d| below 0.5, or null when none is measured.</summary>
    public double? CoplanarShare { get; init; }

    /// <summary>
    ///     Section 8.2's S: the share of measured rectangles with |d| from 0.5 up to below 2, or null when none is
    ///     measured.
    /// </summary>
    public double? SpreadShare { get; init; }

    /// <summary>The presentation section 8.2's rule gives, or null when no rectangle is measured.</summary>
    public BosLevelSceneGroundDepthRule? Rule { get; init; }

    /// <summary>The rule's view-depth pull p (world units), or null when the rule gives none.</summary>
    public double? Offset { get; init; }

    /// <summary>How the rule decided, with its figures.</summary>
    public required string Reason { get; init; }
}

/// <summary>The two presentations of the collision layer section 8.2 of the design chooses between.</summary>
internal enum BosLevelSceneGroundDepthRule
{
    /// <summary>P1 "coplanar": opaque terraces drawn with a view-depth offset of p toward the viewer.</summary>
    Coplanar,

    /// <summary>P2 "spread": outlined terraces (Mask, a one-texel border texture per class) with the same offset.</summary>
    Spread
}
