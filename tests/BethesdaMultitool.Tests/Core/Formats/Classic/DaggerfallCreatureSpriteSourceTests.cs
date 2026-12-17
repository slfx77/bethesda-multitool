using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     A Daggerfall creature in the actor view: its archive decoded through the shared sprite pipeline (ART_PAL.COL,
///     index 0 see-through because the game draws a creature as a flat), played by its MONSTER.BSA script in eight
///     directions where the install has one, else its records grouped in runs of five views and a single record after
///     the last whole run. Record r's second pixel holds palette index r + 1, and indexes 1 to 7 each have their own
///     color, so a record in the wrong view shows.
/// </summary>
public sealed class DaggerfallCreatureSpriteSourceTests : IDisposable
{
    private static readonly string[] Labels = ["Records 0 to 4", "Record 5", "Record 6"];

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bmt-df-creature-sprites-");

    [Fact]
    public void GroupsRecordsIntoViewsAndDecodesThroughTheSpritePipeline()
    {
        var data = DaggerfallCreatureFixture.WriteRat(_root.FullName);
        File.WriteAllBytes(Path.Combine(data, "TEXTURE.255"), Texture(7));
        File.WriteAllBytes(Path.Combine(data, "ART_PAL.COL"), Palette7());
        var token = TestContext.Current.CancellationToken;

        var source = DaggerfallCreatureSpriteSource.Open(data, "TEXTURE.255", token);

        var catalog = source.Catalog;
        Assert.Equal(Labels, catalog.Clips.Select(static clip => clip.Label));
        Assert.Equal(5, catalog.Directions.Count);
        Assert.Equal("View 1", catalog.Directions[0].Label);
        Assert.Contains(catalog.Notes,
            static note => note.Contains("inferred from the record counts", StringComparison.Ordinal));
        var run = source.LoadClip(0, token);
        for (var view = 0; view < 5; view++)
        {
            var frame = Assert.Single(run.Runs[view]!.Frames);
            byte[] expected = [0, 0, 0, 0, (byte)(10 * (view + 1)), 20, 30, 255];
            Assert.Equal(expected, frame.Rgba);
            Assert.Equal($"TEXTURE.255 record {view}", run.Runs[view]!.Source);
            Assert.False(run.Runs[view]!.Mirrored);
        }

        var single = source.LoadClip(1, token);
        Assert.Equal("TEXTURE.255 record 5", single.Runs[0]!.Source);
        Assert.All(single.Runs.Skip(1), static view => Assert.Null(view));
        Assert.Equal(SpriteAnimation.OursUnread, single.Runs[0]!.Rate);
    }

    [Fact]
    public void PlaysTheCreaturesScriptInEightDirectionsWhereTheInstallHasOne()
    {
        var data = DaggerfallCreatureFixture.WriteRat(_root.FullName);
        File.WriteAllBytes(Path.Combine(data, "TEXTURE.255"), Texture(10));
        File.WriteAllBytes(Path.Combine(data, "ART_PAL.COL"), Palette7());
        File.WriteAllBytes(Path.Combine(data, "MONSTER.BSA"), DaggerfallMonsterScriptTests.Archive(
            ("ASCR0001.ANC", DaggerfallMonsterScriptTests.Script()), ("ASCR0000.ANC", RatScript())));
        var token = TestContext.Current.CancellationToken;

        var source = DaggerfallCreatureSpriteSource.Open(data, "TEXTURE.255", token);

        var catalog = source.Catalog;
        Assert.Equal(["Move", "Melee attack", "Idle"], catalog.Clips.Select(static clip => clip.Label));
        Assert.Equal(8, catalog.Directions.Count);
        Assert.Equal("Facing you", catalog.Directions[0].Label);
        Assert.Contains("Hurt is left out: TEXTURE.255 lacks records or frames its script names.", catalog.Notes);
        var move = source.LoadClip(0, token);
        int[] records = [0, 1, 2, 3, 4, 3, 2, 1];
        for (var direction = 0; direction < 8; direction++)
        {
            var run = move.Runs[direction]!;
            byte[] expected = [0, 0, 0, 0, (byte)(10 * (records[direction] + 1)), 20, 30, 255];
            Assert.Equal(expected, Assert.Single(run.Frames).Rgba);
            Assert.Equal($"TEXTURE.255 record {records[direction]}", run.Source);
            Assert.Equal(direction > 4, run.Mirrored);
        }

        var attack = source.LoadClip(1, token);
        Assert.Null(move.ActionFrame);
        Assert.Equal(1, attack.ActionFrame);
        Assert.Equal(2, attack.Runs[0]!.Frames.Count);
        Assert.Equal("TEXTURE.255 record 8", attack.Runs[5]!.Source);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StillAndClipPreferTheInstalledColThenUseTheDemosSixBitRaw(bool includeCol)
    {
        var data = DaggerfallCreatureFixture.WriteDemoRat(_root.FullName);
        byte[] expected = [0, 0, 0, 0, 20, 69, 255, 255];
        if (includeCol)
        {
            File.WriteAllBytes(Path.Combine(data, "ART_PAL.COL"), Palette7());
            expected = [0, 0, 0, 0, 10, 20, 30, 255];
        }

        var picture = new ClassicActorPicture(nameof(BethesdaGame.Daggerfall), "TEXTURE.255");
        var token = TestContext.Current.CancellationToken;
        foreach (var root in new[] { _root.FullName, data })
        {
            var still = Assert.Single(ClassicActorPictureSource.Draw(root, picture, token).Frames);
            var clip = ClassicActorSpriteSources.Open(root, picture, null, token).LoadClip(0, token);
            Assert.Equal(expected, still.Rgba);
            Assert.Equal(expected, Assert.Single(clip.Runs[0]!.Frames).Rgba);
        }
    }

    [Theory]
    [InlineData("ART_PAL.COL", 768, 0, "COL file must be")]
    [InlineData("ART_PAL.COL", 777, 0, "source limit")]
    [InlineData("pAl.RaW", 767, 0, "6-bit VGA palette")]
    [InlineData("pAl.RaW", 769, 0, "source limit")]
    [InlineData("pAl.RaW", 768, 64, "component 0")]
    public void StillRefusesAMalformedChosenPalette(string name, int size, int value, string reason)
    {
        var data = DaggerfallCreatureFixture.WriteDemoRat(_root.FullName);
        var bytes = new byte[size];
        bytes[0] = (byte)value;
        File.WriteAllBytes(Path.Combine(data, name), bytes);
        var picture = new ClassicActorPicture(nameof(BethesdaGame.Daggerfall), "TEXTURE.255");
        var result = ClassicActorPictureSource.Draw(data, picture, TestContext.Current.CancellationToken);
        Assert.Null(Assert.Single(result.Frames).Rgba);
        Assert.Contains(reason, result.Status, StringComparison.Ordinal);
    }

    [Fact]
    public void PaletteAndCreatureArchiveAloneDoNotIdentifyADemoInstall()
    {
        var data = DaggerfallCreatureFixture.WriteDemoRat(_root.FullName);
        File.Delete(Path.Combine(_root.FullName, "FALL.EXE"));
        var picture = new ClassicActorPicture(nameof(BethesdaGame.Daggerfall), "TEXTURE.255");
        var token = TestContext.Current.CancellationToken;
        foreach (var root in new[] { _root.FullName, data })
        {
            Assert.Null(Assert.Single(ClassicActorPictureSource.Draw(root, picture, token).Frames).Rgba);
            Assert.Throws<FileNotFoundException>(() => ClassicActorSpriteSources.Open(root, picture, null, token));
        }
    }

    [Fact]
    public void RefusesAnotherArchiveAndStatesAMissingOne()
    {
        var data = DaggerfallCreatureFixture.WriteRat(_root.FullName);
        var token = TestContext.Current.CancellationToken;

        Assert.Throws<ArgumentException>(() => DaggerfallCreatureSpriteSource.Open(data, "TEXTURE.210", token));
        Assert.Throws<FileNotFoundException>(() => DaggerfallCreatureSpriteSource.Open(data, "TEXTURE.256", token));
    }

    [Theory]
    [InlineData("r00", 0)]
    [InlineData("r12_f03", 12)]
    [InlineData("f00", null)]
    [InlineData("r", null)]
    [InlineData("rx1", null)]
    public void ReadsTheRecordOfAPipelineLabel(string label, int? record) =>
        Assert.Equal(record, DaggerfallCreatureSpriteSource.RecordOfLabel(label));

    /// <summary>Records single-frame 2 x 1 records; record r holds indexes 0 and r + 1.</summary>
    private static byte[] Texture(int records)
    {
        const int recordBytes = 28 + 2;
        var descriptors = 26 + 20 * records;
        var bytes = new byte[descriptors + records * recordBytes];
        BinaryPrimitives.WriteInt16LittleEndian(bytes, (short)records);
        "   Rat"u8.CopyTo(bytes.AsSpan(2));
        for (var record = 0; record < records; record++)
        {
            var descriptor = descriptors + record * recordBytes;
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(26 + 20 * record + 2), descriptor);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(descriptor + 4), 2);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(descriptor + 6), 1);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(descriptor + 10), 2);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(descriptor + 14), 28);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(descriptor + 20), 1);
            bytes[descriptor + 28 + 1] = (byte)(record + 1);
        }

        return bytes;
    }

    /// <summary>
    ///     ASCR0000.ANC: state 0 at 300 (record base 0, frame 0, a loop), 8 at 306 (base 5, frame 0 twice, the strike
    ///     on the second, then state 48), 48 at 316 (base 5, held), 16 at 321 (base 10, which the archive lacks).
    /// </summary>
    private static byte[] RatScript()
    {
        var bytes = new byte[327];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, 327);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 300);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), 98);
        for (var state = 0; state < 49; state++)
        {
            var at = state switch { 0 => 300, 8 => 306, 16 => 321, 48 => 316, _ => 0x8000 };
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6 + 2 * state), (ushort)at);
        }

        byte[] programs =
        [
            0x0B, 0, 0xFF, 0x04, 0x2C, 0x01,
            0x0B, 5, 0xFF, 0x02, 1, 0, 0xFF, 0x04, 0x3C, 0x01,
            0x0B, 5, 0x03, 0, 0,
            0x0B, 10, 0xFF, 0x04, 0x41, 0x01
        ];
        programs.CopyTo(bytes, 300);
        return bytes;
    }

    /// <summary>ART_PAL.COL with index k (1 to 7) at (10 k, 20, 30), full-range 8-bit as the game's file is.</summary>
    private static byte[] Palette7()
    {
        var palette = new byte[Palette.ColFileLength];
        BinaryPrimitives.WriteInt32LittleEndian(palette, palette.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(palette.AsSpan(4), 0xB123);
        for (var index = 1; index <= 7; index++)
        {
            palette[8 + 3 * index] = (byte)(10 * index);
            palette[8 + 3 * index + 1] = 20;
            palette[8 + 3 * index + 2] = 30;
        }

        return palette;
    }

    public void Dispose() => _root.Delete(recursive: true);
}
