using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Rendering.TopDown;

/// <summary>
///     What a top view kept, dropped and approximated, built with its surface set (textured 2D maps design, section 3.6):
///     layer labels, the CLI report and the tests read it, so nothing the top view leaves out is silent.
/// </summary>
/// <remarks>
///     Triangles are counted per material name, the names the scene reader assigns (Arena: the slot labels and
///     <c>arena.chasm.water</c>, <c>arena.chasm.lava</c>, <c>arena.chasm.dry-fill</c>, <c>arena.missing-texture</c>); top
///     cells per material are counted when the direct path holds (<see cref="TopDownSurfaceSet.HasDirectPath" />). An
///     adapter's own classification (Arena's stand-in caps, background and passage voxels) is the adapter's census, read
///     through <see cref="TopDownSurfaceSet.TopAt" />.
/// </remarks>
internal sealed class TopDownCensus
{
    private readonly List<(string ModelKey, string Reason)> _failures = [];
    private readonly Dictionary<string, TopDownMaterialCensus> _materials = new(StringComparer.Ordinal);

    /// <summary>The instances the set was built from, failed ones included.</summary>
    public int Instances { get; internal set; }

    /// <summary>The instances whose model failed to load or lower, with the reason; the set holds none of their faces.</summary>
    public IReadOnlyList<(string ModelKey, string Reason)> FailedInstances => _failures;

    /// <summary>Triangles of the render primitives the walk reached.</summary>
    public long TrianglesSeen { get; internal set; }

    /// <summary>Triangles kept: their front faces up.</summary>
    public long TrianglesKept { get; internal set; }

    /// <summary>Triangles dropped because their front does not face up (walls, undersides, ceilings).</summary>
    public long DroppedByFacing { get; internal set; }

    /// <summary>Triangles dropped because their rigid world transform is exactly singular (no front).</summary>
    public long DroppedByReflectionRule { get; internal set; }

    /// <summary>Nodes the walk skipped as hidden (a node not visible, and every node under it).</summary>
    public int HiddenNodes { get; internal set; }

    /// <summary>Nodes the walk skipped as camera-facing (billboards and sky, and every node under them).</summary>
    public int BillboardNodes { get; internal set; }

    /// <summary>
    ///     Billboard nodes the walk drew laid flat (<see cref="TopDownBuildOptions.LayBillboard" />); the nodes under
    ///     them are counted in <see cref="BillboardNodes" />.
    /// </summary>
    public int LaidBillboardNodes { get; internal set; }

    /// <summary>Primitives the walk skipped because they are not drawn (a purpose other than render).</summary>
    public long NonRenderPrimitives { get; internal set; }

    /// <summary>
    ///     Triangles of single-sided authored-front skins, which the 3D renderer refuses; the top view draws them with their
    ///     drawn winding and counts them here.
    /// </summary>
    public long RefusedSkinTriangles { get; internal set; }

    /// <summary>Materials whose base texture reads a coordinate set other than 0; they paint their factor only.</summary>
    public int OtherCoordinateSetMaterials { get; internal set; }

    /// <summary>Materials with extra source layers or a layer stack; they paint their base texture only.</summary>
    public int LayeredMaterials { get; internal set; }

    /// <summary>Materials whose render state routes vertex color away from the base color.</summary>
    public int RoutedVertexColorMaterials { get; internal set; }

    /// <summary>Images that did not decode; their materials paint their factor only.</summary>
    public int UndecodedImages { get; internal set; }

    /// <summary>Kept triangles whose finest-level pixel spans more than one texel along an axis (a box average).</summary>
    public long MinifiedTriangles { get; internal set; }

    /// <summary>
    ///     Kept triangles whose map-space bounding box leaves the ladder's bounds on any side; the rasterizer draws
    ///     only what lies inside, so a nonzero count names surfaces the top view cuts off. Laid billboards are counted
    ///     apart (<see cref="LaidBillboardTrianglesOutsideLadder" />), so an adapter's ladder can still be pinned to
    ///     hold every model.
    /// </summary>
    public long TrianglesOutsideLadder { get; internal set; }

    /// <summary>
    ///     Kept triangles of laid billboards (<see cref="TopDownBuildOptions.LayBillboard" />) whose map-space bounding
    ///     box leaves the ladder's bounds; the rasterizer draws only what lies inside.
    /// </summary>
    public long LaidBillboardTrianglesOutsideLadder { get; internal set; }

