using System.Text.Json;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Enumerates every classic install the corpus holds, for a Bucket-B measurement that must reach all of them (assets
///     preview rework, design 11.2), from <c>Sample/Catalog/catalog.json</c> rather than a hand-kept list: a build's
///     directory and its subdirectories to depth 3 that <see cref="ClassicGameLocator.DetectFromDirectory" /> admits (not
///     descending into an admitted one); each disc image under <c>../Media/&lt;build&gt;/</c> that
///     <see cref="ClassicSourceProbe.TryDetectDiscInstall" /> admits; each JAR in the build or its media that
///     <see cref="ClassicGameLocator.DetectFromArchive" /> admits; and the live Steam installs of the classic games as extra
///     rows. Every refused candidate is reported with its reason.
/// </summary>
/// <remarks>
///     Reads directory listings, install markers and disc descriptors only; opens no install. The caller gates it behind
///     <see cref="BucketBTestGuard" />.
/// </remarks>
internal static class CorpusInstallEnumerator
{
    /// <summary>How deep below a build's directory an install root is looked for.</summary>
    internal const int MaximumDepth = 3;

    /// <summary>How many directories above a Steam data root its install root is looked for.</summary>
    private const int MaximumSteamAncestors = 4;

    /// <summary>Scans the corpus catalog's builds and media, then the Steam installs.</summary>
    /// <returns>The installs found and the candidates refused.</returns>
    internal static Scan Enumerate()
    {
        var installs = new List<Install>();
        var refusals = new List<Refusal>();
        if (RealAssetPaths.SampleFile(Path.Combine("Catalog", "catalog.json")) is not { } catalogPath)
        {
            refusals.Add(new Refusal("(corpus)", "Sample/Catalog/catalog.json", "the corpus catalog is not staged"));
        }
        else
        {
            using var stream = File.OpenRead(catalogPath);
            using var document = JsonDocument.Parse(stream);
            foreach (var build in document.RootElement.GetProperty("Builds").EnumerateArray())
            {
                ScanBuild(build, installs, refusals);
            }
        }

        AddSteamInstalls(installs, refusals);
        return new Scan(installs, refusals);
    }

    /// <summary>One build of the catalog: its directory tree, its JARs and its media.</summary>
    /// <param name="build">The build's catalog element.</param>
    /// <param name="installs">The installs found so far.</param>
    /// <param name="refusals">The refusals so far.</param>
    private static void ScanBuild(JsonElement build, List<Install> installs, List<Refusal> refusals)
    {
        var name = build.GetProperty("Name").GetString() ?? string.Empty;
        if (RealAssetPaths.SampleDirectory(Path.Combine("Builds", name)) is not { } directory)
        {
            refusals.Add(new Refusal(name, Path.Combine("Builds", name), "the build directory is not staged"));
        }
        else
        {
            var before = installs.Count;
            ScanDirectory(name, directory, 0, installs, refusals);
            if (installs.Count == before)
            {
                refusals.Add(new Refusal(name, directory, string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"no classic game's install markers in the build directory or its subdirectories to depth {MaximumDepth}")));
            }
        }

        if (!build.TryGetProperty("Media", out var media) || media.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var item in media.EnumerateArray())
        {
            var relative = item.TryGetProperty("Path", out var path) ? path.GetString() : null;
            if (string.IsNullOrWhiteSpace(relative))
            {
                continue;
            }

            if (RealAssetPaths.DiscMedia(name, relative) is not { } file)
            {
                refusals.Add(new Refusal(name, relative, "the media file is not staged"));
            }
            else if (file.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
            {
                AddJar(name, file, installs, refusals);
            }
            else
            {
                AddDiscImage(name, file, installs, refusals);
            }
        }
    }

    /// <summary>A directory and its subdirectories to <see cref="MaximumDepth" />: install roots, and JARs.</summary>
    /// <param name="build">The build's name.</param>
    /// <param name="directory">The directory.</param>
    /// <param name="depth">Its depth below the build's directory.</param>
    /// <param name="installs">The installs found so far.</param>
    /// <param name="refusals">The refusals so far.</param>
    private static void ScanDirectory(string build, string directory, int depth, List<Install> installs,
        List<Refusal> refusals)
    {
        if (ClassicGameLocator.DetectFromDirectory(directory) is { } profile)
        {
            installs.Add(new Install(build, directory, InstallKind.Directory, profile.Game));
            return;
        }

        string[] files;
        string[] subdirectories;
        try
        {
            files = Directory.GetFiles(directory, "*.jar");
            subdirectories = depth < MaximumDepth ? Directory.GetDirectories(directory) : [];
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            refusals.Add(new Refusal(build, directory, "the directory does not list: " + failure.Message));
            return;
        }

        foreach (var jar in files.Order(StringComparer.OrdinalIgnoreCase))
        {
            AddJar(build, jar, installs, refusals);
        }

        foreach (var subdirectory in subdirectories.Order(StringComparer.OrdinalIgnoreCase))
        {
            ScanDirectory(build, subdirectory, depth + 1, installs, refusals);
        }
    }

    /// <summary>A JAR, admitted when its entry names carry a classic game's install markers.</summary>
    /// <param name="build">The build's name.</param>
    /// <param name="jar">The JAR.</param>
    /// <param name="installs">The installs found so far.</param>
    /// <param name="refusals">The refusals so far.</param>
    private static void AddJar(string build, string jar, List<Install> installs, List<Refusal> refusals)
    {
        if (ClassicGameLocator.DetectFromArchive(jar) is { } profile)
        {
            installs.Add(new Install(build, jar, InstallKind.Jar, profile.Game));
        }
        else
        {
            refusals.Add(new Refusal(build, jar, "no classic game's install markers among the JAR's entry names"));
        }
    }

    /// <summary>A disc image, admitted by the one rule for images that are installs.</summary>
    /// <param name="build">The build's name.</param>
    /// <param name="image">The image.</param>
    /// <param name="installs">The installs found so far.</param>
    /// <param name="refusals">The refusals so far.</param>
    private static void AddDiscImage(string build, string image, List<Install> installs, List<Refusal> refusals)
    {
        var (profile, refusal) = ClassicSourceProbe.TryDetectDiscInstall(image);
        if (profile is not null)
        {
            installs.Add(new Install(build, image, InstallKind.DiscImage, profile.Game));
        }
        else
        {
            refusals.Add(new Refusal(build, image,
                refusal ?? "not a disc image whose entries carry a classic game's install markers"));
        }
    }

    /// <summary>The live Steam installs of the classic games, by their data roots' install roots.</summary>
    /// <param name="installs">The installs found so far.</param>
    /// <param name="refusals">The refusals so far.</param>
    private static void AddSteamInstalls(List<Install> installs, List<Refusal> refusals)
    {
        var dataRoots = new (string Game, string? Root)[]
        {
            ("Arena", RealAssetPaths.Classics.Arena()), ("Daggerfall", RealAssetPaths.Classics.Daggerfall()),
            ("Battlespire", RealAssetPaths.Classics.Battlespire()), ("Redguard", RealAssetPaths.Classics.Redguard()),
            ("Fallout", RealAssetPaths.Classics.Fallout1()), ("Fallout 2", RealAssetPaths.Classics.Fallout2()),
            ("Fallout Tactics", RealAssetPaths.Classics.FalloutTactics())
        };
        foreach (var (game, root) in dataRoots)
        {
            if (root is null)
            {
                continue;
            }

            var build = "Steam: " + game;
            if (InstallRootAbove(root) is { } install)
            {
                installs.Add(new Install(build, install.Root, InstallKind.Steam, install.Game));
            }
            else
            {
                refusals.Add(new Refusal(build, root, "no classic install root at or above the data root"));
            }
        }
    }

    /// <summary>The install root at or above a data root, as Explore detects it.</summary>
    /// <param name="dataRoot">The data root.</param>
    /// <returns>The root and its game, or null.</returns>
    private static (string Root, BethesdaGame Game)? InstallRootAbove(string dataRoot)
    {
        var current = Path.GetFullPath(dataRoot);
        for (var step = 0; step <= MaximumSteamAncestors && current is not null; step++)
        {
            if (ClassicGameLocator.DetectFromDirectory(current) is { } profile)
            {
                return (current, profile.Game);
            }

            current = Path.GetDirectoryName(current);
        }

        return null;
    }

    /// <summary>How an install was found, which is how Explore opens it.</summary>
    internal enum InstallKind
    {
        /// <summary>A corpus build's directory (or one below it) that is an install root.</summary>
        Directory,

        /// <summary>A disc image that is the install.</summary>
        DiscImage,

        /// <summary>A J2ME JAR that is the install.</summary>
        Jar,

        /// <summary>A live Steam install.</summary>
        Steam
    }

    /// <summary>One install to measure.</summary>
    /// <param name="Build">The corpus build (or Steam game) it belongs to.</param>
    /// <param name="Path">The directory, image or JAR Explore opens.</param>
    /// <param name="Kind">How it was found.</param>
    /// <param name="Game">The game its markers name.</param>
    internal sealed record Install(string Build, string Path, InstallKind Kind, BethesdaGame Game);

    /// <summary>One candidate that is no install, and why.</summary>
    /// <param name="Build">The corpus build (or Steam game) it belongs to.</param>
    /// <param name="Path">The candidate.</param>
    /// <param name="Reason">Why it was refused.</param>
    internal sealed record Refusal(string Build, string Path, string Reason);

    /// <summary>The scan's result.</summary>
    /// <param name="Installs">The installs, in catalog order, the Steam installs last.</param>
    /// <param name="Refusals">The refused candidates.</param>
    internal sealed record Scan(IReadOnlyList<Install> Installs, IReadOnlyList<Refusal> Refusals);
}
