using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

[Collection(SequentialIntegrationGroup.Name)]
public sealed class DaggerfallDemoSpectralActorTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bmt-df-demo-spectral-");

    [Theory]
    [InlineData("TEXTURE.273")]
    [InlineData("TEXTURE.278")]
    public void StillAndClipUseTheNamedDestinationAndShowTheEyes(string archive)
    {
        var data = WriteSpectralRow(archive);
        var token = TestContext.Current.CancellationToken;
        var picture = new ClassicActorPicture(nameof(BethesdaGame.Daggerfall), archive);
        var still = ClassicActorPictureSource.Draw(data, picture, token);
        var rgba = Assert.IsType<byte[]>(Assert.Single(still.Frames).Rgba);
        var source = ClassicActorSpriteSources.Open(_root.FullName, picture, null, token);
        Assert.Equal(rgba, Assert.Single(source.LoadClip(0, token).Runs[0]!.Frames).Rgba);
        Assert.Equal(18 * 4, rgba.Length);
        Assert.Equal([0, 0, 0, 0], rgba[..4]);

        // Our shade cell [row, 189] points to a color with VGA red = row. The last cell points to black.
        byte[] reds = [203, 195, 186, 178, 170, 162, 154, 146, 138, 130, 121, 113, 0];
        for (var i = 0; i < reds.Length; i++)
        {
            var pixel = (i + 1) * 4;
            Assert.Equal(new byte[] { reds[i], 0, 0, 255 }, rgba[pixel..(pixel + 4)]);
        }
        Assert.Equal([154, 24, 8, 255, 154, 24, 8, 255], rgba[(14 * 4)..(16 * 4)]);
        Assert.Equal(new byte[8], rgba[(16 * 4)..]); // Undefined rows 16 and 17 are omitted from the preview.
        Assert.Contains("189", still.Status, StringComparison.Ordinal);
        Assert.Contains("17", still.Status, StringComparison.Ordinal);
        Assert.Contains(source.Catalog.Notes, note => note.Contains("189", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("TEXTURE.273")]
    [InlineData("TEXTURE.278")]
    public void SpriteRenderAutoAndAssetsOpenedOnArena2ApplyTheDemoSpectralEffect(string archive)
    {
        var data = WriteSpectralRow(archive);
        var cli = SpriteRenderPipeline.Decode(Path.Combine(data, archive), null);
        Assert.Equal(ClassicSpriteGame.Daggerfall, cli.Game);
        var pixels = Assert.Single(cli.Frames).Texture.Pixels;
        Assert.Equal([203, 0, 0, 255], pixels[4..8]); // Source 1 shades the backdrop through row 50.
        Assert.Equal([154, 24, 8, 255], pixels[(14 * 4)..(15 * 4)]); // Source 14 takes palette index 245.

        using var session = AssetBrowseSession.OpenFolder(data);
        var node = Assert.Single(session.Root.Children, child => child.Name == archive);
        var gallery = AssetImageDecoding.TryDecode(session, node,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(gallery);
        Assert.Equal(pixels, Assert.Single(gallery.Frames).Rgba);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RetailMapOrInstalledColKeepsTheRetailShadeApproximation(bool hasMaps)
    {
        var data = WriteSpectralRow("TEXTURE.273");
        if (hasMaps)
        {
            File.WriteAllBytes(Path.Combine(data, "MAPS.BSA"), []);
        }
        else
        {
            var retail = DaggerfallCreatureFixture.WriteRat(_root.CreateSubdirectory("retail").FullName);
            var col = File.ReadAllBytes(Path.Combine(retail, "ART_PAL.COL"));
            col[8 + 245 * 3] = 255;
            File.WriteAllBytes(Path.Combine(data, "ART_PAL.COL"), col);
        }

        var token = TestContext.Current.CancellationToken;
        var picture = new ClassicActorPicture(nameof(BethesdaGame.Daggerfall), "TEXTURE.273");
        var still = ClassicActorPictureSource.Draw(data, picture, token);
        var rgba = Assert.IsType<byte[]>(Assert.Single(still.Frames).Rgba);
        var clip = ClassicActorSpriteSources.Open(data, picture, null, token).LoadClip(0, token);
        Assert.Equal(rgba, Assert.Single(clip.Runs[0]!.Frames).Rgba);
        Assert.Equal([0, 0, 0], rgba[(14 * 4)..(14 * 4 + 3)]);
        Assert.DoesNotContain("189", still.Status, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Category", TestCategories.BucketB)]
    [InlineData("1995-10, PC - Demo)", "TEXTURE.273")]
    [InlineData(@"1995-11-9, PC - Demo)\Game", "TEXTURE.273")]
    [InlineData("1995-10, PC - Demo)", "TEXTURE.278")]
    [InlineData(@"1995-11-9, PC - Demo)\Game", "TEXTURE.278")]
    [InlineData("1995-10, PC - Demo)", "TEXTURE.283")]
    public void OriginalStillAndEveryClipFrameMatchSourcePixels(string install, string archive)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = @"Builds\The Elder Scrolls II - Daggerfall (" + install;
        var root = RealAssetPaths.SampleDirectory(path);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(path));
        var token = TestContext.Current.CancellationToken;
        var picture = new ClassicActorPicture(nameof(BethesdaGame.Daggerfall), archive);
        var still = ClassicActorPictureSource.Draw(root!, picture, token);
        var rgba = Assert.IsType<byte[]>(Assert.Single(still.Frames).Rgba);
        var source = ClassicActorSpriteSources.Open(Path.Combine(root!, "ARENA2"), picture, null, token);
        Assert.Equal(rgba, source.LoadClip(0, token).Runs[0]!.Frames[0].Rgba);

        // Independent cropped index scanlines, spectral rules for 273/278, ordinary base palette for October's 283.
        var expected = archive switch
        {
            "TEXTURE.273" => "6edfe32ad724ec18e4730773ebc9a9a2a860741446597f568fb2ce4c7702af9c",
            "TEXTURE.278" => "286decbf05993f40a3b572128eea2b3be6584dc78276ddca673b6e0b4d83245b",
            _ => "ca882e813414597b32624171eb44ce7b29042ab9e714249c3f8b62d4995303d1"
        };
        Span<byte> size = stackalloc byte[4];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var count = 0;
        for (var clip = 0; clip < source.Catalog.Clips.Count; clip++)
        {
            foreach (var run in source.LoadClip(clip, token).Runs)
            {
                if (run is null)
                {
                    continue;
                }

                foreach (var frame in run.Frames)
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(size, checked((ushort)frame.Width));
                    BinaryPrimitives.WriteUInt16LittleEndian(size[2..], checked((ushort)frame.Height));
                    hash.AppendData(size);
                    hash.AppendData(frame.Rgba);
                    count++;
                }
            }
        }
        Assert.Equal(45, count);
        Assert.Equal(expected, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }

    private string WriteSpectralRow(string archive)
    {
        var data = DaggerfallCreatureFixture.WriteDemoRat(_root.FullName);
        var rat = File.ReadAllBytes(Path.Combine(data, "TEXTURE.255"));
        var descriptor = BinaryPrimitives.ReadInt32LittleEndian(rat.AsSpan(28));
        var start = descriptor + BinaryPrimitives.ReadInt32LittleEndian(rat.AsSpan(descriptor + 14));
        const short width = 18;
        Array.Resize(ref rat, start + width);
        BinaryPrimitives.WriteInt16LittleEndian(rat.AsSpan(descriptor + 4), width);
        BinaryPrimitives.WriteInt32LittleEndian(rat.AsSpan(descriptor + 10), width);
        for (byte i = 0; i < width; i++)
        {
            rat[start + i] = i;
        }

        File.WriteAllBytes(Path.Combine(data, archive), rat);

        var raw = new byte[768];
        var shade = new byte[64 * 256];
        for (byte row = 0; row < 64; row++)
        {
            raw[(32 + row) * 3] = row;
            shade[row * 256 + 189] = (byte)(32 + row);
        }
        shade[26 * 256 + 189] = 0;
        raw[245 * 3] = 38;
        raw[245 * 3 + 1] = 6;
        raw[245 * 3 + 2] = 2;
        File.WriteAllBytes(Path.Combine(data, "pAl.RaW"), raw);
        File.WriteAllBytes(Path.Combine(data, "SHADE.000"), shade);
        return data;
    }

    public void Dispose() => _root.Delete(recursive: true);
}
