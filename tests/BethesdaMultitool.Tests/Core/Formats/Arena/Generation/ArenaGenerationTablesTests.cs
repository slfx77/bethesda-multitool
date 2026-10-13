using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     <see cref="ArenaGenerationTables.Read(ArenaExeLoadImage)" /> over a synthetic image shaped like
///     ACD.EXE v1.07 with made-up table contents: every value must come back as planted (so none is
///     compiled into the reader), and an unknown build or a broken table must be refused.
/// </summary>
public sealed class ArenaGenerationTablesTests
{
    [Fact]
    public void Read_SyntheticImage_ReturnsThePlantedTables()
    {
        var tables = ArenaGenerationTables.Read(ArenaSyntheticExecutable.CreateLoadImage());

        Assert.Same(ArenaGenerationBuild.AcdExeV107, tables.Build);
        Assert.True(tables.IsCoastal(9));
        Assert.False(tables.IsCoastal(8));
        Assert.Equal("tco%d.mif", tables.Family(ArenaCityType.Town, true).NameFormat);
        Assert.Equal(2, tables.Family(ArenaCityType.Town, true).Count);
        Assert.Equal(3, tables.Family(ArenaCityType.CityState, true).Count);
        Assert.Equal(new ArenaStartPosition(13, 14), tables.Family(ArenaCityType.Town, true).StartPositions[1]);
        Assert.Equal(new ArenaStartPosition(7, 7), tables.Family(ArenaCityType.CityState, true).StartPositions[2]);
        Assert.Equal("cit3.mif", tables.Family(ArenaCityType.CityState, false).SkeletonName(2));
        Assert.Equal(".dun", tables.DungeonNameExtension);
        Assert.Equal("imperial.mif", tables.ImperialSkeleton);
        Assert.Equal(0x2020, tables.ImperialStartWord);
        Assert.Equal(ArenaSyntheticExecutable.ReservedLists.Count, tables.ReservedLists.Count);
        for (var i = 0; i < tables.ReservedLists.Count; i++)
        {
            Assert.Equal(ArenaSyntheticExecutable.ReservedLists[i], tables.ReservedLists[i]);
        }

        Assert.Equal(ArenaSyntheticExecutable.Variations, tables.BlockVariations);
        Assert.Equal(ArenaSyntheticExecutable.Codes, tables.BlockCodes);
        Assert.Equal(ArenaSyntheticExecutable.TwoDigitTemplate, tables.BlockTemplateTwoDigit);
        Assert.Equal(ArenaSyntheticExecutable.OneDigitTemplate, tables.BlockTemplateOneDigit);
        Assert.Equal(
            ArenaSyntheticExecutable.Thresholds.Select(t => new ArenaBlockThreshold(t.Threshold, t.Type)),
            tables.BlockThresholds);
        Assert.Equal("c07.inf", tables.CityInfNames[7]);
        Assert.Equal("w08.inf", tables.WildernessInfNames[8]);
        Assert.Equal(ArenaSyntheticExecutable.ClimateValues, tables.ClimateValues);
        Assert.Equal(2, tables.WildernessLists.Count);
        Assert.Equal(0x9000, tables.WildernessLists[1].Weight);
        Assert.Equal(new byte[] { 5, 6 }, tables.WildernessLists[0].Blocks);
        Assert.Equal("chnk042.rmd", tables.WildernessChunkName(42));
        Assert.Equal(new ushort[] { 0, 0x80, 0x4000, 0x4080 }, tables.QuarterOffsets);
        Assert.Equal("%s%d.int", tables.InteriorNameFormat);
        Assert.Equal("p10", tables.InteriorPrefixes[10]);
        Assert.Equal("Green", tables.NamePools.TavernPrefixes[0]);
        Assert.Equal("N22", tables.NamePools.TavernPrefixes[22]);
        Assert.Equal("N23", tables.NamePools.TavernSuffixesCoastal[0]);
        Assert.Equal("N69", tables.NamePools.TemplePrefixes[0]);
        Assert.Equal(10, tables.NamePools.TempleSuffixes[2].Count);
        Assert.Equal("N125", tables.NamePools.EquipmentSuffixes[9]);
        Assert.Equal(ArenaSyntheticExecutable.NameGeneratorFileName, tables.NameGenerator.FileName);
        Assert.Equal(ArenaSyntheticExecutable.RaceListCounts, tables.NameGenerator.RaceListCounts);
        Assert.Equal(ArenaSyntheticExecutable.NordSuffix, tables.NameGenerator.NordSuffix);
        Assert.Equal(ArenaSyntheticExecutable.CityTypeWords, tables.CityTypeWords);
        Assert.Equal(ArenaSyntheticExecutable.ImperialPalaceLevel, tables.ImperialPalaceLevel);
    }

