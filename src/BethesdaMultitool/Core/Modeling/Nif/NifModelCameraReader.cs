using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Cut 2: types every NiCamera block placed in the scene graph as one Shared <see cref="SceneCamera" /> in ascending
///     block order, placed by every occurrence of the block's own node (<see cref="NifModelNodeReader.WithCameras" />),
///     and keeps every stored camera field in one <see cref="Kind" /> native row per camera.
/// </summary>
/// <remarks>
///     <para>
///         Lens: <see cref="NifModelCameraLens" /> (perspective from the frustum, orthographic when the stored byte is
///         not zero; ReverseEngineered). Frame: the camera node's local rotation is post-multiplied by P
///         (<see cref="NifModelCameraBasis" />; ReverseEngineered), declared on the node as its
///         <see cref="SceneNode.RestPoseProvenance" />; the node keeps its name, role and every other placement. The
///         camera's name is the node's display name (a palette name when the block has none).
///     </para>
///     <para>
///         Refused, with the coverage reason and a <see cref="RefusedDiagnostic" /> (the block stays native and its node
///         stays placed): a non-zero screen-polygon or screen-texture count
///         (<see cref="NifModelCoverage.CameraScreenLinksReason" />: <c>NiCamera::LoadBinary</c>, FNV PC 0xA71450, reads
///         that many link IDs after each count through 0xA64670, which nif.xml does not model, so the fields after the
///         first such count are not where nif.xml puts them); a camera block that did not decode exactly
///         (<see cref="NifModelCoverage.CameraDecodeReason" />); a frustum outside the lens domain
///         (<see cref="NifModelCoverage.CameraLensReason" />); a node whose rotation a clip drives
///         (<see cref="NifModelCoverage.CameraAnimatedFrameReason" />: the basis change would have to be composed into
///         every rotation key; translation and the uniform NIF scale commute with it and are allowed); and a node a skin
///         binds as a joint (<see cref="NifModelCoverage.CameraJointReason" />). No retail camera meets any of them
///         (TestOutput/cut2-nif-cameras-20261002/MEASURE.md: 627 of 627 walked cameras). Since cut-2 package K8 a camera
///         whose version stores no Camera Flags (before 10.1.0.0: NetImmerse 4.0.0.2 also stores no orthographic flag and
///         no screen-texture count) is refused with <see cref="NifModelCoverage.CameraLegacyLayoutReason" />: the lens of
///         that layout is not mapped (Morrowind's five cameras, in its first-person skeleton files).
///     </para>
///     <para>
///         Reported, the camera still typed: an off-center frustum (<see cref="LensShiftDiagnostic" />, Degraded: the
///         shift is dropped, the extents kept, and every image point moves by exactly the reported normalized-device
///         offset); a viewport that is not the full window, a LOD Adjust that is not 1, or a Scene link
///         (<see cref="NativeFieldsDiagnostic" />, Metadata: no Shared or glTF counterpart, kept in the native row). The
///         Camera Flags are kept in the row without a diagnostic: <c>NiCamera::LoadBinary</c> reads them into a local it
///         never stores. Every BSFrustumFOVController gets a <see cref="FieldOfViewDiagnostic" />: Shared has no camera
///         lens property track, so the animated field of view is Dropped (the controller, its interpolator and its key
///         data keep <see cref="NifModelCoverage.CameraFovReason" />, <see cref="NifModelAnimationCoverage" />), and its
///         clock, interpolator and key facts join the target camera's row.
///     </para>
///     <para>
///         Which cameras the engine consumes is recorded as evidence and does not change the mapping (read A section 4,
///         read B Q4): only the VATS camera loader (0x58C5D0) reads a file NiCamera, the root's first child, and per frame
///         copies its Left, Right, Top and Bottom into the main camera with Left and Right scaled by (W/H)/(4/3)
///         (0x58CF60), keeping the main camera's Near and Far; Camera1st and Camera3rd are node-name lookups on the player
///         skeletons (0x94E1D0), the scope wobble reads its root's rotation (0x8D6970), and the gambling-table, inventory
///         and FO3 cutscene cameras are not read as cameras. The document carries each camera's own projection.
///     </para>
/// </remarks>
internal static class NifModelCameraReader
{
    /// <summary>The per-camera native row kind.</summary>
    public const string Kind = "bmt.nif.camera";

