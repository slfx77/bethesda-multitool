using BethesdaMultitool.Core.AssetBrowse;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the gallery's order index (the sort of a large listing, off the UI thread) to the present comparison sort,
///     <see cref="AssetGallerySort.Order{T}" />: for every column and both directions, on generated rows with a seed
///     written here, the index returns exactly the order the comparison sort returns. A hand-made set scores the near
///     misses a rank-based sort gets wrong: equal names in different folders, an unknown value, and a descending
///     sort's tie-break, which stays the name ascending.
/// </summary>
public sealed class AssetGalleryOrderIndexTests
{
    /// <summary>The comparer the near misses' deliberately wrong sorts use for names and folders.</summary>
    private static readonly NaturalStringComparer Natural = NaturalStringComparer.OrdinalIgnoreCase;

    /// <summary>The generator's seed: the rows are the same on every run and every machine.</summary>
    private const int Seed = 20261117;

    /// <summary>Generated rows: enough that every name, caption and folder repeats many times.</summary>
    private const int GeneratedCount = 600;

    /// <summary>Names: digit runs, leading zeros, case variants, repeats, no extension, a trailing dot, null.</summary>
    private static readonly string?[] Names =
    [
        "tex1.dds",
        "TEX1.dds",
        "tex01.dds",
        "tex2.dds",
        "tex10.dds",
        "Tex10.DDS",
        "a.nif",
        "A.NIF",
        "b9z.kf",
        "b10.kf",
        "b10a.kf",
        "noext",
        "dot.",
        "z.tga",
        "Z9.TGA",
        "file007.dds",
        "File07.DDS",
        "a01c.dds",
        "a1b.dds",
        "\u00e9t\u00e9.dds",
        "Ete.dds",
        "ETF.dds",
        "x\u0663.dds",
        "000.nif",
        "0.nif",
        null
    ];

    /// <summary>Type captions: known ones with case variants and digit runs, and unknown ones (empty, null).</summary>
    private static readonly string?[] Types = ["Texture", "texture", "Model", "Sprite 2", "Sprite 10", "", null];

    /// <summary>Source labels: known ones with a case variant, and unknown ones (empty, null).</summary>
    private static readonly string?[] Sources =
        ["Fallout - Textures.ba2", "fallout - textures.BA2", "Data", "Fallout4.esm", "", null];

    /// <summary>Folders: the root (empty), natural digit runs, a case variant and null.</summary>
    private static readonly string?[] Folders =
        ["", @"meshes\a2", @"meshes\a10", @"Meshes\A2", "textures", null];

    /// <summary>Format cells: the census's captions with a case variant, the DDX kinds, and unknown ones (empty, null).</summary>
    private static readonly string?[] Formats =
        ["Console (big-endian)", "console (BIG-endian)", "PlayStation 3", "PC form (little-endian)", "3XDO", "3xdo",
            "3XDR", "", null];

    /// <summary>The Format ascending order of the census listing: 3XDO, 3XDR, the console NIF, the PC NIF, then the unread rows.</summary>
    private static readonly int[] CensusFormatAscending = [3, 2, 0, 1, 4];

    /// <summary>Decoded sizes: three of the same area (width, then height, break the tie) and frame counts.</summary>
    private static readonly AssetImageInfo[] Images =
    [
        new(4, 4, 1),
        new(2, 8, 1),
        new(8, 2, 3),
        new(4, 4, 12),
        new(16, 16, 1)
    ];

    /// <summary>
    ///     Adversarial names: the same number with and without leading zeros and in three cases, a run that decides
    ///     before a letter does (a1b before a01c), and a non-ASCII letter that sorts after every ASCII one.
    /// </summary>
    private static readonly string[] AdversarialNames =
    [
        "file007.dds",
        "file7.dds",
        "File07.DDS",
        "a01c.dds",
        "a1b.dds",
        "\u00e9t\u00e9.dds",
        "Ete.dds",
        "ETF.dds",
        "FILE7.DDS"
    ];

    /// <summary>The adversarial names ascending: the comparer's order, walked by hand.</summary>
    private static readonly int[] AdversarialAscending = [4, 3, 6, 7, 1, 8, 2, 0, 5];

    /// <summary>The adversarial names descending: groups reversed, file7 and FILE7 still in source order.</summary>
    private static readonly int[] AdversarialDescending = [5, 0, 2, 1, 8, 7, 6, 3, 4];

    /// <summary>Near miss: the names in raw ordinal order (case-sensitive, digits as characters).</summary>
    private static readonly int[] AdversarialOrdinal = [7, 6, 8, 2, 3, 4, 0, 1, 5];

