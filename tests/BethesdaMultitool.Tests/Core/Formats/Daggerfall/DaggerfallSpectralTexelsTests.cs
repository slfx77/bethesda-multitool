using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Tests.Core.Formats.Classic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

[Collection(SequentialIntegrationGroup.Name)]
public sealed class DaggerfallSpectralTexelsTests
{
    [Fact]
    public void OnlyTheGhostAndTheWraithAreSpectralSets()
    {
        Assert.True(DaggerfallSpectralTexels.IsSpectralArchive(273));
        Assert.True(DaggerfallSpectralTexels.IsSpectralArchive(278));
        Assert.False(DaggerfallSpectralTexels.IsSpectralArchive(255));
        Assert.False(DaggerfallSpectralTexels.IsSpectralArchive(274));
    }

    [Theory]
    [InlineData(new byte[] { 0, 1, 17, 31, 0 }, true)]
    [InlineData(new byte[] { 0, 0, 0 }, false)]
    [InlineData(new byte[] { 0, 1, 32 }, false)]
    [InlineData(new byte[] { 200 }, false)]
    public void ReservedShapeIsEveryNonZeroIndexInOneToThirtyOne(byte[] indices, bool expected)
    {
        Assert.Equal(expected, DaggerfallSpectralTexels.UsesOnlyReservedEntries(indices));
    }

    [Fact]
    public void ShadeAlphaIsEachRowsAverageDarkeningOverTheColorEntries()
    {
        var palette = GrayPalette(200);
        var table = IdentityShade();
        // Row 1 sends every entry to entry 0 (black): full darkening. Row 2 stays the identity: none. Row 3 sends
        // half of the color entries 32..255 to black: half.
        table.AsSpan(1 * 256, 256).Clear();
        for (var entry = 32; entry < 144; entry++)
        {
            table[3 * 256 + entry] = 0;
        }

        var alpha = DaggerfallSpectralTexels.ShadeAlpha(table, palette);
        Assert.Equal(32, alpha.Length);
        Assert.Equal((255, 0, 128), (alpha[1], alpha[2], alpha[3]));
    }

    [Fact]
    public void ShadeDrawsReservedEntriesAsBlackAndKeepsEntryZeroAndTheColors()
    {
        var palette = GrayPalette(200).WithEntry(5, 255, 206, 90, 255).WithTransparentIndex(0);
        var table = IdentityShade();
        table.AsSpan(5 * 256, 256).Clear();
        var shaded = DaggerfallSpectralTexels.Shade(palette, table);
        Assert.Equal(((byte)0, (byte)0, (byte)0, (byte)255), shaded.GetEntry(5));
        Assert.Equal(((byte)0, (byte)0, (byte)0, (byte)0), shaded.GetEntry(6));
        Assert.Equal(0, shaded.GetEntry(0).A);
        Assert.Equal(palette.GetEntry(32), shaded.GetEntry(32));
        Assert.Equal(palette.GetEntry(255), shaded.GetEntry(255));
    }

    [Fact]
    public void ATableOfAnotherLengthIsRefused()
    {
        Assert.Throws<InvalidDataException>(() =>
            DaggerfallSpectralTexels.ShadeAlpha(new byte[16_383], GrayPalette(200)));
    }

