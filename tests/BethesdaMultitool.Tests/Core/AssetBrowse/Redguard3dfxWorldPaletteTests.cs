using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

public sealed class Redguard3dfxWorldPaletteTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-fxart-world-").FullName;
    private static readonly byte[] WorldColor = [120, 140, 164, 255];
    private static readonly byte[] Black = [0, 0, 0, 255];
    private static readonly byte[] StartupMagenta = [255, 0, 255, 255];

    public void Dispose() => Directory.Delete(_root, true);

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void RegisteredRobUsesTheFxArtWorldBankForIndexedFacesAndImages(bool splitDemo, bool raw)
    {
        var token = TestContext.Current.CancellationToken;
        var data = splitDemo ? Directory.CreateDirectory(Path.Combine(_root, "Common_Files")).FullName : _root;
        var art = Directory.CreateDirectory(splitDemo
            ? Path.Combine(_root, "3DFX_Art", "fxart") : Path.Combine(data, "fxart")).FullName;
        var software = Directory.CreateDirectory(Path.Combine(data, "3dart")).FullName;
        File.WriteAllText(Path.Combine(data, "WORLD.INI"), """
            [world]
            world_map[1]=maps/OTHER.RGM
            world_palette[1]=3dart/UNUSED.COL
            world_map[7]=maps/TEST.RGM
            world_palette[7]=3dart/WORLD.COL
            """);
        File.WriteAllBytes(Path.Combine(software, "WORLD.COL"), new byte[776]);
        var world = new byte[raw ? 768 : 776];
        int start = raw ? 0 : 8;
        world[start] = 23; // World upload always forces row zero to black.
        world[start + 3 * 85] = raw ? (byte)30 : (byte)123;
        world[start + 3 * 85 + 1] = raw ? (byte)35 : (byte)141;
        world[start + 3 * 85 + 2] = raw ? (byte)41 : (byte)167;
        File.WriteAllBytes(Path.Combine(art, "WORLD.COL"), world);
        File.WriteAllBytes(Path.Combine(art, "TEST.COL"), new byte[776]);
        File.WriteAllBytes(Path.Combine(art, "REDGUARD.COL"), new byte[776]);
        File.WriteAllBytes(Path.Combine(art, "TEXBSI.161"),
            RedguardTexBsiFileTests.Build(RedguardTexBsiFileTests.Still("B61001", 1, 1, 85)));
        var rob = Path.Combine(art, "TEST.ROB");
        File.WriteAllBytes(rob, RedguardSceneTestData.Rob(
            ("IMAGE", 0, Redguard3dfxMeshReaderTests.Mesh()),
            ("FLAT", 0, Redguard3dfxMeshReaderTests.Mesh(material: 0xfff05500)),
            ("BLACK", 0, Redguard3dfxMeshReaderTests.Mesh(material: 0xfff00000))));

        using var session = AssetBrowseSession.OpenArchive(rob, cancellationToken: token);
        foreach (var (name, key, expected) in new[]
                 {
                     ("IMAGE.3D", @"textures\redguard\fxart\b61001", WorldColor),
                     ("FLAT.3D", @"textures\redguard\fxart\flat\fff05500", WorldColor),
                     ("BLACK.3D", @"textures\redguard\fxart\flat\fff00000", Black)
                 })
        {
            var node = Assert.Single(session.Root.Children, item => item.Name == name);
            var scene = ClassicMeshPreviewSource.TryLoad(session, node, token);
            Assert.NotNull(scene);
            var color = Assert.Single(scene.GeneratedTextures);
            Assert.Equal(key, color.Key);
            Assert.Equal(expected, color.Value.Pixels);
            Assert.Contains(scene.SourceNotes, note => note.Contains("WORLD.INI world 7", StringComparison.Ordinal));
            var tile = ClassicMeshThumbnailSource.Prepare(session, node, token);
            Assert.NotNull(tile.Scene);
            Assert.Equal(ClassicMeshThumbnailSource.SceneDigest(scene), ClassicMeshThumbnailSource.SceneDigest(tile.Scene));
        }
    }

    [Fact]
    public void ALooseMeshReportsItsActualStartupPlaceholderTexels()
    {
        var token = TestContext.Current.CancellationToken;
        var palette = new byte[776];
        palette[8 + 3 * 11] = 255;
        palette[8 + 3 * 11 + 2] = 255;
        File.WriteAllBytes(Path.Combine(_root, "REDGUARD.COL"), palette);
        File.WriteAllBytes(Path.Combine(_root, "TEXBSI.161"),
            RedguardTexBsiFileTests.Build(RedguardTexBsiFileTests.Still("B61001", 2, 2, 11)));
        File.WriteAllBytes(Path.Combine(_root, "LOOSE.3D"), Redguard3dfxMeshReaderTests.Mesh());

        using var session = AssetBrowseSession.OpenFolder(_root);
        var node = Assert.Single(session.Root.Children, item => item.Name == "LOOSE.3D");
        var scene = ClassicMeshPreviewSource.TryLoad(session, node, token);
        Assert.NotNull(scene);
        Assert.Equal(StartupMagenta, Assert.Single(scene.GeneratedTextures).Value.Pixels[..4]);
        Assert.Contains(scene.SourceNotes, note => note.Contains("4 decoded TEXBSI texel", StringComparison.Ordinal));
    }
}