    /// <summary>
    ///     Triangles of the source set a height cut dropped whole, no corner below it
    ///     (<see cref="TopDownSurfaceSet.Below" />); 0 for a set the builder made.
    /// </summary>
    public long TrianglesAboveCut { get; internal set; }

    /// <summary>
    ///     Triangles of the source set a height cut clipped (some corners below it, some not), each kept as the one or two
    ///     triangles of its part below the cut (<see cref="TopDownSurfaceSet.Below" />); 0 for a set the builder made.
    /// </summary>
    public long TrianglesClipped { get; internal set; }

    /// <summary>Whether coarser levels render directly (<see cref="TopDownSurfaceSet.HasDirectPath" />).</summary>
    public bool DirectPath { get; internal set; }

    /// <summary>Why the direct path does not hold, or null when it does.</summary>
    public string? DirectPathReason { get; internal set; }

    /// <summary>How many triangles or cells violated the direct path's precondition.</summary>
    public long DirectPathViolations { get; internal set; }

    /// <summary>Kept triangles and top cells per material name.</summary>
    public IReadOnlyDictionary<string, TopDownMaterialCensus> Materials => _materials;

    /// <summary>One line naming what the set holds and what it left out.</summary>
    /// <returns>The text.</returns>
    public string Describe()
    {
        var culture = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        text.Append(culture, $"{TrianglesKept} of {TrianglesSeen} triangle(s) face up in {_materials.Count} material(s)");
        if (_failures.Count > 0)
        {
            text.Append(culture, $"; {_failures.Count} of {Instances} instance(s) failed");
        }

        if (MinifiedTriangles > 0)
        {
            text.Append(culture, $"; {MinifiedTriangles} minified at the finest level");
        }

        if (RefusedSkinTriangles > 0)
        {
            text.Append(culture, $"; {RefusedSkinTriangles} in skins the 3D view refuses");
        }

        if (OtherCoordinateSetMaterials + LayeredMaterials + RoutedVertexColorMaterials + UndecodedImages > 0)
        {
            text.Append(culture,
                $"; materials painted in part: {OtherCoordinateSetMaterials} other coordinate set, {LayeredMaterials} " +
                $"layered, {RoutedVertexColorMaterials} routed vertex color; {UndecodedImages} undecoded image(s)");
        }

        text.Append(DirectPath
            ? "; direct path"
            : string.Create(culture, $"; by reduction ({DirectPathReason})"));
        return text.ToString();
    }

    internal void Fail(string modelKey, string reason)
    {
        _failures.Add((modelKey, reason));
    }

    /// <summary>
    ///     A census for a height cut of this census's set (<see cref="TopDownSurfaceSet.Below" />): the walk's counts and the
    ///     failed instances copied; the kept, minified and outside counts, the per-material counts and every direct-path
    ///     field left at their defaults, for the cut set to fill.
    /// </summary>
    /// <returns>The new census.</returns>
    internal TopDownCensus CopyForCut()
    {
        var copy = new TopDownCensus
        {
            Instances = Instances,
            TrianglesSeen = TrianglesSeen,
            DroppedByFacing = DroppedByFacing,
            DroppedByReflectionRule = DroppedByReflectionRule,
            HiddenNodes = HiddenNodes,
            BillboardNodes = BillboardNodes,
            LaidBillboardNodes = LaidBillboardNodes,
            NonRenderPrimitives = NonRenderPrimitives,
            RefusedSkinTriangles = RefusedSkinTriangles,
            OtherCoordinateSetMaterials = OtherCoordinateSetMaterials,
            LayeredMaterials = LayeredMaterials,
            RoutedVertexColorMaterials = RoutedVertexColorMaterials,
            UndecodedImages = UndecodedImages
        };
        copy._failures.AddRange(_failures);
        return copy;
    }

    internal TopDownMaterialCensus Material(string name)
    {
        if (!_materials.TryGetValue(name, out var census))
        {
            census = new TopDownMaterialCensus();
            _materials.Add(name, census);
        }

        return census;
    }

    internal void Violate(string reason)
    {
        DirectPathViolations++;
        DirectPathReason ??= reason;
    }
}

/// <summary>One material's share of a top view.</summary>
internal sealed class TopDownMaterialCensus
{
    /// <summary>Kept triangles bound to the material.</summary>
    public long Triangles { get; internal set; }

    /// <summary>Cells whose top surface the material paints (direct path only; 0 otherwise).</summary>
    public long TopCells { get; internal set; }
}
