using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using static BethesdaMultitool.Tests.Core.Modeling.RealAsset.NifModelOracleSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Hop A1's camera family (cut 2): the reader's typed cameras and their <c>bmt.nif.camera</c> rows against the
///     independent probe's <c>cameras</c> expectation (tools/scripts/nif_cover_expectations.py over
///     tools/scripts/nif_feature_probe.py) and against the engine's arithmetic. Every mismatch is returned, so a test can
///     run the same comparison on a mutated expectation, or on a document with the basis change undone, as its control.
/// </summary>
/// <remarks>
///     <para>
///         Per probe camera (keyed by block index): the reader typed a camera on that block; the row's camera flags, the
///         six frustum floats, the orthographic byte, the viewport, LOD Adjust, the Scene link and both screen counts
///         equal the probe's bit for bit; the lens kind follows the orthographic byte; the lens follows the engine's
///         projection (TestOutput/cut2-nif-cameras-20261002/re: NiDX9Renderer::Do_SetCameraData builds _11 = 2/(R-L) and
///         _22 = 2/(T-B) from the extents at unit distance): the glTF projection scales 1/(aspect tan(yfov/2)) and
///         1/tan(yfov/2), or 1/xmag and 1/ymag, equal them within 1e-12 relative, and znear and zfar are the stored
///         distances; the symmetry flag and the dropped shift ((R+L)/(R-L), (T+B)/(T-B)) follow the probe's floats;
///         every occurrence the probe walked (each path from a footer root, in pre-order) is a document node whose world
///         -Z, +Y and +X equal the engine's view direction, up and right (columns 0, 1 and 2 of the world rotation the
///         probe composed in double) within <see cref="AxisTolerance" />; a camera on the exporter's basis has the
///         identity local rotation within <see cref="IdentityTolerance" /> radians; and the row lists the probe's
///         BSFrustumFOVControllers with their interpolator, key data and key facts. The probe's camera tags agree.
///     </para>
///     <para>
///         The orientation check composes the document's own float32 node matrices; a chain of up to five nodes keeps a
///         unit axis within a few 1e-7 of the double composition, so the tolerance is 1e-5, and a reader that skipped the
///         basis change misses the view direction by a quarter turn (a component difference of at least 0.8).
///     </para>
/// </remarks>
internal static class NifModelCameraComparisons
{
    /// <summary>The largest component difference allowed between a document camera axis and the engine's vector.</summary>
    public const double AxisTolerance = 1e-5;

    /// <summary>The largest angle, in radians, an exporter-basis camera's local rotation may make with the identity.</summary>
    public const double IdentityTolerance = 1e-6;

    /// <summary>The relative tolerance of the lens against the engine's projection scales (double transcendental round trip).</summary>
    public const double ProjectionTolerance = 1e-12;

    /// <summary>Compares the document's cameras with the probe's (see the type remarks).</summary>
    /// <param name="document">The reader's document.</param>
    /// <param name="expectation">The probe record (its <c>cameras</c> member and tags).</param>
    /// <param name="local">
    ///     The local matrix the orientation check composes per node; null uses the document's own (a control passes the
    ///     authored camera transform to show the check discriminates).
    /// </param>
    /// <returns>The mismatches, the cameras compared, and notes.</returns>
    public static NifModelFieldComparison Cameras(ModelDocument document, JsonObject expectation,
        Func<int, Matrix4x4>? local = null)
    {
        var mismatches = new List<string>();
        var notes = new List<string>();
        var compared = 0;
        if (expectation["cameras"] is not JsonObject probeCameras)
        {
            return new NifModelFieldComparison(mismatches, 0, notes);
        }

        var rows = IndexedRows(document, NifModelCameraReader.Kind)
            .ToDictionary(row => Int(row.Payload["block"]), row => row);
        foreach (var (key, value) in probeCameras)
        {
            var block = int.Parse(key, CultureInfo.InvariantCulture);
            var probe = value!.AsObject();
            var where = $"NiCamera block {block}";
            if (!rows.TryGetValue(block, out var row))
            {
                mismatches.Add($"{where}: the probe parsed the camera but the reader typed none.");
                continue;
            }

            CompareFields(where, row.Payload, probe, mismatches);
            CompareLens(where, document.Cameras[row.Index], row.Payload, probe, mismatches);
            CompareOrientation(where, document, row.Payload, probe, local, mismatches);
            CompareControllers(where, row.Payload, probe, mismatches);
            compared++;
        }

        foreach (var block in rows.Keys.Where(block =>
                     !probeCameras.ContainsKey(block.ToString(CultureInfo.InvariantCulture))))
        {
            notes.Add($"NiCamera block {block}: typed by the reader, not parsed by the probe");
        }

        CompareTags(document, expectation, probeCameras, mismatches);
        return new NifModelFieldComparison(mismatches, compared, notes);
    }

