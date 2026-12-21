using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the Details view's column model: which columns each kind can fill (what its loader produces), which columns
///     a source shows (dates only when it states them, the source column only when it is layered), the persisted
///     identities, the row template's placement, and the header resources the markup binds.
/// </summary>
public sealed class AssetGalleryColumnsTests : IDisposable
{
    [Fact]
    public void Details_PrioritizesFileIdentityAndKeepsAllOptionalFields()
    {
        var ordered = AssetGalleryColumns.OrderForDetails(AssetGalleryColumns.All);

        Assert.Equal(AssetGalleryColumns.Always, ordered.Take(3));
        Assert.Equal(AssetGalleryColumns.All.Where(column => !AssetGalleryColumns.Always.Contains(column)),
            ordered.Skip(3));
        Assert.Equal(AssetGalleryColumns.All.Count, ordered.Distinct().Count());
        Assert.Equal(AssetGalleryColumns.Always, AssetGalleryColumns.OrderForDetails(AssetGalleryColumns.Always));
    }

    /// <summary>The one resource suffix under a column header's Uid: its caption text.</summary>
    private static readonly string[] HeaderSuffixes = [".Text"];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "bmt-details-columns-" + Guid.NewGuid().ToString("N"));

    /// <summary>Removes the loose fixture directories.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    /// <summary>The display order is the declaration order, and every identity reads back only in its exact spelling.</summary>
    [Fact]
    public void All_IsTheDisplayOrderAndEveryIdRoundTrips()
    {
        Assert.Equal("name folder modified type format size dimensions frames duration source",
            Ids(AssetGalleryColumns.All));
        Assert.Equal("name type size", Ids(AssetGalleryColumns.Always));
        foreach (var column in AssetGalleryColumns.All)
        {
            Assert.True(AssetGalleryColumns.TryParseId(AssetGalleryColumns.Id(column), out var parsed));
            Assert.Equal(column, parsed);
        }

        // A persisted identity is machine text, not a caption: no other spelling names a column.
        Assert.False(AssetGalleryColumns.TryParseId("Size", out _));
        Assert.False(AssetGalleryColumns.TryParseId("size ", out _));
        Assert.False(AssetGalleryColumns.TryParseId("", out _));
        Assert.False(AssetGalleryColumns.TryParseId(null, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetGalleryColumns.Id((AssetGalleryColumn)99));
    }

    /// <summary>
    ///     A kind fills the columns its loader produces and nothing more: pictures and playable movies are decoded by the
    ///     thumbnail loader, movies also carry a duration, and audio, models, maps and text are inspected by nothing.
    /// </summary>
    [Theory]
    [InlineData("WALL.IMG", AssetNodeKind.Sprite, "name type size dimensions frames")]
    [InlineData("TEXTURE.000", AssetNodeKind.Texture, "name type size dimensions frames")]
    [InlineData("INTRO.FLC", AssetNodeKind.Video, "name type size dimensions frames duration")]
    [InlineData("CLIP.XYZ", AssetNodeKind.Video, "name type size")]
    [InlineData("MUSIC.VOC", AssetNodeKind.Audio, "name type size")]
    [InlineData("MESH.3D", AssetNodeKind.Model, "name type size")]
    [InlineData("CITY.MIF", AssetNodeKind.Map, "name type size")]
    [InlineData("TEMPLATE.TXT", AssetNodeKind.Text, "name type size")]
    public void Fillable_IsWhatTheKindsLoaderProduces(string name, AssetNodeKind kind, string expected)
    {
        Assert.Equal(expected, Ids(AssetGalleryColumns.Fillable(new AssetNode(name, name, kind, 1))));
    }

    /// <summary>The date and source columns follow what the source stated about the file, whatever its kind.</summary>
    [Fact]
    public void Fillable_AddsTheDateAndTheSourceOnlyWhenTheSourceStatesThem()
    {
        var stated = new AssetNode("A.DDS", "A.DDS", AssetNodeKind.Texture, 1, @"C:\Data",
            new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        var unstated = new AssetNode("A.DDS", "A.DDS", AssetNodeKind.Texture, 1);

        Assert.Equal("name modified type size dimensions frames source", Ids(AssetGalleryColumns.Fillable(stated)));
        Assert.Equal("name type size dimensions frames", Ids(AssetGalleryColumns.Fillable(unstated)));
    }

    /// <summary>
    ///     An archive is one layer that states no dates, so it shows neither a date nor a source column even though
    ///     every file carries the archive's label; a picture in it adds the decoded columns.
    /// </summary>
    [Fact]
    public void ForSource_AnArchiveShowsNeitherADateNorASourceColumn()
    {
        using var archive = new FakeGameFileSystem(("WALL.IMG", 10), ("MUSIC.VOC", 20), (@"MAPS\CITY.MIF", 30));
        Assert.Equal("name type size dimensions frames",
            Ids(AssetGalleryColumns.ForSource(AssetTreeBuilder.Build(archive, "GLOBAL.BSA"))));

        // Near miss: the same archive without its picture fills only the columns every file has.
        using var sounds = new FakeGameFileSystem(("MUSIC.VOC", 20), (@"MAPS\CITY.MIF", 30));
        Assert.Equal("name type size", Ids(AssetGalleryColumns.ForSource(AssetTreeBuilder.Build(sounds, "GLOBAL.BSA"))));
    }

    /// <summary>A loose folder states each file's write time, so the date column appears.</summary>
    [Fact]
    public void ForSource_ALooseFolderShowsTheDateItStates()
    {
        Write(@"ARENA\WALL.IMG");
        Write(@"ARENA\SOUND\MUSIC.VOC");
        using var loose = new LooseFileSystem(Path.Combine(_root, "ARENA"));

        Assert.Equal("name modified type size dimensions frames",
            Ids(AssetGalleryColumns.ForSource(AssetTreeBuilder.Build(loose, "ARENA"))));
    }

    /// <summary>Files from two layers carry two source labels, so the source column appears; one layer alone does not.</summary>
    [Fact]
    public void ForSource_ALayeredSourceAddsTheSourceColumn()
    {
        Write(@"upper\a.txt");
        Write(@"lower\b.txt");
        using var layered = new LayeredGameFileSystem(
            [new LooseFileSystem(Path.Combine(_root, "upper")), new LooseFileSystem(Path.Combine(_root, "lower"))]);

        Assert.Equal("name modified type size source",
            Ids(AssetGalleryColumns.ForSource(AssetTreeBuilder.Build(layered, "install"))));

        // Near miss: one of the two layers on its own is a single source.
        using var single = new LooseFileSystem(Path.Combine(_root, "upper"));
        Assert.Equal("name modified type size", Ids(AssetGalleryColumns.ForSource(AssetTreeBuilder.Build(single, "upper"))));
    }

    /// <summary>A movie this build plays brings the duration column; a source without one does not show it.</summary>
    [Fact]
    public void ForSource_APlayableMovieAddsTheDuration()
    {
        using var movies = new FakeGameFileSystem(("INTRO.FLC", 10), ("WALL.IMG", 10));
        Assert.Equal("name type size dimensions frames duration",
            Ids(AssetGalleryColumns.ForSource(AssetTreeBuilder.Build(movies, "ARENA"))));

        using var empty = new FakeGameFileSystem();
        Assert.Equal("name type size", Ids(AssetGalleryColumns.ForSource(AssetTreeBuilder.Build(empty, "empty"))));
    }

    /// <summary>
    ///     A NIF model or a DDX texture brings the Format column, decided by name with nothing read: the census fills it
    ///     later. A tree without either does not show it, nor does one whose only NIF is a mesh recovered from a memory
    ///     dump. Near misses: a .dds texture and a .kf animation, which no census reads.
    /// </summary>
    [Fact]
    public void ForSource_ANifOrADdxAddsTheFormat()
    {
        using var models = new FakeGameFileSystem((@"MESHES\ROCK.NIF", 60), (@"MESHES\IDLE.KF", 60));
        Assert.Equal("name type format size", Ids(AssetGalleryColumns.ForSource(AssetTreeBuilder.Build(models, "MESHES.BSA"))));

        using var textures = new FakeGameFileSystem((@"TEXTURES\ROCK.DDX", 60));
        Assert.Contains(AssetGalleryColumn.Format,
            AssetGalleryColumns.ForSource(AssetTreeBuilder.Build(textures, "TEXTURES.BSA")));

        using var plain = new FakeGameFileSystem((@"TEXTURES\ROCK.DDS", 60), (@"MESHES\IDLE.KF", 60));
        Assert.DoesNotContain(AssetGalleryColumn.Format,
            AssetGalleryColumns.ForSource(AssetTreeBuilder.Build(plain, "PLAIN.BSA")));

        var recovered = new AssetNode("mesh.nif", @"recovered\mesh.nif", AssetNodeKind.Model, 60)
        {
            IsRecoveredRuntimeMesh = true
        };
        Assert.False(AssetGalleryColumns.CanFill(AssetGalleryColumn.Format, recovered));
        var dump = new AssetNode("dump", string.Empty, AssetNodeKind.Folder, 0);
        dump.AddChild(recovered);
        Assert.DoesNotContain(AssetGalleryColumn.Format, AssetGalleryColumns.ForSource(dump));
    }

    /// <summary>
    ///     The Folder column follows the SCOPE: shown while subfolders are included and the scope has a subfolder (the
    ///     root, and a nested folder holding a folder), not in a leaf folder, not before a scope, not with subfolders
    ///     off, and a set already holding it is returned as is. Near misses: the column chosen by the source root
    ///     (shown in the leaf folder, where every row's folder is the same) and a column shown with subfolders off.
    /// </summary>
    [Fact]
    public void ForScope_AddsTheFolderOnlyWhereTheScopeHasASubfolder()
    {
        using var nested = new FakeGameFileSystem(("MUSIC.VOC", 20), (@"MAPS\CITY.MIF", 30), (@"MAPS\OLD\X.MIF", 40));
        var root = AssetTreeBuilder.Build(nested, "nested");
        var maps = root.Children[0];
        var old = maps.Children[0];
        Assert.Equal(@"MAPS\OLD", old.VirtualPath);
        var columns = AssetGalleryColumns.ForSource(root);
        Assert.Equal("name type size", Ids(columns));

        Assert.Equal("name folder type size", Ids(AssetGalleryColumns.ForScope(columns, root, true)));
        Assert.Equal("name folder type size", Ids(AssetGalleryColumns.ForScope(columns, maps, true)));
        Assert.Same(columns, AssetGalleryColumns.ForScope(columns, old, true));
        Assert.Same(columns, AssetGalleryColumns.ForScope(columns, null, true));
        Assert.Same(columns, AssetGalleryColumns.ForScope(columns, root, false));

        IReadOnlyList<AssetGalleryColumn> withFolder =
            [AssetGalleryColumn.Name, AssetGalleryColumn.Folder, AssetGalleryColumn.Type];
        Assert.Same(withFolder, AssetGalleryColumns.ForScope(withFolder, root, true));
    }

    /// <summary>
    ///     The Folder column belongs to the listing, not to a file: no node can fill it, so a source's own set never
    ///     holds it, however deep its files sit. Near miss: CanFill true for a nested file, which would show the
    ///     column with subfolders off.
    /// </summary>
    [Fact]
    public void Folder_IsNeverASourceColumn()
    {
        using var nested = new FakeGameFileSystem((@"MESHES\A\B.NIF", 20), (@"MAPS\CITY.MIF", 30));
        var root = AssetTreeBuilder.Build(nested, "nested");
        var deep = root.Children[1].Children[0].Children[0];
        Assert.Equal(@"MESHES\A\B.NIF", deep.VirtualPath);

        Assert.False(AssetGalleryColumns.CanFill(AssetGalleryColumn.Folder, deep));
        Assert.DoesNotContain(AssetGalleryColumn.Folder, AssetGalleryColumns.Fillable(deep));
        Assert.DoesNotContain(AssetGalleryColumn.Folder, AssetGalleryColumns.ForSource(root));
    }

    /// <summary>Each shown column gets its display slot, every other cell is hidden, and a repeated column is refused.</summary>
    [Fact]
    public void Place_PutsEachShownColumnInItsSlotAndHidesTheRest()
    {
        var placement = AssetGalleryColumns.Place(
            [AssetGalleryColumn.Name, AssetGalleryColumn.Type, AssetGalleryColumn.Size, AssetGalleryColumn.Duration]);

        Assert.Equal(new[] { 0, -1, -1, 1, -1, 2, -1, -1, 3, -1 }, placement);
        Assert.Equal(Enumerable.Range(0, AssetGalleryColumns.All.Count), AssetGalleryColumns.Place(AssetGalleryColumns.All));
        Assert.Throws<ArgumentException>(() => AssetGalleryColumns.Place([AssetGalleryColumn.Name, AssetGalleryColumn.Name]));
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetGalleryColumns.Place([(AssetGalleryColumn)99]));
    }

    /// <summary>
    ///     Every header caption, button name and tooltip the markup binds exists in English, and nothing else sits under
    ///     those prefixes. The live localizer binds EVERY key under a Uid prefix: a <c>.Content</c> key under a button's
    ///     prefix would replace its caption and sort glyph, and a property the element lacks throws as the tab loads.
    /// </summary>
    [Fact]
    public void HeaderResources_ExistAndBindOnlyTheirOwnProperties()
    {
        const string automationName = ".[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name";
        const string toolTip = ".[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip";
        foreach (var column in AssetGalleryColumns.All)
        {
            var header = AssetGalleryColumns.HeaderUid(column);
            var sort = AssetGalleryColumns.SortUid(column);
            AssertCaption(header + ".Text");
            AssertCaption(sort + automationName);
            AssertCaption(sort + toolTip);
            Assert.Equal(HeaderSuffixes, Suffixes(header));
            Assert.Equal(new[] { automationName, toolTip }, Suffixes(sort));
        }

        foreach (var key in new[]
                 {
                     "AssetDetails_SortedAscending", "AssetDetails_SortedDescending", "AssetDetails_NotSorted",
                     AssetGalleryCells.BytesKey, AssetGalleryCells.KilobytesKey, AssetGalleryCells.MegabytesKey,
                     AssetGalleryCells.GigabytesKey, AssetGalleryCells.DimensionsKey
                 })
        {
            AssertCaption(key);
        }
    }

    /// <summary>The columns' identities joined by spaces, for one-line assertions.</summary>
    private static string Ids(IEnumerable<AssetGalleryColumn> columns) => string.Join(' ', columns.Select(AssetGalleryColumns.Id));

    /// <summary>Every resource suffix under one Uid prefix, ordinally sorted.</summary>
    private static string[] Suffixes(string uid) => EnglishResources.All.Keys
        .Where(key => key.StartsWith(uid + ".", StringComparison.Ordinal))
        .Select(key => key[uid.Length..])
        .Order(StringComparer.Ordinal)
        .ToArray();

    /// <summary>A caption exists, is not blank and uses no em or en dash.</summary>
    private static void AssertCaption(string key)
    {
        Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
    }

    /// <summary>Writes a small loose file under the fixture root.</summary>
    private void Write(string relative)
    {
        var path = Path.Combine(_root, relative.Replace('\\', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[4]);
    }
}