    /// <summary>The payload version of <see cref="Kind" /> rows.</summary>
    public const int PayloadVersion = 1;

    /// <summary>Diagnostic code for a placed NiCamera kept native without a <see cref="SceneCamera" />.</summary>
    public const string RefusedDiagnostic = "bmt.nif.camera-refused";

    /// <summary>Diagnostic code for an off-center frustum whose lens shift the centered lens drops (Degraded).</summary>
    public const string LensShiftDiagnostic = "bmt.nif.camera-lens-shift";

    /// <summary>Diagnostic code for a BSFrustumFOVController, whose animated field of view no clip carries (Dropped).</summary>
    public const string FieldOfViewDiagnostic = "bmt.nif.camera-fov-animation";

    /// <summary>Diagnostic code for camera fields with no Shared or glTF counterpart that are not at their defaults.</summary>
    public const string NativeFieldsDiagnostic = "bmt.nif.camera-native-fields";

    /// <summary>The camera block type.</summary>
    public const string CameraType = "NiCamera";

    /// <summary>The camera field-of-view controller type.</summary>
    public const string FieldOfViewControllerType = "BSFrustumFOVController";

    /// <summary>The most camera diagnostics one file gets; the rest are counted in one more row.</summary>
    public const int MaximumDiagnostics = 64;

    /// <summary>The rule the field-of-view rows and diagnostics state for BSFrustumFOVController.</summary>
    public const string FieldOfViewRule =
        "BSFrustumFOVController::Update (FNV PC 0xA42DC0) sets Left = -v, Right = v, Top = 0.75 v, Bottom = -0.75 v " +
        "from the interpolated value v, keeps Near, Far and the projection and calls NiCamera::SetViewFrustum " +
        "(0xA6FAF0): yfov(t) = 2 atan(0.75 v(t)) at a 4:3 aspect";

    /// <summary>The perspective lens rule the camera rows state.</summary>
    public const string PerspectiveRule =
        "yfov = 2 atan((T - B) / 2), aspectRatio = (R - L) / (T - B), znear = N, zfar = F (L, R, T, B at unit distance; " +
        "NiDX9Renderer::Do_SetCameraData 0xE6C780, NiCamera::WorldToCameraMatrix 0xA70BA0)";

    /// <summary>The orthographic lens rule the camera rows state.</summary>
    public const string OrthographicRule =
        "xmag = (R - L) / 2, ymag = (T - B) / 2, znear = N, zfar = F (NiDX9Renderer::Do_SetCameraData 0xE6C780)";

