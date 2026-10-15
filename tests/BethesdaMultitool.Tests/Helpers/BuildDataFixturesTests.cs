using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Synthetic coverage for <see cref="BuildDataFixtureResolver" />, the rules behind <see cref="BuildDataFixtures" />.
///     A temporary <c>Sample</c> tree holds a staged build <c>Data</c> folder with real, tiny archives written by the
///     production <see cref="BsaWriter" />, so the build read, the refusal of extracted paths, the skip text, the
///     texture-source rule and the kept-warm registry hold run everywhere without retail data. The probe is an injected
///     lambda over that tree, so no process-wide variable is touched.
///     <para>
///         The discriminating case is the second one: copies with DIFFERENT bytes sit at the retired extracted locations
///         the former resolver read first (<c>Unpacked_Builds/.../Data</c> and <c>Meshes/meshes_.../</c>). The read must
///         return the archive's bytes, and a path spelled under an extracted tree must throw rather than resolve.
///     </para>
/// </summary>
public sealed class BuildDataFixturesTests : IDisposable
{
    private const string DataPath = "Builds/Synthetic (Steam - Final)/Data";

    private static readonly byte[] ArchiveBytes = [9, 9, 9, 9];
    private static readonly byte[] ExtractedBytes = [1, 2, 3];
    private static readonly byte[] ShippedLooseBytes = [7, 7];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-build-fixtures-").FullName;

    private readonly BuildDataTree _tree = new("Synthetic", DataPath, ["Synthetic - Textures.bsa"]);

    private readonly BuildDataFixtureResolver _resolver;

    public BuildDataFixturesTests()
    {
        // Private archive opens: the temporary archives must close with each mount so Dispose can delete them.
        _resolver = new BuildDataFixtureResolver(SampleDirectory, [_tree], registry: null);
    }

    private string Data => Full(DataPath);

