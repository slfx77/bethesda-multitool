using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of index 0 on the retail TEXTURE sets, through `sprite render`'s own
///     decode (<see cref="SpriteRenderPipeline.Decode" />): in a set the game draws as flats or pictures, every frame
///     of the record has exactly as many see-through pixels as it has texels of value 0, counted from the reader's
///     index planes (no palette involved); in a face set or a set no read reaches, none. And the table
///     (<see cref="DaggerfallTextureDraws" />) against the install: its 472 TEXTURE sets, each listed one exists, 53
///     unlisted.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class DaggerfallTextureDrawRetailTests
{
    /// <summary>
    ///     One record of each class: TEXTURE.176 (people, placed), 255 (a creature), 504 (a winter tree), 432 (a
    ///     clothing picture), 250 (an armor picture of a body variant) and 53 record 21 (a sign, both ways) show their
    ///     zeros see-through; 302 (the ground), 53 record 22 (a sign face) and 506 (no draw read) show none. Near
    ///     misses: a frame whose see-through count differs from its zeros (a dark-color key, or zeros kept opaque);
    ///     any alpha 0 in a face set; TEXTURE.176 record 0 without zeros (the check would then prove nothing).
    /// </summary>
    /// <param name="archive">The set.</param>
    /// <param name="record">The record.</param>
    /// <param name="seeThrough">Whether the game skips value 0 in this record.</param>
    [Theory]
    [InlineData(176, 0, true)]
    [InlineData(255, 0, true)]
    [InlineData(504, 0, true)]
    [InlineData(432, 0, true)]
    [InlineData(250, 0, true)]
    [InlineData(53, 21, true)]
    [InlineData(302, 0, false)]
    [InlineData(53, 22, false)]
    [InlineData(506, 0, false)]
    public void ARecordShowsItsZerosSeeThroughExactlyWhereTheGameSkipsThem(int archive, int record, bool seeThrough)
    {
        var path = TexturePath(archive);
        var name = Path.GetFileName(path);
        var parsed = DaggerfallTextureFile.Parse(File.ReadAllBytes(path), name).Records;
        Assert.InRange(record, 0, parsed.Count - 1);
        var first = parsed.Take(record).Sum(static earlier => earlier.Frames.Count);
        var frames = parsed[record].Frames;
        Assert.NotEmpty(frames);

        var decoded = SpriteRenderPipeline.Decode(path, null);

        Assert.Equal(ClassicSpriteGame.Daggerfall, decoded.Game);
        var zerosInRecord = 0;
        for (var f = 0; f < frames.Count; f++)
        {
            var zeros = frames[f].Indices.Count(static index => index == 0);
            zerosInRecord += zeros;
            var pixels = decoded.Frames[first + f].Texture.Pixels;
            var transparent = 0;
            for (var alpha = 3; alpha < pixels.Length; alpha += 4)
            {
                if (pixels[alpha] == 0)
                {
                    transparent++;
                }
            }

            Assert.Equal(seeThrough ? zeros : 0, transparent);
        }

        if (archive == 176)
        {
            Assert.True(zerosInRecord > 0, "TEXTURE.176 record 0 has no texel of value 0");
        }
    }

    /// <summary>
    ///     The install holds 472 TEXTURE sets; every set the three lists name is among them, and 53 are in no list.
    ///     Near misses: a list naming a set the install lacks (a typo); an unread count other than the design's.
    /// </summary>
    [Fact]
    public void TheTableCoversTheInstall()
    {
        var arena2 = Arena2();
        var installed = Directory.EnumerateFiles(arena2, "TEXTURE.*")
            .Select(static file => DaggerfallTextureDraws.TryParseArchive(Path.GetFileName(file), out var archive)
                ? archive
                : -1)
            .Where(static archive => archive >= 0)
            .ToHashSet();
        var listed = DaggerfallTextureDraws.FlatArchives
            .Concat(DaggerfallTextureDraws.PictureArchives)
            .Concat(DaggerfallTextureDraws.FaceArchives)
            .ToArray();

        Assert.Equal(472, installed.Count);
        Assert.All(listed, archive => Assert.Contains(archive, installed));
        Assert.Equal(53, installed.Count(archive => !listed.Contains(archive)));
    }

    private static string Arena2()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));
        return arena2;
    }

    private static string TexturePath(int archive)
    {
        var path = Path.Combine(Arena2(), "TEXTURE." + archive.ToString("D3", CultureInfo.InvariantCulture));
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(path));
        return path;
    }
}