    /// <summary>Near miss: the natural keys alone, without the comparer's tie-breaks (ties in source order).</summary>
    private static readonly int[] AdversarialKeysOnly = [4, 3, 6, 7, 0, 1, 2, 8, 5];

    /// <summary>Near miss: the ascending order reversed (the tie between file7 and FILE7 reversed too).</summary>
    private static readonly int[] AdversarialReversed = [5, 0, 2, 8, 1, 7, 6, 3, 4];

    /// <summary>The near-miss rows: b.dds in x, a.dds in y, A.DDS at the root, a.dds in x.</summary>
    private static readonly AssetGalleryRowValues[] NearMissRows =
    [
        Row("b.dds", "x", null),
        Row("a.dds", "y", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
        Row("A.DDS", "", null),
        Row("a.dds", "x", new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc))
    ];

    /// <summary>Name descending: b.dds, then the three equal names in source order.</summary>
    private static readonly int[] NameDescending = [0, 1, 2, 3];

    /// <summary>Near miss: equal names broken by their folder (a rank that took the folder in).</summary>
    private static readonly int[] NameDescendingByFolder = [0, 2, 3, 1];

    /// <summary>Near miss: names ranked case-sensitively (ordinal), so A.DDS is not equal to a.dds.</summary>
    private static readonly int[] NameDescendingOrdinal = [0, 1, 3, 2];

    /// <summary>Near miss: the descending sort also reversing the source-order tie-break.</summary>
    private static readonly int[] NameDescendingReversedTies = [0, 3, 2, 1];

    /// <summary>Size descending (every size equal): the name ascending, then the source order.</summary>
    private static readonly int[] SizeDescending = [1, 2, 3, 0];

    /// <summary>Near miss: the name tie-break taking the sort's direction.</summary>
    private static readonly int[] SizeDescendingDirectedTies = [0, 1, 2, 3];

    /// <summary>Modified ascending: the two known dates, then the unknown ones by name.</summary>
    private static readonly int[] ModifiedAscending = [1, 3, 2, 0];

    /// <summary>Near miss: an unknown date taken as the smallest value.</summary>
    private static readonly int[] ModifiedAscendingUnknownFirst = [2, 0, 1, 3];

    /// <summary>
    ///     Every column, both directions and no sort: the index orders all generated rows exactly as the comparison
    ///     sort does. Catches any key that differs from the comparison (a rank of the wrong text, unknown values placed
    ///     by their rank, a direction applied to the name tie-break, ties not in source order).
    /// </summary>
    [Fact]
    public void Order_IsThePresentOrderForEveryColumnAndDirection()
    {
        var rows = GeneratedRows();
        var all = Enumerable.Range(0, rows.Length).ToList();
        var index = AssetGalleryOrderIndex.Build(rows, TestContext.Current.CancellationToken);

        Assert.Equal(rows.Length, index.Count);
        foreach (var sort in EverySort())
        {
            var present = sort.Order(all, row => rows[row]);
            var ordered = index.Order(sort, all, null, TestContext.Current.CancellationToken);
            Assert.True(present.SequenceEqual(ordered), $"The {sort} order differs from the comparison sort.");
        }
    }

    /// <summary>
    ///     The gallery's case: the index is built from rows that know no decoded size or duration (no tile made yet),
    ///     a request orders only the visible rows (a subset in source order) and passes what the made tiles' loader
    ///     published. The result is the comparison sort of the same rows with the made tiles' values. Catches the
    ///     made tiles' values ignored, applied to the wrong row, or a subset ordered by its listing places.
    /// </summary>
    [Fact]
    public void Order_OfVisibleRowsWithMadeTilesIsThePresentOrder()
    {
        var generated = GeneratedRows();
        var unloaded = generated.Select(row => row with { Image = null, Duration = null }).ToArray();
        var visible = Enumerable.Range(0, unloaded.Length).Where(row => row % 3 != 1).ToList();
        var loaded = visible.Where(row => row % 5 == 0).ToDictionary(row => row,
            row => new AssetGalleryLoadedValues(generated[row].Image, generated[row].Duration));
        var index = AssetGalleryOrderIndex.Build(unloaded, TestContext.Current.CancellationToken);

        Assert.Contains(loaded.Values, values => values.Image is not null);
        foreach (var sort in EverySort())
        {
            var present = sort.Order(visible, row => loaded.TryGetValue(row, out var made)
                ? unloaded[row] with { Image = made.Image, Duration = made.Duration }
                : unloaded[row]);
            var ordered = index.Order(sort, visible, loaded, TestContext.Current.CancellationToken);
            Assert.True(present.SequenceEqual(ordered), $"The {sort} order of the visible rows differs.");
        }
    }