    /// <summary>
    ///     The same planted contents at the v1.06 and v1.04 offsets read back as planted under each build, and only the
    ///     v1.04 build reports no first-temple override (its record builder has none).
    /// </summary>
    [Fact]
    public void Read_SyntheticImageOfEachBuild_ReadsTheNewTablesAtThatBuildsOffsets()
    {
        foreach (var build in ArenaGenerationBuild.Known)
        {
            var tables = ArenaGenerationTables.Read(
                ArenaSyntheticExecutable.CreateLoadImage(ArenaSyntheticExecutable.CreateImage(build)));

            Assert.Same(build, tables.Build);
            Assert.Equal(ArenaSyntheticExecutable.NameGeneratorFileName, tables.NameGenerator.FileName);
            Assert.Equal(ArenaSyntheticExecutable.CityTypeWords, tables.CityTypeWords);
            Assert.Equal(ArenaSyntheticExecutable.ImperialPalaceLevel, tables.ImperialPalaceLevel);
            Assert.Equal(build != ArenaGenerationBuild.AExeV104, tables.Build.ForcesFirstTemples);
        }
    }

    [Fact]
    public void Identify_MatchesEachBuildOnlyByItsLengthAndDataSegment()
    {
        Assert.Same(ArenaGenerationBuild.AcdExeV107, ArenaGenerationBuild.Identify(ArenaSyntheticExecutable.CreateLoadImage()));

        // The right length with the wrong DGROUP immediate is not the build.
        var image = ArenaSyntheticExecutable.CreateImage();
        image[1] ^= 0x01;
        Assert.Null(ArenaGenerationBuild.Identify(ArenaSyntheticExecutable.CreateLoadImage(image)));
    }

    [Fact]
    public void Read_UnknownBuild_IsRefused()
    {
        var image = ArenaSyntheticExecutable.CreateImage();
        Array.Resize(ref image, image.Length + 16);

        var error = Assert.Throws<NotSupportedException>(() =>
            ArenaGenerationTables.Read(ArenaSyntheticExecutable.CreateLoadImage(image)));

        Assert.Contains("Unknown Arena executable build", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_ImageWithoutTheDataSegmentEntry_IsRefused()
    {
        var image = ArenaSyntheticExecutable.CreateImage();
        image[0] = 0x90;

        Assert.Throws<NotSupportedException>(() => ArenaGenerationTables.Read(ArenaSyntheticExecutable.CreateLoadImage(image)));
    }

    [Theory]
    [InlineData("building name pools")]
    [InlineData("coastal ids")]
    [InlineData("block thresholds")]
    [InlineData("wilderness weights")]
    [InlineData("name generator")]
    [InlineData("city type words")]
    [InlineData("Imperial palace level")]
    public void Read_BrokenTable_IsRefusedNamingTheTable(string table)
    {
        var build = ArenaGenerationBuild.AcdExeV107;
        var image = ArenaSyntheticExecutable.CreateImage();
        var d = build.DataSegmentImageOffset;
        switch (table)
        {
            case "building name pools":
                image[build.NamePoolsImageOffset] = (byte)'g';
                break;
            case "coastal ids":
                image[d + build.CoastalIds + 1] = 0;
                break;
            case "block thresholds":
                image[d + build.BlockTables + 0x33 + 2] = 9;
                break;
            case "name generator":
                // Race 1 one list short of the five its branch reads.
                image[d + build.NameGenerator + 0x0D + 1] = 4;
                break;
            case "city type words":
                image[d + build.CityTypeWords] = (byte)'M';
                break;
            case "Imperial palace level":
                image[d + build.ImperialPalaceLevel + ArenaSyntheticExecutable.ImperialPalaceLevel.Length - 1] = (byte)'x';
                break;
            default:
                image[d + build.WildernessWeights + 4] = 0;
                image[d + build.WildernessWeights + 5] = 0x10;
                break;
        }

        var error = Assert.Throws<InvalidDataException>(() =>
            ArenaGenerationTables.Read(ArenaSyntheticExecutable.CreateLoadImage(image)));

        Assert.Contains(table, error.Message, StringComparison.Ordinal);
    }
}
