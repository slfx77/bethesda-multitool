using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Tests.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     The exterior sky's executable data (<see cref="ArenaSkyTables" />) over synthetic load images: the tables are read
///     from the image at each build's measured offsets, never computed, and every broken table is refused.
/// </summary>
public sealed class ArenaSkyTablesTests
{
    /// <summary>The synthetic sine table's SHA-256 (ArenaSyntheticExecutable.SkySine).</summary>
    private const string SyntheticSineSha256 = "0189202d936422ad4789b661296ba57d8b2bc789ab2f2b11a6a453060a64788a";

    /// <summary>
    ///     Every table comes from the image at v1.07's offsets: the planted sine table (its SHA-256), the synthetic star seed,
    ///     the ramp rows 10 down to 0 and the window colors. ⛔ Near miss: a reader computing round(32,767 sin) would differ
    ///     from the planted table on 61 entries (checked here), and one returning the retail seed 0x12345679 would not see
    ///     the planted 0x2468ACE1.
    /// </summary>
    [Fact]
    public void Read_TakesEveryTableFromTheImage()
    {
        var build = ArenaGenerationBuild.AcdExeV107;
        var exe = ArenaSyntheticExecutable.CreateLoadImage(
            ArenaSyntheticExecutable.PlantSkyTables(ArenaSyntheticExecutable.CreateImage(build), build));

        var tables = ArenaSkyTables.Read(exe);

        Assert.Same(build, tables.Build);
        Assert.Equal(SyntheticSineSha256, Sha256(tables.Sine));
        Assert.Equal(61, Enumerable.Range(0, ArenaSkyTables.SineEntries)
            .Count(entry => tables.Sine[entry] != Math.Round(32767 * Math.Sin(2 * Math.PI * entry / 512))));
        Assert.Equal(ArenaSyntheticExecutable.SkyStarSeed, tables.StarSeed);
        Assert.NotEqual(ArenaSkyTables.RetailStarSeed, tables.StarSeed);
        Assert.Equal(new[] { 10, 9, 8, 7, 6, 5, 4, 4, 3, 3, 2, 2, 1, 1, 0, 0 }, tables.LightRamp);
        Assert.Equal(ArenaSyntheticExecutable.SkyWindowRamp, tables.WindowRamp);
    }

    /// <summary>
    ///     v1.06 and v1.04 read their own offsets (the same tables planted at 0xAEA6, 0xC9E0, 0x3C0A and 0xA96A, 0xC4A4,
    ///     0x3AA2). ⛔ Near miss: v1.07's offsets read in the v1.06 image land on unplanted bytes and fail validation.
    /// </summary>
    /// <param name="index">The build's index in <see cref="ArenaGenerationBuild.Known" /> (1 v1.06, 2 v1.04).</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Read_UsesEachBuildsOffsets(int index)
    {
        var build = ArenaGenerationBuild.Known[index];
        var image = ArenaSyntheticExecutable.PlantSkyTables(ArenaSyntheticExecutable.CreateImage(build), build);

        var tables = ArenaSkyTables.Read(ArenaSyntheticExecutable.CreateLoadImage(image));

        Assert.Same(build, tables.Build);
        Assert.Equal(SyntheticSineSha256, Sha256(tables.Sine));
        Assert.Equal(ArenaSyntheticExecutable.SkyStarSeed, tables.StarSeed);
        Assert.Equal(ArenaSyntheticExecutable.SkyWindowRamp, tables.WindowRamp);
        Assert.Throws<InvalidDataException>(() => ArenaSkyTables.Read(image, ArenaGenerationBuild.AcdExeV107));
    }

    /// <summary>
    ///     Each broken table is refused, and each case breaks one rule only, so a reader without that rule would accept it:
    ///     the sine table's minimum one off (entry 384 -32,767), an anchor off (entry 0 = 1), one inverted pair; a ramp word
    ///     with a low byte (0x0901 at step 1: row 9 still falls from 10 to 8), a ramp that rises (0x0A00 at step 2, after
    ///     row 9), a ramp that does not end at 0 (0x0100 at steps 14 and 15: rows 1, 1, 1 from step 13 still do not rise),
    ///     an all-zero ramp (review R-4: zeros pass "multiples of 0x100, non-increasing" and fail the night anchor 0x0A00);
    ///     a window component above 63 (entry 5), and a night window color one off ((62, 41, 0) at entry 0). ⛔ Near misses
    ///     (package review F3): a low byte at step 0 (0x0A01) also breaks the night anchor, and a non-zero last word alone
    ///     (0x0100 at step 15) also rises above step 14's 0, so neither would pin its rule.
    /// </summary>
    /// <param name="damage">Which table to break.</param>
    [Theory]
    [InlineData("minimum")]
    [InlineData("anchor")]
    [InlineData("inverted")]
    [InlineData("rampLowByte")]
    [InlineData("rampRising")]
    [InlineData("rampEnd")]
    [InlineData("windowComponent")]
    [InlineData("windowNight")]
    [InlineData("zeroRamp")]
    public void Read_RefusesABrokenTable(string damage)
    {
        var build = ArenaGenerationBuild.AcdExeV107;
        var image = ArenaSyntheticExecutable.PlantSkyTables(ArenaSyntheticExecutable.CreateImage(build), build);
        var sine = build.DataSegmentImageOffset + build.SkySineTable;
        var ramp = build.DataSegmentImageOffset + build.SkyLightRamp;
        switch (damage)
        {
            case "minimum":
                BinaryPrimitives.WriteInt16LittleEndian(image.AsSpan(sine + 2 * 384), -32767);
                break;
            case "anchor":
                BinaryPrimitives.WriteInt16LittleEndian(image.AsSpan(sine), 1);
                break;
            case "inverted":
                var tenth = image.AsSpan(sine + 20, 2).ToArray();
                image.AsSpan(sine + 22, 2).CopyTo(image.AsSpan(sine + 20));
                tenth.CopyTo(image.AsSpan(sine + 22));
                break;
            case "rampLowByte":
                BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(ramp + 2), 0x0901);
                break;
            case "rampRising":
                BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(ramp + 2 * 2), 0x0A00);
                break;
            case "rampEnd":
                BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(ramp + 2 * 14), 0x0100);
                BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(ramp + 2 * 15), 0x0100);
                break;
            case "windowComponent":
                image[ramp + ArenaSkyTables.WindowRampOffset + 3 * 5 + 1] = 64;
                break;
            case "windowNight":
                image[ramp + ArenaSkyTables.WindowRampOffset] = 62;
                break;
            default:
                image.AsSpan(ramp, ArenaSkyTables.RampEntries * 2).Clear();
                break;
        }

        Assert.Throws<InvalidDataException>(() => ArenaSkyTables.Read(image, build));
    }

    /// <summary>
    ///     An executable that is not a measured build is refused before any table is read, as the generation tables refuse
    ///     it. ⛔ Near miss: reading v1.07's offsets in an image of another length.
    /// </summary>
    [Fact]
    public void Read_RefusesAnUnmeasuredBuild()
    {
        var image = new byte[ArenaGenerationBuild.AcdExeV107.ImageLength + 16];
        ArenaSyntheticExecutable.CreateImage().CopyTo(image, 0);

        Assert.Throws<NotSupportedException>(() => ArenaSkyTables.Read(ArenaSyntheticExecutable.CreateLoadImage(image)));
    }

    private static string Sha256(IReadOnlyList<short> table)
    {
        var bytes = new byte[table.Count * 2];
        for (var entry = 0; entry < table.Count; entry++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(2 * entry), table[entry]);
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}