    /// <summary>
    ///     The near misses a rank-based sort gets wrong, on four rows: equal names (one a case variant) in different
    ///     folders keep their source order in a descending name sort; a descending size sort breaks its ties by the
    ///     name ascending; an unknown date sorts last ascending. Each expected order is also the comparison sort's;
    ///     each near miss is computed by a deliberately wrong sort, pinned to the hand walk, and must differ.
    /// </summary>
    [Fact]
    public void Order_KeepsTheTieBreaksARankSortGetsWrong()
    {
        var all = Enumerable.Range(0, NearMissRows.Length).ToList();
        var index = AssetGalleryOrderIndex.Build(NearMissRows, TestContext.Current.CancellationToken);
        var nameDescending = new AssetGallerySort(AssetGalleryColumn.Name, false);
        var sizeDescending = new AssetGallerySort(AssetGalleryColumn.Size, false);
        var modifiedAscending = new AssetGallerySort(AssetGalleryColumn.Modified, true);

        var byName = index.Order(nameDescending, all, null, TestContext.Current.CancellationToken);
        Assert.Equal(NameDescending, byName);
        Assert.Equal(NameDescending, nameDescending.Order(all, row => NearMissRows[row]));
        // Each near miss is computed by a deliberately wrong sort; it must be the order the walk says, and differ.
        var byFolder = all.OrderByDescending(row => NearMissRows[row].Name, Natural)
            .ThenBy(row => NearMissRows[row].FolderText, Natural).ToArray();
        var ordinal = all.OrderByDescending(row => NearMissRows[row].Name, StringComparer.Ordinal).ToArray();
        var reversedTies = all.OrderByDescending(row => NearMissRows[row].Name, Natural)
            .ThenByDescending(row => row).ToArray();
        Assert.Equal(NameDescendingByFolder, byFolder);
        Assert.Equal(NameDescendingOrdinal, ordinal);
        Assert.Equal(NameDescendingReversedTies, reversedTies);
        Assert.NotEqual(byFolder, byName);
        Assert.NotEqual(ordinal, byName);
        Assert.NotEqual(reversedTies, byName);

        var bySize = index.Order(sizeDescending, all, null, TestContext.Current.CancellationToken);
        Assert.Equal(SizeDescending, bySize);
        Assert.Equal(SizeDescending, sizeDescending.Order(all, row => NearMissRows[row]));
        var directedTies = all.OrderByDescending(row => NearMissRows[row].Size)
            .ThenByDescending(row => NearMissRows[row].Name, Natural).ToArray();
        Assert.Equal(SizeDescendingDirectedTies, directedTies);
        Assert.NotEqual(directedTies, bySize);

        var byDate = index.Order(modifiedAscending, all, null, TestContext.Current.CancellationToken);
        Assert.Equal(ModifiedAscending, byDate);
        Assert.Equal(ModifiedAscending, modifiedAscending.Order(all, row => NearMissRows[row]));
        var unknownFirst = all.OrderBy(row => NearMissRows[row].ModifiedUtc ?? DateTime.MinValue)
            .ThenBy(row => NearMissRows[row].Name, Natural).ToArray();
        Assert.Equal(ModifiedAscendingUnknownFirst, unknownFirst);
        Assert.NotEqual(unknownFirst, byDate);
    }

