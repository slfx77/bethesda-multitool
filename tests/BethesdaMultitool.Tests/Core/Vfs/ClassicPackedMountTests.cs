using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Vfs;

/// <summary>
///     The classic mount of a Daggerfall 1.0 CD shaped install (<see cref="GameFileSystem.OpenGameRoot" />): the
///     packed ARCH3D.BSA and DAGGER.SND join the archive layers exactly where their loose copies would sit, ordered by
///     file name together with the files each glob matches. Numbered XnGine archives share entry names, so the layer
///     order decides which record a bare id names; id 7 is stored in ARCH3D.BSA (0xAA), BLOCKS.BSA (0xBB) and
///     DAGGER.SND (0x55) here.
/// </summary>
public sealed class ClassicPackedMountTests : IDisposable
{
    private static readonly byte[] Arch3DRecord451 = [0x11, 0x12];

    private static readonly byte[] Arch3DRecord7 = [0xAA];

    private static readonly byte[] SoundRecord19 = [0x80, 0x80, 0x80];

    private static readonly byte[] LooseArch3DRecord451 = [0x99];

    private static readonly byte[] TextureBytes = [1];

    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-classic-packed-mount-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     Worked by hand from the order (loose ARENA2; ARCH3D packed, BLOCKS, MAPS for <c>ARENA2\*.BSA</c>; DAGGER.SND
    ///     packed for <c>ARENA2\DAGGER.SND</c>): five layers; 451 is ARCH3D's; 7 is ARCH3D's, the first of the three
    ///     archives that store it; 19 is DAGGER.SND's; each packed entry's source names its container and entry. Near
    ///     miss: the packed layers appended after the globs, where 7 would read BLOCKS.BSA's 0xBB.
    /// </summary>
    [Fact]
    public void OpenGameRoot_MountsPackedArchivesWhereTheLooseOnesWouldSit()
    {
        var root = Install();
        var profile = ClassicGameLocator.DetectFromDirectory(root);
        Assert.Equal(BethesdaGame.Daggerfall, profile?.Game);

        using var fs = GameFileSystem.OpenGameRoot(profile!, root);

        Assert.Equal(5, fs.Layers.Count);
        Assert.Equal(Arch3DRecord451, fs.TryReadAllBytes("451"));
        Assert.Equal(Arch3DRecord7, fs.TryReadAllBytes("7"));
        Assert.Equal(SoundRecord19, fs.TryReadAllBytes("19"));
        Assert.EndsWith("|ARENA2/ARCH3D.BSA", fs.TryStat("451")!.Source, StringComparison.Ordinal);
        Assert.EndsWith("|ARENA2/DAGGER.SND", fs.TryStat("19")!.Source, StringComparison.Ordinal);
        Assert.Equal(TextureBytes, fs.TryReadAllBytes("TEXTURE.001"));
    }

    /// <summary>
    ///     The 1997 re-press's shape: loose ARCH3D.BSA and DAGGER.SND beside PACKED.DAT. The loose files are the
    ///     layers, as before this rule; no layer is a packed one. Near miss: mounting both copies (six layers, or the
    ///     packed one first, where 451 would read 0x11 0x12).
    /// </summary>
    [Fact]
    public void OpenGameRoot_LooseArchivesShadowThePackedOnes()
    {
        var root = Install();
        var arena2 = Path.Combine(root, "ARENA2");
        File.WriteAllBytes(Path.Combine(arena2, "ARCH3D.BSA"), DaggerfallSoundFileTests.Archive((451, [0x99])));
        File.WriteAllBytes(Path.Combine(arena2, "DAGGER.SND"), DaggerfallSoundFileTests.Archive((19, [0x01])));
        var profile = ClassicGameLocator.DetectFromDirectory(root);

        using var fs = GameFileSystem.OpenGameRoot(profile!, root);

        Assert.Equal(5, fs.Layers.Count);
        Assert.Equal(LooseArch3DRecord451, fs.TryReadAllBytes("451"));
        Assert.All(fs.Layers, static layer => Assert.DoesNotContain("|", layer.Label, StringComparison.Ordinal));
    }

    /// <summary>
    ///     The packed layer's label ends in the archive's own file name, so Explore's tree names a DAGGER.SND record
    ///     as audio by its source's extension, as it names the loose file's. Near miss: a label ending in PACKED.DAT,
    ///     which leaves the record Raw.
    /// </summary>
    [Fact]
    public void OpenGameRoot_PackedLabelNamesTheArchiveForTheTree()
    {
        var root = Install();
        var profile = ClassicGameLocator.DetectFromDirectory(root);
        using var fs = GameFileSystem.OpenGameRoot(profile!, root);

        var tree = AssetTreeBuilder.Build(fs, "DAGGER", AssetTreeBuilder.HeadReader(fs));

        var sound = Assert.Single(tree.Children, static node => node.Name == "19");
        Assert.Equal(AssetNodeKind.Audio, sound.Kind);
    }

    /// <summary>
    ///     An install detected by its loose ARCH3D.BSA and MAPS.BSA whose PACKED.DAT no reader opens: the mount tries
    ///     the packed DAGGER.SND (four layers, the last that lazy layer), so the quest preview's note may no longer say
    ///     the PACKED route is not opened; it says that a PACKED.DAT that does not decode serves none. Near miss: the
    ///     old note, "(demo/nested/PACKED-only routes are not opened)", untrue of a route that was tried.
    /// </summary>
    [Fact]
    public void QuestPreview_NotesAPackedDaggerSndThatDoesNotOpenInTrueWords()
    {
        var root = Path.Combine(_folder, "DAGGER-JUNK");
        var arena2 = Path.Combine(root, "ARENA2");
        Directory.CreateDirectory(arena2);
        File.WriteAllBytes(Path.Combine(arena2, "ARCH3D.BSA"), DaggerfallSoundFileTests.Archive((451, [0x99])));
        File.WriteAllBytes(Path.Combine(arena2, "MAPS.BSA"), DaggerfallSoundFileTests.Archive((3, [0x33])));
        File.WriteAllBytes(Path.Combine(arena2, "PACKED.DAT"), [0x56, 0x49, 0x44]);
        var profile = ClassicGameLocator.DetectFromDirectory(root);
        Assert.Equal(BethesdaGame.Daggerfall, profile?.Game);
        var stop = new DaggerfallQuestPreviewIndex.ReadStop(TestContext.Current.CancellationToken);
        using var fs = GameFileSystem.OpenGameRoot(profile!, root);

        var result = DaggerfallQuestPreviewIndex.BuildIndex(fs, DaggerfallQbnBuild.Release107, string.Empty,
            new Lazy<DaggerfallQuestPreviewIndex.CatalogObservation>(
                () => DaggerfallQuestPreviewIndex.Observe(fs, "MAPS.BSA", stop)),
            stop);

        Assert.Equal(4, fs.Layers.Count);
        var note = Assert.Single(result.References.Notes,
            static text => text.StartsWith("Sound metadata unavailable", StringComparison.Ordinal));
        Assert.StartsWith(
            "Sound metadata unavailable (demo and nested routes are not opened; a PACKED.DAT that does not decode " +
            "serves none): ",
            note,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     An install root whose ARENA2 holds PACKED.DAT (<see cref="ClassicPackedArchiveTests.PackedDat" />), MAPS.BSA
    ///     (id 3), BLOCKS.BSA (id 7, 0xBB) and a loose TEXTURE.001.
    /// </summary>
    private string Install()
    {
        var root = Path.Combine(_folder, "DAGGER");
        var arena2 = Path.Combine(root, "ARENA2");
        Directory.CreateDirectory(arena2);
        File.WriteAllBytes(Path.Combine(arena2, "PACKED.DAT"), ClassicPackedArchiveTests.PackedDat());
        File.WriteAllBytes(Path.Combine(arena2, "MAPS.BSA"), DaggerfallSoundFileTests.Archive((3, [0x33])));
        File.WriteAllBytes(Path.Combine(arena2, "BLOCKS.BSA"), DaggerfallSoundFileTests.Archive((7, [0xBB])));
        File.WriteAllBytes(Path.Combine(arena2, "TEXTURE.001"), TextureBytes);
        return root;
    }
}
