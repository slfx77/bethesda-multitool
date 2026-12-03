using System.Security.Cryptography;
using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

[Collection(SequentialIntegrationGroup.Name)]
public sealed class DaggerfallCreatureActorsTests
{
    [Fact]
    public async Task InstallActorListAndClassicExportUseTheCreatureNamePaletteAndFrame()
    {
        var root = Directory.CreateTempSubdirectory("bmt-df-actor-");
        try
        {
            var token = TestContext.Current.CancellationToken;
            var data = DaggerfallCreatureFixture.WriteRat(root.FullName);
            // Only the header exists for the next creature. Listing cannot depend on pixel data.
            var header = File.ReadAllBytes(Path.Combine(data, "TEXTURE.255"))[..DaggerfallTextureFile.HeaderLength];
            "\tImp"u8.CopyTo(header.AsSpan(2));
            header[6] = 0;
            File.WriteAllBytes(Path.Combine(data, "texture.256"), header);
            File.WriteAllBytes(Path.Combine(data, "TEXTURE.294"), header);
            File.WriteAllBytes(Path.Combine(data, "TEXTURE.004"), header);
            using var loaded = await ClassicGameAnalyzer.LoadAsync(root.FullName, token);
            var list = ClassicActorLists.For(loaded.Records.Game, loaded.Records.GenericRecords);
            Assert.NotNull(list);
            Assert.Equal(["Rat", "Imp"], list.Actors.Select(a => a.Name));
            var rat = list.Actors[0];
            Assert.Equal(("CREATURE_00", 0x1A000000u), (rat.EditorId, rat.FormId));
            var frame = Assert.Single(ClassicActorPictureSource.Draw(data, Assert.IsType<ClassicActorPicture>(rat.Picture), token).Frames);
            byte[] colors = [0, 0, 0, 0, 42, 161, 220, 255];
            Assert.Equal(("r0f0", 2, 1), (frame.Key, frame.Width, frame.Height));
            Assert.Equal(colors, frame.Rgba);
            var imp = Assert.IsType<ClassicActorPicture>(list.Actors[1].Picture);
            Assert.Null(Assert.Single(ClassicActorPictureSource.Draw(data, imp, token).Frames).Rgba);

            var output = Path.Combine(root.FullName, "output");
            await ClassicActorsCommand.ExportAsync(root.FullName, output, rat.EditorId, token);
            Assert.Equal(TruecolorPngEncoder.Encode(2, 1, colors, true),
                await File.ReadAllBytesAsync(Path.Combine(output, "CREATURE_00_r0f0.png"), token));
            Assert.Equal("CREATURE_00: drawn", (await File.ReadAllTextAsync(Path.Combine(output, "actors.txt"), token)).Trim());

            File.Delete(Path.Combine(data, "ART_PAL.COL"));
            Assert.Contains("ART_PAL.COL", ClassicActorPictureSource.Draw(data, rat.Picture!, token).Status);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(@"Builds\The Elder Scrolls II - Daggerfall (1995-10, PC - Demo)")]
    [InlineData(@"Builds\The Elder Scrolls II - Daggerfall (1995-11-9, PC - Demo)\Game")]
    [Trait("Category", BucketBTestGuard.Category)]
    public void Original1995RatOpensAsAStillAndAClipThroughItsInstalledPalette(string path)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(path);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(path));
        var data = Path.Combine(root!, "ARENA2");
        var token = TestContext.Current.CancellationToken;
        var records = DaggerfallCreatureActors.ReadRecords(data, token);
        var rat = Assert.Single(ClassicActorLists.For(BethesdaGame.Daggerfall, records)!.Actors,
            actor => actor.EditorId == "CREATURE_00");
        var picture = Assert.IsType<ClassicActorPicture>(rat.Picture);

        var still = Assert.Single(ClassicActorPictureSource.Draw(root!, picture, token).Frames);
        var clip = ClassicActorSpriteSources.Open(data, picture, null, token).LoadClip(0, token);
        var first = clip.Runs[0]!.Frames[0];
        Assert.Equal((65, 67), (still.Width, still.Height));
        Assert.Equal((still.Width, still.Height), (first.Width, first.Height));
        Assert.NotNull(still.Rgba);
        // Independently decoded original TEXTURE.255, record 0 frame 0, drawn through each demo's six-bit PAL.RAW.
        Assert.Equal("b783a7c4d38d3ecea13ab3a028f92470a0376a4ea0107dc8095b6acd2043dce7",
            Convert.ToHexStringLower(SHA256.HashData(still.Rgba)));
        Assert.Equal(still.Rgba, first.Rgba);
    }

    [Fact]
    [Trait("Category", BucketBTestGuard.Category)]
    public void OriginalRatPortraitMatchesTheFirstFrameAndArtPalette()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(data is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        var token = TestContext.Current.CancellationToken;
        var records = DaggerfallCreatureActors.ReadRecords(data, token);
        var actors = ClassicActorLists.For(BethesdaGame.Daggerfall, records)!.Actors;
        Assert.Equal(42, actors.Count);
        var rat = Assert.Single(actors, a => a.EditorId == "CREATURE_00");
        Assert.Equal("Rat", rat.Name);
        var picture = Assert.IsType<ClassicActorPicture>(rat.Picture);
        Assert.Equal("TEXTURE.255", picture.Key);
        var frame = Assert.Single(ClassicActorPictureSource.Draw(data, picture, token).Frames);
        Assert.Equal((65, 67), (frame.Width, frame.Height));
        Assert.NotNull(frame.Rgba);

        var texture = File.ReadAllBytes(Path.Combine(data, picture.Key));
        var indices = DaggerfallTextureFile.DecodeRecord(texture, picture.Key, 0, BethesdaGame.Daggerfall).Frames[0].Indices;
        var palette = File.ReadAllBytes(Path.Combine(data, "ART_PAL.COL"));
        var expected = new byte[indices.Length * 4];
        for (var i = 0; i < indices.Length; i++)
        {
            palette.AsSpan(8 + indices[i] * 3, 3).CopyTo(expected.AsSpan(i * 4));
            expected[i * 4 + 3] = indices[i] == 0 ? (byte)0 : byte.MaxValue;
        }

        Assert.Contains(indices, index => index != 0);
        Assert.Equal(expected, frame.Rgba);
    }
}