    /// <summary>The rotation angle of a document node's local rotation, or null for a matrix node.</summary>
    public static double? LocalAngle(SceneNode node)
    {
        return node.LocalTrs is { } trs ? 2 * Math.Acos(Math.Min(1.0, Math.Abs((double)trs.Rotation.W))) : null;
    }

    private static void CompareFields(string where, JsonObject row, JsonObject probe, List<string> mismatches)
    {
        if (Long(row["cameraFlags"]) != Long(probe["cameraFlags"]))
        {
            mismatches.Add($"{where}: camera flags {row["cameraFlags"]} vs probe {probe["cameraFlags"]}.");
        }

        string[] frustumNames = ["left", "right", "top", "bottom", "near", "far"];
        var frustum = probe["frustum"]!.AsArray();
        for (var i = 0; i < frustumNames.Length; i++)
        {
            CompareBits($"{where}: frustum {frustumNames[i]}", row["frustum"]![frustumNames[i]], frustum[i], mismatches);
        }

        if (Long(row["orthographicByte"]) != Long(probe["orthographic"]))
        {
            mismatches.Add($"{where}: orthographic byte {row["orthographicByte"]} vs probe {probe["orthographic"]}.");
        }

        string[] viewportNames = ["left", "right", "top", "bottom"];
        var viewport = probe["viewport"]!.AsArray();
        for (var i = 0; i < viewportNames.Length; i++)
        {
            CompareBits($"{where}: viewport {viewportNames[i]}", row["viewport"]![viewportNames[i]], viewport[i],
                mismatches);
        }

        CompareBits($"{where}: LOD Adjust", row["lodAdjust"], probe["lodAdjust"], mismatches);
        foreach (var (rowName, probeName) in new[]
                 {
                     ("scene", "scene"), ("numScreenPolygons", "numScreenPolygons"),
                     ("numScreenTextures", "numScreenTextures")
                 })
        {
            if (Long(row[rowName]) != Long(probe[probeName]))
            {
                mismatches.Add($"{where}: {rowName} {row[rowName]} vs probe {probe[probeName]}.");
            }
        }
    }

