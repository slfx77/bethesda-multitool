using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Lowers a scene reader's document (a cut-2 <c>ModelDocument</c>) into the form the Assets pane's native document
///     preview presents (BoS level plan, slice S6), and measures its framing bounds: Shared's native scene stack draws no
///     layer set and no source geometry form, and interprets only the legacy right-handed +Y-up basis in its own units.
/// </summary>
/// <remarks>
///     <para>
///         Steps, each a Shared rule the world view already applies (<c>WorldSceneModelComposer</c>): the layer sets are
///         lowered with <see cref="WorldSceneLayerLowering" />, every DEFAULT-OFF set turned off as a viewer would turn it off,
///         so the preview draws what a default export draws (a scene reader's <c>scene.collision</c>, <c>scene.markers</c>,
///         <c>scene.lights</c>, <c>scene.editor</c> and <c>scene.terrain</c> are not drawn; the default-on
///         <c>scene.ceilings</c> is); then the source node roles the presenter's pose admission refuses (a BoS placement is a
///         <see cref="SceneNodeRole.Marker" /> node, refused even when its set hides it), the source geometry forms and the
///         source images, all with <see cref="WorldSceneSourceLowering" /> (roles by Shared's GLB writer's draw rule, the
///         rule this preview applied itself until the world view took it over on 2026-10-14); then the document is
///         composed once (<see cref="ModelSceneComposer" />) under the rotation that carries its declared up axis onto +Y
///         and declares no basis, the minimum cardinal rotation Shared's GLB writer uses for the same declaration (+Z up
///         maps (x, y, z) to (x, z, -y)), so the preview and a converted GLB are the same picture. ⛔ The world view's own
///         policy draws default-off sets too (its terrain sets carry ground a world cannot do without); a preview of one
///         document follows the export defaults instead.
///     </para>
///     <para>
///         Units: the presenter interprets one unit per unit, and the camera frames the measured bounds, so a declared factor
///         other than one would only rescale what the camera frames. The preview presents such a document one source unit
///         per unit and composes it under the factor-one fallback (<see cref="PresentedUnits" />; the reader's own unit
///         stays in its diagnostics), where it used to refuse it: the BoS level reader declares the Assumed inch since
///         2026-10-14.
///     </para>
///     <para>
///         Refused (<see cref="NotSupportedException" />, a reason the preview states): a declared reflected-face rule, a
///         left-handed or non-cardinal basis (the preview does not reflect), a document whose images exceed the native
///         presenter's own preparation limits (<see cref="MaximumPixelBytes" />, <see cref="MaximumEncodedImageBytes" />),
///         and one with no drawn geometry to frame (<see cref="InvalidDataException" />). The measurement runs the same Shared
///         pose admission the presenter runs (<see cref="ScenePoseEvaluator" />, then <see cref="ScenePresentationWorkspace" />),
///         so a document this returns is one the presenter's pose stage admits.
///     </para>
/// </remarks>
internal static class NativeDocumentLowering
{
    /// <summary>The pose workspace budget of the measurement (the one Shadowkey's native presentation uses).</summary>
    internal const long PoseWorkspaceBytes = 128L * 1024 * 1024;

    /// <summary>The native presenter's retained straight RGBA8 pixel allowance (<c>NativeScenePresenter</c>: 256 MiB).</summary>
    internal const long MaximumPixelBytes = 256L * 1024 * 1024;

    /// <summary>The native presenter's limit on one image's encoded PNG copy (<c>NativeScenePresenter</c>: 16 MiB).</summary>
    internal const int MaximumEncodedImageBytes = 16 * 1024 * 1024;

    /// <summary>The identity of the one placement the presented document composes.</summary>
    internal const string PlacementIdentity = "preview";

    /// <summary>The bytes before a PNG's IHDR width: the signature, the chunk length and the chunk type.</summary>
    private const int PngWidthOffset = 16;

