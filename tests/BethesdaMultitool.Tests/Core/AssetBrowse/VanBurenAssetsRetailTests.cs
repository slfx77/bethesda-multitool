using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of every picture and every <c>B3D</c> model of the Van Buren prototype,
///     through the session the Assets pane opens. The numbers and digests come from a Python reader written apart from
///     the app (VB-MODEL-PREVIEW oracle/expect.py, December 15, 2026): the pictures as RGBA with the top row first; the
///     models as the corners of their drawn triangles with positions, normals, texture coordinates, bound colors and
///     surface states, and the pixels of the textures they bind. The people's coordinates are those of their own
///     pictures, by the cells of the game's joined one (VB-PEOPLE-PICTURES oracle/expect.py, December 16, 2026).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class VanBurenAssetsRetailTests
{
    /// <summary>The directory position of each member by its listed name, one table a session.</summary>
    private static readonly ConditionalWeakTable<AssetBrowseSession, Dictionary<string, int>> PositionsBySession = [];

    /// <summary>Every member <c>resource.rht</c> calls a texture opens, and no other is listed as one.</summary>
    /// <param name="group">The archive.</param>
    /// <param name="members">Its members.</param>
    /// <param name="pictures">The pictures among them.</param>
    /// <param name="digest">The first 8 bytes of the pixels' digest.</param>
    [Theory]
    [InlineData("Critters", 1574, 566, "9cfdc00240cf87cd")]
    [InlineData("Effects", 147, 15, "1ec81cb88c0b2b39")]
    [InlineData("Engine", 25, 17, "13afe41da36f9dc8")]
    [InlineData("Interface", 453, 422, "2ab88e145c949e3d")]
    [InlineData("Items", 226, 4, "fae61ee4238c012a")]
    [InlineData("Maps", 668, 555, "0283731ab118da69")]
    [InlineData("Props", 437, 32, "260da0b215891c35")]
    [InlineData("Tiles", 2979, 42, "8d51a625c3807d6a")]
    [InlineData("Sounds", 129, 0, "e3b0c44298fc1c14")]
    public void EveryPictureOpens(string group, int members, int pictures, string digest)
    {
        using var session = Open(group);
        var nodes = Members(session);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var opened = 0;
        foreach (var node in nodes.Where(static node => node.Kind == AssetNodeKind.Texture))
        {
            var frame = Assert.Single(AssetImageDecoding.TryDecodeFrames(session, node) ?? []);
            Append(hash, Position(session, node), frame.Width, frame.Height);
            hash.AppendData(frame.Rgba);
            opened++;
        }

        Assert.Equal((members, pictures, digest), (nodes.Count, opened, Short(hash)));
    }

    /// <summary>
    ///     Every member of the 24 archives has its authored name, in directory order: the count and digest of a Python
    ///     reader that takes the names from <c>resource.rht</c> and the extensions from F3.exe's own table (VB-NAMES
    ///     oracle/names.py, December 15, 2026). ⚑ The table's independent witness is the levels: the header of map
    ///     <c>zz_TestMapsMarkTest.map</c> cites <c>MarkTest.8</c> and <c>MarkTest.rle</c>, the names these two get.
    /// </summary>
    [Fact]
    public void EveryMemberHasItsAuthoredName()
    {
        var root = Root();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var members = 0;
        var examples = new List<string>();
        foreach (var path in Directory.GetFiles(Path.Combine(root, "data"), "*.grp")
                     .OrderBy(static path => Path.GetFileName(path), StringComparer.Ordinal))
        {
            using var backend = new VanBurenGrpBackend(path);
            var names = backend.ListFiles().Select(static entry => entry.Name).ToList();
            members += names.Count;
            hash.AppendData(Encoding.Latin1.GetBytes(string.Concat(names.Select(name =>
                Path.GetFileName(path) + "/" + name + "\n"))));
            if (Path.GetFileName(path) == "Maps.grp")
            {
                examples.AddRange(names[1..4]);
            }
        }

        Assert.Equal((7044, "7b10a65c12a26b67"), (members, Short(hash)));
        Assert.Equal(["zz_TestMapsMarkTest.map", "MarkTest.8", "MarkTest.rle"], examples);
    }

    /// <summary>
    ///     The 37 levels of Maps.grp open in the 2D pane under their authored names, 34 of them with the walk grid the
    ///     index pairs (<c>VanBurenMapRetailTests</c> pins that pairing).
    /// </summary>
    [Fact]
    public void EveryLevelOpens()
    {
        using var session = Open("Maps");
        var levels = Members(session).Where(static node => node.Kind == AssetNodeKind.Map).ToList();
        var sources = levels.Select(node => AssetLevel2DSource.TryOpen(session, node,
            TestContext.Current.CancellationToken)).OfType<VanBurenMapLevel2DSource>().ToList();

        Assert.All(levels, static node => Assert.EndsWith(".map", node.Name, StringComparison.Ordinal));
        Assert.Equal((37, 37, 34),
            (levels.Count, sources.Count, sources.Count(static source => source.Layers.Contains(Level2DLayer.Floor))));
        var mark = Assert.Single(sources, static source => source.DisplayName == "MarkTest");
        Assert.Equal((84 * mark.Scale, 84 * mark.Scale),
            (mark.Render(Level2DLayer.Floor)!.Value.Width, mark.Render(Level2DLayer.Floor)!.Value.Height));
    }

    /// <summary>Every model draws what the game's rules say, but the three its own loader refuses too.</summary>
    /// <param name="group">The archive.</param>
    /// <param name="models">The models drawn.</param>
    /// <param name="refused">The models refused.</param>
    /// <param name="parts">The parts drawn.</param>
    /// <param name="textured">The parts with a texture.</param>
    /// <param name="lost">The models that name a texture the build does not hold.</param>
    /// <param name="digest">The first 8 bytes of the drawn corners' digest.</param>
    [Theory]
    [InlineData("Critters", 453, 3, 606, 597, 8, "aeac12e1f43184df")]
    [InlineData("Effects", 13, 0, 20, 19, 1, "541432d835bd2ccf")]
    [InlineData("Items", 131, 0, 137, 135, 1, "21a9061adc18405e")]
    [InlineData("Props", 387, 0, 826, 754, 1, "0e5ec3b59bdc54a2")]
    [InlineData("Tiles", 2928, 0, 6803, 5851, 0, "62616238cd49c2e0")]
    public void EveryModelDrawsAsTheGamesRulesSay(string group, int models, int refused, int parts, int textured,
        int lost, string digest)
    {
        using var session = Open(group);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var census = new Census();
        foreach (var node in Members(session).Where(static node => node.Kind == AssetNodeKind.Model))
        {
            var tile = ClassicMeshThumbnailSource.Prepare(session, node, TestContext.Current.CancellationToken);
            if (tile.Scene is null)
            {
                Assert.Contains("invalid scene token 0x35", tile.Detail, StringComparison.Ordinal);
                census.Refused++;
                continue;
            }

            census.Models++;
            census.Lost += tile.Scene.SourceNotes.Exists(static note => note.Contains("does not hold",
                StringComparison.Ordinal))
                ? 1
                : 0;
            Append(hash, Position(session, node), tile.Scene.MeshParts.Count);
            foreach (var part in tile.Scene.MeshParts)
            {
                census.Parts++;
                census.Textured += AppendPart(hash, tile.Scene, part) ? 1 : 0;
            }
        }

        Assert.Equal((models, refused, parts, textured, lost, digest),
            (census.Models, census.Refused, census.Parts, census.Textured, census.Lost, Short(hash)));
    }

    /// <summary>
    ///     One part: its states, then every corner's position, normal, texture coordinate and color, then its texture.
    /// </summary>
    private static bool AppendPart(IncrementalHash hash, BethesdaViewerScene scene, BethesdaViewerMeshPart part)
    {
        var submesh = part.Submesh;
        var textured = submesh.DiffuseTexturePath is not null;
        Append(hash,
            (submesh.IsDoubleSided ? 1 : 0) | (submesh.HasAlphaBlend ? 2 : 0) |
            (submesh is { HasAlphaBlend: true, DstBlendMode: 0 } ? 4 : 0) | (submesh.HasAlphaTest ? 8 : 0) |
            (textured ? 16 : 0), submesh.Triangles.Length);
        Corners(hash, submesh.Triangles, submesh.Positions, 3);
        Corners(hash, submesh.Triangles, submesh.Normals!, 3);
        Corners(hash, submesh.Triangles, submesh.UVs!, 2);
        Corners(hash, submesh.Triangles, submesh.VertexColors!, 4);
        if (textured)
        {
            Assert.True(scene.TryGetGeneratedTexture(submesh.DiffuseTexturePath!, out var texture));
            Append(hash, texture!.Width, texture.Height);
            hash.AppendData(SHA256.HashData(texture.Pixels));
        }

        return textured;
    }

    private static void Corners<T>(IncrementalHash hash, ushort[] triangles, T[] values, int width)
        where T : unmanaged
    {
        var corners = new T[triangles.Length * width];
        for (var at = 0; at < triangles.Length; at++)
        {
            values.AsSpan(triangles[at] * width, width).CopyTo(corners.AsSpan(at * width));
        }

        hash.AppendData(MemoryMarshal.AsBytes(corners.AsSpan()));
    }

    private static void Append(IncrementalHash hash, params ReadOnlySpan<int> values)
    {
        Span<byte> bytes = stackalloc byte[4];
        foreach (var value in values)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
            hash.AppendData(bytes);
        }
    }

    private static string Short(IncrementalHash hash)
    {
        return Convert.ToHexStringLower(hash.GetHashAndReset())[..16];
    }

    private static int Position(AssetBrowseSession session, AssetNode node)
    {
        return Positions(session)[node.Name];
    }

    /// <summary>The members in directory order.</summary>
    private static List<AssetNode> Members(AssetBrowseSession session)
    {
        return [.. session.Root.Children.OrderBy(node => Position(session, node))];
    }

    private static Dictionary<string, int> Positions(AssetBrowseSession session)
    {
        return PositionsBySession.GetValue(session, static opened =>
            VanBurenGrpArchive.Open(opened.SourcePath, out _).Entries
                .ToDictionary(static entry => entry.Name, static entry => entry.Index, StringComparer.Ordinal));
    }

    private static string Root()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.VanBuren();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Van Buren prototype data"));
        return root;
    }

    private static AssetBrowseSession Open(string group)
    {
        var path = Path.Combine(Root(), "data", group + ".grp");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("Van Buren prototype data"));
        return AssetBrowseSession.OpenArchive(path, sniffContent: true,
            cancellationToken: TestContext.Current.CancellationToken);
    }

    private sealed class Census
    {
        public int Models { get; set; }

        public int Refused { get; set; }

        public int Parts { get; set; }

        public int Textured { get; set; }

        public int Lost { get; set; }
    }
}
