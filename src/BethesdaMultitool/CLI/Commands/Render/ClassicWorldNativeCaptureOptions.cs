using System.Globalization;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>An explicit camera for a classic world capture: the eye in document units and its heading in degrees.</summary>
/// <param name="X">The eye's first document coordinate.</param>
/// <param name="Y">The eye's second document coordinate.</param>
/// <param name="Z">The eye's third document coordinate.</param>
/// <param name="YawDegrees">
///     Degrees turned about world up from the map's top (north on a north-up map); positive turns to the right.
/// </param>
/// <param name="PitchDegrees">
///     Degrees above the ground plane, within +/-<see cref="ClassicWorldNativeCaptureOptions.MaximumPitchDegrees" />;
///     positive looks up.
/// </param>
internal readonly record struct ClassicWorldCapturePose(double X, double Y, double Z, double YawDegrees,
    double PitchDegrees);

/// <summary>Immutable admission and destination policy for one bounded native capture of a classic world's scene.</summary>
/// <remarks>
///     Validates syntax only: nothing here opens the install, loads a catalog or touches the output directory, so the
///     portable build refuses a request after exactly this validation and before any I/O. Every budget the capture uses
///     is stated here as a number, so a test can hold the largest output to them and a reader of the receipt finds them
///     in one place.
/// </remarks>
internal sealed class ClassicWorldNativeCaptureOptions
{
    /// <summary>The default output width; 1920 x 1080 is the smallest capture the owner accepts (ruling of 2026-09-01).</summary>
    internal const int DefaultWidth = 1920;

    /// <summary>The default output height.</summary>
    internal const int DefaultHeight = 1080;

    /// <summary>The smallest accepted side, in pixels.</summary>
    internal const int MinimumDimension = 16;

    /// <summary>The largest accepted side, 4,096 pixels: the target and readback budgets below are sized for it.</summary>
    internal const int MaximumDimension = 4096;

    /// <summary>The default size as the command spells it.</summary>
    internal const string DefaultSize = "1920x1080";

    /// <summary>The largest pitch magnitude, 89 degrees; at 90 the view direction would be parallel to world up.</summary>
    internal const double MaximumPitchDegrees = 89;

    /// <summary>CPU sample payload for both pose/normal pairs: 256 MiB, the Shared world presenter's.</summary>
    internal const long PreparationSampleBytes = 256L * 1024 * 1024;

    /// <summary>Each referenced encoded PNG copy: 16 MiB, the presenter's.</summary>
    internal const int PreparationEncodedImageBytes = 16 * 1024 * 1024;

    /// <summary>Retained RGBA8 texture payload: 256 MiB, the presenter's.</summary>
    internal const long PreparationPixelBytes = 256L * 1024 * 1024;

    /// <summary>GPU geometry and index payload: 256 MiB, the presenter's.</summary>
    internal const ulong LimitGeometryBytes = 256UL * 1024 * 1024;

    /// <summary>GPU texture and staging payload: 512 MiB, the presenter's.</summary>
    internal const ulong LimitTextureBytes = 512UL * 1024 * 1024;

    /// <summary>GPU depth buffer: 256 MiB, the presenter's.</summary>
    internal const ulong LimitDepthBytes = 256UL * 1024 * 1024;

    /// <summary>
    ///     The offscreen color target plus its descriptor: 68 MiB, above the 64 MiB a 4,096 x 4,096 BGRA8 target takes (the
    ///     allocation is 64 KiB aligned and the descriptor a few bytes).
    /// </summary>
    internal const long MaximumTargetBytes = 68L * 1024 * 1024;

    /// <summary>
    ///     The readback heap plus the returned pixels: 136 MiB, above the 128 MiB a 4,096 x 4,096 image takes twice over
    ///     (its 16,384-byte row pitch is already 256-byte aligned).
    /// </summary>
    internal const long MaximumReadbackBytes = 136L * 1024 * 1024;

