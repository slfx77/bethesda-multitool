using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The K2 six-KF cover, five pinned skeletons and one out-of-key decline control. Uses the established
///     cut-1a fixture resolver and requires the recorded source SHA-256. The 20.0.0.5 skeleton is intentionally
///     outside K1 admission; its KF's values can be decoded but its full model read must still decline.
/// </summary>
public static class Cut2NifK2CoverManifest
{
    /// <summary>The manifest's repository-relative path.</summary>
    public const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k2-cover-manifest.json";

    /// <summary>The role of a pinned skeleton, including the unsupported 20.0.0.5 boundary control.</summary>
    public const string SkeletonRole = "skeleton";

    /// <summary>The role of a pinned 20.0.0.4 <c>.kf</c>, read with its <see cref="Cut2NifK2SkeletonPin" />.</summary>
    public const string KfRole = "kf";

    private static readonly Lazy<Cut2NifK2Manifest> LazyManifest = new(Load);

    /// <summary>Every manifest file in manifest order (empty when the manifest cannot be located).</summary>
    internal static IReadOnlyList<Cut1aCoverFile> Files => LazyManifest.Value.Files;

    /// <summary>The skeleton pin of every <c>kf</c> row, by the row's SHA-256.</summary>
    internal static IReadOnlyDictionary<string, Cut2NifK2SkeletonPin> Skeletons => LazyManifest.Value.Skeletons;

    /// <summary>One theory row per pinned <c>.kf</c>: (entry, SHA-256).</summary>
    public static TheoryData<string, string> KfRows()
    {
        return Rows(static file => string.Equals(file.Role, KfRole, StringComparison.Ordinal));
    }

    /// <summary>One theory row per decline control: (entry, SHA-256).</summary>
    public static TheoryData<string, string> DeclinedRows()
    {
        return Rows(static file => file.IsDeclinedControl);
    }

    /// <summary>The manifest file with the given SHA-256.</summary>
    /// <exception cref="InvalidOperationException">No manifest file has that digest.</exception>
    internal static Cut1aCoverFile Require(string sha256)
    {
        return Files.SingleOrDefault(f => string.Equals(f.Sha256, sha256, StringComparison.Ordinal))
               ?? throw new InvalidOperationException(
                   $"The cut-2 K2 cover manifest ({RelativePath}) has no file with SHA-256 {sha256}.");
    }

    /// <summary>The skeleton pin of a <c>kf</c> row.</summary>
    /// <exception cref="InvalidOperationException">The row has no pin.</exception>
    internal static Cut2NifK2SkeletonPin RequireSkeleton(Cut1aCoverFile kf)
    {
        ArgumentNullException.ThrowIfNull(kf);
        return Skeletons.TryGetValue(kf.Sha256, out var pin)
            ? pin
            : throw new InvalidOperationException($"{kf}: the K2 manifest pins no skeleton for this row.");
    }

    /// <summary>Parses a manifest of the cut-1a shape into its files (manifest order) and the kf rows' skeleton pins.</summary>
    /// <param name="json">The manifest text.</param>
    /// <returns>The parsed manifest.</returns>
    internal static Cut2NifK2Manifest Parse(string json)
    {
        var manifest = JsonNode.Parse(json)!.AsObject();
        var files = new List<Cut1aCoverFile>();
        var skeletons = new Dictionary<string, Cut2NifK2SkeletonPin>(StringComparer.Ordinal);
        foreach (var key in manifest["keys"]!.AsArray())
        {
            var keyName = key!["key"]!.GetValue<string>();
            foreach (var file in key["files"]!.AsArray())
            {
                var alsoIn = new List<Cut1aCoverSource>();
                foreach (var other in file!["alsoIn"]!.AsArray())
                {
                    alsoIn.Add(new Cut1aCoverSource(other!["source"]!.GetValue<string>(),
                        other["entry"]!.GetValue<string>()));
                }

                var row = new Cut1aCoverFile(keyName, file["role"]!.GetValue<string>(),
                    file["source"]!.GetValue<string>(), file["entry"]!.GetValue<string>(),
                    file["sha256"]!.GetValue<string>(), file["size"]!.GetValue<long>(), alsoIn.AsReadOnly());
                files.Add(row);
                if (file["skeleton"] is JsonObject skeleton)
                {
                    skeletons[row.Sha256] = new Cut2NifK2SkeletonPin(skeleton["entry"]!.GetValue<string>(),
                        skeleton["sha256"]!.GetValue<string>());
                }
            }
        }

        return new Cut2NifK2Manifest(files.AsReadOnly(), skeletons);
    }

    private static TheoryData<string, string> Rows(Func<Cut1aCoverFile, bool> predicate)
    {
        var rows = new TheoryData<string, string>();
        foreach (var file in Files.Where(predicate))
        {
            rows.Add(file.Entry, file.Sha256);
        }

        return rows;
    }

    private static Cut2NifK2Manifest Load()
    {
        var path = Cut1aCoverManifest.RepoFile(RelativePath);
        if (path is null || !File.Exists(path))
        {
            return new Cut2NifK2Manifest([], new Dictionary<string, Cut2NifK2SkeletonPin>(StringComparer.Ordinal));
        }

        return Parse(File.ReadAllText(path));
    }
}
