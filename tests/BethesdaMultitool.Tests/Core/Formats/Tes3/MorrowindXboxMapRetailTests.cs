using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): both Xbox discs' <c>Data Files\Morrowind.esm.map</c> against an independent
///     Python reader (MW-XBOX-MAPS oracle/mw_xbox_map_oracle.py, output beside it). The oracle also checks every map
///     against its master (each exterior on a grid of Morrowind.esm, each interior named as one of its cells) and that
///     the pictures lie row 0 north: in the exteriors with ten or more placed houses the houses fall on brighter pixels
///     as stored than mirrored or turned in 21 of 23 (2002) and 16 of 24 (Game of the Year).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class MorrowindXboxMapRetailTests
{
    private static string MapPath(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = build == "2002"
            ? RealAssetPaths.Consoles.MorrowindXboxBuild()
            : RealAssetPaths.Consoles.MorrowindXboxGotyBuild();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Morrowind Xbox build (" + build + ")"));
        return Path.Combine(root, "Data Files", "Morrowind.esm.map");
    }

    /// <summary>
    ///     Every record as the oracle reads it: one line per cell (flag; name; the two int32; per tile its floats'
    ///     stored bits and the first 16 hex digits of its DXT1 bytes' SHA-256), the world map's bytes, and three
    ///     decoded pictures pixel for pixel. Exterior floats are the grid times 8,192 (X exactly, Y up to 1/128 lower).
    /// </summary>
    [Theory]
    [InlineData("2002", 1_404, 1_134, 2_629, "959cca4a6e7a181ad64b90dabe294b09f11736ed587d2053dec9e4e62608230b",
        "5402a98424e1a03a00b32be200a20f7da8e0629468d20d40359901036482d1bf",
        "66bc8cb1ea44e3e4744c157d2b41876c6535062b63968b8bae2e00076f853757",
        "88e2f25a9159b464e899b10c7e63c05e672960c7616a4ed2623a4a6500fc58e4",
        "fc97cc3db0075f7d48c397dec1d997a49a1cd0cbd10088a992f3c4d5ec91a213")]
    [InlineData("GOTY", 1_559, 1_328, 3_099, "6a333db3b0ae3c33d5bca32ed6b54e4fa466b95170a46b070baf6b84f11d3b3f",
        "26c6a6a1886501249c349789db1c6a49b5650c5ce6190ef988fbe374c511df7b",
        "57a45c1f0cd91714efadf265c03655b753838ce866902fa3b426cc667813cb5e",
        "9a05afc105e3b12b2c74b032311875f4810e3d53812a8743b496c0cc71f7c4d6",
        "76e91113f457c99fe9a4890373bb8096dfe0807f6a72b7135e52d6381f5776dc")]
    public void Map_ReadsAsTheOracle(string build, int exteriors, int interiors, int tiles, string canon, string world,
        string seydaNeen, string akulakhan, string abernanit)
    {
        var map = MorrowindXboxMapFile.Parse(File.ReadAllBytes(MapPath(build)), "Morrowind.esm.map");

        Assert.Equal(exteriors, map.Cells.Count(cell => !cell.IsInterior));
        Assert.Equal(interiors, map.Cells.Count(cell => cell.IsInterior));
        Assert.Equal(tiles, map.Cells.Sum(cell => cell.Tiles.Count));
        Assert.Equal(canon, Sha256(string.Join('\n', map.Cells.Select(Line))));
        Assert.Equal((512, 9), (map.World.Side, map.World.Second));
        Assert.Equal(world, Sha256(map.World.Rgb));
        var fit = new MorrowindXboxBakedMap(map).OverviewToMapPlane;
        Assert.NotNull(fit);
        Assert.InRange(Vector2.Transform(new Vector2(257, 265), fit.Value).Length(), 0f, .04f);
        Assert.InRange(Vector2.Distance(new Vector2(8192, -8192),
            Vector2.Transform(new Vector2(266, 256), fit.Value)), 0f, .04f);
        Assert.All(map.Cells.Where(cell => !cell.IsInterior), cell =>
        {
            Assert.Equal(cell.First * 8192f, cell.Tiles[0].X);
            Assert.InRange(cell.Second * 8192.0 - cell.Tiles[0].Y, 0, 1 / 128.0);
        });
        Assert.Equal(seydaNeen, Sha256(map.Cells.Single(cell =>
            cell is { IsInterior: false, Name: "Seyda Neen", First: -2, Second: -9 }).Tiles[0].DecodeRgba()));
        Assert.Equal(akulakhan, Sha256(Interior(map, "Akulakhan's Chamber").Tiles[0].DecodeRgba()));
        Assert.Equal(abernanit, Sha256(Interior(map, "Abernanit").Tiles[0].DecodeRgba()));
    }

    /// <summary>`sprite info` lists the world map and every picture once, each under its own file name.</summary>
    [Theory]
    [InlineData("2002", 2_630)]
    [InlineData("GOTY", 3_100)]
    public void Sprite_ListsEveryPictureUnderItsOwnName(string build, int frames)
    {
        var path = MapPath(build);
        var list = SpriteRenderPipeline.Describe(path, null, ClassicSpriteGame.Auto, out _, out var game,
            out _);

        Assert.Equal(ClassicSpriteGame.MorrowindXbox, game);
        Assert.Equal(frames, list.Count);
        Assert.Equal(frames, list.Select(frame => frame.Label).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(("world", 512), (list[0].Label, list[0].Width));
        Assert.All(list.Skip(1), frame => Assert.Equal((256, 256), (frame.Width, frame.Height)));

        using var assets = AssetBrowseSession.OpenArchive(path);
        var images = assets.FileSystem.EnumerateFiles().ToArray();
        Assert.Equal(frames, images.Length);
        Assert.Equal(frames, images.Select(image => image.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        var overview = Assert.Single(assets.Root.Children, node => node.Name == "World map.tga");
        var view = Assert.Single(AssetImagePreviewSource.TryLoad(assets, overview, TestContext.Current.CancellationToken)!.Frames);
        Assert.Equal((512, 512), (view.Width, view.Height));
    }

    private static MorrowindXboxCellMap Interior(MorrowindXboxMapFile map, string name) =>
        map.Cells.Single(cell => cell.IsInterior && cell.Name == name);

    private static string Line(MorrowindXboxCellMap cell) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{(cell.IsInterior ? 1 : 0)};{cell.Name};{cell.First};{cell.Second};") +
        string.Join(';', cell.Tiles.Select(tile =>
            $"{Bits(tile.X)},{Bits(tile.Y)},{Sha256(tile.Dxt1)[..16]}"));

    private static string Bits(float value) =>
        BitConverter.SingleToUInt32Bits(value).ToString("x8", CultureInfo.InvariantCulture);

    private static string Sha256(string text) => Sha256(Encoding.UTF8.GetBytes(text));

    private static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
