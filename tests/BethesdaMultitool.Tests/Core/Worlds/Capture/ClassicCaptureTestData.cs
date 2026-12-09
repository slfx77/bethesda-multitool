using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Worlds.Capture;

namespace BethesdaMultitool.Tests.Core.Worlds.Capture;

/// <summary>
///     A synthetic <c>render classic-world</c> receipt in the layout of schema <c>bmt-classic-world-native-capture-v4</c>
///     (the members of <c>ClassicWorldNativeCapture.WriteReceipt</c>, in its order, with a shortened composition), with
///     every value a comparison test may vary; <see cref="ProgrammedMaterials" /> null with <see cref="Schema" /> set to
///     <see cref="ClassicCaptureReceipt.SchemaV1" /> writes the earlier layout, which has no palette light object.
/// </summary>
internal sealed class ClassicCaptureReceiptBuilder
{
    /// <summary>The schema; <see cref="ClassicCaptureReceipt.Schema" /> by default.</summary>
    internal string Schema { get; set; } = ClassicCaptureReceipt.Schema;

    /// <summary>The game.</summary>
    internal string Profile { get; set; } = "Arena";

    /// <summary>The entry id.</summary>
    internal string EntryId { get; set; } = ClassicCaptureTestData.StartEntry;

    /// <summary>The install root; the one input lies directly below it.</summary>
    internal string InstallRoot { get; set; } = ClassicCaptureTestData.DefaultInstallRoot;

    /// <summary>The input's SHA-256.</summary>
    internal string InputSha256 { get; set; } = new('a', 64);

    /// <summary>The input's length.</summary>
    internal long InputLength { get; set; } = 16_802_136;

    /// <summary>The adapter's description.</summary>
    internal string Adapter { get; set; } = "Synthetic Adapter";

    /// <summary>Faithful filtering; null leaves the member out, as a receipt from before 2026-10-10 does.</summary>
    internal bool? PointSampled { get; set; } = false;

    /// <summary>The layer sets turned off; null leaves the member out, as a receipt from before 2026-10-10 does.</summary>
    internal IReadOnlyList<string>? HiddenLayerSets { get; set; } = [];

    /// <summary>
    ///     The screen background source's type name, written under appearance.screenBackground with the frame it drew
    ///     (2026-10-20); null leaves the member out, as a capture without a screen background and every earlier receipt do.
    /// </summary>
    internal string? ScreenBackgroundSource { get; set; }

    /// <summary>The GPU geometry budget.</summary>
    internal long GeometryBytes { get; set; } = 268_435_456;

    /// <summary>The explicit pose (x, y, z, yaw, pitch), or null for the start pose.</summary>
    internal double[]? Pose { get; set; }

    /// <summary>The composed model's material count (a context leaf).</summary>
    internal int Materials { get; set; } = 24;

    /// <summary>The palette light route's programmed materials; null leaves the paletteLight object out (schema v1).</summary>
    internal int? ProgrammedMaterials { get; set; } = 0;

    /// <summary>The palette light route's program revision.</summary>
    internal string ProgramRevision { get; set; } = "shared.palette-light/1";

    /// <summary>The environments the composed document names: id, digest and the state the eye selected.</summary>
    internal IReadOnlyList<(string Id, string Digest, string State)> Environments { get; set; } = [];

    /// <summary>The total elapsed milliseconds (a timing, never compared).</summary>
    internal long ElapsedMilliseconds { get; set; } = 18_765;

    /// <summary>The requested width.</summary>
    internal int RequestWidth { get; set; } = 32;

    /// <summary>The requested height.</summary>
    internal int RequestHeight { get; set; } = 16;

    /// <summary>The preferred source aspect; null fills the target.</summary>
    internal double? PreferredAspectRatio { get; set; }

    /// <summary>Overrides the actual camera aspect; absent uses the target's full aspect.</summary>
    internal float? AspectRatio { get; set; }

    /// <summary>Overrides whether to record the preferred aspect; normally v4, v3 or a nonnull aspect records it.</summary>
    internal bool? RecordPreferredAspectRatio { get; set; }

