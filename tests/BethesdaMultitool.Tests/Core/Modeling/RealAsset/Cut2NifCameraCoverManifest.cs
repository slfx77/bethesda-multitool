using System.Text.Json.Nodes;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The checked-in cut-2 NiCamera cover manifest (<c>cut2-nif-camera-cover-manifest.json</c>): the 26-file cover of
///     TestOutput/cut2-nif-cameras-20261002/MEASURE.md section 8, one file per class tuple (version key, orthographic
///     flag, aspect class, placement class) over the 340 census candidates, proved optimal there. It has the cut-1a
///     manifest's shape (keys, then files with role, source, entry, SHA-256, size and alsoIn), so each row is a
///     <see cref="Cut1aCoverFile" /> that <see cref="Cut1aFixtureResolver" /> resolves unchanged: every candidate is
///     verified against the pinned SHA-256 before it is used.
/// </summary>
/// <remarks>
///     The manifest was built from the measured pick by TestOutput/cut2-nif-cameras-20261002/scratch/make_camera_manifest.py,
///     which read every candidate with the probe's own BSA reader and listed only the copies that reproduce the pin. The
///     class is public because xUnit resolves <c>MemberData</c> members reflectively and requires them to be public.
/// </remarks>
public static class Cut2NifCameraCoverManifest
{
    /// <summary>The manifest's repository-relative path.</summary>
    public const string RelativePath =
        "tests/BethesdaMultitool.Tests/Core/Modeling/Samples/cut2-nif-camera-cover-manifest.json";

    private static readonly Lazy<IReadOnlyList<Cut1aCoverFile>> LazyFiles = new(Load);

    /// <summary>Every manifest file in manifest order (empty when the manifest cannot be located).</summary>
    internal static IReadOnlyList<Cut1aCoverFile> Files => LazyFiles.Value;

    /// <summary>One theory row per manifest file: (entry, SHA-256).</summary>
    public static TheoryData<string, string> Rows()
    {
        var rows = new TheoryData<string, string>();
        foreach (var file in Files)
        {
            rows.Add(file.Entry, file.Sha256);
        }

        return rows;
    }

    /// <summary>The manifest file with the given SHA-256.</summary>
    /// <exception cref="InvalidOperationException">No manifest file has that digest.</exception>
    internal static Cut1aCoverFile Require(string sha256)
    {
        return Files.SingleOrDefault(f => string.Equals(f.Sha256, sha256, StringComparison.Ordinal))
               ?? throw new InvalidOperationException(
                   $"The cut-2 camera cover manifest ({RelativePath}) has no file with SHA-256 {sha256}.");
    }

    /// <summary>Parses a manifest of the cut-1a shape into its files, in manifest order.</summary>
    /// <param name="json">The manifest text.</param>
    /// <returns>The files.</returns>
    internal static IReadOnlyList<Cut1aCoverFile> Parse(string json)
    {
        var manifest = JsonNode.Parse(json)!.AsObject();
        var files = new List<Cut1aCoverFile>();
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

                files.Add(new Cut1aCoverFile(keyName, file["role"]!.GetValue<string>(),
                    file["source"]!.GetValue<string>(), file["entry"]!.GetValue<string>(),
                    file["sha256"]!.GetValue<string>(), file["size"]!.GetValue<long>(), alsoIn.AsReadOnly()));
            }
        }

        return files.AsReadOnly();
    }

    private static IReadOnlyList<Cut1aCoverFile> Load()
    {
        var path = Cut1aCoverManifest.RepoFile(RelativePath);
        if (path is null || !File.Exists(path))
        {
            return [];
        }

        return Parse(File.ReadAllText(path));
    }
}
