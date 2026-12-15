using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of every texture and object mesh in the clumps of both Brotherhood of
///     Steel discs, through the session the Assets pane opens. The digests come from Python readers written apart from
///     the app (BOS-CLUMP-ASSETS oracle/pixels.py and final.py, December 15, 2026): each hashes one sorted text line
///     per section.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosClumpAssetsRetailTests
{
    /// <summary>The PS2 disc's 2,983 textures open at the size their header states.</summary>
    [Fact]
    public void EveryPs2TextureIsAPicture()
    {
        var data = BosMeshRetailCorpus.RequirePs2Data();
        var lines = Textures(data, "DATA/", static _ => string.Empty);

        Assert.Equal(2983, lines.Count);
        Assert.Equal("57a9461915345c79fae8d48be5f1e546f8eadd9d9a9a1d6d3114ea54fb6edcd8", Digest(lines));
    }

    /// <summary>
    ///     The Xbox disc's 3,686 textures, every pixel: the loader's boosted colors and the alpha their flags state.
    /// </summary>
    [Fact]
    public void EveryXboxTextureIsThePictureTheOracleDecodes()
    {
        var resx = BosMeshRetailCorpus.RequireXboxResx();
        var lines = Textures(resx, "EXTRACTED/RESX/",
            static frame => " " + Convert.ToHexStringLower(SHA256.HashData(frame.Rgba)));

        Assert.Equal(3686, lines.Count);
        Assert.Equal("84d4f48e8437c841a0746f923fa73422f2f7b8d6c6ca37c76a3c5e3ef4999d97", Digest(lines));
    }

    /// <summary>The PS2 disc's 2,356 object meshes draw, 2,041 with the texture a record names for them.</summary>
    [Fact]
    public void EveryPs2MeshWearsTheTextureItsRecordNames()
    {
        var census = Meshes(BosMeshRetailCorpus.RequirePs2Data(), "DATA/");

        Assert.Equal((2356, 2041, 0, 314, 1),
            (census.Pairs.Count, census.SameClump, census.OtherClump, census.NoRecord, census.Missing));
        Assert.Equal("923f63c2eed976118fe311a1abcb8856b90a7567989329397e1d7110fc92b459", Digest(census.Pairs));
    }

    /// <summary>
    ///     The Xbox disc's 2,358 object meshes draw, 2,043 with a texture, 146 of them from a neighboring clump.
    /// </summary>
    [Fact]
    public void EveryXboxMeshWearsTheTextureItsRecordNames()
    {
        var census = Meshes(BosMeshRetailCorpus.RequireXboxResx(), "EXTRACTED/RESX/");

        Assert.Equal((2358, 1897, 146, 314, 1),
            (census.Pairs.Count, census.SameClump, census.OtherClump, census.NoRecord, census.Missing));
        Assert.Equal("3f15fc8fbbad498c1bc5b813899773e3b84a75b664672876e7ec0f31a45a8070", Digest(census.Pairs));
    }

    /// <summary>One line per texture: the clump, the tag, the size and what <paramref name="more" /> adds.</summary>
    private static List<string> Textures(string root, string prefix, Func<AssetImageFrame, string> more)
    {
        var lines = new List<string>();
        foreach (var (session, node, name) in Sections(root, prefix))
        {
            Assert.Equal(node.Kind == AssetNodeKind.Texture, node.IsClumpTexture);
            if (!node.IsClumpTexture)
            {
                continue;
            }

            var frames = AssetImageDecoding.TryDecodeFrames(session, node);
            Assert.True(frames is { Count: 1 }, name);
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"{name} {frames[0].Width}x{frames[0].Height}{more(frames[0])}"));
        }

        return lines;
    }

    private static MeshCensus Meshes(string root, string prefix)
    {
        var census = new MeshCensus();
        foreach (var (session, node, name) in Sections(root, prefix))
        {
            Assert.Equal(node.Kind == AssetNodeKind.Model, node.IsClumpMesh);
            if (!node.IsClumpMesh)
            {
                continue;
            }

            var tile = ClassicMeshThumbnailSource.Prepare(session, node, TestContext.Current.CancellationToken);
            Assert.True(tile.Scene is { MeshParts.Count: > 0 }, $"{name}: {tile.Outcome} {tile.Detail}");
            census.Add(name, tile.Scene, Path.GetFileName(node.Source));
        }

        return census;
    }

    /// <summary>Every section of every clump with its line's head, the clump's path and the section's tag.</summary>
    private static IEnumerable<(AssetBrowseSession Session, AssetNode Node, string Name)> Sections(string root,
        string prefix)
    {
        var token = TestContext.Current.CancellationToken;
        foreach (var path in BosMeshRetailCorpus.ClumpFiles(root).Where(BosClumpBackend.TryProbe))
        {
            var clump = prefix + Path.GetRelativePath(root, path).Replace('\\', '/').ToUpperInvariant();
            using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
            foreach (var node in Leaves(session.Root))
            {
                token.ThrowIfCancellationRequested();
                if (BosClumpBackend.TryReadTag(node.VirtualPath, out var tag))
                {
                    yield return (session, node,
                        string.Create(CultureInfo.InvariantCulture, $"{clump} {tag:X8}"));
                }
                else
                {
                    Assert.False(node.IsClumpTexture || node.IsClumpMesh, $"{clump} {node.VirtualPath}");
                }
            }
        }
    }

    private static string Digest(List<string> lines)
    {
        return Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines.Order(StringComparer.Ordinal)))));
    }

    private static List<AssetNode> Leaves(AssetNode root)
    {
        var pending = new Stack<AssetNode>([root]);
        var leaves = new List<AssetNode>();
        while (pending.TryPop(out var node))
        {
            if (node.Kind != AssetNodeKind.Folder)
            {
                leaves.Add(node);
            }

            foreach (var child in node.Children)
            {
                pending.Push(child);
            }
        }

        return leaves;
    }

    /// <summary>The meshes by where their texture is, read from the scene's own parts and note.</summary>
    private sealed class MeshCensus
    {
        public List<string> Pairs { get; } = [];

        public int SameClump { get; private set; }

        public int OtherClump { get; private set; }

        public int NoRecord { get; private set; }

        public int Missing { get; private set; }

        public void Add(string name, BethesdaViewerScene scene, string clump)
        {
            var paths = scene.MeshParts.Select(static part => part.Submesh.DiffuseTexturePath).Distinct().ToList();
            var path = Assert.Single(paths);
            if (path is null)
            {
                var unnamed = scene.SourceNotes.Contains(BosClumpMeshPreview.NoRecordNote);
                NoRecord += unnamed ? 1 : 0;
                Missing += unnamed ? 0 : 1;
                Pairs.Add(name + " -");
                return;
            }

            Assert.True(scene.TryGetGeneratedTexture(path, out _), name);
            var tag = path[(BosClumpMeshPreview.TexturePathPrefix.Length + BosClumpBackend.TagPrefix.Length)..];
            var same = scene.SourceNotes.Any(note =>
                note.Contains($" in {clump}, named by ", StringComparison.OrdinalIgnoreCase));
            SameClump += same ? 1 : 0;
            OtherClump += same ? 0 : 1;
            Pairs.Add($"{name} {tag}");
        }
    }
}
