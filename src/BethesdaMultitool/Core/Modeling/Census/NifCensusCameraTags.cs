using System.Globalization;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The camera tags of the cut-2 NiCamera probe (<c>tools/scripts/nif_feature_probe.py</c>, CAMERA TAGS, both scopes:
///     <c>camera_tags</c> and the controller branch's <c>camera:fovctrl=1</c>), derived from each NiCamera's
///     <c>bmt.nif.block</c> row under the nif.xml field names, so they need no camera-specific reader row:
///     <c>camera=perspective|orthographic</c> (Use Orthographic Projection non-zero), <c>camera:aspect=X</c> ((Right -
///     Left) / (Top - Bottom) to four decimals, omitted when an extent is not finite or the height is zero),
///     <c>camera:asymmetric=1</c> (Left != -Right or Bottom != -Top, bit-exact), <c>camera:basis=exporter|yforward|general</c>
///     (the nine stored rotation floats in file order, each rounded to four decimals), <c>camera:viewport=partial</c> (not
///     the full window 0, 1, 1, 0), <c>camera:lodadjust!=1</c>, <c>camera:scene=1</c> (a Scene link) and
///     <c>camera:screen=1</c> (a screen polygon or texture count). A camera whose row is opaque marks every camera family
///     undecidable instead (<see cref="Families" />).
/// </summary>
internal static class NifCensusCameraTags
{
    /// <summary>The camera block type.</summary>
    public const string CameraType = "NiCamera";

    /// <summary>The controller type whose camera target adds <see cref="FovControllerTag" />.</summary>
    public const string FovControllerType = "BSFrustumFOVController";

    /// <summary>The tag of a BSFrustumFOVController targeting a camera.</summary>
    public const string FovControllerTag = "camera:fovctrl=1";

    /// <summary>The probe's half step of a four-decimal rounding: a value rounds to d exactly when it lies within it.</summary>
    private const double FourDecimalHalfStep = 0.00005;

    /// <summary>The families a camera row feeds (the probe's <c>camera_tags</c>).</summary>
    public static readonly string[] Families =
    [
        "camera", "camera:aspect", "camera:asymmetric", "camera:basis", "camera:viewport", "camera:lodadjust!",
        "camera:scene", "camera:screen"
    ];

    /// <summary>The probe's <c>CAMERA_EXPORTER_BASIS</c>: the nine rotation floats in file order.</summary>
    private static readonly double[] ExporterBasis = [0, 0, 1, 0, 1, 0, -1, 0, 0];

    /// <summary>The probe's <c>CAMERA_YFORWARD_BASIS</c>: the engine SceneGraph camera frame.</summary>
    private static readonly double[] YForwardBasis = [0, 0, 1, 1, 0, 0, 0, 1, 0];

    /// <summary>Tags every non-opaque NiCamera row.</summary>
    /// <param name="file">The NIF read.</param>
    public static void Tag(NifCensusFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        foreach (var block in file.Blocks)
        {
            if (!block.IsOpaque && string.Equals(block.Type, CameraType, StringComparison.Ordinal))
            {
                TagCamera(file.Tags, block);
            }
        }
    }

    /// <summary>
    ///     The probe's <c>camera_basis</c> of the nine stored rotation floats in file order: <c>exporter</c>,
    ///     <c>yforward</c> or <c>general</c>. A float rounds to a four-decimal constant exactly when it lies within half a
    ///     step of it (no binary32 value lies on a half step), so the comparison needs no decimal rounding; NaN never
    ///     matches.
    /// </summary>
    /// <param name="rotation">The nine floats in file order.</param>
    /// <returns>The basis class.</returns>
    public static string Basis(IReadOnlyList<double> rotation)
    {
        ArgumentNullException.ThrowIfNull(rotation);
        if (Matches(rotation, ExporterBasis))
        {
            return "exporter";
        }

        return Matches(rotation, YForwardBasis) ? "yforward" : "general";
    }

    /// <summary>
    ///     Python's <c>'%.4f' % value</c>: the correctly rounded four-decimal text, an exact tie rounded to even. A binary64
    ///     value is a tie at the fifth decimal only when it is an odd multiple of 1/32, which is the one case decimal
    ///     arithmetic settles here; every other finite value has no tie and formats correctly rounded.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The text, <c>inf</c> or <c>-inf</c> for an infinity, <c>nan</c> for NaN.</returns>
    public static string FormatFourDecimals(double value)
    {
        if (double.IsNaN(value))
        {
            return "nan";
        }

        if (double.IsInfinity(value))
        {
            return value > 0 ? "inf" : "-inf";
        }

        var scaled = value * 32;
        if (Math.Abs(scaled) < 1e15 && scaled == Math.Floor(scaled) && Math.Abs(scaled % 2) == 1)
        {
            var exact = (decimal)scaled / 32m;
            return decimal.Round(exact, 4, MidpointRounding.ToEven).ToString("F4", CultureInfo.InvariantCulture);
        }

        return value.ToString("F4", CultureInfo.InvariantCulture);
    }

    /// <summary>The tags of one camera (see the type summary).</summary>
    private static void TagCamera(MeshCensusTagSet tags, NifCensusBlock camera)
    {
        if (camera.Int("Use Orthographic Projection") is { } orthographic)
        {
            tags.Add("camera=" + (orthographic != 0 ? "orthographic" : "perspective"));
        }
        else
        {
            tags.MarkUndecidable("camera");
        }

        if (Floats(camera, "Frustum Left", "Frustum Right", "Frustum Top", "Frustum Bottom") is { } frustum)
        {
            double left = frustum[0], right = frustum[1], top = frustum[2], bottom = frustum[3];
            var width = right - left;
            var height = top - bottom;
            if (double.IsFinite(width) && double.IsFinite(height) && height != 0)
            {
                tags.Add("camera:aspect=" + FormatFourDecimals(width / height));
            }

            if (!(left == -right && bottom == -top))
            {
                tags.Add("camera:asymmetric=1");
            }
        }
        else
        {
            tags.MarkUndecidable("camera:aspect", "camera:asymmetric");
        }

        if (NifCensusNodeTags.MatrixOf(camera.Struct("Rotation")) is { } rotation)
        {
            tags.Add("camera:basis=" + Basis(rotation));
        }
        else
        {
            tags.MarkUndecidable("camera:basis");
        }

        if (Floats(camera, "Viewport Left", "Viewport Right", "Viewport Top", "Viewport Bottom") is { } viewport)
        {
            if (!(viewport[0] == 0 && viewport[1] == 1 && viewport[2] == 1 && viewport[3] == 0))
            {
                tags.Add("camera:viewport=partial");
            }
        }
        else
        {
            tags.MarkUndecidable("camera:viewport");
        }

        if (camera.Float("LOD Adjust") is { } lodAdjust)
        {
            if (lodAdjust != 1f)
            {
                tags.Add("camera:lodadjust!=1");
            }
        }
        else
        {
            tags.MarkUndecidable("camera:lodadjust!");
        }

        if (camera.Ref("Scene") is { } scene)
        {
            if (scene >= 0)
            {
                tags.Add("camera:scene=1");
            }
        }
        else
        {
            tags.MarkUndecidable("camera:scene");
        }

        if (camera.Int("Num Screen Polygons") is { } polygons && camera.Int("Num Screen Textures") is { } textures)
        {
            if (polygons != 0 || textures != 0)
            {
                tags.Add("camera:screen=1");
            }
        }
        else
        {
            tags.MarkUndecidable("camera:screen");
        }
    }

    /// <summary>The named float fields as doubles, or null when one is missing or not a float.</summary>
    private static double[]? Floats(NifCensusBlock block, params string[] names)
    {
        var values = new double[names.Length];
        for (var k = 0; k < names.Length; k++)
        {
            if (block.Float(names[k]) is not { } value)
            {
                return null;
            }

            values[k] = value;
        }

        return values;
    }

    /// <summary>Whether every float lies within half a four-decimal step of the constant.</summary>
    private static bool Matches(IReadOnlyList<double> rotation, double[] basis)
    {
        if (rotation.Count != basis.Length)
        {
            return false;
        }

        for (var k = 0; k < basis.Length; k++)
        {
            if (!(Math.Abs(rotation[k] - basis[k]) < FourDecimalHalfStep))
            {
                return false;
            }
        }

        return true;
    }
}