    /// <summary>
    ///     The distance fade a v4 receipt records (on, off or none; none by default, as a game whose scene draws no fade
    ///     records it); null leaves the member out. Older schemas never write it.
    /// </summary>
    internal string? DistanceFade { get; set; } = ClassicCaptureReceipt.FadeNone;

    /// <summary>
    ///     The display-blend declaration's digest written as request.displayBlendsDigest after the distance fade; null (the
    ///     default) leaves the member out, as a capture without a declaration does. Written for any schema, so the refusal
    ///     of an older receipt that records it can be tested.
    /// </summary>
    internal string? DisplayBlendsDigest { get; set; }

    /// <summary>
    ///     The Game lens's strength written as request.gameLens after the display-blend digest; null (the default)
    ///     leaves the member out, as a capture without the lens does. Written for any schema, so the refusal of an
    ///     older receipt that records it can be tested.
    /// </summary>
    internal double? GameLens { get; set; }

    /// <summary>
    ///     The palette light lens state written as paletteLight.lens after the environments (design d20 3.7): the fade,
    ///     the three axes of the direction and the art fade, each written as given; null (the default) leaves the member
    ///     out, as a capture without a lens control does. Written for any schema, so the refusal of an older receipt that
    ///     records it can be tested, and with any number of axes, so a malformed direction can be.
    /// </summary>
    internal (double Fade, double[] Ahead, double ArtFade)? LensState { get; set; }

    /// <summary>The published width.</summary>
    internal int OutputWidth { get; set; } = 32;

    /// <summary>The published height.</summary>
    internal int OutputHeight { get; set; } = 16;

    /// <summary>The PNG path the receipt records (never compared).</summary>
    internal string PngPath { get; set; } = "capture.png";

    /// <summary>The recorded PNG digest.</summary>
    internal string PngSha256 { get; set; } = ClassicCaptureTestData.SyntheticPngSha256;

    /// <summary>The recorded pixel digest.</summary>
    internal string RgbaSha256 { get; set; } = new('0', 64);

    /// <summary>The capture state.</summary>
    internal string CaptureState { get; set; } = "completed";

    /// <summary>Whether the native device retired.</summary>
    internal bool NativeDisposalSucceeded { get; set; } = true;

    /// <summary>Whether the inputs were unchanged.</summary>
    internal bool InputHashesUnchanged { get; set; } = true;

