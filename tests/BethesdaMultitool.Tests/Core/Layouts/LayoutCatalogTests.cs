using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Layouts;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Layouts;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Layouts;

/// <summary>
///     What the Layouts tab is built from (LayoutCatalog): which sources offer a layout, the list and its order, the
///     search, the entry a record opens, the row's name, and the route from an entry to the provider that opens it.
///     Synthetic records only; no game file is read.
/// </summary>
public sealed class LayoutCatalogTests
{
    /// <summary>
    ///     A Daggerfall source with a book record offers layouts: one entry named by the book's title, with its editor
    ///     ID beside it and the record's FormID (domain 0x13, book 103).
    ///     Near miss: a provider that lists nothing hides the tab from the one game that has books.
    /// </summary>
    [Fact]
    public void A_daggerfall_source_with_a_book_offers_layouts()
    {
        var catalog = DaggerfallBookLayouts.CreateCatalog(Daggerfall(Book(103, "King Edward, Part IV")));

        Assert.Equal(new LayoutEntry("daggerfall-book", "13000067", "King Edward, Part IV", "BOK00103", "13000067"),
            Assert.Single(catalog.Entries));
    }

    /// <summary>
    ///     A Daggerfall source whose records hold no book offers none: a text record in the book domain, a record
    ///     typed DBOK outside the book domain, and a book number past the five digits a BOK file name holds.
    ///     Near miss: a provider that lists by record type alone, or by domain alone, shows the tab with rows that
    ///     open no book.
    /// </summary>
    [Fact]
    public void A_daggerfall_source_without_books_offers_none()
    {
        var book = Book(103, "King Edward, Part IV");
        var catalog = DaggerfallBookLayouts.CreateCatalog(Daggerfall(
            book with { RecordType = "DTXT" },
            book with { FormId = 103 },
            book with { FormId = ClassicFormIdScheme.Compose(DaggerfallRecordSource.BookDomain, 100000) }));

        Assert.Empty(catalog.Entries);
    }

    /// <summary>
    ///     Another game's records offer none, even when they hold a record typed and numbered as a Daggerfall book.
    ///     Near miss: a provider that never asks which game the records are shows the tab for Arena or a plugin.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Arena)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Unknown)]
    public void Another_games_records_offer_none(BethesdaGame game)
    {
        var records = new RecordCollection { Game = game, GenericRecords = [Book(103, "King Edward, Part IV")] };

        Assert.Empty(DaggerfallBookLayouts.CreateCatalog(records).Entries);
    }

    /// <summary>
    ///     No loaded records are the empty catalog: nothing offered, nothing found.
    ///     Near miss: a catalog that throws on null breaks every reset of the tab.
    /// </summary>
    [Fact]
    public void No_records_offer_none()
    {
        var catalog = DaggerfallBookLayouts.CreateCatalog(null);

        Assert.Same(LayoutCatalog.Empty, catalog);
        Assert.Empty(catalog.Entries);
        Assert.Null(catalog.FindForRecord("13000067"));
    }

    /// <summary>
    ///     The list is by title ignoring case, equal titles by FormID; a book without a title is listed under its
    ///     editor ID and shows no second text.
    ///     Near miss: a case-sensitive order puts "an Overview" last; record order puts book 3 first; a book without a
    ///     title listed with an empty first text is a blank row.
    /// </summary>
    [Fact]
    public void The_list_is_by_title_then_by_record()
    {
        var catalog = Shelf();

        Assert.Equal(
            new[]
            {
                new LayoutEntry("daggerfall-book", "13000002", "A Tale", "BOK00002", "13000002"),
                new LayoutEntry("daggerfall-book", "13000007", "A Tale", "BOK00007", "13000007"),
                new LayoutEntry("daggerfall-book", "13000003", "an Overview", "BOK00003", "13000003"),
                new LayoutEntry("daggerfall-book", "13000009", "BOK00009", null, "13000009"),
                new LayoutEntry("daggerfall-book", "13000001", "Brief History of the Empire", "BOK00001", "13000001")
            },
            catalog.Entries);
    }

    /// <summary>
    ///     The search finds a text in the title or in the second text, ignoring case and the spaces around the query,
    ///     and keeps the list's order.
    ///     Near miss: a case-sensitive search finds nothing for "tale"; a search of the title alone finds no book by
    ///     its file name; an untrimmed query finds nothing for a name typed with a trailing space.
    /// </summary>
    [Fact]
    public void The_search_reads_both_texts_of_a_row()
    {
        var catalog = Shelf();

        Assert.Equal(new[] { "13000002", "13000007" }, catalog.Search("tale").Select(entry => entry.RecordId));
        Assert.Equal(new[] { "13000007" }, catalog.Search("  bok00007 ").Select(entry => entry.RecordId));
        Assert.Equal(catalog.Entries, catalog.Search("BOK0000"));
        Assert.Empty(catalog.Search("Barenziah"));
    }

    /// <summary>
    ///     A blank search shows the whole list.
    ///     Near miss: a search that treats spaces as a text to find empties the list when the box holds one space.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_search_is_the_whole_list(string? query)
    {
        var catalog = Shelf();

        Assert.Same(catalog.Entries, catalog.Search(query));
    }

    /// <summary>
    ///     A record opens the entry with its FormID; a record without a layout opens none (the Records button shows
    ///     for the first and hides for the second).
    ///     Near miss: a lookup by list position returns a neighbor's book; one that ignores the domain byte finds
    ///     book 7 for any record numbered 7.
    /// </summary>
    [Fact]
    public void A_record_finds_its_own_entry()
    {
        var catalog = Shelf();

        Assert.Equal(new LayoutEntry("daggerfall-book", "13000007", "A Tale", "BOK00007", "13000007"), catalog.FindForRecord("13000007"));
        Assert.Null(catalog.FindForRecord("13000008"));
        Assert.Null(catalog.FindForRecord("00000007"));
    }

