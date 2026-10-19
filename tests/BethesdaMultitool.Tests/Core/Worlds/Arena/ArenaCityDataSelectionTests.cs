using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>Directory and image CITYDATA selection, including catalog fallback without an executable.</summary>
public sealed class ArenaCityDataSelectionTests
{
    /// <summary>The primary table wins when present; otherwise the CD table supplies the same catalog path.</summary>
    /// <param name="image">Reads the image when true, otherwise the directory.</param>
    /// <param name="primary">Includes a distinct primary table when true.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task SelectedTable_UsesPrimaryBeforeCd(bool image, bool primary)
    {
        using var disc = Arrange(primary ? Table("PrimaryCity") : null, Table("CdCity"));
        var root = image ? disc.Image : disc.Install.Root;
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        var bytes = ArenaWorldGenerator.ReadCityData(library, out var name);
        Assert.NotNull(bytes);
        var selected = ArenaCityDataFile.Parse(bytes, name);
        Assert.Equal(primary ? "CITYDATA.00" : "CITYDATA.65", selected.Name);
        Assert.Equal(primary ? "PrimaryCity" : "CdCity", selected.Provinces[0].Locations[9].Name);

        await using var source = ArenaWorldSource.Open(root);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);
        Assert.StartsWith("No ACD.EXE or A.EXE in ", source.GeneratorUnavailableReason, StringComparison.Ordinal);
        Assert.True(catalog.TryGetEntry("arena/location/0:9", out var entry));
        Assert.Equal(selected.Provinces[0].Locations[9].Name, entry.Label);
        Assert.False(entry.HasMap2D);
    }

    /// <summary>A present malformed primary is selected and refused, even beside a valid CD table.</summary>
    /// <param name="image">Reads the image when true, otherwise the directory.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MalformedPrimary_DoesNotUseValidCdTable(bool image)
    {
        using var disc = Arrange([1], Table("CdCity"));
        var root = image ? disc.Image : disc.Install.Root;
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        var bytes = ArenaWorldGenerator.ReadCityData(library, out var name);
        Assert.NotNull(bytes);
        Assert.Equal("CITYDATA.00", name);
        var error = Assert.Throws<InvalidDataException>(() => ArenaCityDataFile.Parse(bytes, name));
        Assert.Contains("CITYDATA.00", error.Message, StringComparison.Ordinal);
        await AssertNoLocationsAsync(root);
    }

    /// <summary>An absent primary does not turn malformed CD data into a usable table.</summary>
    /// <param name="image">Reads the image when true, otherwise the directory.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MalformedCdTable_IsRejectedWhenPrimaryIsAbsent(bool image)
    {
        using var disc = Arrange(null, [1]);
        var root = image ? disc.Image : disc.Install.Root;
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        var bytes = ArenaWorldGenerator.ReadCityData(library, out var name);
        Assert.NotNull(bytes);
        Assert.Equal("CITYDATA.65", name);
        var error = Assert.Throws<InvalidDataException>(() => ArenaCityDataFile.Parse(bytes, name));
        Assert.Contains("CITYDATA.65", error.Message, StringComparison.Ordinal);
        await AssertNoLocationsAsync(root);
    }

    /// <summary>Neither file means no world locations; existing MIF entries remain readable.</summary>
    /// <param name="image">Reads the image when true, otherwise the directory.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingTables_LeaveLocationsUnavailable(bool image)
    {
        using var disc = Arrange(null, null);
        var root = image ? disc.Image : disc.Install.Root;
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, root);
        Assert.Null(ArenaWorldGenerator.ReadCityData(library, out _));
        await AssertNoLocationsAsync(root);
    }

    private static async Task AssertNoLocationsAsync(string root)
    {
        await using var source = ArenaWorldSource.Open(root);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);
        Assert.False(catalog.TryGetEntry("arena/location/0:9", out _));
        Assert.True(catalog.TryGetEntry("arena/mif/START.MIF", out var start));
        Assert.True(start.HasMap2D);
    }

    private static ArenaDiscTestData.Disc Arrange(byte[]? primary, byte[]? cd)
    {
        return ArenaDiscTestData.Create(arrange: root =>
        {
            var primaryPath = Path.Combine(root, "CITYDATA.00");
            if (primary is null)
            {
                File.Delete(primaryPath);
            }
            else
            {
                File.WriteAllBytes(primaryPath, primary);
            }

            if (cd is not null)
            {
                File.WriteAllBytes(Path.Combine(root, "CITYDATA.65"), cd);
            }
        });
    }

    private static byte[] Table(string name)
    {
        var bytes = ArenaSyntheticExecutable.CreateCityData();
        var location = bytes.AsSpan(ArenaCityDataFile.NameLength + 8 + 9 * ArenaCityDataFile.LocationRecordLength,
            ArenaCityDataFile.NameLength);
        location.Clear();
        Encoding.ASCII.GetBytes(name).CopyTo(location);
        return bytes;
    }
}