    /// <summary>Types the placed cameras of one file.</summary>
    /// <param name="state">The read state.</param>
    /// <param name="graph">The placed node graph (meshes, skins and joints applied).</param>
    /// <param name="clips">The animation stage's clips, which decide whether a camera node's rotation is driven.</param>
    /// <param name="cancellationToken">Observed per block.</param>
    /// <returns>The cameras, their placements, dispositions, rows and diagnostics.</returns>
    public static NifModelCameraResult Read(NifModelReadState state, NifModelNodeGraph graph,
        IReadOnlyList<SceneAnimation> clips, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(clips);
        var rotationDriven = RotationDrivenNodes(clips, cancellationToken);
        var controllers = FieldOfViewControllers(state, cancellationToken);
        var cameras = new List<SceneCamera>();
        var placements = new Dictionary<int, NifModelCameraPlacement>();
        var dispositions = new Dictionary<int, NifModelBlockDisposition>();
        var rows = new List<SceneNativeState>();
        var diagnostics = new List<SceneDiagnostic>();
        var cameraByBlock = new Dictionary<int, int>();
        foreach (var block in graph.FactsByBlock.Keys.Order())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var facts = graph.FactsByBlock[block];
            if (!state.Schema.Inherits(facts.TypeName, CameraType))
            {
                continue;
            }

            var decoded = state.Blocks[block];
            var occurrences = graph.OccurrencesByBlock[block];
            var fields = ReadFields(decoded);
            var lens = fields is null ? null : NifModelCameraLens.Map(fields.Frustum);
            if (Refusal(decoded, fields, lens, occurrences, graph, rotationDriven) is { } refusal)
            {
                dispositions[block] = NifModelBlockDisposition.NativeOnly(refusal.Reason);
                diagnostics.Add(new SceneDiagnostic(RefusedDiagnostic, DocumentText.Raw(string.Create(
                    CultureInfo.InvariantCulture,
                    $"NiCamera block {block} is kept as native state with no SceneCamera: {refusal.Reason} " +
                    $"({refusal.Detail}). Its node stays placed."))));
                continue;
            }

            var mapped = lens!;
            var stored = fields!;
            var index = cameras.Count;
            cameras.Add(mapped.Perspective is { } perspective
                ? new SceneCamera(facts.Name, perspective)
                : new SceneCamera(facts.Name, orthographic: mapped.Orthographic));
            var transform = NifModelCameraBasis.Resolve(facts);
            var location = Location(state, decoded);
            placements[block] = new NifModelCameraPlacement(index, transform,
                new SceneRestPoseProvenance(SceneValueProvenance.ReverseEngineered, false, NifModelCameraBasis.Evidence,
                    location));
            dispositions[block] = NifModelBlockDisposition.Typed;
            cameraByBlock[block] = index;
            if (mapped.HasShift)
            {
                diagnostics.Add(ShiftDiagnostic(index, block, stored.Frustum, mapped));
            }

            if (NativeFieldsText(stored) is { } nativeFields)
            {
                diagnostics.Add(new SceneDiagnostic(NativeFieldsDiagnostic, DocumentText.Raw(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Camera {index} (NiCamera block {block}): {nativeFields}. They have no Shared or glTF " +
                    $"counterpart and are kept only in its {Kind} native row (Metadata)."))));
            }