    [Fact]
    public void Read_ServesTheEntryFromTheBuildsArchive()
    {
        var archive = WriteBsa(Path.Combine(Data, "Synthetic - Meshes.bsa"), (@"meshes\clutter\a.nif", ArchiveBytes));

        var fixture = _resolver.Read(DataPath + "/meshes/clutter/a.nif");

        Assert.Equal(ArchiveBytes, fixture.Data);
        Assert.True(fixture.FromArchive);
        Assert.Equal(archive, fixture.Source);
        Assert.Equal(@"meshes\clutter\a.nif", fixture.DataRelativePath);
        Assert.Same(_tree, fixture.Tree);
        Assert.StartsWith("archive", fixture.Provenance, StringComparison.Ordinal);
        Assert.Contains("Synthetic - Meshes.bsa", fixture.Provenance, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_NeverConsultsAnExtractedTree()
    {
        WriteBsa(Path.Combine(Data, "Synthetic - Meshes.bsa"), (@"meshes\clutter\b.nif", ArchiveBytes));
        // The retired layouts, each holding a copy with different bytes: the former resolver read these first.
        WriteFile(Full(@"Unpacked_Builds\Synthetic\Data\meshes\clutter\b.nif"), ExtractedBytes);
        WriteFile(Full(@"Meshes\meshes_synthetic\meshes\clutter\b.nif"), ExtractedBytes);

        var fixture = _resolver.Read(@"Sample\Builds\Synthetic (Steam - Final)\Data\meshes\clutter\b.nif");

        Assert.Equal(ArchiveBytes, fixture.Data);
        Assert.True(fixture.FromArchive);
        Assert.Throws<ArgumentException>(() =>
            _resolver.TryRead(@"Unpacked_Builds\Synthetic\Data\meshes\clutter\b.nif", out _));
        Assert.Throws<ArgumentException>(() =>
            _resolver.TryRead(@"Sample\Meshes\meshes_synthetic\meshes\clutter\b.nif", out _));
    }

    [Fact]
    public void Read_ALooseFileTheBuildShips_ShadowsTheArchive_AsTheProductionMountDoes()
    {
        WriteBsa(Path.Combine(Data, "Synthetic - Meshes.bsa"), (@"meshes\c.nif", ArchiveBytes));
        WriteFile(Path.Combine(Data, "meshes", "c.nif"), ShippedLooseBytes);

        var fixture = _resolver.Read(DataPath + "/meshes/c.nif");

        Assert.Equal(ShippedLooseBytes, fixture.Data);
        Assert.False(fixture.FromArchive);
        Assert.Equal(Path.GetFullPath(Data), fixture.Source);
        Assert.StartsWith(@"loose meshes\c.nif", fixture.Provenance, StringComparison.Ordinal);
    }

    [Fact]
    public void TryRead_NamesThePathAndEveryArchiveWhenNothingHasIt()
    {
        WriteBsa(Path.Combine(Data, "Synthetic - Meshes.bsa"), (@"meshes\clutter\other.nif", ArchiveBytes));
        WriteBsa(Path.Combine(Data, "Synthetic - Textures.bsa"), (@"textures\clutter\t.ddx", ArchiveBytes));

        var fixture = _resolver.TryRead(DataPath + "/meshes/clutter/missing.nif", out var report);

        Assert.Null(fixture);
        Assert.Contains(DataPath + "/meshes/clutter/missing.nif", report, StringComparison.Ordinal);
        Assert.Contains("Synthetic - Meshes.bsa", report, StringComparison.Ordinal);
        Assert.Contains("Synthetic - Textures.bsa", report, StringComparison.Ordinal);
        Assert.Contains(Data, report, StringComparison.Ordinal);
        Assert.Contains(RealAssetPaths.RootVariable, report, StringComparison.Ordinal);
    }

    [Fact]
    public void TryRead_ReportsTheMissingBuildWhenNoDataFolderExists()
    {
        var fixture = _resolver.TryRead(DataPath + "/meshes/x.nif", out var report);

        Assert.Null(fixture);
        Assert.Contains("No staged Synthetic build", report, StringComparison.Ordinal);
        Assert.Contains(DataPath, report, StringComparison.Ordinal);
    }

    [Fact]
    public void TryRead_ReportsADataFolderWithoutArchives()
    {
        WriteFile(Path.Combine(Data, "Synthetic.esm"), ShippedLooseBytes);

        var fixture = _resolver.TryRead(DataPath + "/Synthetic.esm", out var report);

        Assert.Null(fixture);
        Assert.Contains("No archive in", report, StringComparison.Ordinal);
    }

    [Fact]
    public void TryParse_RejectsAPathOutsideEveryBuild_AndReadThrows()
    {
        Assert.False(_resolver.TryParse("Builds/Other (Steam - Final)/Data/meshes/x.nif", out var tree, out _));
        Assert.Null(tree);
        Assert.False(_resolver.TryParse(DataPath, out _, out _));
        Assert.True(_resolver.TryParse(@"Sample\" + DataPath + @"\meshes\armor\d.nif", out tree,
            out var dataRelativePath));
        Assert.Same(_tree, tree);
        Assert.Equal(@"meshes\armor\d.nif", dataRelativePath);
        Assert.Throws<ArgumentException>(() =>
            _resolver.TryRead("Builds/Other (Steam - Final)/Data/meshes/x.nif", out _));
    }

    [Fact]
    public void Read_WithAKeptWarmRegistry_KeepsTheArchiveParsedBetweenReads()
    {
        WriteBsa(Path.Combine(Data, "Synthetic - Meshes.bsa"), (@"meshes\g.nif", ArchiveBytes));
        var registry = new ArchiveHandleRegistry();
        var resolver = new BuildDataFixtureResolver(SampleDirectory, [_tree], registry);
        using (registry.KeepWarm())
        {
            // Every read disposes its mount; the keep-warm scope is what parks the handle instead of closing it.
            Assert.True(resolver.Read(DataPath + "/meshes/g.nif").FromArchive);
            Assert.Equal(1, registry.OpenHandleCount);
            Assert.True(resolver.Read(DataPath + "/meshes/g.nif").FromArchive);
            Assert.Equal(1, registry.OpenHandleCount);
        }

        // The control: without a scope the mount's release closes the handle, so a cold registry parses per read
        // and leaves no lock on the archive.
        Assert.Equal(0, registry.OpenHandleCount);
        Assert.True(resolver.Read(DataPath + "/meshes/g.nif").FromArchive);
        Assert.Equal(0, registry.OpenHandleCount);
    }

    [Fact]
    public void TextureSources_AreTheTextureArchives_AndALooseTextureTheBuildShipsGoesFirst()
    {
        var textures = WriteBsa(Path.Combine(Data, "Synthetic - Textures.bsa"),
            (@"textures\clutter\a.ddx", ArchiveBytes));
        WriteBsa(Path.Combine(Data, "Synthetic - Meshes.bsa"), (@"meshes\a.nif", ArchiveBytes));
        // A file below textures that is not a texture does not count.
        WriteFile(Path.Combine(Data, "textures", "clutter", "a_mip0.png"), ShippedLooseBytes);

        var fromArchives = _resolver.TextureSources(_tree, out var archiveDescription);

        Assert.Equal(new[] { textures }, fromArchives);
        Assert.Contains("Synthetic - Textures.bsa", archiveDescription, StringComparison.Ordinal);
        Assert.False(BuildDataFixtureResolver.HoldsTextures(Data));

        WriteFile(Path.Combine(Data, "textures", "clutter", "a.dds"), ShippedLooseBytes);
        var looseFirst = _resolver.TextureSources(_tree, out var looseDescription);

        Assert.Equal(new[] { Data, textures }, looseFirst);
        Assert.Contains("loose textures the build ships", looseDescription, StringComparison.Ordinal);
        Assert.True(BuildDataFixtureResolver.HoldsTextures(Data));
    }

    [Fact]
    public void TextureSources_IgnoreAnExtractedTextureTree()
    {
        var textures = WriteBsa(Path.Combine(Data, "Synthetic - Textures.bsa"),
            (@"textures\clutter\b.ddx", ArchiveBytes));
        WriteFile(Full(@"Unpacked_Builds\Synthetic\Data\textures\clutter\b.dds"), ExtractedBytes);
        WriteFile(Full(@"Textures\textures_synthetic\textures\clutter\b.dds"), ExtractedBytes);

        var sources = _resolver.TextureSources(_tree, out _);

        Assert.Equal(new[] { textures }, sources);
    }

    [Fact]
    public void TextureSources_AreEmptyAndSayWhyWhenNeitherExists()
    {
        var missingBuild = _resolver.TextureSources(_tree, out var missingDescription);

        Assert.Empty(missingBuild);
        Assert.Contains("No staged Synthetic build", missingDescription, StringComparison.Ordinal);
        Assert.Contains(RealAssetPaths.RootVariable, missingDescription, StringComparison.Ordinal);

        WriteBsa(Path.Combine(Data, "Synthetic - Meshes.bsa"), (@"meshes\a.nif", ArchiveBytes));
        var noTextures = _resolver.TextureSources(_tree, out var noTextureDescription);

        Assert.Empty(noTextures);
        Assert.Contains("Synthetic - Textures.bsa", noTextureDescription, StringComparison.Ordinal);
        Assert.Contains(RealAssetPaths.RootVariable, noTextureDescription, StringComparison.Ordinal);
    }

    [Fact]
    public void DataDirectory_RequiresAnArchiveNotJustTheFolder()
    {
        Directory.CreateDirectory(Data);

        Assert.Null(_resolver.DataDirectory(_tree));
        Assert.Null(_resolver.OpenData(_tree, out var mounted));
        Assert.Null(mounted);

        WriteBsa(Path.Combine(Data, "Synthetic - Meshes.bsa"), (@"meshes\f.nif", ArchiveBytes));

        Assert.Equal(Data, _resolver.DataDirectory(_tree));
        using var files = _resolver.OpenData(_tree, out mounted);
        Assert.NotNull(files);
        Assert.Equal(Data, mounted);
        Assert.Equal(ArchiveBytes, Assert.IsType<byte[]>(files.TryReadAllBytes(@"meshes\f.nif")));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // A leaked temp directory must not fail an otherwise passing run.
        }
    }

    private string Full(string sampleRelativePath)
    {
        var relative = sampleRelativePath.Replace('\\', Path.DirectorySeparatorChar)
            .Replace('/', Path.DirectorySeparatorChar);
        return Path.Combine(_root, relative);
    }

    private string? SampleDirectory(string sampleRelativePath)
    {
        var full = Full(sampleRelativePath);
        return Directory.Exists(full) ? full : null;
    }

    private static void WriteFile(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
    }

    private static string WriteBsa(string path, params (string Entry, byte[] Data)[] files)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writer = BsaWriter.CreateWithAutoFlags(files.Select(static file => file.Entry));
        foreach (var (entry, data) in files)
        {
            writer.AddFile(entry, data);
        }

        writer.Write(path);
        return path;
    }
}