    /// <summary>
    ///     Adversarial names (leading zeros, three cases of one name, a digit run that decides before a letter, a
    ///     non-ASCII letter) in both Name directions: the index gives the comparison sort's order, which the hand walk
    ///     pins. Near misses, each computed here by a deliberately wrong sort: raw ordinal names; the natural keys
    ///     without the comparer's tie-breaks (file007, file7, File07 and FILE7 have one key); the ascending order
    ///     reversed for descending (it reverses the tie between file7 and FILE7, which must stay in source order).
    /// </summary>
    [Fact]
    public void Order_KeepsTheComparerOrderForAdversarialNames()
    {
        var rows = AdversarialNames.Select(name => Row(name, "", null)).ToArray();
        var all = Enumerable.Range(0, rows.Length).ToList();
        var index = AssetGalleryOrderIndex.Build(rows, TestContext.Current.CancellationToken);
        var ascending = new AssetGallerySort(AssetGalleryColumn.Name, true);
        var descending = new AssetGallerySort(AssetGalleryColumn.Name, false);

        var up = index.Order(ascending, all, null, TestContext.Current.CancellationToken);
        var down = index.Order(descending, all, null, TestContext.Current.CancellationToken);
        Assert.Equal(AdversarialAscending, up);
        Assert.Equal(AdversarialDescending, down);
        Assert.Equal(AdversarialAscending, ascending.Order(all, row => rows[row]));
        Assert.Equal(AdversarialDescending, descending.Order(all, row => rows[row]));

        var ordinal = all.OrderBy(row => AdversarialNames[row], StringComparer.Ordinal).ToArray();
        var keysOnly = all.OrderBy(row => NaturalKey.Of(AdversarialNames[row]), StringComparer.Ordinal).ToArray();
        var reversed = Enumerable.Reverse(up).ToArray();
        Assert.Equal(AdversarialOrdinal, ordinal);
        Assert.Equal(AdversarialKeysOnly, keysOnly);
        Assert.Equal(AdversarialReversed, reversed);
        Assert.NotEqual(ordinal, up);
        Assert.NotEqual(keysOnly, up);
        Assert.NotEqual(reversed, down);
    }

    /// <summary>
    ///     The gallery's own index (<see cref="AssetGalleryOrderIndex.ForNodes" />) orders a listing of nodes as the
    ///     comparison sort orders what a new tile of each node reports. Catches a caption read from another kind or a
    ///     folder or source taken from the wrong node.
    /// </summary>
    [Fact]
    public void ForNodes_OrdersAListingAsTheUnloadedValuesSort()
    {
        var root = new AssetNode("Data", "", AssetNodeKind.Folder, 0);
        var meshes = new AssetNode("meshes", "meshes", AssetNodeKind.Folder, 0);
        var textures = new AssetNode("textures", "textures", AssetNodeKind.Folder, 0);
        root.AddChild(meshes);
        root.AddChild(textures);
        var stamp = new DateTime(2025, 3, 4, 0, 0, 0, DateTimeKind.Utc);
        AssetNode[] listing =
        [
            new("Fallout4.esm", "Fallout4.esm", AssetNodeKind.Plugin, 300, @"C:\Data", stamp),
            new("Fallout4 - Meshes.ba2", "Fallout4 - Meshes.ba2", AssetNodeKind.Archive, 900, @"C:\Data", stamp),
            new("chair10.nif", @"meshes\chair10.nif", AssetNodeKind.Model, 40, @"C:\Data\Fallout4 - Meshes.ba2"),
            new("Chair2.NIF", @"meshes\Chair2.NIF", AssetNodeKind.Model, 40, @"C:\Data\Fallout4 - Meshes.ba2"),
            new("chair2.dds", @"textures\chair2.dds", AssetNodeKind.Texture, 40, @"C:\Data", stamp.AddDays(1)),
            new("wall.dds", @"textures\wall.dds", AssetNodeKind.Texture, 12, @"C:\Data\Fallout4 - Textures1.ba2")
        ];
        root.AddChild(listing[0]);
        root.AddChild(listing[1]);
        meshes.AddChild(listing[2]);
        meshes.AddChild(listing[3]);
        textures.AddChild(listing[4]);
        textures.AddChild(listing[5]);
        var captions = Enum.GetValues<AssetNodeKind>().ToDictionary(kind => kind, kind => kind.ToString());
        var unloaded = new AssetGalleryUnloadedValues(kind => kind.ToString());
        var index = AssetGalleryOrderIndex.ForNodes(listing, captions, TestContext.Current.CancellationToken);
        var all = Enumerable.Range(0, listing.Length).ToList();

        foreach (var sort in EverySort())
        {
            var present = sort.Order(listing, unloaded.For);
            var ordered = index.Order(sort, all, null, TestContext.Current.CancellationToken)
                .Select(row => listing[row]);
            Assert.True(present.SequenceEqual(ordered), $"The {sort} order of the nodes differs.");
        }
    }

