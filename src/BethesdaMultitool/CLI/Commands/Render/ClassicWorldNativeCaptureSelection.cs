using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Capture;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>A classic install resolved for capture: its world source (which opens on first use) and how it was identified.</summary>
/// <param name="Source">The world source over the install; the caller disposes it.</param>
/// <param name="Detected">Whether the game and its install root were detected from the data root rather than named.</param>
internal sealed record ClassicWorldCaptureInstall(ClassicWorldSource Source, bool Detected);

/// <summary>The portable decisions of a classic world capture: which install, which entry and which camera.</summary>
/// <remarks>
///     Kept out of the Windows-only runner so they run under the portable test project. The camera rules reproduce the
///     Shared world presenter's: the start camera comes from <see cref="WorldSceneCameraPlan.CreateStartCamera" /> over
///     the document, and an explicit pose is applied by handing that same plan a copy of the document whose
///     <see cref="WorldSceneDocument.StartPose" /> is the explicit one, so lens, limits and pivot follow the one rule.
/// </remarks>
internal static class ClassicWorldNativeCaptureSelection
{
    /// <summary>The source generation of a capture: one source per process, never reloaded.</summary>
    internal const long Generation = 0;

    /// <summary>The most matches an ambiguity message lists.</summary>
    private const int PreviewLimit = 12;

    /// <summary>
    ///     Resolves the install a request names: the given game over the data root, or the game detected from the data
    ///     root as Explore detects it from the same path.
    /// </summary>
    /// <param name="options">The validated request.</param>
    /// <returns>The world source (unopened; the caller disposes it) and whether it was detected.</returns>
    /// <exception cref="ArgumentException">
    ///     No classic install was detected for the data root, and the data root is no file that is an install
    ///     (a disc image Explore opens as a plain archive included, with the shared rule's reason).
    /// </exception>
    /// <exception cref="NotSupportedException">The game is two-dimensional or has no world adapter.</exception>
    /// <remarks>
    ///     <para>
    ///         A directory is resolved by <see cref="ClassicGameLocator.DetectRootForFile" />, which walks up from the
    ///         directory of a file name, so the data root itself is probed first and then its ancestors, as
    ///         <c>stats</c> does for a file inside an install; the install root the locator names is what the adapter
    ///         opens, which is what Explore &gt; Maps opens (<c>AssetBrowseSession.SourcePath</c>). If no install
    ///         claims that path, Explore's source planner may resolve the marker-confirmed immediate ARENA child;
    ///         its existing plugin precedence and non-recursive discovery remain authoritative.
    ///     </para>
    ///     <para>
    ///         A file is resolved as Explore resolves it (<see cref="DetectInstall" />): the install at or above the
    ///         file's directory first, as Explore's source planner opens the install around a classic file, else the
    ///         file itself when it is an install in one file, by the one rule Explore opens such a file with
    ///         (<see cref="AssetBrowseSession.DetectInstallFile" />, which
    ///         <see cref="AssetBrowseSession.TryOpenGameArchive" /> calls): a JAR whose entries carry a game's install
    ///         markers, else a disc image whose game's readers open the image itself (Fallout: Brotherhood of Steel's
    ///         PS2 and Xbox discs, the Oblivion PSP UMDs and the Arena v1.07 CD, as a 2,048-byte-sector image or as the
    ///         CHD the corpus stores; the disc probe's gate admits no <c>.cue</c> or raw <c>.bin</c>). The adapter then
    ///         opens the file itself, as Explore &gt; Maps opens it.
    ///     </para>
    ///     <para>
    ///         A disc image that rule refuses although its entries carry a game's install markers (another game's,
    ///         whose world adapter reads directories) is the usage error, carrying the rule's reason; Explore opens the
    ///         same image as a plain archive, with no game.
    ///     </para>
    ///     <para>
    ///         A named game (<c>--profile</c>) is opened over the data root as given, file or directory; nothing is
    ///         detected.
    ///     </para>
    /// </remarks>
    internal static ClassicWorldCaptureInstall ResolveInstall(ClassicWorldNativeCaptureOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        GameProfile profile;
        string root;
        var detected = false;
        if (options.Profile is { } game)
        {
            profile = GameProfiles.For(game);
            root = options.DataRoot;
        }
        else
        {
            var isFile = File.Exists(options.DataRoot);
            var (install, refusal) = DetectInstall(options.DataRoot, isFile);
            var found = install ??
                        throw new ArgumentException(NotDetected(options.DataRoot, isFile, refusal), nameof(options));
            profile = found.Profile;
            root = found.Root;
            detected = true;
        }

        if (profile.WorldDimensions != WorldDimensions.ThreeDimensional)
            throw new NotSupportedException(profile.Game +
                                            " is a two-dimensional game (GameProfile.WorldDimensions); it has no 3D scene to capture.");
        var source = ClassicWorldAdapters.TryOpen(profile, root, Generation) ??
                     throw new NotSupportedException(profile.Game + " has no world adapter.");
        return new ClassicWorldCaptureInstall(source, detected);
    }

