using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of every picture and every <c>B3D</c> model of the Van Buren prototype,
///     through the session the Assets pane opens. The numbers and digests come from a Python reader written apart from
///     the app (VB-MODEL-PREVIEW oracle/expect.py, December 15, 2026): the pictures as RGBA with the top row first; the
///     models as the corners of their drawn triangles with positions, normals, texture coordinates, bound colors and
///     surface states, and the pixels of the textures they bind.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class VanBurenAssetsRetailTests
{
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
            Append(hash, Position(node), frame.Width, frame.Height);
            hash.AppendData(frame.Rgba);
            opened++;
        }

        Assert.Equal((members, pictures, digest), (nodes.Count, opened, Short(hash)));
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
    [InlineData("Critters", 453, 3, 606, 597, 8, "d581c27c64cc44e0")]
    [InlineData("Effects", 13, 0, 20, 19, 1, "d9b0e69251edb5a1")]
    [InlineData("Items", 131, 0, 137, 135, 1, "2140b1eac3007403")]
    [InlineData("Props", 387, 0, 826, 754, 1, "30d247f660870199")]
    [InlineData("Tiles", 2928, 0, 6803, 5851, 0, "4e83e2c39986078d")]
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
            Append(hash, Position(node), tile.Scene.MeshParts.Count);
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

    private static int Position(AssetNode node)
    {
        return int.Parse(node.Name[..5], CultureInfo.InvariantCulture);
    }

    private static List<AssetNode> Members(AssetBrowseSession session)
    {
        return [.. session.Root.Children.OrderBy(static node => node.Name, StringComparer.Ordinal)];
    }

    private static AssetBrowseSession Open(string group)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.VanBuren();
        var path = root is null ? null : Path.Combine(root, "data", group + ".grp");
        Assert.SkipWhen(path is null || !File.Exists(path), RealAssetPaths.SkipMessage("Van Buren prototype data"));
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