    /// <summary>The largest PNG re-opened for its digest: 80 MiB, above the 64 MiB of raw pixels at the largest size.</summary>
    internal const long MaximumPngBytes = 80L * 1024 * 1024;

    /// <summary>Each install marker file hashed into the receipt: 256 MiB; a larger marker is listed without a digest.</summary>
    internal const long MaximumMarkerBytes = 256L * 1024 * 1024;

    /// <summary>The most placements composed into one scene: 4,096, the presenter's default and the composer's ceiling.</summary>
    internal const int MaximumPlacements = WorldSceneCompositionPlan.DefaultMaximumPlacements;

    private static readonly char[] SizeSeparators = ['x', 'X'];
    private static readonly char[] PoseSeparators = [',', ';', ' '];

    /// <summary>Validates the request's syntax and canonicalizes its paths without reading anything.</summary>
    /// <param name="dataRoot">
    ///     The install root, a directory below it, or a file that is the install (a disc image); with a profile, the
    ///     directory or file that game's adapter opens.
    /// </param>
    /// <param name="profile">The game's name, or null to detect it from the data root.</param>
    /// <param name="entry">An entry id or a name prefix; with <paramref name="list" />, an optional filter.</param>
    /// <param name="outputPath">A new PNG; a new sibling .capture.json receipt is also required. Optional when listing.</param>
    /// <param name="list">Whether to list the catalog instead of capturing.</param>
    /// <param name="size">WIDTHxHEIGHT in pixels, or null for <see cref="DefaultSize" />.</param>
    /// <param name="pose">The explicit camera tokens (x y z yaw pitch, in any split), or null for the start pose.</param>
    /// <exception cref="ArgumentException">A path, profile, entry, size or pose is inadmissible.</exception>
    internal ClassicWorldNativeCaptureOptions(string dataRoot, string? profile, string? entry, string? outputPath,
        bool list, string? size, IReadOnlyList<string>? pose)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        DataRoot = Path.GetFullPath(dataRoot);
        Profile = ResolveProfile(profile);
        Entry = string.IsNullOrWhiteSpace(entry) ? null : entry.Trim();
        List = list;
        if (!list && Entry is null)
            throw new ArgumentException("Capture needs an entry (--entry); --list shows the catalog.", nameof(entry));
        if (!list && string.IsNullOrWhiteSpace(outputPath))
            throw new ArgumentException("Capture needs a new PNG destination (--output).", nameof(outputPath));
        if (!string.IsNullOrWhiteSpace(outputPath))
        {
            OutputPath = Path.GetFullPath(outputPath);
            if (!Path.GetExtension(OutputPath).Equals(".png", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Capture output must have a .png extension.", nameof(outputPath));
        }

        (Width, Height) = ParseSize(size ?? DefaultSize);
        Pose = ParsePose(pose);
    }

    /// <summary>
    ///     The canonical data root as given, a directory or a file; detection may open the adapter on an ancestor of
    ///     it, or on the file itself when it is the install
    ///     (<see cref="ClassicWorldNativeCaptureSelection.ResolveInstall" />).
    /// </summary>
    internal string DataRoot { get; }

    /// <summary>The named game, or null to detect it from the data root.</summary>
    internal BethesdaGame? Profile { get; }

    /// <summary>The entry selector, or null when listing without a filter.</summary>
    internal string? Entry { get; }

    /// <summary>The canonical PNG destination; null only when listing.</summary>
    internal string? OutputPath { get; }

    /// <summary>The receipt beside the PNG; null only when listing.</summary>
    internal string? ReceiptPath => OutputPath is null ? null : OutputPath + ".capture.json";

    /// <summary>Whether the command lists the catalog instead of capturing.</summary>
    internal bool List { get; }

    /// <summary>The output width in pixels.</summary>
    internal int Width { get; }

    /// <summary>The output height in pixels.</summary>
    internal int Height { get; }

    /// <summary>The explicit camera, or null for the entry's start pose.</summary>
    internal ClassicWorldCapturePose? Pose { get; }

    /// <summary>
    ///     Whether every texture is presented point sampled at full resolution, as the viewer's faithful texture filtering
    ///     presents it (Shared <c>WorldSceneTextureFiltering</c>); false draws the samplers as declared, the viewer's default.
    /// </summary>
    internal bool PointSampledTextures { get; init; }

    /// <summary>
    ///     The identities of the layer sets turned off, as the viewer's Layers settings turn them off (for example
    ///     <c>scene.ceilings</c>), canonicalized by <see cref="ParseLayerSets" />; empty for none, the viewer's default.
    /// </summary>
    internal IReadOnlyList<string> HiddenLayerSets { get; init; } = [];

    /// <summary>
    ///     Whether a scene that states its game's view shape (Stormhold and Dawnstar, 176 / 156) still fills the whole
    ///     output (<c>--fill-view</c>); false, the viewer's default, frames it in that shape with black bars, as
    ///     Explore &gt; Maps shows it.
    /// </summary>
    internal bool FillsView { get; init; }

    /// <summary>
    ///     Whether a Stormhold or Dawnstar scene is drawn without its fog (<c>--no-fog</c>): its plain copy shown, its
    ///     faded copy hidden, as the viewer's Fog switch turned off; false, the viewer's default, draws the fog.
    /// </summary>
    internal bool NoFog { get; init; }

    /// <summary>
    ///     The strength of Stormhold's or Dawnstar's game depth scale (<c>--game-lens</c>), 0 (the default) for none:
    ///     walls shrink by a fixed step a cell, as the game draws them, instead of as a real lens does, seen from a level,
    ///     unturned start eye. Above 0 and at most 1; drawn through the fog's faded copy, so never with <c>--no-fog</c>.
    /// </summary>
    internal double GameLens { get; init; }

    /// <summary>Refuses both existing outputs before expensive preparation; final publication also refuses replacement.</summary>
    /// <exception cref="IOException">Either destination already names a file or directory.</exception>
    internal void EnsureDestinationsAbsent()
    {
        if (OutputPath is null || ReceiptPath is null) return;
        if (File.Exists(OutputPath) || Directory.Exists(OutputPath) ||
            File.Exists(ReceiptPath) || Directory.Exists(ReceiptPath))
            throw new IOException("Capture refuses an existing PNG or receipt destination.");
    }

    /// <summary>Parses WIDTHxHEIGHT within the accepted side range.</summary>
    /// <param name="size">The size text, such as 1920x1080.</param>
    /// <returns>The width and height.</returns>
    /// <exception cref="ArgumentException">The text is not two integers separated by x.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A side is outside the accepted range.</exception>
    internal static (int Width, int Height) ParseSize(string size)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(size);
        var parts = size.Trim().Split(SizeSeparators, StringSplitOptions.TrimEntries);
        if (parts.Length != 2 ||
            !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var width) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var height))
            throw new ArgumentException("Size must be WIDTHxHEIGHT in pixels, such as 1920x1080.", nameof(size));
        if (width < MinimumDimension || width > MaximumDimension || height < MinimumDimension ||
            height > MaximumDimension)
            throw new ArgumentOutOfRangeException(nameof(size), string.Create(CultureInfo.InvariantCulture,
                $"Each side must be within {MinimumDimension}..{MaximumDimension} pixels."));
        return (width, height);
    }

    /// <summary>Parses the five pose numbers from however the shell split them (five tokens, or one comma-separated token).</summary>
    /// <param name="tokens">The option's tokens, or null or empty for no explicit pose.</param>
    /// <returns>The pose, or null.</returns>
    /// <exception cref="ArgumentException">The tokens do not hold exactly five finite numbers.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The pitch exceeds <see cref="MaximumPitchDegrees" /> or the eye does not fit Float32.</exception>
    internal static ClassicWorldCapturePose? ParsePose(IReadOnlyList<string>? tokens)
    {
        if (tokens is null || tokens.Count == 0) return null;
        var values = new List<double>(5);
        foreach (var token in tokens)
        {
            foreach (var part in token.Split(PoseSeparators,
                         StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
                    !double.IsFinite(value))
                    throw new ArgumentException("Pose values must be finite numbers: x y z yaw pitch.", nameof(tokens));
                values.Add(value);
            }
        }

        if (values.Count != 5)
            throw new ArgumentException("A pose is exactly five numbers: x y z yaw pitch.", nameof(tokens));
        for (var axis = 0; axis < 3; axis++)
        {
            if (!float.IsFinite((float)values[axis]))
                throw new ArgumentOutOfRangeException(nameof(tokens), "The eye position must fit Float32.");
        }

        if (Math.Abs(values[4]) > MaximumPitchDegrees)
            throw new ArgumentOutOfRangeException(nameof(tokens), string.Create(CultureInfo.InvariantCulture,
                $"Pitch must be within -{MaximumPitchDegrees}..{MaximumPitchDegrees} degrees."));
        return new ClassicWorldCapturePose(values[0], values[1], values[2], values[3], values[4]);
    }

    /// <summary>Canonicalizes the layer sets to turn off: each identity trimmed, in first order, repeats dropped.</summary>
    /// <param name="ids">The option's values, or null for none.</param>
    /// <returns>The identities, compared ordinally as the viewer compares them.</returns>
    /// <exception cref="ArgumentException">An identity is empty or blank.</exception>
    internal static IReadOnlyList<string> ParseLayerSets(IReadOnlyList<string>? ids)
    {
        if (ids is null || ids.Count == 0) return [];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>(ids.Count);
        foreach (var id in ids)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("A layer set to hide must name its identity, such as scene.ceilings.",
                    nameof(ids));
            var trimmed = id.Trim();
            if (seen.Add(trimmed)) result.Add(trimmed);
        }

        return result;
    }

    /// <summary>Resolves a game name to a game with a registered world adapter, case-insensitively.</summary>
    /// <param name="name">The game's <see cref="BethesdaGame" /> name, or null or blank for detection.</param>
    /// <returns>The game, or null for detection.</returns>
    /// <exception cref="ArgumentException">The name is not a game, or the game has no world adapter.</exception>
    /// <remarks>
    ///     Only a member's exact name is accepted. <see cref="Enum.TryParse{TEnum}(string?, bool, out TEnum)" /> also takes
    ///     a number ("12") and a comma-separated list, whose OR can land on another defined member, and names such as
    ///     Fallout1 carry digits, so neither a digit test nor <see cref="Enum.IsDefined{TEnum}(TEnum)" /> separates them.
    /// </remarks>
    internal static BethesdaGame? ResolveProfile(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var trimmed = name.Trim();
        var match = Array.Find(Enum.GetNames<BethesdaGame>(),
            member => string.Equals(member, trimmed, StringComparison.OrdinalIgnoreCase));
        var game = match is null ? BethesdaGame.Unknown : Enum.Parse<BethesdaGame>(match);
        if (game == BethesdaGame.Unknown)
            throw new ArgumentException("Unknown game '" + name + "'; the games with a 3D world adapter are " +
                                        ThreeDimensionalProfileNames() + ".", nameof(name));
        if (!ClassicWorldAdapters.Games.Contains(game))
            throw new ArgumentException(game + " has no world adapter; the games with a 3D world adapter are " +
                                        ThreeDimensionalProfileNames() + ".", nameof(name));
        return game;
    }

    /// <summary>The registered games whose worlds offer 3D views, for messages.</summary>
    /// <returns>A comma-separated list in name order.</returns>
    internal static string ThreeDimensionalProfileNames()
    {
        return string.Join(", ", ClassicWorldAdapters.Games
            .Where(static game => GameProfiles.For(game).WorldDimensions == WorldDimensions.ThreeDimensional)
            .Select(static game => game.ToString())
            .OrderBy(static game => game, StringComparer.Ordinal));
    }
}