    /// <summary>
    ///     The classic install a data root resolves to when no game is named (see <see cref="ResolveInstall" />): for a
    ///     directory, the install at or above it, else Explore's confirmed Arena wrapper; for a file, the install
    ///     at or above the file's directory, else the
    ///     file itself when it is an install in one file (a JAR or a disc image).
    /// </summary>
    /// <param name="dataRoot">The canonical data root.</param>
    /// <param name="isFile">Whether the data root names an existing file.</param>
    /// <returns>
    ///     The game and the root its adapter opens, or null when nothing is detected; and the reason the shared rule
    ///     refused the file (a disc image whose game's readers need a directory), else null.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         A file walks from its own directory (<see cref="ClassicGameLocator.DetectRootForFile" /> over the file,
    ///         the call <c>ExploreSourcePlanner</c> makes), so a file that lies in an install opens that install, as
    ///         Explore opens it; only a file no walk claims is probed as an install in one file, so the walk wins.
    ///     </para>
    ///     <para>
    ///         That probe is Explore's own method, <see cref="AssetBrowseSession.DetectInstallFile" />, never a copy
    ///         of it: one rule decides for both, so a disc image Explore opens as a plain archive is refused here with
    ///         the same reason. Its probes are gated (the JAR behind the zip signature, the disc image behind the ISO
    ///         9660, XDVDFS or CHD one), so an ordinary file is never mounted. A two-dimensional game's JAR is then
    ///         refused as two-dimensional, as <c>--profile</c> refuses it, rather than reported as no install.
    ///     </para>
    /// </remarks>
    private static ((GameProfile Profile, string Root)? Install, string? Refusal) DetectInstall(string dataRoot,
        bool isFile)
    {
        if (!isFile)
        {
            if (ClassicGameLocator.DetectRootForFile(Path.Combine(dataRoot, "_")) is { } containing)
            {
                return (containing, null);
            }

            if (Directory.Exists(dataRoot))
            {
                var plan = ExploreSourcePlanner.Create(dataRoot);
                if (plan.AnalysisType == AnalysisFileType.ClassicGameData && plan.AnalysisPath is { } root &&
                    ClassicGameLocator.DetectFromDirectory(root) is { Game: BethesdaGame.Arena } profile)
                {
                    return ((profile, root), null);
                }
            }

            return (null, null);
        }

        if (ClassicGameLocator.DetectRootForFile(dataRoot) is { } around)
        {
            return (around, null);
        }

        // Explore's rule for an install in one file, the method AssetBrowseSession.TryOpenGameArchive calls.
        var (packaged, refusal) = AssetBrowseSession.DetectInstallFile(dataRoot);
        if (packaged is null)
        {
            return (null, refusal);
        }

        return ((packaged, dataRoot), null);
    }