    /// <summary>
    ///     The census's Format texts reach the index through ForNodes' lookup, which the unloaded values read too: every
    ///     sort orders the listing as the comparison sort of the same values, and the Format sort is the hand walk's (the
    ///     DDX kinds, then the models' captions, the unread rows last). Near miss: the lookup left out of the index, which
    ///     leaves every Format cell empty and the listing in name order.
    /// </summary>
    [Fact]
    public void ForNodes_RanksTheCensusFormatTexts()
    {
        AssetNode[] listing =
        [
            new("rock.nif", @"meshes\rock.nif", AssetNodeKind.Model, 40),
            new("chair.nif", @"meshes\chair.nif", AssetNodeKind.Model, 40),
            new("wall.ddx", @"textures\wall.ddx", AssetNodeKind.Texture, 40),
            new("floor.ddx", @"textures\floor.ddx", AssetNodeKind.Texture, 40),
            new("broken.nif", @"meshes\broken.nif", AssetNodeKind.Model, 40)
        ];
        var texts = new Dictionary<AssetNode, string>(ReferenceEqualityComparer.Instance)
        {
            [listing[0]] = "Console (big-endian)",
            [listing[1]] = "PC form (little-endian)",
            [listing[2]] = "3XDR",
            [listing[3]] = "3XDO"
        };
        Func<AssetNode, string> formatText = node => texts.TryGetValue(node, out var text) ? text : string.Empty;
        var captions = Enum.GetValues<AssetNodeKind>().ToDictionary(kind => kind, kind => kind.ToString());
        var unloaded = new AssetGalleryUnloadedValues(kind => kind.ToString(), formatText);
        var index = AssetGalleryOrderIndex.ForNodes(listing, captions, TestContext.Current.CancellationToken, formatText);
        var all = Enumerable.Range(0, listing.Length).ToList();

        foreach (var sort in EverySort())
        {
            var present = sort.Order(listing, unloaded.For);
            var ordered = index.Order(sort, all, null, TestContext.Current.CancellationToken)
                .Select(row => listing[row]);
            Assert.True(present.SequenceEqual(ordered), $"The {sort} order of the census listing differs.");
        }

        var format = new AssetGallerySort(AssetGalleryColumn.Format, true);
        Assert.Equal(CensusFormatAscending, index.Order(format, all, null, TestContext.Current.CancellationToken));
        var withoutLookup = AssetGalleryOrderIndex.ForNodes(listing, captions, TestContext.Current.CancellationToken);
        Assert.NotEqual(CensusFormatAscending,
            withoutLookup.Order(format, all, null, TestContext.Current.CancellationToken));
    }

    /// <summary>A cancelled token stops the build and a sorted order, with the token's exception.</summary>
    [Fact]
    public void BuildAndOrder_StopOnTheToken()
    {
        var rows = GeneratedRows();
        var all = Enumerable.Range(0, rows.Length).ToList();
        var index = AssetGalleryOrderIndex.Build(rows, TestContext.Current.CancellationToken);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => AssetGalleryOrderIndex.Build(rows, cancellation.Token));
        Assert.ThrowsAny<OperationCanceledException>(() =>
            index.Order(new AssetGallerySort(AssetGalleryColumn.Type, true), all, null, cancellation.Token));
    }

    /// <summary>No sort, then every column in both directions.</summary>
    /// <returns>The sorts.</returns>
    private static List<AssetGallerySort> EverySort()
    {
        List<AssetGallerySort> sorts = [AssetGallerySort.None];
        foreach (var column in AssetGalleryColumns.All)
        {
            sorts.Add(new AssetGallerySort(column, true));
            sorts.Add(new AssetGallerySort(column, false));
        }

        return sorts;
    }

    /// <summary>The generated rows: every value drawn from the pools above, each unknown some of the time.</summary>
    /// <returns>The rows, the same on every run.</returns>
    private static AssetGalleryRowValues[] GeneratedRows()
    {
        var random = new Random(Seed);
        var epoch = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var rows = new AssetGalleryRowValues[GeneratedCount];
        for (var row = 0; row < rows.Length; row++)
        {
            var name = Names[random.Next(Names.Length)];
            var type = Types[random.Next(Types.Length)];
            var size = random.Next(0, 6) * 512L;
            DateTime? modified = random.Next(4) == 0 ? null : epoch.AddDays(random.Next(0, 5));
            var image = random.Next(3) == 0 ? null : Images[random.Next(Images.Length)];
            TimeSpan? duration = random.Next(3) == 0 ? null : TimeSpan.FromSeconds(random.Next(0, 4));
            var source = Sources[random.Next(Sources.Length)];
            var folder = Folders[random.Next(Folders.Length)];
            var format = Formats[random.Next(Formats.Length)];
            rows[row] = new AssetGalleryRowValues(name!, type!, size, modified, image, duration, source!, folder!,
                format!);
        }

        return rows;
    }

    /// <summary>One near-miss row: size 5, a texture caption, a source label, the name, folder and date.</summary>
    private static AssetGalleryRowValues Row(string name, string folder, DateTime? modified) =>
        new(name, "Texture", 5, modified, null, null, "Data", folder);
}