    /// <summary>Writes the receipt.</summary>
    /// <returns>Its UTF-8 JSON, indented as the capture writes it.</returns>
    internal byte[] Build()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", Schema);
            writer.WriteString("scope", "Native offscreen only.");
            writer.WriteString("profile", Profile);
            writer.WriteString("worldDimensions", "ThreeDimensional");
            writer.WriteString("dataRoot", InstallRoot);
            writer.WriteString("installRoot", InstallRoot);
            writer.WriteBoolean("installDetected", true);
            writer.WriteNumber("sourceGeneration", 0);
            WriteInputs(writer);
            writer.WriteStartObject("catalog");
            writer.WriteNumber("groups", 35);
            writer.WriteNumber("entries", 1_570);
            writer.WriteEndObject();
            writer.WriteStartObject("entry");
            writer.WriteString("id", EntryId);
            writer.WriteString("label", "START");
            writer.WriteNull("parentId");
            writer.WriteEndObject();
            writer.WriteStartObject("document");
            writer.WriteNumber("instances", 1);
            WriteVector(writer, "worldUp", 0, 1, 0);
            writer.WriteEndObject();
            WriteComposition(writer);
            WritePaletteLight(writer);
            WriteCamera(writer);
            WriteAppearance(writer);
            WriteRequest(writer);
            writer.WriteStartObject("adapter");
            writer.WriteString("name", Adapter);
            writer.WriteString("selection", "First non-software adapter.");
            writer.WriteEndObject();
            writer.WriteStartObject("elapsedMilliseconds");
            writer.WriteNumber("total", ElapsedMilliseconds);
            writer.WriteEndObject();
            writer.WriteString("captureState", CaptureState);
            WriteOutput(writer);
            writer.WriteBoolean("nativeDisposalSucceeded", NativeDisposalSucceeded);
            writer.WriteBoolean("inputHashesUnchanged", InputHashesUnchanged);
            writer.WriteEndObject();
        }

        return buffer.ToArray();
    }

    private static void WriteVector(Utf8JsonWriter writer, string name, float x, float y, float z)
    {
        writer.WriteStartArray(name);
        writer.WriteNumberValue(x);
        writer.WriteNumberValue(y);
        writer.WriteNumberValue(z);
        writer.WriteEndArray();
    }

    private void WriteInputs(Utf8JsonWriter writer)
    {
        writer.WriteStartArray("inputs");
        writer.WriteStartObject();
        writer.WriteString("path", Path.Combine(InstallRoot, "GLOBAL.BSA"));
        writer.WriteNumber("length", InputLength);
        writer.WriteString("sha256", InputSha256);
        writer.WriteEndObject();
        writer.WriteEndArray();
    }

    private void WriteComposition(Utf8JsonWriter writer)
    {
        writer.WriteStartObject("composition");
        writer.WriteString("excludedStates", "Disabled, Helper, LodStandIn");
        writer.WriteNumber("maximumPlacements", 4_096);
        if (PointSampled is { } pointSampled) writer.WriteBoolean("pointSampledTextures", pointSampled);
        if (HiddenLayerSets is { } hidden)
        {
            writer.WriteStartArray("hiddenLayerSets");
            foreach (var id in hidden) writer.WriteStringValue(id);
            writer.WriteEndArray();
        }

        writer.WriteString("states", "None");
        writer.WriteNumber("plannedPlacements", 1);
        writer.WriteStartArray("notes");
        writer.WriteEndArray();
        writer.WriteStartArray("models");
        writer.WriteStartObject();
        writer.WriteString("key", ClassicCaptureTestData.StartEntry);
        writer.WriteBoolean("loaded", true);
        writer.WriteNumber("materials", Materials);
        writer.WriteEndObject();
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private void WritePaletteLight(Utf8JsonWriter writer)
    {
        if (ProgrammedMaterials is not { } programmed) return;
        writer.WriteStartObject("paletteLight");
        writer.WriteString("programRevision", ProgramRevision);
        writer.WriteNumber("programmedMaterials", programmed);
        writer.WriteBoolean("uncorrectedCameraMembers", true);
        writer.WriteString("filtering", "programmed materials fetch their index texels exactly");
        writer.WriteStartArray("environments");
        foreach (var (id, digest, state) in Environments)
        {
            writer.WriteStartObject();
            writer.WriteString("id", id);
            writer.WriteString("digest", digest);
            writer.WriteString("revision", "bmt.redguard.palette-light/1");
            writer.WriteString("state", state);
            writer.WriteNumber("states", 1);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        if (LensState is { } lens)
        {
            writer.WriteStartObject("lens");
            writer.WriteNumber("fade", lens.Fade);
            writer.WriteStartArray("ahead");
            foreach (var axis in lens.Ahead)
            {
                writer.WriteNumberValue(axis);
            }

            writer.WriteEndArray();
            writer.WriteNumber("artFade", lens.ArtFade);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private void WriteCamera(Utf8JsonWriter writer)
    {
        writer.WriteStartObject("camera");
        writer.WriteString("framing", Pose is null ? "startPose" : "explicit");
        if (Pose is { } pose)
        {
            writer.WriteStartObject("explicitPose");
            writer.WriteNumber("x", pose[0]);
            writer.WriteNumber("y", pose[1]);
            writer.WriteNumber("z", pose[2]);
            writer.WriteNumber("yawDegrees", pose[3]);
            writer.WriteNumber("pitchDegrees", pose[4]);
            writer.WriteEndObject();
        }

        WriteVector(writer, "eye", 6_208, 60, 3_392);
        writer.WriteEndObject();
    }

    private void WriteAppearance(Utf8JsonWriter writer)
    {
        writer.WriteStartObject("appearance");
        WriteVector(writer, "background", .04f, .04f, .04f);
        WriteVector(writer, "lightDirection", .371f, .743f, .557f);
        writer.WriteNumber("lightIntensity", .75f);
        WriteVector(writer, "ambient", .2f, .2f, .2f);
        writer.WriteBoolean("wireframe", false);
        if (ScreenBackgroundSource is { } source)
        {
            writer.WriteStartObject("screenBackground");
            writer.WriteString("source", source);
            writer.WriteNumber("frame", 1);
            writer.WriteNumber("firstFrame", 1);
            writer.WriteNumber("framesPerSecond", 12);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private void WriteRequest(Utf8JsonWriter writer)
    {
        writer.WriteStartObject("request");
        writer.WriteNumber("width", RequestWidth);
        writer.WriteNumber("height", RequestHeight);
        writer.WriteNumber("aspectRatio", AspectRatio ?? RequestWidth / (float)RequestHeight);
        if (Schema == ClassicCaptureReceipt.Schema || Schema == ClassicCaptureReceipt.SchemaV3)
        {
            writer.WriteString("framingPolicy", PreferredAspectRatio.HasValue
                ? ClassicCaptureReceipt.SourceAspectPolicy : ClassicCaptureReceipt.FillPolicy);
        }
        if (RecordPreferredAspectRatio ?? (Schema == ClassicCaptureReceipt.Schema ||
                                           Schema == ClassicCaptureReceipt.SchemaV3 || PreferredAspectRatio.HasValue))
        {
            if (PreferredAspectRatio is { } preferred)
            {
                writer.WriteNumber("preferredAspectRatio", preferred);
            }
            else
            {
                writer.WriteNull("preferredAspectRatio");
            }
        }
        if (Schema == ClassicCaptureReceipt.Schema && DistanceFade is { } fade)
        {
            writer.WriteString("distanceFade", fade);
        }
        if (DisplayBlendsDigest is { } digest)
        {
            writer.WriteString("displayBlendsDigest", digest);
        }
        if (GameLens is { } lens)
        {
            writer.WriteNumber("gameLens", lens);
        }
        writer.WriteBoolean("ignoreOutputAlpha", true);
        writer.WriteNumber("backgroundAlpha", 1);
        writer.WriteBoolean("loopClip", false);
        writer.WriteBoolean("frameFromRestPose", false);
        writer.WriteStartObject("budgets");
        writer.WriteNumber("preparationSampleBytes", 268_435_456);
        writer.WriteNumber("geometryBytes", GeometryBytes);
        writer.WriteNumber("textureBytes", 536_870_912);
        writer.WriteNumber("maximumPlacements", 4_096);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private void WriteOutput(Utf8JsonWriter writer)
    {
        writer.WriteStartObject("output");
        writer.WriteString("pngPath", PngPath);
        writer.WriteNumber("pngLength", 1_313_632);
        writer.WriteString("pngSha256", PngSha256);
        writer.WriteString("rgbaSha256", RgbaSha256);
        writer.WriteNumber("width", OutputWidth);
        writer.WriteNumber("height", OutputHeight);
        writer.WriteEndObject();
    }
}

/// <summary>Synthetic images and captures for the classic capture parity gate's tests.</summary>
internal static class ClassicCaptureTestData
{
    /// <summary>The default entry id.</summary>
    internal const string StartEntry = "arena/mif/START.MIF";

    /// <summary>The PNG digest a synthetic in-memory capture records and measures.</summary>
    internal const string SyntheticPngSha256 = "5ca1ab1e5ca1ab1e5ca1ab1e5ca1ab1e5ca1ab1e5ca1ab1e5ca1ab1e5ca1ab1e";

    /// <summary>The default install root: fully qualified on every system, never created.</summary>
    internal static string DefaultInstallRoot => Path.Combine(Path.GetTempPath(), "classic-capture-receipt", "ARENA");

    /// <summary>A left-to-right ramp (red and green rise with x, blue with y): far from its own mirror.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>Opaque RGBA8 pixels.</returns>
    internal static byte[] Gradient(int width, int height)
    {
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = (y * width + x) * 4;
                rgba[offset] = (byte)(x * 255 / Math.Max(1, width - 1));
                rgba[offset + 1] = (byte)(x * 200 / Math.Max(1, width - 1));
                rgba[offset + 2] = (byte)(y * 255 / Math.Max(1, height - 1));
                rgba[offset + 3] = 255;
            }
        }

        return rgba;
    }

    /// <summary>An image equal to its own horizontal mirror (each pixel depends on its distance to the nearer edge).</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>Opaque RGBA8 pixels.</returns>
    internal static byte[] Symmetric(int width, int height)
    {
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = (y * width + x) * 4;
                var edge = Math.Min(x, width - 1 - x);
                rgba[offset] = (byte)(edge * 16);
                rgba[offset + 1] = (byte)(255 - edge * 16);
                rgba[offset + 2] = (byte)(y * 8);
                rgba[offset + 3] = 255;
            }
        }

        return rgba;
    }

    /// <summary>The horizontal mirror of an image.</summary>
    /// <param name="rgba">The image.</param>
    /// <param name="width">Its width.</param>
    /// <param name="height">Its height.</param>
    /// <returns>A new mirrored copy.</returns>
    internal static byte[] Mirror(byte[] rgba, int width, int height)
    {
        var mirrored = new byte[rgba.Length];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                Array.Copy(rgba, (y * width + width - 1 - x) * 4, mirrored, (y * width + x) * 4, 4);
            }
        }

        return mirrored;
    }

    /// <summary>A copy of an image with one pixel replaced.</summary>
    /// <param name="rgba">The image.</param>
    /// <param name="width">Its width.</param>
    /// <param name="x">The pixel's column.</param>
    /// <param name="y">The pixel's row.</param>
    /// <param name="pixel">The new pixel.</param>
    /// <returns>The copy.</returns>
    internal static byte[] WithPixel(byte[] rgba, int width, int x, int y,
        (byte Red, byte Green, byte Blue, byte Alpha) pixel)
    {
        var copy = (byte[])rgba.Clone();
        var offset = (y * width + x) * 4;
        copy[offset] = pixel.Red;
        copy[offset + 1] = pixel.Green;
        copy[offset + 2] = pixel.Blue;
        copy[offset + 3] = pixel.Alpha;
        return copy;
    }

    /// <summary>The lowercase SHA-256 of some bytes.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The digest.</returns>
    internal static string Sha256(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>
    ///     An in-memory capture whose receipt records the pixels' true digest and the synthetic PNG digest, sized to the
    ///     image, then adjusted by <paramref name="configure" />.
    /// </summary>
    /// <param name="rgba">The pixels.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="configure">Changes to the receipt, or null.</param>
    /// <returns>The capture.</returns>
    internal static ClassicCaptureImage Image(byte[] rgba, int width, int height,
        Action<ClassicCaptureReceiptBuilder>? configure = null)
    {
        var builder = Receipt(rgba, width, height);
        configure?.Invoke(builder);
        return new ClassicCaptureImage("synthetic.png", ClassicCaptureReceipt.Parse(builder.Build()),
            SyntheticPngSha256, width, height, rgba);
    }

    /// <summary>A receipt builder for an image: its size and its true pixel digest.</summary>
    /// <param name="rgba">The pixels.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The builder.</returns>
    internal static ClassicCaptureReceiptBuilder Receipt(byte[] rgba, int width, int height)
    {
        return new ClassicCaptureReceiptBuilder
        {
            RequestWidth = width,
            RequestHeight = height,
            OutputWidth = width,
            OutputHeight = height,
            RgbaSha256 = Sha256(rgba)
        };
    }

    /// <summary>
    ///     Writes a capture to disk as the CLI reads it: the PNG (encoded by the repository's writer) and its receipt beside
    ///     it, recording both true digests, then adjusted by <paramref name="configure" />.
    /// </summary>
    /// <param name="directory">An existing directory.</param>
    /// <param name="name">The capture's name; the PNG is name.png.</param>
    /// <param name="rgba">The pixels.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="configure">Changes to the receipt, or null.</param>
    /// <returns>The PNG's path.</returns>
    internal static string WriteCapture(string directory, string name, byte[] rgba, int width, int height,
        Action<ClassicCaptureReceiptBuilder>? configure = null)
    {
        var png = PngWriter.EncodeRgba(rgba, width, height);
        var path = Path.Combine(directory, name + ".png");
        File.WriteAllBytes(path, png);
        var builder = Receipt(rgba, width, height);
        builder.PngPath = path;
        builder.PngSha256 = Sha256(png);
        configure?.Invoke(builder);
        File.WriteAllBytes(ClassicCaptureImage.ReceiptPathFor(path), builder.Build());
        return path;
    }
}