    private static void CompareLens(string where, SceneCamera camera, JsonObject row, JsonObject probe,
        List<string> mismatches)
    {
        var frustum = probe["frustum"]!.AsArray();
        double left = Float(frustum[0]), right = Float(frustum[1]), top = Float(frustum[2]), bottom = Float(frustum[3]);
        double near = Float(frustum[4]), far = Float(frustum[5]);
        var horizontal = 2 / (right - left);
        var vertical = 2 / (top - bottom);
        var orthographic = Long(probe["orthographic"]) != 0;
        if (orthographic)
        {
            if (camera.Orthographic is not { } lens)
            {
                mismatches.Add($"{where}: the probe's orthographic byte is set but the lens is not orthographic.");
                return;
            }

            Within($"{where}: 1/xmag", 1 / lens.XMagnitude, horizontal, mismatches);
            Within($"{where}: 1/ymag", 1 / lens.YMagnitude, vertical, mismatches);
            Exact($"{where}: znear", lens.NearPlane, near, mismatches);
            Exact($"{where}: zfar", lens.FarPlane, far, mismatches);
        }
        else
        {
            if (camera.Perspective is not { } lens || lens.AspectRatio is not { } aspect || lens.FarPlane is not { } zfar)
            {
                mismatches.Add($"{where}: the probe's camera is perspective but the lens is not a complete perspective lens.");
                return;
            }

            var tangent = Math.Tan(lens.VerticalFieldOfViewRadians / 2);
            Within($"{where}: 1/tan(yfov/2)", 1 / tangent, vertical, mismatches);
            Within($"{where}: 1/(aspect tan(yfov/2))", 1 / (aspect * tangent), horizontal, mismatches);
            Exact($"{where}: znear", lens.NearPlane, near, mismatches);
            Exact($"{where}: zfar", zfar, far, mismatches);
        }

        var symmetric = Float(frustum[0]) == -Float(frustum[1]) && Float(frustum[3]) == -Float(frustum[2]);
        var lensRow = row["lens"]!.AsObject();
        if (Bool(lensRow["symmetric"]) != symmetric)
        {
            mismatches.Add($"{where}: symmetric {lensRow["symmetric"]} vs probe floats {symmetric}.");
        }

        var shiftX = (right + left) / (right - left);
        var shiftY = (top + bottom) / (top - bottom);
        if (Math.Abs(Double(lensRow["shift"]![0]) - shiftX) > 1e-15 ||
            Math.Abs(Double(lensRow["shift"]![1]) - shiftY) > 1e-15)
        {
            mismatches.Add($"{where}: shift {lensRow["shift"]} vs probe ({shiftX:R}, {shiftY:R}).");
        }
    }

    private static void CompareOrientation(string where, ModelDocument document, JsonObject row, JsonObject probe,
        Func<int, Matrix4x4>? local, List<string> mismatches)
    {
        var occurrences = row["occurrences"]!.AsArray().Select(node => Int(node)).ToList();
        var walked = probe["occurrences"]!.AsArray();
        if (occurrences.Count != walked.Count)
        {
            mismatches.Add($"{where}: {occurrences.Count} document occurrence(s) vs {walked.Count} probe path(s).");
            return;
        }

        for (var k = 0; k < occurrences.Count; k++)
        {
            var path = walked[k]!.AsObject();
            var axes = NifModelCameraFixtures.DocumentAxes(document, occurrences[k], local);
            foreach (var (name, actual, expected) in new[]
                     {
                         ("-Z", axes.Forward, Vector(path["direction"])), ("+Y", axes.Up, Vector(path["up"])),
                         ("+X", axes.Right, Vector(path["right"]))
                     })
            {
                var deviation = NifModelCameraFixtures.Deviation(expected, actual);
                if (deviation > AxisTolerance)
                {
                    mismatches.Add($"{where}, node {occurrences[k]} (path {path["chain"]!.ToJsonString()}): {name} " +
                                   $"{actual} vs the engine's {expected} (deviation {deviation:R}).");
                }
            }
        }

        if (string.Equals(Text(probe["basis"]), "exporter", StringComparison.Ordinal))
        {
            foreach (var node in occurrences)
            {
                var angle = local is null
                    ? LocalAngle(document.Nodes[node])
                    : AngleOf(local(node));
                if (angle is not { } radians || radians > IdentityTolerance)
                {
                    mismatches.Add($"{where}, node {node}: an exporter-basis camera whose local rotation is " +
                                   $"{(angle is { } a ? a.ToString("R", CultureInfo.InvariantCulture) + " rad" : "a matrix")} " +
                                   "from the identity after the basis change.");
                }
            }
        }
    }