    /// <summary>
    ///     A row is named by the texts it shows, in their order; a row with one text by that text.
    ///     Near miss: the record's generated ToString names every row "LayoutEntry { Kind = daggerfall-book, ...".
    /// </summary>
    [Fact]
    public void A_row_is_named_by_what_it_shows()
    {
        Assert.Equal("King Edward, Part IV, BOK00103",
            new LayoutEntry("daggerfall-book", "13000067", "King Edward, Part IV", "BOK00103", "13000067").ToString());
        Assert.Equal("BOK00009", new LayoutEntry("daggerfall-book", "13000009", "BOK00009", null, "13000009").ToString());
    }

    /// <summary>
    ///     Opening a book reads the file its record number names, BOOKS\BOK00103.TXT, first; a source without it
    ///     fails with that path.
    ///     Near miss: a provider that builds the path from the editor ID or the title asks for "../unrelated".
    /// </summary>
    [Fact]
    public async Task Opening_a_book_reads_the_file_its_number_names()
    {
        var files = new MissingFiles();
        await using var source = new BethesdaBrowseSource(
            new AssetBrowseSession(files, "fixture", "fixture", sniffContent: false));
        var catalog = DaggerfallBookLayouts.CreateCatalog(Daggerfall(Book(103, "King Edward, Part IV", "../unrelated")));

        var error = Assert.Throws<InvalidDataException>(() =>
            catalog.Open(Assert.Single(catalog.Entries), source, CancellationToken.None));

        Assert.Contains(@"BOOKS\BOK00103.TXT", error.Message, StringComparison.Ordinal);
        Assert.Equal(new[] { @"BOOKS\BOK00103.TXT" }, files.Asked);
    }

    /// <summary>
    ///     A second provider's entries are listed beside the books and opened by that provider; an entry the catalog
    ///     never listed is refused.
    ///     Near miss: a catalog that opens every entry as a book fails here on the missing book file; one that asks
    ///     the first provider only never reaches the second kind.
    /// </summary>
    [Fact]
    public async Task A_second_kind_is_listed_and_opened_by_its_own_provider()
    {
        var files = new MissingFiles();
        await using var source = new BethesdaBrowseSource(
            new AssetBrowseSession(files, "fixture", "fixture", sniffContent: false));
        var notes = new NoteProvider();
        var catalog = new LayoutCatalog([new DaggerfallBookLayouts(Daggerfall(Book(103, "King Edward, Part IV"))), notes]);

        Assert.Equal(new[] { "Holotape", "King Edward, Part IV" }, catalog.Entries.Select(entry => entry.Title));

        var document = catalog.Open(catalog.Entries[0], source, CancellationToken.None);

        Assert.Equal(1, document.PageCount);
        Assert.Equal(new[] { "Holotape" }, notes.Opened);
        Assert.Empty(files.Asked);
        Assert.Throws<ArgumentException>(() =>
            catalog.Open(new LayoutEntry("test-note", "00009999", "Unlisted"), source, CancellationToken.None));
        Assert.Throws<ArgumentException>(() =>
            LayoutCatalog.Empty.Open(catalog.Entries[0], source, CancellationToken.None));
    }

    private static LayoutCatalog Shelf() => DaggerfallBookLayouts.CreateCatalog(Daggerfall(
        Book(3, "an Overview"),
        Book(1, "Brief History of the Empire"),
        Book(7, "A Tale"),
        Book(2, "A Tale"),
        Book(9, null)));

    private static RecordCollection Daggerfall(params GenericEsmRecord[] records) =>
        new() { Game = BethesdaGame.Daggerfall, GenericRecords = [.. records] };

    private static GenericEsmRecord Book(uint number, string? title, string? editorId = null) => new()
    {
        RecordType = DaggerfallRecordSource.BookRecordType,
        FormId = ClassicFormIdScheme.Compose(DaggerfallRecordSource.BookDomain, number),
        EditorId = editorId ?? "BOK" + number.ToString("D5", CultureInfo.InvariantCulture),
        FullName = title
    };

    /// <summary>A second kind: one entry, one page, and a record of what it was asked to open.</summary>
    private sealed class NoteProvider : ILayoutProvider
    {
        public List<string> Opened { get; } = [];

        /// <inheritdoc />
        public string Kind => "test-note";

        /// <inheritdoc />
        public IReadOnlyList<LayoutEntry> Entries { get; } =
            [new LayoutEntry("test-note", "00001234", "Holotape", "Note01")];

        /// <inheritdoc />
        public ILayoutDocument Open(LayoutEntry entry, IAssetSource source,
            CancellationToken token)
        {
            Opened.Add(entry.Title);
            return new OnePage();
        }
    }

    private sealed class OnePage : ILayoutDocument
    {
        /// <inheritdoc />
        public int PageCount => 1;

        /// <inheritdoc />
        public int Width => 2;

        /// <inheritdoc />
        public int Height => 1;

        /// <inheritdoc />
        public byte[] Draw(int pageIndex, CancellationToken cancellationToken) => new byte[8];
    }

    /// <summary>A source that holds no file and notes each full read it is asked for.</summary>
    private sealed class MissingFiles : IGameFileSystem
    {
        public List<string> Asked { get; } = [];

        /// <inheritdoc />
        public string Label => "fixture";

        /// <inheritdoc />
        public bool Exists(string path) => false;

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) => null;

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path)
        {
            Asked.Add(path);
            return null;
        }

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            Asked.Add(path);
            return null;
        }

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => [];

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) => new([], false);

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