    /// <summary>The usage error for a data root nothing was detected from, naming what the command accepts.</summary>
    /// <param name="dataRoot">The canonical data root.</param>
    /// <param name="isFile">Whether the data root names an existing file.</param>
    /// <param name="refusal">
    ///     Why the shared rule refused the file although its entries name a game
    ///     (<see cref="AssetBrowseSession.DetectInstallFile" />), or null.
    /// </param>
    /// <returns>The message.</returns>
    private static string NotDetected(string dataRoot, bool isFile, string? refusal)
    {
        var message = "No classic install was detected at or above '" + dataRoot + "'";
        if (refusal is not null)
        {
            message += ", and " + refusal;
        }
        else if (isFile)
        {
            message += ", and the file is no JAR or disc image whose entries carry a classic game's install markers";
        }

        return message + "; pass the install root or a disc image that is the install, or name the game with " +
               "--profile (" + ClassicWorldNativeCaptureOptions.ThreeDimensionalProfileNames() + ").";
    }

    /// <summary>
    ///     The layer sets a capture turns off: the request's (<c>--hide-layer</c>) in their order, then those the install's
    ///     world adapter opens its scenes with turned off (<see cref="ClassicWorldSource.HiddenLayerSets" />, as Explore &gt;
    ///     Maps' presenter is told to: a Brotherhood of Steel level's collision terraces) that the request does not name;
    ///     with <c>--no-fog</c>, the Stormhold or Dawnstar plain copy shown and its faded copy hidden
    ///     (<see cref="TravelsSceneFog.HiddenSets" />), refused for any other game. A <c>--hide-layer</c> naming the fog set
    ///     the fog choice shows is refused; one naming the set the choice hides is admitted and changes nothing (a
    ///     receipt's own list replays so through the capture gate).
    /// </summary>
    /// <param name="options">The validated request.</param>
    /// <param name="source">The install's world source.</param>
    /// <returns>The sets; the request's own list, unchanged, when the adapter names none.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="NotSupportedException"><c>--no-fog</c> for a game whose 3D scene draws no fog.</exception>
    /// <exception cref="ArgumentException">A <c>--hide-layer</c> names the fog set the fog choice shows.</exception>
    internal static IReadOnlyList<string> HiddenLayerSets(ClassicWorldNativeCaptureOptions options,
        ClassicWorldSource source)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(source);
        if (options.NoFog && !TravelsSceneFog.IsOfferedFor(source.Profile.Game))
        {
            throw new NotSupportedException("--no-fog applies to Stormhold and Dawnstar only: " + source.Profile.Game +
                                            "'s 3D scene draws no fog.");
        }

        // D9: the fog's two sets are chosen by --no-fog. A --hide-layer may name the set that choice hides (a receipt's
        // own list replays so), never the one it shows.
        if (options.HiddenLayerSets.Contains(TravelsSceneFog.ShownSet(!options.NoFog), StringComparer.Ordinal))
        {
            throw new ArgumentException("--hide-layer cannot name " + TravelsSceneFog.FadedSet + " without --no-fog, nor " +
                                        TravelsSceneFog.PlainSet + " with it; use --no-fog to draw a Stormhold or " +
                                        "Dawnstar scene without its fog.", nameof(options));
        }

        if (source.HiddenLayerSets.Count == 0)
        {
            return options.HiddenLayerSets;
        }

        var sets = new List<string>(options.HiddenLayerSets);
        foreach (var id in source.HiddenLayerSets)
        {
            if (!sets.Contains(id, StringComparer.Ordinal))
            {
                sets.Add(id);
            }
        }