    private static void CompareControllers(string where, JsonObject row, JsonObject probe, List<string> mismatches)
    {
        var listed = row["fovControllers"]!.AsArray();
        var walked = probe["fovControllers"]!.AsArray();
        if (listed.Count != walked.Count)
        {
            mismatches.Add($"{where}: {listed.Count} field-of-view controller(s) in the row vs {walked.Count} probed.");
            return;
        }

        for (var i = 0; i < listed.Count; i++)
        {
            var mine = listed[i]!.AsObject();
            var theirs = walked[i]!.AsObject();
            foreach (var (rowName, probeName) in new[]
                     {
                         ("block", "block"), ("interpolator", "interpolator"), ("data", "data"),
                         ("numKeys", "numKeys"), ("keyType", "keyType"), ("flags", "flags")
                     })
            {
                if (mine[rowName]?.ToJsonString() != theirs[probeName]?.ToJsonString())
                {
                    mismatches.Add($"{where}: field-of-view controller {i} {rowName} {mine[rowName]} vs probe " +
                                   $"{theirs[probeName]}.");
                }
            }
        }
    }

    private static void CompareTags(ModelDocument document, JsonObject expectation, JsonObject probeCameras,
        List<string> mismatches)
    {
        var anyOrthographic = probeCameras.Any(pair => Long(pair.Value!["orthographic"]) != 0);
        var anyPerspective = probeCameras.Any(pair => Long(pair.Value!["orthographic"]) == 0);
        if (HasTag(expectation, "camera=orthographic") != anyOrthographic ||
            HasTag(expectation, "camera=perspective") != anyPerspective)
        {
            mismatches.Add("the probe's camera= tags disagree with its parsed cameras.");
        }

        var documentOrthographic = document.Cameras.Any(camera => camera.Orthographic is not null);
        if (documentOrthographic != HasTag(expectation, "camera=orthographic"))
        {
            mismatches.Add($"the document has {(documentOrthographic ? "an" : "no")} orthographic camera, the probe's " +
                           "tags say otherwise.");
        }

        var anyController = probeCameras.Any(pair => pair.Value!["fovControllers"]!.AsArray().Count > 0);
        if (HasTag(expectation, "camera:fovctrl=1") != anyController)
        {
            mismatches.Add("the probe's camera:fovctrl tag disagrees with its parsed field-of-view controllers.");
        }
    }

    private static void CompareBits(string where, JsonNode? actual, JsonNode? expected, List<string> mismatches)
    {
        if (!TryFloat(actual, out var reader) || !TryFloat(expected, out var probe) || !SameBits(probe, reader))
        {
            mismatches.Add($"{where}: {actual?.ToJsonString() ?? "null"} vs probe {expected?.ToJsonString() ?? "null"}.");
        }
    }

    private static void Within(string where, double actual, double expected, List<string> mismatches)
    {
        if (!(Math.Abs(actual - expected) <= ProjectionTolerance * Math.Abs(expected)))
        {
            mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                $"{where} {actual:R} vs the engine's {expected:R}."));
        }
    }

    private static void Exact(string where, double actual, double expected, List<string> mismatches)
    {
        if (BitConverter.DoubleToUInt64Bits(actual) != BitConverter.DoubleToUInt64Bits(expected))
        {
            mismatches.Add(string.Create(CultureInfo.InvariantCulture, $"{where} {actual:R} vs stored {expected:R}."));
        }
    }

    private static NifTestVector3D Vector(JsonNode? triple)
    {
        var array = triple!.AsArray();
        return new NifTestVector3D(Double(array[0]), Double(array[1]), Double(array[2]));
    }

    private static double? AngleOf(Matrix4x4 matrix)
    {
        if (!Matrix4x4.Decompose(matrix, out _, out var rotation, out _))
        {
            return null;
        }

        return 2 * Math.Acos(Math.Min(1.0, Math.Abs((double)rotation.W)));
    }
}
