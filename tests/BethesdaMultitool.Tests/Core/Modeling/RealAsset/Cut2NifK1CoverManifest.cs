using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The checked-in cover manifest of cut-2 slice K1 (<c>cut2-nif-k1-cover-manifest.json</c>, written by
///     <c>tools/scripts/nif_cover_k1.py</c> with the independent probe's BSA reader and its scope <c>cut2</c> walk): every
///     little-endian 20.0.0.4 user-11 BS-11 skeleton of Oblivion's Meshes BSA (the 34 files the reader's scene-graph bound
///     was measured on; the five whose block types together reach all 69, the smallest such set by exhaustive search,
///     have role <see cref="CoverRole" />, the other 29 <see cref="SkeletonRole" />), FNV and FO3's
///     <c>triggers/collisionboxstatic.nif</c> (role <see cref="CoverRole" />, byte-identical in the FNV PC, X360 and PS3
///     archives, the FO3 archive and the installed FNV), two 20.0.0.4 <c>.kf</c> with the skeleton each binds to (role
///     <see cref="KfRole" />, <see cref="Cut2NifK1SkeletonPin" />), and the two Oblivion skeletons outside the key (role
///     <see cref="Cut1aCoverFile.DeclinedControlRole" />: 10.1.0.106 and 10.2.0.0).
/// </summary>
/// <remarks>
///     The shape is the cut-1a manifest's (keys, then files with role, source, entry, SHA-256, size and alsoIn), so each
///     row is a <see cref="Cut1aCoverFile" /> that <see cref="Cut1aFixtureResolver" /> resolves unchanged, every candidate
///     verified against the pinned SHA-256; a <c>kf</c> row adds its <c>skeleton</c> pin. The class is public because
///     xUnit resolves <c>MemberData</c> members reflectively and requires them to be public.
/// </remarks>
public static class Cut2NifK1CoverManifest
{
    /// <summary>The manifest's repository-relative path.</summary>
    public const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-k1-cover-manifest.json";

    /// <summary>The role of a scene graph in the smallest type cover (and of collisionboxstatic.nif).</summary>
    public const string CoverRole = "cover";

    /// <summary>The role of every other 20.0.0.4 skeleton: read and compared like a cover file.</summary>
    public const string SkeletonRole = "skeleton";

    /// <summary>The role of a pinned 20.0.0.4 <c>.kf</c>, read with its <see cref="Cut2NifK1SkeletonPin" />.</summary>
    public const string KfRole = "kf";

    private static readonly Lazy<Cut2NifK1Manifest> LazyManifest = new(Load);

    /// <summary>Every manifest file in manifest order (empty when the manifest cannot be located).</summary>
    internal static IReadOnlyList<Cut1aCoverFile> Files => LazyManifest.Value.Files;

    /// <summary>The skeleton pin of every <c>kf</c> row, by the row's SHA-256.</summary>
    internal static IReadOnlyDictionary<string, Cut2NifK1SkeletonPin> Skeletons => LazyManifest.Value.Skeletons;

    /// <summary>One theory row per scene graph (roles cover and skeleton): (entry, SHA-256).</summary>
    public static TheoryData<string, string> SceneGraphRows()
    {
        return Rows(IsSceneGraph);
    }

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

    /// <summary>True for a scene-graph row (roles cover and skeleton), which the reader reads for its nodes.</summary>
    internal static bool IsSceneGraph(Cut1aCoverFile file)
    {
        return file.Role is CoverRole or SkeletonRole;
    }

    /// <summary>The manifest file with the given SHA-256.</summary>
    /// <exception cref="InvalidOperationException">No manifest file has that digest.</exception>
    internal static Cut1aCoverFile Require(string sha256)
    {
        return Files.SingleOrDefault(f => string.Equals(f.Sha256, sha256, StringComparison.Ordinal))
               ?? throw new InvalidOperationException(
                   $"The cut-2 K1 cover manifest ({RelativePath}) has no file with SHA-256 {sha256}.");
    }

    /// <summary>The skeleton pin of a <c>kf</c> row.</summary>
    /// <exception cref="InvalidOperationException">The row has no pin.</exception>
    internal static Cut2NifK1SkeletonPin RequireSkeleton(Cut1aCoverFile kf)
    {
        ArgumentNullException.ThrowIfNull(kf);
        return Skeletons.TryGetValue(kf.Sha256, out var pin)
            ? pin
            : throw new InvalidOperationException($"{kf}: the K1 manifest pins no skeleton for this row.");
    }

    /// <summary>Parses a manifest of the cut-1a shape into its files (manifest order) and the kf rows' skeleton pins.</summary>
    /// <param name="json">The manifest text.</param>
    /// <returns>The parsed manifest.</returns>
    internal static Cut2NifK1Manifest Parse(string json)
    {
        var manifest = JsonNode.Parse(json)!.AsObject();
        var files = new List<Cut1aCoverFile>();
        var skeletons = new Dictionary<string, Cut2NifK1SkeletonPin>(StringComparer.Ordinal);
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
                    skeletons[row.Sha256] = new Cut2NifK1SkeletonPin(skeleton["entry"]!.GetValue<string>(),
                        skeleton["sha256"]!.GetValue<string>());
                }
            }
        }

        return new Cut2NifK1Manifest(files.AsReadOnly(), skeletons);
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

    private static Cut2NifK1Manifest Load()
    {
        var path = Cut1aCoverManifest.RepoFile(RelativePath);
        if (path is null || !File.Exists(path))
        {
            return new Cut2NifK1Manifest([], new Dictionary<string, Cut2NifK1SkeletonPin>(StringComparer.Ordinal));
        }

        return Parse(File.ReadAllText(path));
    }
}