    [Fact]
    public void GhostPictureIsDrawnAsTheShadeAndNotDrawnWithoutShadeTable()
    {
        var root = Directory.CreateTempSubdirectory("bmt-df-ghost-");
        try
        {
            var token = TestContext.Current.CancellationToken;
            var data = DaggerfallCreatureFixture.WriteRat(root.FullName);
            // The rat's one-row record with its second pixel set to entry 5 and the set renamed: a Ghost.
            var ghost = File.ReadAllBytes(Path.Combine(data, "TEXTURE.255"));
            "Ghost\0"u8.CopyTo(ghost.AsSpan(2));
            ghost[^1] = 5;
            File.WriteAllBytes(Path.Combine(data, "TEXTURE.273"), ghost);
            var colors = new byte[Palette.ColFileLength];
            BinaryPrimitives.WriteInt32LittleEndian(colors, colors.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(colors.AsSpan(4), Palette.DaggerfallColMagic);
            colors.AsSpan(8 + 32 * 3).Fill(200);
            colors[8 + 1 * 3] = 42;
            colors[8 + 1 * 3 + 1] = 161;
            colors[8 + 1 * 3 + 2] = 220;
            colors[8 + 5 * 3] = 255;
            colors[8 + 5 * 3 + 1] = 206;
            colors[8 + 5 * 3 + 2] = 90;
            File.WriteAllBytes(Path.Combine(data, "ART_PAL.COL"), colors);
            var table = IdentityShade();
            table.AsSpan(5 * 256, 256).Clear();
            File.WriteAllBytes(Path.Combine(data, DaggerfallSpectralTexels.ShadeFileName), table);

            var set = DaggerfallCreatureActors.Draw(data, "TEXTURE.273", token);
            var frame = Assert.Single(set.Frames);
            Assert.Equal(new byte[] { 0, 0, 0, 0, 0, 0, 0, 255 }, frame.Rgba);
            Assert.Equal("drawn; " + DaggerfallSpectralTexels.Caveat, set.Status);

            File.Delete(Path.Combine(data, DaggerfallSpectralTexels.ShadeFileName));
            var missing = DaggerfallCreatureActors.Draw(data, "TEXTURE.273", token);
            Assert.Null(Assert.Single(missing.Frames).Rgba);
            Assert.StartsWith("not drawn: ", missing.Status, StringComparison.Ordinal);
            Assert.Contains(DaggerfallSpectralTexels.ShadeFileName, missing.Status, StringComparison.Ordinal);

            // The rat keeps its palette color (entry 1): the shade applies to the two spectral sets only.
            var rat = Assert.Single(DaggerfallCreatureActors.Draw(data, "TEXTURE.255", token).Frames);
            Assert.Equal(new byte[] { 0, 0, 0, 0, 42, 161, 220, 255 }, rat.Rgba);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    [Trait("Category", BucketBTestGuard.Category)]
    public void RetailCensusFindsReservedEntriesInExactlyTheGhostAndTheWraith()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(data is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        var token = TestContext.Current.CancellationToken;
        foreach (var archive in DaggerfallTextureDraws.CreatureArchiveNumbers.ToArray())
        {
            token.ThrowIfCancellationRequested();
            var name = $"TEXTURE.{archive:D3}";
            var path = Path.Combine(data, name);
            if (!File.Exists(path))
            {
                continue;
            }

            var file = DaggerfallTextureFile.Parse(File.ReadAllBytes(path), name, BethesdaGame.Daggerfall);
            var frames = file.Records.SelectMany(record => record.Frames).ToList();
            Assert.NotEmpty(frames);
            if (DaggerfallSpectralTexels.IsSpectralArchive(archive))
            {
                Assert.All(frames, frame => Assert.True(DaggerfallSpectralTexels.UsesOnlyReservedEntries(frame.Indices),
                    $"{name}: a frame holds a color entry"));
            }
            else
            {
                Assert.All(frames, frame => Assert.DoesNotContain(frame.Indices,
                    index => index is > 0 and <= DaggerfallSpectralTexels.HighestReservedEntry));
            }
        }

        // The Ghost's tile: every drawn pixel is black, none takes ART_PAL.COL's yellow entries.
        var ghost = Assert.Single(DaggerfallCreatureActors.Draw(data, "TEXTURE.273", token).Frames);
        var rgba = Assert.IsType<byte[]>(ghost.Rgba);
        var drawn = 0;
        for (var i = 0; i < rgba.Length; i += 4)
        {
            if (rgba[i + 3] == 0)
            {
                continue;
            }

            drawn++;
            Assert.Equal((0, 0, 0), (rgba[i], rgba[i + 1], rgba[i + 2]));
        }

        Assert.True(drawn > 0);
    }

    private static Palette GrayPalette(byte gray)
    {
        var colors = new byte[Palette.ColFileLength];
        BinaryPrimitives.WriteInt32LittleEndian(colors, colors.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(colors.AsSpan(4), Palette.DaggerfallColMagic);
        colors.AsSpan(8 + 32 * 3).Fill(gray);
        return Palette.LoadDaggerfallCol(colors);
    }

    private static byte[] IdentityShade()
    {
        var table = new byte[DaggerfallSpectralTexels.ShadeFileLength];
        for (var row = 0; row < DaggerfallSpectralTexels.ShadeRowCount; row++)
        {
            for (var entry = 0; entry < 256; entry++)
            {
                table[row * 256 + entry] = (byte)entry;
            }
        }

        return table;
    }
}
