using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Synthetic coverage for <see cref="UnpackedBuildFixtureResolver" />, the rules behind
///     <see cref="UnpackedBuildFixtures" />. A temporary <c>Sample</c> tree holds an unpacked <c>Data</c> directory and
///     a staged build <c>Data</c> folder with real, tiny archives written by the production <see cref="BsaWriter" />,
///     so the loose probe, the archive fallback, the skip text, the texture-source rule and the kept-warm registry
///     hold run everywhere without retail data. The probes are injected lambdas over that tree, so no process-wide
///     variable is touched.
///     <para>
///         The discriminating case is the second one: the loose directory EXISTS and the file does not, which is
///         exactly the state the emptied <c>Sample/Unpacked_Builds</c> trees are in. A directory check passes it; the
///         resolver must not.
///     </para>
/// </summary>
public sealed class UnpackedBuildFixturesTests : IDisposable
{
    private static readonly byte[] LooseBytes = [1, 2, 3];
    private static readonly byte[] ArchiveBytes = [9, 9, 9, 9];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-unpacked-fixtures-").FullName;

    private readonly UnpackedBuildTree _tree = new(
        "Synthetic",
        "Unpacked_Builds/Synthetic/Data",
        "Builds/Synthetic (Steam - Final)/Data",
        ["Synthetic - Textures.bsa"],
        ["Meshes/meshes_synthetic"],
        "The synthetic archive ships .ddx only.");

    private readonly UnpackedBuildFixtureResolver _resolver;

    public UnpackedBuildFixturesTests()
    {
        // Private archive opens: the temporary archives must close with each mount so Dispose can delete them.
        _resolver = new UnpackedBuildFixtureResolver(SampleFile, SampleDirectory, [_tree], registry: null);
    }

    private string LooseData => Full(_tree.LooseDataDirectory);
    private string ArchiveData => Full(_tree.ArchiveDataDirectory);

