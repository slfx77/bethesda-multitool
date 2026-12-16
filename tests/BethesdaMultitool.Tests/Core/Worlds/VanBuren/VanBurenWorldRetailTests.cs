using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.VanBuren;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.VanBuren;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the levels of the staged December 9, 2003 prototype. The figures of the
///     scenes were measured on December 15, 2026 by a decoder written apart from the app's, in Python
///     (<c>TestOutput/matrix-plan-20261116/VB-LEVELS/oracle/pins.py</c>); which way up a level lies is checked against
///     pictures the developers made themselves.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class VanBurenWorldRetailTests
{
    /// <summary>The walk grid's value for a blocked cell.</summary>
    private const byte Blocked = 47;

    private static async Task<(VanBurenWorldSource Source, WorldCatalog Catalog)> OpenAsync()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.VanBuren();
        Assert.SkipWhen(root is null || !Directory.Exists(Path.Combine(root, "data")),
            RealAssetPaths.SkipMessage("Van Buren prototype"));
        var source = VanBurenWorldSource.Open(root);
        return (source, await source.LoadCatalogAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Every scene reads to its last byte with the counts and the very triangles of the independent decoder: the
    ///     digest covers each triangle's material, light map, texture, surface word and three corners, in file order.
    /// </summary>
    [Theory]
    [InlineData("0201_Furnace_Storage_Mining", 328975, 274885, 319, 1, "8617b08463f07482")]
    [InlineData("0202_Spelunking", 354147, 295250, 1431, 4, "ffef628496868d25")]
    [InlineData("0301_Mining_Cave_2", 276723, 236252, 311, 1, "a711a4f3188f513a")]
    [InlineData("03_Tutorial_Junktown", 175985, 157602, 510, 4, "674961aa0102ba6c")]
    [InlineData("04_Tutorial_Vault", 68718, 47144, 75, 4, "f2bfddb836421dfb")]
    [InlineData("0501_Chiefs_Fallout_Shelter_Surface", 11772, 23994, 85, 1, "b657e6f9482d3235")]
    [InlineData("05_Chiefs_Fallout_Shelter", 29457, 19565, 20, 1, "9ca9f61bee5f7f65")]
    [InlineData("aarontemp", 17605, 15563, 15, 1, "28403228ead6f9c4")]
    [InlineData("aarontemp2", 4404, 3864, 21, 4, "23a900bdf41f6533")]
    [InlineData("CanyonWater01", 25982, 47215, 80, 1, "259819d7c869735e")]
    [InlineData("Canyon_Random_01", 32144, 73532, 399, 4, "5c15784ba0bb6d7a")]
    [InlineData("Canyon_Random_02", 33196, 37369, 388, 4, "42dbf6223e456e7d")]
    [InlineData("Default_StartMap", 2835, 8960, 3, 4, "cf388866029e929a")]
    [InlineData("KihanTest", 1272, 2084, 5, 1, "04cd1afd5f80a5a1")]
    [InlineData("Mainmenu", 11627, 24168, 71, 4, "d14dd179306b36ae")]
    [InlineData("MarkTest", 256, 448, 5, 1, "52e377a0d14cfe55")]
    [InlineData("ScottE_Test1", 16979, 9737, 11, 4, "366f82b5dfdff9fc")]
    [InlineData("ScottE_Test2", 47454, 58094, 166, 4, "fd4445b73e98d4c8")]
    [InlineData("ScottE_Test4", 7468, 8312, 5, 4, "ad449286c62c0197")]
    [InlineData("Test_Brian", 1296, 4096, 5, 1, "5d0e800ac9d3e846")]
    [InlineData("Test_City_Building01", 11238, 9329, 21, 4, "29cf77bc43c48729")]
    [InlineData("Test_City_Building02", 15245, 31486, 36, 4, "9a8cd1d76bd27c12")]
    [InlineData("Test_City_Building03", 12349, 23976, 34, 4, "82c70a0485c6ab5b")]
    [InlineData("Test_City_Building04", 10719, 20212, 35, 4, "99ffb8477b98c20d")]
    [InlineData("Test_City_Building05_a", 24579, 17154, 117, 1, "7e421aac4e1ffea7")]
    [InlineData("Test_City_Building05_b", 28090, 23703, 59, 1, "06e813754ad3a48d")]
    [InlineData("Test_City_Fences", 14430, 14431, 20, 4, "f2e3eb468716193a")]
    [InlineData("Test_City_Streets", 14340, 14470, 5, 1, "c0e7982615e864a8")]
    [InlineData("Test_Ext5x5", 1116, 1184, 5, 1, "112356d2b347d350")]
    [InlineData("Test_Ext5x5_City1", 15417, 10286, 11, 1, "7454787d97aafb63")]
    [InlineData("Test_Int10x10_Sewers1", 89201, 83176, 1722, 1, "6aa64651fb50b5fd")]
    [InlineData("Test_Int_Mines1_10x10", 176775, 150984, 1047, 1, "5bee4a9df0c8a812")]
    [InlineData("Test_Int_Vault13", 27332, 46224, 432, 1, "4b0fad0aae148fe9")]
    [InlineData("Test_Int_Vault1_5x5", 2599, 4466, 11, 1, "978916e18d77c805")]
    [InlineData("Test_Junktown_Shacks", 28010, 26964, 55, 4, "fe2ba9b8259af5c8")]
    [InlineData("Test_Mesa_2", 1080, 1920, 5, 1, "13c5203e913e6a13")]
    [InlineData("Test_Mesa_Fade10", 6937, 16796, 106, 1, "be2b08818ca4c45f")]
    [InlineData("Test_Mesa_Tiles", 17459, 44466, 41, 1, "eed02f2f7d49ba91")]
    [InlineData("Test_Tutorial_5x5", 71821, 47716, 78, 1, "faebb7f785bf2872")]
    public async Task Scene_HoldsTheTrianglesOfTheIndependentDecoder(string stem, int vertices, int triangles,
        int parts, int flagWidth, string digest)
    {
        var (source, _) = await OpenAsync();
        await using var _1 = source;

        var scene = (await VanBurenWorldTestData.LevelAsync(source, stem)).Scene!;

        Assert.Equal((vertices, triangles, parts, flagWidth), (scene.Buffers.Sum(static buffer => buffer.Length),
            scene.TriangleCount, scene.NodeCount, scene.FlagWidth));
        Assert.Equal(digest, Digest(scene));
    }

    /// <summary>
    ///     The build lists 42 levels: 38 maps, 35 of them with a scene, and 4 scenes that no map names; the three maps
    ///     without a scene still open with their placements.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsEveryMapAndScene()
    {
        var (source, catalog) = await OpenAsync();
        await using var _ = source;

        Assert.Equal(42, catalog.Entries.Count);
        var files = catalog.Entries.Select(entry =>
        {
            Assert.True(source.TryGetLevel(entry.Id, out var file));
            return file;
        }).ToList();
        Assert.Equal(38, files.Count(static file => file.Map is not null));
        Assert.Equal(39, files.Count(static file => file.Scene is not null));
        Assert.All(catalog.Entries.Zip(files), static item => Assert.Equal(item.Second.Scene is null
            ? WorldCapabilities.Map2D
            : WorldCapabilities.Map2D | WorldCapabilities.Scene3D, item.First.Capabilities));
        Assert.Equal(["Test_Building", "Test_Junktown_fences_metas", "Weapon_Ammo_Item_Test1"],
            files.Where(static file => file.Scene is null).Select(static file => file.Stem)
                .Order(StringComparer.Ordinal));
        Assert.Equal(
            [
                "0301_Mining_Cave_2", "0501_Chiefs_Fallout_Shelter_Surface", "Test_City_Building05_b", "Test_Ext5x5"
            ], files.Where(static file => file.Map is null).Select(static file => file.Stem)
                .Order(StringComparer.Ordinal));
    }

    /// <summary>
    ///     The developers' own area maps are green where a level can not be walked. On all 33 levels whose picture has
    ///     the walk grid's size the cells blocked by the grid agree with it better the way the app lays the grid than
    ///     in the stored order or turned left to right, and on 25 of them every cell agrees.
    /// </summary>
    [Fact]
    public async Task WalkGrids_LieAsTheDevelopersAreaMapsShow()
    {
        var (source, catalog) = await OpenAsync();
        await using var _ = source;
        int compared = 0, exact = 0;
        foreach (var entry in catalog.Entries)
        {
            Assert.True(source.TryGetLevel(entry.Id, out var file));
            var level = await source.LoadLevelAsync(file, TestContext.Current.CancellationToken);
            if (level is not { AreaMap: { } picture, WalkGrid: { } grid })
            {
                continue;
            }

            compared++;
            var laid = Agreement((x, y) => grid.At(x, grid.Height - 1 - y));
            Assert.True(laid > Agreement(grid.At), entry.Id + " agrees as well upside down");
            Assert.True(laid > Agreement((x, y) => grid.At(grid.Width - 1 - x, grid.Height - 1 - y)),
                entry.Id + " agrees as well turned left to right");
            exact += laid == grid.Width * grid.Height ? 1 : 0;

            int Agreement(Func<int, int, byte> cell)
            {
                var pixels = picture.Pixels.Span;
                var same = 0;
                for (var at = 0; at < grid.Width * grid.Height; at++)
                {
                    same += pixels[at * 4 + 1] > 127 == (cell(at % grid.Width, at / grid.Width) == Blocked) ? 1 : 0;
                }

                return same;
            }
        }

        Assert.Equal((33, 25), (compared, exact));
    }

    /// <summary>
    ///     No texture or light map that a scene uses is missing from the build, and every scene draws something with
    ///     the roofs off and on. The one exception is as the game has it: all 3,864 triangles of the test scene
    ///     aarontemp2 carry the flag of a surface that is hidden at load and appears with the roof off.
    /// </summary>
    [Fact]
    public async Task EveryScene_HasItsPicturesAndDraws()
    {
        var (source, catalog) = await OpenAsync();
        await using var _ = source;
        var token = TestContext.Current.CancellationToken;
        var drawn = 0;
        var empty = new List<string>();
        foreach (var entry in catalog.Entries)
        {
            Assert.True(source.TryGetLevel(entry.Id, out var file));
            if (file.Scene is null)
            {
                continue;
            }

            var scene = (await source.LoadLevelAsync(file, token)).Scene!;
            var pictures = scene.Leaves.SelectMany(static leaf => leaf.Runs).SelectMany(Pictures).Distinct().ToList();
            foreach (var roofs in (VanBurenWorldRoofs[])[VanBurenWorldRoofs.Lifted, VanBurenWorldRoofs.On])
            {
                var set = await source.LoadSurfacesAsync(file, roofs, token);
                Assert.DoesNotContain(pictures, index => set.Image(index) is null);
                var coarsest = set.Ladder.LevelCount - 1;
                var pixels = TopDownRasterizer.Render(set, coarsest, 0, 0, set.Ladder.PixelWidth(coarsest),
                    set.Ladder.PixelHeight(coarsest), token);
                if (!Array.Exists(pixels, static value => value != 0))
                {
                    empty.Add($"{entry.Id} {roofs}");
                }
            }

            drawn++;

            IEnumerable<int> Pictures(VanBurenSceneRun run)
            {
                if (run.Texture > 0)
                {
                    yield return run.Texture - 1;
                }

                if (run.LightMap > 0)
                {
                    yield return scene.TextureCount + run.LightMap - 1;
                }
            }
        }

        Assert.Equal(39, drawn);
        Assert.Equal(["van-buren/level/aarontemp2 On"], empty);
    }

    private static string Digest(VanBurenSceneGeometry scene)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var record = new byte[13 * sizeof(uint)];
        foreach (var leaf in scene.Leaves)
        {
            foreach (var run in leaf.Runs)
            {
                for (var at = run.Start; at < run.Start + run.Count; at += 3)
                {
                    Word(0, (uint)run.Material);
                    Word(1, (uint)run.LightMap);
                    Word(2, (uint)run.Texture);
                    Word(3, leaf.Flags[at / 3]);
                    for (var corner = 0; corner < 3; corner++)
                    {
                        var position = scene.Buffers[leaf.Buffer][leaf.Indices[at + corner]].Position;
                        Word(4 + corner * 3, BitConverter.SingleToUInt32Bits(position.X));
                        Word(5 + corner * 3, BitConverter.SingleToUInt32Bits(position.Y));
                        Word(6 + corner * 3, BitConverter.SingleToUInt32Bits(position.Z));
                    }

                    hash.AppendData(record);
                }
            }
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset()[..8]);

        void Word(int index, uint value)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(index * sizeof(uint)), value);
        }
    }
}