        // Under --game-lens the source's own sets carry the floor and ceiling (TravelsGameBackground.ReplacedLayerSets),
        // as they do for Explore > Maps: one rule for the view and the capture.
        // D9: --no-fog shows the plain copy the Travels adapter hides and hides the faded copy.
        return options.NoFog ? TravelsSceneFog.HiddenSets(sets, false) : sets.AsReadOnly();
    }

    /// <summary>
    ///     Applies <c>--game-lens</c> to the install's world source before any scene loads
    ///     (<see cref="ClassicWorldSource.TrySetTravelsGameLens" />): nothing for a strength of 0, the default; a strength
    ///     above 0 and at most 1 sets Stormhold's or Dawnstar's game depth scale, which draws through the fog's faded copy
    ///     only, so <c>--no-fog</c> beside it is refused, as is any other game, which has no such scale; and
    ///     <c>--fill-view</c> is refused beside it, since the lens draws the game's 176 x 156 view in its own frame
    ///     (the GUI holds Game's frame on under the lens; unframed, the side art reads its black beyond the game's
    ///     columns).
    /// </summary>
    /// <param name="options">The validated request.</param>
    /// <param name="source">The install's world source, before its first scene.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    ///     A strength outside (0, 1] (NaN included), or <c>--game-lens</c> with <c>--no-fog</c> or <c>--fill-view</c>.
    /// </exception>
    /// <exception cref="NotSupportedException">The install is not a Stormhold or Dawnstar install.</exception>
    internal static void ApplyGameLens(ClassicWorldNativeCaptureOptions options, ClassicWorldSource source)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(source);
        if (options.GameLens == 0)
        {
            return;
        }

        if (!(options.GameLens > 0 && options.GameLens <= 1))
        {
            throw new ArgumentException("--game-lens is a strength above 0 and at most 1.", nameof(options));
        }

        if (options.NoFog)
        {
            throw new ArgumentException("--game-lens draws through the fog's copy: drop --no-fog.", nameof(options));
        }

        if (options.FillsView)
        {
            throw new ArgumentException(
                "--game-lens draws the game's 176 x 156 view in its own frame: drop --fill-view.", nameof(options));
        }

        if (!source.TrySetTravelsGameLens(options.GameLens))
        {
            throw new NotSupportedException("--game-lens applies to Stormhold and Dawnstar only.");
        }
    }

    /// <summary>
    ///     The receipt's <c>request.distanceFade</c> (D9): <see cref="ClassicCaptureReceipt.FadeOn" /> for a Stormhold or
    ///     Dawnstar scene drawn with its fog, <see cref="ClassicCaptureReceipt.FadeOff" /> with <c>--no-fog</c>, and
    ///     <see cref="ClassicCaptureReceipt.FadeNone" /> for every other game, whose scene draws no fade.
    /// </summary>
    /// <param name="options">The validated request.</param>
    /// <param name="source">The install's world source.</param>
    /// <returns>on, off or none.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static string DistanceFade(ClassicWorldNativeCaptureOptions options, ClassicWorldSource source)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(source);
        if (!TravelsSceneFog.IsOfferedFor(source.Profile.Game))
        {
            return ClassicCaptureReceipt.FadeNone;
        }

        return options.NoFog ? ClassicCaptureReceipt.FadeOff : ClassicCaptureReceipt.FadeOn;
    }

    /// <summary>Picks the entry a selector names.</summary>
    /// <param name="catalog">The loaded catalog.</param>
    /// <param name="selector">An exact entry id; else a prefix of an entry's name or id, case-insensitively.</param>
    /// <returns>The entry, which offers a 3D scene.</returns>
    /// <exception cref="ArgumentException">Nothing matches, or several entries do and none is named exactly.</exception>
    /// <exception cref="NotSupportedException">The chosen entry offers no 3D scene.</exception>
    /// <remarks>
    ///     An exact id wins outright. Among prefix matches, the entries with a 3D scene are preferred; one match is taken,
    ///     and several are resolved only by an exact (case-insensitive) name. The ambiguity message lists the ids.
    /// </remarks>
    internal static WorldEntry SelectEntry(WorldCatalog catalog, string selector)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentException.ThrowIfNullOrWhiteSpace(selector);
        if (catalog.TryGetEntry(selector, out var exact)) return RequireScene(exact);
        var candidates = MatchEntries(catalog, selector);
        if (candidates.Count == 0)
            throw new ArgumentException("No catalog entry has the id, or a name or id starting with, '" + selector +
                                        "'; --list shows the catalog.", nameof(selector));
        var scenes = candidates.Where(static entry => entry.HasScene3D).ToList();
        var pool = scenes.Count > 0 ? scenes : candidates;
        if (pool.Count == 1) return RequireScene(pool[0]);
        var named = pool.Where(entry => string.Equals(entry.Label, selector, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (named.Count == 1) return RequireScene(named[0]);
        throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
            $"'{selector}' matches {pool.Count} entries; give the id of one: {Preview(pool)}"), nameof(selector));
    }

    /// <summary>The entries whose name or id starts with a selector, case-insensitively, in catalog order.</summary>
    /// <param name="catalog">The loaded catalog.</param>
    /// <param name="selector">The prefix.</param>
    /// <returns>The matches; empty for none.</returns>
    internal static IReadOnlyList<WorldEntry> MatchEntries(WorldCatalog catalog, string selector)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentException.ThrowIfNullOrWhiteSpace(selector);
        return catalog.Entries.Where(entry =>
                entry.Label.StartsWith(selector, StringComparison.OrdinalIgnoreCase) ||
                entry.Id.StartsWith(selector, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>One listing line: id, views, kind, name, and the detail or the unavailable reason when present, tab-separated.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The line.</returns>
    internal static string FormatEntry(WorldEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var builder = new StringBuilder();
        builder.Append(entry.Id).Append('\t').Append(Views(entry)).Append('\t').Append(entry.Kind.ToString())
            .Append('\t').Append(entry.Label);
        if (!string.IsNullOrEmpty(entry.Detail)) builder.Append('\t').Append(entry.Detail);
        if (!entry.HasMap2D && !entry.HasScene3D && entry.UnavailableReason is { } reason)
            builder.Append('\t').Append(reason);
        return builder.ToString();
    }

    /// <summary>The explicit camera pose in the document's frame (see <see cref="ClassicWorldCapturePose" />).</summary>
    /// <param name="document">The scene document, whose map frame fixes the front.</param>
    /// <param name="worldUp">The normalized world up the camera plan uses.</param>
    /// <param name="pose">The explicit pose.</param>
    /// <returns>The pose: the eye at the given point, facing yaw degrees right of the map's top and pitch degrees up.</returns>
    /// <exception cref="ArgumentNullException">The document is null.</exception>
    /// <remarks>
    ///     Front is <see cref="WorldSceneCameraPlan.ResolveFront" /> (the map's -Y axis in the ground plane), right is
    ///     front x up, so in a right-handed Y-up document facing -Z, yaw 90 faces +X.
    /// </remarks>
    internal static CameraPose CreatePose(WorldSceneDocument document, Vector3 worldUp, ClassicWorldCapturePose pose)
    {
        ArgumentNullException.ThrowIfNull(document);
        var front = WorldSceneCameraPlan.ResolveFront(document, worldUp);
        var right = Vector3.Normalize(Vector3.Cross(front, worldUp));
        var yaw = pose.YawDegrees * Math.PI / 180;
        var pitch = pose.PitchDegrees * Math.PI / 180;
        var level = Math.Cos(pitch);
        var along = level * Math.Cos(yaw);
        var across = level * Math.Sin(yaw);
        var rise = Math.Sin(pitch);
        var forward = new Vector3(
            (float)(along * front.X + across * right.X + rise * worldUp.X),
            (float)(along * front.Y + across * right.Y + rise * worldUp.Y),
            (float)(along * front.Z + across * right.Z + rise * worldUp.Z));
        return new CameraPose(new Vector3((float)pose.X, (float)pose.Y, (float)pose.Z), forward, worldUp);
    }

    /// <summary>A copy of a scene document with another start pose and everything else shared.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pose">The replacement start pose.</param>
    /// <returns>
    ///     The copy; its instances, content, collision, ground collision, motion options, walk body, lens, preferred
    ///     aspect, bounds and frame are the document's.
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static WorldSceneDocument WithStartPose(WorldSceneDocument document, CameraPose pose)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(pose);
        return new WorldSceneDocument(document.Coordinates, document.WorldUp, document.Units, document.Bounds,
            document.Legend)
        {
            Instances = document.Instances,
            Billboards = document.Billboards,
            Lights = document.Lights,
            WaterPlanes = document.WaterPlanes,
            ChunkSource = document.ChunkSource,
            StartPose = pose,
            VerticalFieldOfViewRadians = document.VerticalFieldOfViewRadians,
            PreferredAspectRatio = document.PreferredAspectRatio,
            Collision = document.Collision,
            GroundCollision = document.GroundCollision,
            Content = document.Content,
            MotionOptions = document.MotionOptions,
            WalkBody = document.WalkBody
        };
    }

    /// <summary>
    ///     The source aspect a capture frames its picture in, as Explore &gt; Maps' presenter does by default: the
    ///     document's <see cref="WorldSceneDocument.PreferredAspectRatio" /> (Stormhold and Dawnstar state the game's
    ///     176 / 156), or null when the request fills the output or the document states none.
    /// </summary>
    /// <param name="document">The scene document.</param>
    /// <param name="fillsView">Whether the request fills the whole output (<c>--fill-view</c>).</param>
    /// <returns>The aspect, or null to fill the output.</returns>
    /// <exception cref="ArgumentNullException">The document is null.</exception>
    internal static double? PreferredAspect(WorldSceneDocument document, bool fillsView)
    {
        ArgumentNullException.ThrowIfNull(document);
        return fillsView ? null : document.PreferredAspectRatio;
    }

    /// <summary>
    ///     The camera's aspect for an output, as the presenter frames it: the width over the height of the centered
    ///     integer rectangle that <see cref="SceneViewportFraming.Resolve" /> contains the preferred aspect in (the
    ///     limited side rounded down), or the whole output's without one.
    /// </summary>
    /// <param name="width">The output width, 1 or more.</param>
    /// <param name="height">The output height, 1 or more.</param>
    /// <param name="preferredAspect">The source aspect, or null to fill the output.</param>
    /// <returns>The aspect.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     A side is below 1 or above Shared's limit, or the aspect is not finite and positive.
    /// </exception>
    internal static float CameraAspect(int width, int height, double? preferredAspect)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        return SceneViewportFraming.Resolve((uint)width, (uint)height, preferredAspect).AspectRatio;
    }

    /// <summary>Returns an entry that offers a 3D scene, or refuses it with its own reason.</summary>
    /// <param name="entry">The chosen entry.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="NotSupportedException">The entry offers no 3D scene.</exception>
    private static WorldEntry RequireScene(WorldEntry entry)
    {
        if (entry.HasScene3D) return entry;
        var message = "'" + entry.Id + "' offers no 3D scene";
        if (entry.UnavailableReason is { } reason) message += " (" + reason + ")";
        throw new NotSupportedException(message + ".");
    }

    /// <summary>The views an entry offers, for the listing.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>2D+3D, 3D, 2D or none.</returns>
    private static string Views(WorldEntry entry)
    {
        if (entry.HasMap2D && entry.HasScene3D) return "2D+3D";
        if (entry.HasScene3D) return "3D";
        return entry.HasMap2D ? "2D" : "none";
    }

    /// <summary>The first ids of an ambiguous match, for its message.</summary>
    /// <param name="entries">The matches.</param>
    /// <returns>Up to <see cref="PreviewLimit" /> ids, then an ellipsis note.</returns>
    private static string Preview(IReadOnlyList<WorldEntry> entries)
    {
        var ids = string.Join(", ", entries.Take(PreviewLimit).Select(static entry => entry.Id));
        if (entries.Count <= PreviewLimit) return ids;
        return string.Create(CultureInfo.InvariantCulture, $"{ids}, and {entries.Count - PreviewLimit} more");
    }
}