    [Fact]
    public void Read_PrefersTheLooseFileOverTheArchiveCopy()
    {
        var loose = WriteFile(Path.Combine(LooseData, "meshes", "clutter", "a.nif"), LooseBytes);
        WriteBsa(Path.Combine(ArchiveData, "Synthetic - Meshes.bsa"), (@"meshes\clutter\a.nif", ArchiveBytes));

        var fixture = _resolver.Read("Unpacked_Builds/Synthetic/Data/meshes/clutter/a.nif");

        Assert.Equal(LooseBytes, fixture.Data);
        Assert.False(fixture.FromArchive);
        Assert.Equal(loose, fixture.Source);
        Assert.Equal(@"meshes\clutter\a.nif", fixture.DataRelativePath);
        Assert.Same(_tree, fixture.Tree);
        Assert.StartsWith("loose file", fixture.Provenance, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_FallsBackToTheArchiveWhenOnlyTheLooseDirectoryExists()
    {
        // The emptied-tree shape: the directory is there, the file is not.
        Directory.CreateDirectory(Path.Combine(LooseData, "meshes", "clutter"));
        var archive = WriteBsa(Path.Combine(ArchiveData, "Synthetic - Meshes.bsa"),
            (@"meshes\clutter\b.nif", ArchiveBytes));

        var fixture = _resolver.Read(@"Sample\Unpacked_Builds\Synthetic\Data\meshes\clutter\b.nif");

        Assert.True(Directory.Exists(Path.Combine(LooseData, "meshes")), "The control: the old directory gate passes.");
        Assert.Equal(ArchiveBytes, fixture.Data);
        Assert.True(fixture.FromArchive);
        Assert.Equal(archive, fixture.Source);
        Assert.Equal(@"meshes\clutter\b.nif", fixture.DataRelativePath);
        Assert.Contains("Synthetic - Meshes.bsa", fixture.Provenance, StringComparison.Ordinal);
    }

    [Fact]
    public void TryReadFromArchives_IgnoresTheLooseCopy()
    {
        WriteFile(Path.Combine(LooseData, "meshes", "clutter", "c.nif"), LooseBytes);
        WriteBsa(Path.Combine(ArchiveData, "Synthetic - Meshes.bsa"), (@"meshes\clutter\c.nif", ArchiveBytes));

        var fixture = _resolver.TryReadFromArchives("Unpacked_Builds/Synthetic/Data/meshes/clutter/c.nif", out var report);

        Assert.NotNull(fixture);
        Assert.Equal(string.Empty, report);
        Assert.Equal(ArchiveBytes, fixture.Data);
        Assert.True(fixture.FromArchive);
    }

    [Fact]
    public void TryRead_NamesThePathTheLooseCandidatesAndEveryArchiveWhenNothingHasIt()
    {
        Directory.CreateDirectory(Path.Combine(LooseData, "meshes"));
        WriteBsa(Path.Combine(ArchiveData, "Synthetic - Meshes.bsa"), (@"meshes\clutter\other.nif", ArchiveBytes));
        WriteBsa(Path.Combine(ArchiveData, "Synthetic - Textures.bsa"), (@"textures\clutter\t.ddx", ArchiveBytes));

        var fixture = _resolver.TryRead("Unpacked_Builds/Synthetic/Data/meshes/clutter/missing.nif", out var report);

        Assert.Null(fixture);
        Assert.Contains("Unpacked_Builds/Synthetic/Data/meshes/clutter/missing.nif", report, StringComparison.Ordinal);
        Assert.Contains(@"Unpacked_Builds\Synthetic\Data\meshes\clutter\missing.nif", report, StringComparison.Ordinal);
        Assert.Contains("Synthetic - Meshes.bsa", report, StringComparison.Ordinal);
        Assert.Contains("Synthetic - Textures.bsa", report, StringComparison.Ordinal);
        Assert.Contains(ArchiveData, report, StringComparison.Ordinal);
        Assert.Contains(RealAssetPaths.RootVariable, report, StringComparison.Ordinal);
        Assert.DoesNotContain(".ddx only", report, StringComparison.Ordinal);
    }

    [Fact]
    public void TryRead_AddsTheConvertedTextureNoteOnlyForADdsMiss()
    {
        WriteBsa(Path.Combine(ArchiveData, "Synthetic - Textures.bsa"), (@"textures\clutter\t.ddx", ArchiveBytes));

        var dds = _resolver.TryRead("Unpacked_Builds/Synthetic/Data/textures/clutter/t.dds", out var ddsReport);
        var nif = _resolver.TryRead("Unpacked_Builds/Synthetic/Data/meshes/clutter/t.nif", out var nifReport);

        Assert.Null(dds);
        Assert.Null(nif);
        Assert.Contains("The synthetic archive ships .ddx only.", ddsReport, StringComparison.Ordinal);
        Assert.DoesNotContain("The synthetic archive ships .ddx only.", nifReport, StringComparison.Ordinal);
    }

    [Fact]
    public void TryRead_ReportsTheMissingBuildWhenNoArchiveFolderExists()
    {
        Directory.CreateDirectory(Path.Combine(LooseData, "meshes"));

        var fixture = _resolver.TryRead("Unpacked_Builds/Synthetic/Data/meshes/x.nif", out var report);

        Assert.Null(fixture);
        Assert.Contains("No staged Synthetic build", report, StringComparison.Ordinal);
        Assert.Contains(_tree.ArchiveDataDirectory, report, StringComparison.Ordinal);
    }

    [Fact]
    public void LegacyRoot_ProbesTheLegacyExtractThenTheUnpackedTreeThenTheArchive()
    {
        const string legacy = @"Sample\Meshes\meshes_synthetic\meshes\armor\d.nif";
        WriteBsa(Path.Combine(ArchiveData, "Synthetic - Meshes.bsa"), (@"meshes\armor\d.nif", ArchiveBytes));

        var fromArchive = _resolver.Read(legacy);
        var unpacked = WriteFile(Path.Combine(LooseData, "meshes", "armor", "d.nif"), [7]);
        var fromUnpacked = _resolver.Read(legacy);
        var extract = WriteFile(Full(@"Meshes\meshes_synthetic\meshes\armor\d.nif"), LooseBytes);
        var fromExtract = _resolver.Read(legacy);

        Assert.True(fromArchive.FromArchive);
        Assert.Equal(unpacked, fromUnpacked.Source);
        Assert.Equal(extract, fromExtract.Source);
        Assert.Equal(LooseBytes, fromExtract.Data);
        Assert.True(_resolver.TryParse(legacy, out var tree, out var dataRelativePath, out var legacyRoot));
        Assert.Same(_tree, tree);
        Assert.Equal(@"meshes\armor\d.nif", dataRelativePath);
        Assert.Equal("Meshes/meshes_synthetic", legacyRoot);
    }

    [Fact]
    public void LooseFile_ReturnsOnlyALooseCopy()
    {
        WriteBsa(Path.Combine(ArchiveData, "Synthetic - Meshes.bsa"), (@"meshes\e.nif", ArchiveBytes));

        Assert.Null(_resolver.LooseFile("Unpacked_Builds/Synthetic/Data/meshes/e.nif"));
        var message = _resolver.LooseSkipMessage("Unpacked_Builds/Synthetic/Data/meshes/e.nif");
        Assert.Contains(@"Unpacked_Builds\Synthetic\Data\meshes\e.nif", message, StringComparison.Ordinal);

        var loose = WriteFile(Path.Combine(LooseData, "meshes", "e.nif"), LooseBytes);
        Assert.Equal(loose, _resolver.LooseFile("Unpacked_Builds/Synthetic/Data/meshes/e.nif"));
    }

    [Fact]
    public void TryParse_RejectsAPathOutsideEveryTree_AndReadThrows()
    {
        Assert.False(_resolver.TryParse("Unpacked_Builds/Other/Data/meshes/x.nif", out var tree, out _, out _));
        Assert.Null(tree);
        Assert.False(_resolver.TryParse("Unpacked_Builds/Synthetic/Data", out _, out _, out _));
        Assert.Throws<ArgumentException>(() => _resolver.TryRead("Unpacked_Builds/Other/Data/meshes/x.nif", out _));
    }

    [Fact]
    public void Read_WithAKeptWarmRegistry_KeepsTheArchiveParsedBetweenReads()
    {
        WriteBsa(Path.Combine(ArchiveData, "Synthetic - Meshes.bsa"), (@"meshes\g.nif", ArchiveBytes));
        var registry = new ArchiveHandleRegistry();
        var resolver = new UnpackedBuildFixtureResolver(SampleFile, SampleDirectory, [_tree], registry);
        using (registry.KeepWarm())
        {
            // Every read disposes its mount; the keep-warm scope is what parks the handle instead of closing it.
            Assert.True(resolver.Read("Unpacked_Builds/Synthetic/Data/meshes/g.nif").FromArchive);
            Assert.Equal(1, registry.OpenHandleCount);
            Assert.True(resolver.Read("Unpacked_Builds/Synthetic/Data/meshes/g.nif").FromArchive);
            Assert.Equal(1, registry.OpenHandleCount);
        }

        // The control: without a scope the mount's release closes the handle, so a cold registry parses per read
        // and leaves no lock on the archive.
        Assert.Equal(0, registry.OpenHandleCount);
        Assert.True(resolver.Read("Unpacked_Builds/Synthetic/Data/meshes/g.nif").FromArchive);
        Assert.Equal(0, registry.OpenHandleCount);
    }

    [Fact]
    public void TextureSources_ListsTheLooseDataFirstWhenItHoldsATextureThenTheArchives()
    {
        // PNG mip dumps are what the emptied PC tree still holds; they are not textures.
        WriteFile(Path.Combine(LooseData, "textures", "clutter", "a_mip0.png"), LooseBytes);
        var textures = WriteBsa(Path.Combine(ArchiveData, "Synthetic - Textures.bsa"),
            (@"textures\clutter\a.ddx", ArchiveBytes));
        WriteBsa(Path.Combine(ArchiveData, "Synthetic - Meshes.bsa"), (@"meshes\a.nif", ArchiveBytes));

        var fromArchives = _resolver.TextureSources(_tree, out var archiveDescription);

        Assert.Equal(new[] { textures }, fromArchives);
        Assert.Contains("no texture below", archiveDescription, StringComparison.Ordinal);
        Assert.Contains("Synthetic - Textures.bsa", archiveDescription, StringComparison.Ordinal);
        Assert.False(UnpackedBuildFixtureResolver.HoldsTextures(LooseData));

        // A loose texture puts the loose Data first; the archive stays behind it to back a partial loose set.
        WriteFile(Path.Combine(LooseData, "textures", "clutter", "a.dds"), LooseBytes);
        var looseFirst = _resolver.TextureSources(_tree, out var looseDescription);

        Assert.Equal(new[] { LooseData, textures }, looseFirst);
        Assert.Contains("loose textures below", looseDescription, StringComparison.Ordinal);
        Assert.Contains("backed by texture archives Synthetic - Textures.bsa", looseDescription,
            StringComparison.Ordinal);
        Assert.True(UnpackedBuildFixtureResolver.HoldsTextures(LooseData));
    }

    [Fact]
    public void TextureSources_IsTheLooseDataAloneWhenNoArchiveExists()
    {
        WriteFile(Path.Combine(LooseData, "textures", "clutter", "b.ddx"), LooseBytes);

        var sources = _resolver.TextureSources(_tree, out var description);

        Assert.Equal(new[] { LooseData }, sources);
        Assert.Contains("loose textures below", description, StringComparison.Ordinal);
        Assert.DoesNotContain("backed by", description, StringComparison.Ordinal);
    }

    [Fact]
    public void TextureSources_IsEmptyAndSaysWhyWhenNeitherExists()
    {
        var sources = _resolver.TextureSources(_tree, out var description);

        Assert.Empty(sources);
        Assert.Contains("Synthetic - Textures.bsa", description, StringComparison.Ordinal);
        Assert.Contains(RealAssetPaths.RootVariable, description, StringComparison.Ordinal);
    }

    [Fact]
    public void ArchiveDataDirectory_RequiresAnArchiveNotJustTheFolder()
    {
        Directory.CreateDirectory(ArchiveData);

        Assert.Null(_resolver.ArchiveDataDirectory(_tree));
        Assert.Null(_resolver.OpenArchiveData(_tree, out var mounted));
        Assert.Null(mounted);

        WriteBsa(Path.Combine(ArchiveData, "Synthetic - Meshes.bsa"), (@"meshes\f.nif", ArchiveBytes));

        Assert.Equal(ArchiveData, _resolver.ArchiveDataDirectory(_tree));
        using var files = _resolver.OpenArchiveData(_tree, out mounted);
        Assert.NotNull(files);
        Assert.Equal(ArchiveData, mounted);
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

    private string? SampleFile(string sampleRelativePath)
    {
        var full = Full(sampleRelativePath);
        return File.Exists(full) ? full : null;
    }

    private string? SampleDirectory(string sampleRelativePath)
    {
        var full = Full(sampleRelativePath);
        return Directory.Exists(full) ? full : null;
    }

    private static string WriteFile(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
        return path;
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
