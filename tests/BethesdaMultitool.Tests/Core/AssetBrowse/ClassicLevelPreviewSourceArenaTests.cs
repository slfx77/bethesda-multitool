using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The Arena half of Explore's 3D level pane, through the calls Explore makes: the data root opened with
///     <see cref="AssetBrowseSession.TryOpenGameRoot" />, a <c>.MIF</c> found in the merged tree, and
///     <see cref="ClassicLevelPreviewSource.TryLoad" />.
///     <para>
///         The owner saw "Waiting for the native Bethesda renderer session." on every Arena map. That message is
///         shown only after this call returned a scene, so the defect was the viewer's missing render session
///         (<c>SceneViewerSessionAttachmentSourceContractTests</c>), not this half. Until 2026-10-07 no test
///         covered this half for Arena at all (<c>ClassicLevelPreviewSourceTests</c> covers Battlespire and
///         Daggerfall), so this pins that the scene the pane receives carries geometry and the install's art.
///     </para>
///     <para>
///         The two maps cover both residencies: <c>START.MIF</c> ships only loose and <c>MAGE6.MIF</c> only inside
///         <c>GLOBAL.BSA</c>. Structure only, no counts: the Arena install is the Steam root, which Steam's depot
///         updates rewrite.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ClassicLevelPreviewSourceArenaTests
{
    private static string RequireArenaDataRoot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Arena"));
        return root;
    }

    private static AssetNode? FindNode(AssetNode node, string name)
    {
        if (node.Kind != AssetNodeKind.Folder && node.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            return node;
        }

        foreach (var child in node.Children)
        {
            if (FindNode(child, name) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    [Theory]
    [InlineData("START.MIF")]
    [InlineData("MAGE6.MIF")]
    public void ArenaMapsAssembleTexturedFromTheDataRootExploreOpens(string mapName)
    {
        var root = RequireArenaDataRoot();
        using var session = AssetBrowseSession.TryOpenGameRoot(root);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Arena, session.Profile?.Game);

        var node = FindNode(session.Root, mapName);
        Assert.NotNull(node);
        Assert.True(ClassicLevelPreviewSource.CanPreview(session, node));

        var scene = ClassicLevelPreviewSource.TryLoad(session, node, CancellationToken.None);
        Assert.NotNull(scene);
        Assert.NotEmpty(scene.MeshParts);

        // Textured from the install: at least one part names an Arena texture, and the scene carries every one
        // it names. A level whose .INF or GLOBAL.BSA did not resolve assembles bare and names none. Since 2026-10-09
        // a chasm's surface is a texture too (ArenaChasmSurfaces): START.MIF's wet chasms draw WATERANI.RCI's kept rows
        // tiled with their mirror images, 640 x 74, which the pane's repeating sampler draws as the scene readers'
        // mirrored one.
        var named = scene.MeshParts
            .Select(part => part.Submesh.DiffuseTexturePath)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        Assert.NotEmpty(named);
        Assert.All(named, path =>
        {
            Assert.True(path.StartsWith("arena/texture/", StringComparison.OrdinalIgnoreCase) ||
                        path.StartsWith("arena/chasm/", StringComparison.OrdinalIgnoreCase), path);
            Assert.True(scene.TryGetGeneratedTexture(path, out _), $"{path} is named but the scene does not carry it");
        });
        if (mapName == "START.MIF")
        {
            var waterPath = ArenaLevelLibrary.ViewerSurfacePathFor(ArenaChasmSurfaces.WaterRecord);
            Assert.Contains(waterPath, named);
            Assert.True(scene.TryGetGeneratedTexture(waterPath, out var water));
            Assert.NotNull(water);
            Assert.Equal((640, 74), (water.Width, water.Height));
        }
    }

    /// <summary>
    ///     The <c>.RMD</c> wilderness chunks (2026-10-09): a compressed chunk is claimed by its word-RLE tiling and
    ///     assembles textured through the wilderness .INF, as <c>classic level export</c> renders one; a raw city
    ///     quarter is NOT claimed by the 3D pane (its reader has no rule beyond a zero word and the 24,576-byte
    ///     length) and stays in the Maps pane. WILD049 is one of the seven retail chunks whose stream leaves bytes
    ///     after its last packet (458 of them), so claiming it pins that the probe tolerates the residue.
    /// </summary>
    /// <remarks>
    ///     The probe pins read the RETAIL bytes from <c>GLOBAL.BSA</c>, because a played install shadows them: the game
    ///     writes visited chunks back as loose, compressed <c>WILDnnn.RMD</c> files, and the session (like the game)
    ///     shows the winning loose copy. Measured 2026-10-09 on the Steam install: loose WILD001..004.RMD of 4,568,
    ///     3,308, 1,532 and 1,384 bytes shadow the four raw 24,576-byte city quarters.
    /// </remarks>
    [Theory]
    [InlineData("WILD010.RMD")]
    [InlineData("WILD049.RMD")]
    public void CompressedWildernessChunksAssembleTexturedAndTheRawQuartersStayInTheMapsPane(string chunkName)
    {
        var root = RequireArenaDataRoot();
        using var session = AssetBrowseSession.TryOpenGameRoot(root);
        Assert.NotNull(session);

        var bytes = ReadGlobalBsaEntry(root, chunkName);
        Assert.True(ArenaLevelPreview.IsCompressedRmd(bytes));
        var chunk = FindNode(session.Root, chunkName);
        Assert.NotNull(chunk);
        Assert.True(ClassicLevelPreviewSource.CanPreview(session, chunk));

        var scene = ClassicLevelPreviewSource.TryLoad(session, chunk, CancellationToken.None);
        Assert.NotNull(scene);
        Assert.NotEmpty(scene.MeshParts);
        var named = scene.MeshParts.Select(part => part.Submesh.DiffuseTexturePath).OfType<string>().ToHashSet(StringComparer.Ordinal);
        Assert.NotEmpty(named);
        Assert.All(named, path => Assert.True(scene.TryGetGeneratedTexture(path, out _), $"{path} is named but the scene does not carry it"));

        // ⛔ The near miss: the same size and the same count word over a payload that is not a packet stream.
        var decoy = new byte[bytes.Length];
        bytes.AsSpan(0, 2).CopyTo(decoy);
        var seed = 0x2545F491u;
        for (var i = 2; i < decoy.Length; i++)
        {
            seed = seed * 1664525u + 1013904223u;
            decoy[i] = (byte)(seed >> 24);
        }

        Assert.False(ArenaLevelPreview.IsCompressedRmd(decoy));

        // The raw city quarter: the reader reads it and the probe does not claim it.
        var quarterBytes = ReadGlobalBsaEntry(root, "WILD001.RMD");
        Assert.Equal(ArenaRmdFile.UncompressedFileLength, quarterBytes.Length);
        Assert.False(ArenaRmdFile.Parse(quarterBytes, "WILD001.RMD").WasCompressed);
        Assert.False(ArenaLevelPreview.IsCompressedRmd(quarterBytes));

        // The session's winning copy: the 2D pane opens it, and the 3D pane claims it exactly when it is compressed (the
        // raw retail quarter stays in the Maps pane; a played install's game-written loose copy is compressed).
        var quarter = FindNode(session.Root, "WILD001.RMD");
        Assert.NotNull(quarter);
        var winning = session.FileSystem.TryReadAllBytes(quarter.VirtualPath);
        Assert.NotNull(winning);
        Assert.Equal(ArenaLevelPreview.IsCompressedRmd(winning), ClassicLevelPreviewSource.CanPreview(session, quarter));
        Assert.Equal(ArenaLevelPreview.IsCompressedRmd(winning), ArenaRmdFile.Parse(winning, quarter.Name).WasCompressed);
        Assert.True(AssetLevel2DSource.CanOpen(quarter));
    }

    /// <summary>Reads an entry's retail bytes from <c>GLOBAL.BSA</c>, whatever loose copy shadows it.</summary>
    /// <param name="root">The Arena data root.</param>
    /// <param name="name">The entry name.</param>
    /// <returns>The bytes.</returns>
    private static byte[] ReadGlobalBsaEntry(string root, string name)
    {
        using var archive = ArchiveReader.Open(Path.Combine(root, "GLOBAL.BSA"));
        var entry = archive.ListFiles()
            .FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        Assert.True(entry is not null, $"{name} is not in GLOBAL.BSA.");
        var bytes = archive.ReadFile(entry.FullPath);
        Assert.NotNull(bytes);
        return bytes;
    }
}