            var targeting = controllers.Where(controller => controller.Target == block).ToList();
            rows.Add(new SceneNativeState(new SceneElementRef(SceneElementKind.Camera, index), Kind, PayloadVersion,
                Payload(index, decoded, facts, occurrences, stored, mapped, transform, targeting).ToJsonString(),
                location));
        }

        foreach (var controller in controllers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            diagnostics.Add(FieldOfViewDiagnosticFor(state, controller, cameraByBlock));
        }

        return new NifModelCameraResult(cameras.AsReadOnly(), placements, dispositions, rows.AsReadOnly(),
            Bounded(diagnostics));
    }

    /// <summary>
    ///     The node indices a clip drives the rotation of: a rotation transform track that is Keyed or Constant (a
    ///     Constant track holds the stored static rotation, in the NiCamera frame), an Euler rotation track or a full
    ///     matrix track. A NotDriven rotation track leaves the authored rest rotation, which carries the basis change, and
    ///     translation and scale tracks commute with the local post-rotation (NIF scale keys are uniform, replicated to
    ///     (s, s, s)).
    /// </summary>
    internal static HashSet<int> RotationDrivenNodes(IReadOnlyList<SceneAnimation> clips,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(clips);
        var nodes = new HashSet<int>();
        foreach (var clip in clips)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var track in clip.TransformTracks)
            {
                if (track.Property == SceneTransformProperty.Rotation &&
                    track.State != SceneAnimationChannelState.NotDriven)
                {
                    nodes.Add(track.NodeIndex);
                }
            }

            foreach (var track in clip.EulerRotationTracks)
            {
                nodes.Add(track.NodeIndex);
            }

            foreach (var track in clip.MatrixTracks)
            {
                nodes.Add(track.NodeIndex);
            }
        }

        return nodes;
    }

    /// <summary>The first refusal that applies, in the documented order, or null when the camera is typed.</summary>
    private static CameraRefusal? Refusal(NifDecodedBlock decoded, CameraFields? fields, NifModelCameraLensResult? lens,
        IReadOnlyList<int> occurrences, NifModelNodeGraph graph, HashSet<int> rotationDriven)
    {
        var polygons = ReadInteger(decoded.Root, "Num Screen Polygons");
        var textures = ReadInteger(decoded.Root, "Num Screen Textures");
        if (polygons is { Value: not 0 } screenPolygons)
        {
            return new CameraRefusal(NifModelCoverage.CameraScreenLinksReason, string.Create(CultureInfo.InvariantCulture,
                $"Num Screen Polygons is {screenPolygons.Value}"));
        }

        if (polygons is not null && textures is { Value: not 0 } screenTextures)
        {
            return new CameraRefusal(NifModelCoverage.CameraScreenLinksReason, string.Create(CultureInfo.InvariantCulture,
                $"Num Screen Textures is {screenTextures.Value}"));
        }

        if (decoded.IsComplete && fields is null && !decoded.Root.TryGet("Camera Flags", out _))
        {
            // Cut-2 package K8: before 10.1.0.0 the camera stores no Camera Flags, orthographic flag or screen textures.
            return new CameraRefusal(NifModelCoverage.CameraLegacyLayoutReason,
                "the block stores no Camera Flags field (nif.xml: since 10.1.0.0)");
        }

        if (!decoded.IsComplete || fields is null)
        {
            var detail = decoded.Failure?.Message ??
                         (decoded.Problems.Count > 0
                             ? decoded.Problems[0].Message
                             : string.Create(CultureInfo.InvariantCulture,
                                 $"consumed {decoded.ConsumedBytes} of {decoded.Size} bytes"));
            return new CameraRefusal(NifModelCoverage.CameraDecodeReason,
                detail.Length <= 1024 ? detail : detail[..1024] + " [truncated]");
        }

        if (lens is { Refusal: { } lensRefusal })
        {
            return new CameraRefusal(NifModelCoverage.CameraLensReason, string.Create(CultureInfo.InvariantCulture,
                $"{lensRefusal}: left {fields.Frustum.Left:R}, right {fields.Frustum.Right:R}, top {fields.Frustum.Top:R}, " +
                $"bottom {fields.Frustum.Bottom:R}, near {fields.Frustum.Near:R}, far {fields.Frustum.Far:R}, orthographic " +
                $"byte {fields.Frustum.OrthographicByte}"));
        }

        var driven = occurrences.Where(rotationDriven.Contains).ToList();
        if (driven.Count > 0)
        {
            return new CameraRefusal(NifModelCoverage.CameraAnimatedFrameReason, string.Create(
                CultureInfo.InvariantCulture, $"node {driven[0]} has a rotation, Euler or matrix track"));
        }

        var joint = occurrences.Where(occurrence => graph.Nodes[occurrence].Role == SceneNodeRole.Joint).ToList();
        return joint.Count > 0
            ? new CameraRefusal(NifModelCoverage.CameraJointReason, string.Create(CultureInfo.InvariantCulture,
                $"node {joint[0]} is a skin joint"))
            : null;
    }

    /// <summary>Every stored NiCamera field after the NiAVObject ones, or null when one did not decode with its shape.</summary>
    private static CameraFields? ReadFields(NifDecodedBlock block)
    {
        var root = block.Root;
        if (ReadInteger(root, "Camera Flags") is not { } flags ||
            ReadFloat(root, "Frustum Left") is not { } left || ReadFloat(root, "Frustum Right") is not { } right ||
            ReadFloat(root, "Frustum Top") is not { } top || ReadFloat(root, "Frustum Bottom") is not { } bottom ||
            ReadFloat(root, "Frustum Near") is not { } near || ReadFloat(root, "Frustum Far") is not { } far ||
            ReadInteger(root, "Use Orthographic Projection") is not { } orthographic ||
            ReadFloat(root, "Viewport Left") is not { } viewportLeft ||
            ReadFloat(root, "Viewport Right") is not { } viewportRight ||
            ReadFloat(root, "Viewport Top") is not { } viewportTop ||
            ReadFloat(root, "Viewport Bottom") is not { } viewportBottom ||
            ReadFloat(root, "LOD Adjust") is not { } lodAdjust ||
            !root.TryGet("Scene", out var sceneValue) || sceneValue is not NifRefValue scene ||
            ReadInteger(root, "Num Screen Polygons") is not { } polygons ||
            ReadInteger(root, "Num Screen Textures") is not { } textures)
        {
            return null;
        }

        return new CameraFields(flags.Value,
            new NifModelCameraFrustum(left, right, top, bottom, near, far, (byte)orthographic.RawBits),
            viewportLeft, viewportRight, viewportTop, viewportBottom, lodAdjust, scene.Index, polygons.Value,
            textures.Value);
    }

    private static float? ReadFloat(NifStructValue owner, string field)
    {
        return owner.TryGet(field, out var value) && value is NifFloatValue single ? single.Value : null;
    }

    private static NifIntegerValue? ReadInteger(NifStructValue owner, string field)
    {
        return owner.TryGet(field, out var value) ? value as NifIntegerValue : null;
    }

    private static int? ReadLink(NifStructValue owner, string field)
    {
        return owner.TryGet(field, out var value) && value is NifRefValue link ? link.Index : null;
    }

    /// <summary>The non-default fields without a Shared or glTF counterpart, listed, or null when there is none.</summary>
    private static string? NativeFieldsText(CameraFields fields)
    {
        var parts = new List<string>();
        if (BitConverter.SingleToUInt32Bits(fields.ViewportLeft) != 0u ||
            BitConverter.SingleToUInt32Bits(fields.ViewportRight) != BitConverter.SingleToUInt32Bits(1f) ||
            BitConverter.SingleToUInt32Bits(fields.ViewportTop) != BitConverter.SingleToUInt32Bits(1f) ||
            BitConverter.SingleToUInt32Bits(fields.ViewportBottom) != 0u)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture,
                $"the viewport (left {fields.ViewportLeft:R}, right {fields.ViewportRight:R}, top {fields.ViewportTop:R}, " +
                $"bottom {fields.ViewportBottom:R}; a window-normalized rectangle from the bottom-left, " +
                $"NiDX9Renderer::Do_SetCameraData 0xE6C780), which is not the full window"));
        }

        if (BitConverter.SingleToUInt32Bits(fields.LodAdjust) != BitConverter.SingleToUInt32Bits(1f))
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"LOD Adjust {fields.LodAdjust:R}"));
        }

        if (fields.Scene >= 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"the Scene link to block {fields.Scene}"));
        }

        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    private static SceneDiagnostic ShiftDiagnostic(int index, int block, NifModelCameraFrustum frustum,
        NifModelCameraLensResult lens)
    {
        return new SceneDiagnostic(LensShiftDiagnostic, DocumentText.Raw(string.Create(CultureInfo.InvariantCulture,
            $"Camera {index} (NiCamera block {block}) has an off-center frustum (left {frustum.Left:R}, right " +
            $"{frustum.Right:R}, top {frustum.Top:R}, bottom {frustum.Bottom:R}). Shared and glTF lenses have no " +
            $"shift, so the camera keeps the extents with the center dropped (Degraded): every image point moves by " +
            $"exactly ({lens.ShiftX:R}, {lens.ShiftY:R}) in normalized device coordinates, half of that as a fraction " +
            $"of the image width and height. The stored frustum stays in its {Kind} native row.")));
    }

    private static SceneDiagnostic FieldOfViewDiagnosticFor(NifModelReadState state, FieldOfViewController controller,
        IReadOnlyDictionary<int, int> cameraByBlock)
    {
        var data = controller.Data is { } dataBlock
            ? ", key data " + dataBlock.ToString(CultureInfo.InvariantCulture)
            : "";
        var blocks = string.Create(CultureInfo.InvariantCulture,
            $"BSFrustumFOVController block {controller.Block} (interpolator {controller.Interpolator}{data})");
        string target;
        if (cameraByBlock.TryGetValue(controller.Target, out var camera))
        {
            target = string.Create(CultureInfo.InvariantCulture,
                $"animates the field of view of camera {camera} (NiCamera block {controller.Target}), which no clip " +
                $"carries (Dropped): Shared has no camera lens property track (ScenePropertyKind has no camera " +
                $"member). The camera keeps its stored frustum and the row lists the controller");
        }
        else if ((uint)controller.Target < (uint)state.Blocks.Count &&
                 state.Schema.Inherits(state.Blocks[controller.Target].Type, CameraType))
        {
            target = string.Create(CultureInfo.InvariantCulture,
                $"targets NiCamera block {controller.Target}, which is not typed");
        }
        else
        {
            target = (uint)controller.Target < (uint)state.Blocks.Count
                ? string.Create(CultureInfo.InvariantCulture,
                    $"targets block {controller.Target} ({state.Blocks[controller.Target].Type}), which is not an " +
                    $"NiCamera (BSFrustumFOVController::InterpTargetIsCorrectType, 0xA42D90, requires one)")
                : string.Create(CultureInfo.InvariantCulture,
                    $"has no target block ({controller.Target})");
        }

        return new SceneDiagnostic(FieldOfViewDiagnostic, DocumentText.Raw(string.Create(CultureInfo.InvariantCulture,
            $"{blocks} {target}. {FieldOfViewRule}. The controller, interpolator and key data stay native " +
            $"(\"{NifModelCoverage.CameraFovReason}\").")));
    }

    /// <summary>Every BSFrustumFOVController of the file, in block order, with the facts a camera row lists.</summary>
    private static List<FieldOfViewController> FieldOfViewControllers(NifModelReadState state,
        CancellationToken cancellationToken)
    {
        var controllers = new List<FieldOfViewController>();
        for (var block = 0; block < state.Blocks.Count; block++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var decoded = state.Blocks[block];
            if (!state.Schema.Inherits(decoded.Type, FieldOfViewControllerType))
            {
                continue;
            }

            var root = decoded.Root;
            var target = ReadLink(root, "Target") ?? -1;
            var interpolator = ReadLink(root, "Interpolator") ?? -1;
            var facts = new JsonObject
            {
                ["block"] = block,
                ["type"] = decoded.Type,
                ["flags"] = ReadInteger(root, "Flags") is { } flags ? JsonValue.Create(flags.RawBits) : null,
                ["frequency"] = FloatJson(root, "Frequency"),
                ["phase"] = FloatJson(root, "Phase"),
                ["startTime"] = FloatJson(root, "Start Time"),
                ["stopTime"] = FloatJson(root, "Stop Time"),
                ["interpolator"] = interpolator,
                ["decodeComplete"] = decoded.IsComplete
            };
            int? data = null;
            if ((uint)interpolator < (uint)state.Blocks.Count)
            {
                var interpolatorBlock = state.Blocks[interpolator];
                facts["interpolatorType"] = interpolatorBlock.Type;
                if (state.Schema.Inherits(interpolatorBlock.Type, "NiFloatInterpolator"))
                {
                    facts["value"] = FloatJson(interpolatorBlock.Root, "Value");
                    data = ReadLink(interpolatorBlock.Root, "Data");
                    facts["data"] = data;
                    if (data is { } dataBlock && (uint)dataBlock < (uint)state.Blocks.Count)
                    {
                        var keyData = state.Blocks[dataBlock];
                        facts["dataType"] = keyData.Type;
                        if (keyData.Root.TryGet("Data", out var group) && group is NifStructValue keys)
                        {
                            facts["numKeys"] = ReadInteger(keys, "Num Keys") is { } count ? JsonValue.Create(count.Value) : null;
                            facts["keyType"] = ReadInteger(keys, "Interpolation") is { } keyType ? JsonValue.Create(keyType.Value) : null;
                        }
                    }
                }
            }

            facts["typed"] = false;
            facts["reason"] = NifModelCoverage.CameraFovReason;
            facts["rule"] = FieldOfViewRule;
            controllers.Add(new FieldOfViewController(block, target, interpolator, data, facts));
        }

        return controllers;
    }

    private static JsonNode? FloatJson(NifStructValue owner, string field)
    {
        return ReadFloat(owner, field) is { } value ? NifModelNativeValues.Float(value) : null;
    }

    /// <summary>The <see cref="Kind" /> payload of one typed camera.</summary>
    private static JsonObject Payload(int index, NifDecodedBlock decoded, NifModelNodeFacts facts,
        IReadOnlyList<int> occurrences, CameraFields fields, NifModelCameraLensResult lens,
        NifModelTransformResult transform, IReadOnlyList<FieldOfViewController> controllers)
    {
        var frustum = fields.Frustum;
        var lensJson = new JsonObject
        {
            ["projection"] = lens.Perspective is not null ? "perspective" : "orthographic",
            ["rule"] = lens.Perspective is not null ? PerspectiveRule : OrthographicRule,
            ["provenance"] = nameof(SceneValueProvenance.ReverseEngineered),
            ["symmetric"] = frustum.IsSymmetric,
            ["shift"] = new JsonArray(NifModelNativeValues.Double(lens.ShiftX), NifModelNativeValues.Double(lens.ShiftY))
        };
        if (lens.Perspective is { } perspective)
        {
            lensJson["yfov"] = NifModelNativeValues.Double(perspective.VerticalFieldOfViewRadians);
            lensJson["aspectRatio"] = NifModelNativeValues.Double(perspective.AspectRatio!.Value);
            lensJson["znear"] = NifModelNativeValues.Double(perspective.NearPlane);
            lensJson["zfar"] = NifModelNativeValues.Double(perspective.FarPlane!.Value);
        }
        else
        {
            var orthographic = lens.Orthographic!;
            lensJson["xmag"] = NifModelNativeValues.Double(orthographic.XMagnitude);
            lensJson["ymag"] = NifModelNativeValues.Double(orthographic.YMagnitude);
            lensJson["znear"] = NifModelNativeValues.Double(orthographic.NearPlane);
            lensJson["zfar"] = NifModelNativeValues.Double(orthographic.FarPlane);
        }

        var rotation = NifModelCameraBasis.PostMultiply(facts.RowMajorRotation);
        var p = NifModelCameraBasis.Rotation;
        var basis = new JsonObject
        {
            ["rule"] = "R P: the stored rotation's columns (c2, c1, -c0), P = R_y(-90 deg)",
            ["provenance"] = nameof(SceneValueProvenance.ReverseEngineered),
            ["p"] = new JsonArray(NifModelNativeValues.Float(p.X), NifModelNativeValues.Float(p.Y),
                NifModelNativeValues.Float(p.Z), NifModelNativeValues.Float(p.W)),
            ["rotationRowMajor"] = new JsonArray(rotation.Select(v => (JsonNode?)NifModelNativeValues.Float(v)).ToArray()),
            ["transformKind"] = transform.Kind.ToString(),
            ["quaternion"] = transform.Trs is { } trs
                ? new JsonArray(NifModelNativeValues.Float(trs.Rotation.X), NifModelNativeValues.Float(trs.Rotation.Y),
                    NifModelNativeValues.Float(trs.Rotation.Z), NifModelNativeValues.Float(trs.Rotation.W))
                : null
        };
        return new JsonObject
        {
            ["camera"] = index,
            ["block"] = decoded.Index,
            ["type"] = decoded.Type,
            ["occurrences"] = NifModelNativeValues.Integers(occurrences),
            ["name"] = facts.Name,
            ["nameSource"] = facts.NameSource,
            ["cameraFlags"] = fields.CameraFlags,
            ["frustum"] = new JsonObject
            {
                ["left"] = NifModelNativeValues.Float(frustum.Left),
                ["right"] = NifModelNativeValues.Float(frustum.Right),
                ["top"] = NifModelNativeValues.Float(frustum.Top),
                ["bottom"] = NifModelNativeValues.Float(frustum.Bottom),
                ["near"] = NifModelNativeValues.Float(frustum.Near),
                ["far"] = NifModelNativeValues.Float(frustum.Far)
            },
            ["orthographicByte"] = frustum.OrthographicByte,
            ["orthographic"] = frustum.IsOrthographic,
            ["viewport"] = new JsonObject
            {
                ["left"] = NifModelNativeValues.Float(fields.ViewportLeft),
                ["right"] = NifModelNativeValues.Float(fields.ViewportRight),
                ["top"] = NifModelNativeValues.Float(fields.ViewportTop),
                ["bottom"] = NifModelNativeValues.Float(fields.ViewportBottom)
            },
            ["lodAdjust"] = NifModelNativeValues.Float(fields.LodAdjust),
            ["scene"] = fields.Scene,
            ["numScreenPolygons"] = fields.ScreenPolygons,
            ["numScreenTextures"] = fields.ScreenTextures,
            ["lens"] = lensJson,
            ["basis"] = basis,
            ["fovControllers"] = new JsonArray(controllers.Select(c => (JsonNode?)c.Facts.DeepClone()).ToArray())
        };
    }

    private static SceneSourceLocation Location(NifModelReadState state, NifDecodedBlock block)
    {
        var owner = state.Item.Reference;
        return new SceneSourceLocation(owner.SourceId, NifModelCoverage.Identity(block.Index), block.Offset, block.Size,
            owner);
    }

    /// <summary>At most <see cref="MaximumDiagnostics" /> rows, plus one counting the rest.</summary>
    private static IReadOnlyList<SceneDiagnostic> Bounded(List<SceneDiagnostic> diagnostics)
    {
        if (diagnostics.Count <= MaximumDiagnostics)
        {
            return diagnostics.AsReadOnly();
        }

        var kept = diagnostics.Take(MaximumDiagnostics).ToList();
        kept.Add(new SceneDiagnostic(RefusedDiagnostic, DocumentText.Raw(string.Create(CultureInfo.InvariantCulture,
            $"{diagnostics.Count - MaximumDiagnostics} more camera diagnostic(s) are not listed; see the {Kind} rows " +
            $"and the coverage of the NiCamera and BSFrustumFOVController blocks."))));
        return kept.AsReadOnly();
    }

    /// <summary>Why a placed NiCamera is not typed: the coverage reason and the specifics for the diagnostic.</summary>
    private readonly record struct CameraRefusal(string Reason, string Detail);

    /// <summary>Every stored NiCamera field after the NiAVObject ones.</summary>
    private sealed record CameraFields(
        long CameraFlags,
        NifModelCameraFrustum Frustum,
        float ViewportLeft,
        float ViewportRight,
        float ViewportTop,
        float ViewportBottom,
        float LodAdjust,
        int Scene,
        long ScreenPolygons,
        long ScreenTextures);

    /// <summary>One BSFrustumFOVController: its block, target, interpolator, key data and row facts.</summary>
    private sealed record FieldOfViewController(int Block, int Target, int Interpolator, int? Data, JsonObject Facts);
}