    /// <summary>Lowers, composes and measures one document (see the type remarks).</summary>
    /// <param name="source">The reader's document, with its layer sets, units and basis.</param>
    /// <param name="identity">The source identity the composition records (the asset path).</param>
    /// <param name="cancellationToken">Checked through every step.</param>
    /// <returns>The presentable document, its framing bounds and what the lowering hid.</returns>
    /// <exception cref="NotSupportedException">A declaration or budget the preview refuses (see the type remarks).</exception>
    /// <exception cref="InvalidDataException">The document draws no geometry, or Shared's admission refuses it.</exception>
    internal static NativeDocumentLoweringResult Lower(ModelDocument source, string identity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(identity);
        cancellationToken.ThrowIfCancellationRequested();
        if (source.ReflectedFaces is not null)
        {
            throw new NotSupportedException("the document declares a reflected-face rule, which the preview does not apply");
        }

        var rotation = UpRotation(source.SourceBasis);
        var hidden = new HashSet<string>(StringComparer.Ordinal);
        foreach (var set in source.LayerSets)
        {
            if (!set.DefaultOn)
            {
                hidden.Add(set.Id);
            }
        }

        var layers = WorldSceneLayerLowering.Lower(source, identity, hidden, cancellationToken);
        var forms = WorldSceneSourceLowering.Lower(layers.Document, identity, cancellationToken);
        var placement = new ModelScenePlacement(PlacementIdentity, forms.Document, rotation);
        var composed = ModelSceneComposer.Compose(source.Name, [placement], PresentedUnits(forms.Document.Units), null,
            identity, cancellationToken).Document;
        var pixels = PixelBytes(composed);
        if (pixels > MaximumPixelBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"its textures decode to {pixels} RGBA bytes, more than the native preview's {MaximumPixelBytes}-byte allowance"));
        }

        var bounds = Measure(composed, cancellationToken) ??
                     throw new InvalidDataException("the document draws no indexed geometry to frame");
        var (nodes, triangles) = DrawnGeometry(composed);
        var hiddenSets = layers.Sets.Where(static set => !set.IsDrawn && set.MemberCount > 0)
            .Select(static set => set.Id).ToArray();
        return new NativeDocumentLoweringResult(composed, bounds, hiddenSets, layers.HiddenNodeCount, nodes, triangles,
            composed.Images.Count, pixels);
    }

    /// <summary>
    ///     The units the composed preview declares: the source's when it declares one unit per unit, else the factor-one
    ///     fallback (see the type remarks), which the presenter's pose stage admits where a declared factor other than one
    ///     would need a writer's conversion.
    /// </summary>
    /// <param name="declared">The source document's units, or null.</param>
    /// <returns>The units to compose under.</returns>
    internal static SceneUnits PresentedUnits(SceneUnits? declared)
    {
        return declared is { MetersPerUnit: 1.0 } ? declared : new SceneUnits(1.0);
    }

    /// <summary>
    ///     The rotation carrying a declared basis's up axis onto +Y without reflecting: identity for an absent basis, one
    ///     without both an up and a forward axis, or +Y up; the half turn about the authored right axis (or forward when
    ///     right is absent) for -Y up; otherwise the minimum cardinal rotation about up x Y, exactly the signed permutation
    ///     Shared's GLB writer builds.
    /// </summary>
    /// <param name="basis">The source basis, or null.</param>
    /// <returns>The row-vector rotation.</returns>
    /// <exception cref="NotSupportedException">The basis is left-handed, or its axes are not orthogonal unit cardinals.</exception>
    internal static Matrix4x4 UpRotation(SceneSourceBasis? basis)
    {
        if (basis is null)
        {
            return Matrix4x4.Identity;
        }

        if (basis.Handedness == SceneHandedness.LeftHanded)
        {
            throw new NotSupportedException("the document declares a left-handed basis; the preview does not reflect");
        }

        // As the writer: a basis without both an up and a forward axis is an unknown one, presented as stored.
        if (basis.Up is not { } up || basis.Forward is not { } forward)
        {
            return Matrix4x4.Identity;
        }

        // Two unit cardinal directions are orthogonal exactly when neither is the other or its opposite.
        if (!IsCardinal(up) || !IsCardinal(forward) || up == forward || up == -forward)
        {
            throw new NotSupportedException("the document's basis axes are not orthogonal unit cardinal directions");
        }

        if (up == Vector3.UnitY)
        {
            return Matrix4x4.Identity;
        }

        if (up == -Vector3.UnitY)
        {
            var axis = basis.Right ?? forward;
            return FromRows(2 * axis * Vector3.Dot(axis, Vector3.UnitX) - Vector3.UnitX,
                2 * axis * Vector3.Dot(axis, Vector3.UnitY) - Vector3.UnitY,
                2 * axis * Vector3.Dot(axis, Vector3.UnitZ) - Vector3.UnitZ);
        }

        var turn = Vector3.Cross(up, Vector3.UnitY);
        return FromRows(Vector3.Cross(turn, Vector3.UnitX) + turn * Vector3.Dot(turn, Vector3.UnitX),
            Vector3.Cross(turn, Vector3.UnitY) + turn * Vector3.Dot(turn, Vector3.UnitY),
            Vector3.Cross(turn, Vector3.UnitZ) + turn * Vector3.Dot(turn, Vector3.UnitZ));
    }

    /// <summary>
    ///     The retained RGBA8 bytes the presenter would decode for every image (level zero from its PNG header, plus its
    ///     authored lower levels), refusing an image whose encoded PNG exceeds <see cref="MaximumEncodedImageBytes" />.
    /// </summary>
    /// <param name="document">The lowered document, whose images are legacy PNG images.</param>
    /// <returns>The total.</returns>
    /// <exception cref="NotSupportedException">One image's PNG is larger than the presenter copies.</exception>
    internal static long PixelBytes(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        long total = 0;
        foreach (var image in document.Images)
        {
            if (image.ByteLength > MaximumEncodedImageBytes)
            {
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"the image {image.Name} is a {image.ByteLength}-byte PNG, more than the native preview's " +
                    $"{MaximumEncodedImageBytes}-byte limit"));
            }

            var png = image.LegacyContent;
            if (png.Length >= PngWidthOffset + 8)
            {
                total += 4L * BinaryPrimitives.ReadUInt32BigEndian(png[PngWidthOffset..]) *
                         BinaryPrimitives.ReadUInt32BigEndian(png[(PngWidthOffset + 4)..]);
            }

            foreach (var level in image.MipLevels)
            {
                total += 4L * level.Width * level.Height;
            }
        }

        return total;
    }

    /// <summary>The drawn nodes (visible, with a mesh) and the triangles their meshes index.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The node and triangle counts.</returns>
    internal static (int Nodes, long Triangles) DrawnGeometry(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var nodes = 0;
        long triangles = 0;
        foreach (var node in document.Nodes)
        {
            if (!node.Visible || node.MeshIndex is not { } mesh)
            {
                continue;
            }

            nodes++;
            foreach (var primitive in document.Meshes[mesh].Primitives)
            {
                triangles += primitive.Indices.Count / 3;
            }
        }

        return (nodes, triangles);
    }

    /// <summary>The default scene's rest-pose bounds, through the pose and presentation admission the presenter runs.</summary>
    private static Bounds3? Measure(ModelDocument document, CancellationToken cancellationToken)
    {
        var evaluator = new ScenePoseEvaluator(document, cancellationToken);
        var pose = evaluator.CreateWorkspace(document.DefaultSceneIndex, PoseWorkspaceBytes, cancellationToken);
        evaluator.EvaluateRest(pose, cancellationToken);
        return new ScenePresentationWorkspace(document, document.DefaultSceneIndex, cancellationToken)
            .MeasureBounds(pose, cancellationToken);
    }

    /// <summary>Recognizes exactly one signed unit component.</summary>
    private static bool IsCardinal(Vector3 value)
    {
        return value == Vector3.UnitX || value == -Vector3.UnitX || value == Vector3.UnitY ||
               value == -Vector3.UnitY || value == Vector3.UnitZ || value == -Vector3.UnitZ;
    }

    /// <summary>A row-vector rotation from the images of the three unit axes.</summary>
    private static Matrix4x4 FromRows(Vector3 x, Vector3 y, Vector3 z)
    {
        return new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1);
    }
}
