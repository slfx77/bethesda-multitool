using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.JavaClass.JavaClassBytes;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The selection of Dawnstar's map names among an install's class files (DAWN-NAMES design 7.5): <c>Select</c> over
///     class bytes in memory and <c>Find</c> over a mounted layer. Every expected text is a refusal of the design's table
///     9.3, written out here, with the expected count 3 or 37.
/// </summary>
public sealed class TravelsMapNameLiteralTests
{
    private static readonly string[] Abc = ["A", "B", "C"];

    /// <summary>The synthetic installs' placeholder class, two bytes.</summary>
    private static readonly byte[] Placeholder = [0x50, 0x48];

    /// <summary>The 37 names of the retail list (DAWN-NAMES design 2.1), used here as plain test text.</summary>
    private static readonly string[] ThirtySeven =
    [
        "Dawnstar", "North Creek", "North Creek 2", "North Creek 3", "Ice Spike", "Ice Spike 2", "Ice Spike 3",
        "Blind Fjord", "Blind Fjord 2", "Blind Fjord 3", "Slipneck Fjord", "Slipneck Fjord 2", "Slipneck Fjord 3",
        "Troll Pace", "Troll Pace 2", "Troll Pace 3", "Ice Tribe Haven", "Ice Tribe Haven 2", "Ice Tribe Haven 3",
        "Dawnstar Run", "Dawnstar Run 2", "Dawnstar Run 3", "Massacre Caves", "Massacre Caves 2", "Massacre Caves 3",
        "Frostheim", "Frostheim 2", "Frostheim 3", "Glacier Run", "Glacier Run 2", "Glacier Run 3", "Troll Hole",
        "Troll Hole 2", "Troll Hole 3", "Ice Council", "Ice Council 2", "Ice Council 3"
    ];

    /// <summary>S1: one class, one stored list of 3: its path and names, nothing refused.</summary>
    [Fact]
    public void Select_TakesTheOneList()
    {
        List<(string Path, byte[]? Bytes)> classes = [("T.class", Base())];

        var result = TravelsMapNameLiteral.Select(classes, 3, TestContext.Current.CancellationToken);

        Assert.Equal("T.class", result.ClassPath);
        Assert.Equal<string>(Abc, result.Names);
        Assert.Null(result.Refusal);
        Assert.Empty(result.UnreadableClasses);
    }

    /// <summary>S2: two classes, each with its own stored list of 3 (U.class is the base renamed U): none is taken.</summary>
    [Fact]
    public void Select_RefusesTwoLists()
    {
        List<(string Path, byte[]? Bytes)> classes = [("T.class", Base()), ("U.class", Patch(Base(), 13, "55"))];

        var result = TravelsMapNameLiteral.Select(classes, 3, TestContext.Current.CancellationToken);

        Assert.Null(result.ClassPath);
        Assert.Empty(result.Names);
        Assert.Equal("2 lists of 3 names are held by the MIDlet's classes, in T.class and U.class, so none was taken",
            result.Refusal);
    }

    /// <summary>
    ///     S9 (added by the review): ONE class holding two stored lists of 3 (the fixture's <c>TwoListsCodeHex</c>, anchors
    ///     1 and 23, both into T.n): two candidates, one path after the distinct step, so none is taken. Control:
    ///     a selection that takes one literal per class takes { "A", "B", "C" }.
    /// </summary>
    [Fact]
    public void Select_RefusesTwoListsInOneClass()
    {
        List<(string Path, byte[]? Bytes)> classes = [("T.class", WithCode(TwoListsCodeHex))];

        var result = TravelsMapNameLiteral.Select(classes, 3, TestContext.Current.CancellationToken);

        Assert.Null(result.ClassPath);
        Assert.Empty(result.Names);
        Assert.Equal("2 lists of 3 names are held by the MIDlet's classes, in T.class, so none was taken",
            result.Refusal);
        Assert.Empty(result.UnreadableClasses);
    }

    /// <summary>
    ///     S10 (added by the review), the bytes of V12b: the one list of 3 is stored into java/lang/Object.n (Fieldref #10's
    ///     class patched to #4 at bytes 93 and 94), a String[] field of another class, so it is no candidate. Control: a
    ///     selection that checks only the descriptor takes { "A", "B", "C" }.
    /// </summary>
    [Fact]
    public void Select_IgnoresAListStoredInAnotherClass()
    {
        List<(string Path, byte[]? Bytes)> classes = [("T.class", Patch(Base(), 93, "00 04"))];

        var result = TravelsMapNameLiteral.Select(classes, 3, TestContext.Current.CancellationToken);

        Assert.Equal("no class file of the MIDlet holds a list of 3 names", result.Refusal);
        Assert.Null(result.ClassPath);
        Assert.Empty(result.UnreadableClasses);
    }

    /// <summary>
    ///     S11 (added by the review), the bytes of V26 (the fixture's <c>TwoInitializers</c>): a class with two
    ///     <c>&lt;clinit&gt;()V</c> methods does not read, so it is listed with its reason and no list is taken. Control: a
    ///     walk over both initializers gives two lists of 3 and the R2 refusal instead.
    /// </summary>
    [Fact]
    public void Select_ListsAClassWithTwoInitializersAsNotRead()
    {
        List<(string Path, byte[]? Bytes)> classes = [("T.class", TwoInitializers())];

        var result = TravelsMapNameLiteral.Select(classes, 3, TestContext.Current.CancellationToken);

        Assert.Equal("no class file of the MIDlet holds a list of 3 names; T.class does not read as a class file",
            result.Refusal);
        var unread = Assert.Single(result.UnreadableClasses);
        Assert.Equal("T.class", unread.Path);
        Assert.Equal("methods 0 and 1 are both the class initializer <clinit>()V, which a Java virtual machine rejects",
            unread.Reason);
    }

    /// <summary>S3: the synthetic installs' 2-byte placeholder: no list, and the class named as not read with its reason.</summary>
    [Fact]
    public void Select_NamesAClassThatDoesNotRead()
    {
        List<(string Path, byte[]? Bytes)> classes = [("ESGame.class", Placeholder)];

        var result = TravelsMapNameLiteral.Select(classes, 37, TestContext.Current.CancellationToken);

        Assert.Equal(
            "no class file of the MIDlet holds a list of 37 names; ESGame.class does not read as a class file",
            result.Refusal);
        var unread = Assert.Single(result.UnreadableClasses);
        Assert.Equal("ESGame.class", unread.Path);
        Assert.Contains("shorter than a class file's 10-byte header", unread.Reason, StringComparison.Ordinal);
    }

    /// <summary>S4 and S5: a list of another length, and a list that is not stored, are no candidates.</summary>
    /// <param name="caseId">S4 (3 entries, 37 expected) or S5 (popped, 3 expected).</param>
    /// <param name="expectedCount">The count searched for.</param>
    /// <param name="refusal">The whole refusal.</param>
    [Theory]
    [InlineData("S4", 37, "no class file of the MIDlet holds a list of 37 names")]
    [InlineData("S5", 3, "no class file of the MIDlet holds a list of 3 names")]
    public void Select_IgnoresListsThatAreNoCandidates(string caseId, int expectedCount, string refusal)
    {
        var bytes = caseId == "S4"
            ? Base()
            : WithCode("06 BD 00 06 59 03 12 0E 53 59 04 12 0F 53 59 05 12 10 53 57 00 00 B1");
        List<(string Path, byte[]? Bytes)> classes = [("T.class", bytes)];

        var result = TravelsMapNameLiteral.Select(classes, expectedCount, TestContext.Current.CancellationToken);

        Assert.Equal(refusal, result.Refusal);
        Assert.Null(result.ClassPath);
        Assert.Empty(result.UnreadableClasses);
    }

    /// <summary>S6: the one list holds U+0000 (<c>C0 80</c>) in its first entry: refused as a control character.</summary>
    [Fact]
    public void Select_RefusesAControlCharacter()
    {
        List<(string Path, byte[]? Bytes)> classes = [("T.class", Splice(Base(), 97, 4, "01 00 02 C0 80"))];

        var result = TravelsMapNameLiteral.Select(classes, 3, TestContext.Current.CancellationToken);

        Assert.Equal("the list of 3 names in T.class holds a control character in name 1", result.Refusal);
        Assert.Null(result.ClassPath);
    }

    /// <summary>
    ///     S7: a class that does not parse and one that could not be read beside the one list: the list is taken (exactly
    ///     one among the classes that read), and both others are named with their reasons.
    /// </summary>
    [Fact]
    public void Select_TakesTheListBesideClassesThatDoNotRead()
    {
        List<(string Path, byte[]? Bytes)> classes = [("a.class", new byte[1]), ("b.class", null), ("T.class", Base())];

        var result = TravelsMapNameLiteral.Select(classes, 3, TestContext.Current.CancellationToken);

        Assert.Equal("T.class", result.ClassPath);
        Assert.Equal<string>(Abc, result.Names);
        Assert.Null(result.Refusal);
        Assert.Equal(2, result.UnreadableClasses.Length);
        Assert.Equal("a.class", result.UnreadableClasses[0].Path);
        Assert.Equal("b.class", result.UnreadableClasses[1].Path);
        Assert.Equal("not readable, or larger than 1 MiB", result.UnreadableClasses[1].Reason);
    }

    /// <summary>S8: four classes that do not read: the first three are named and the rest counted.</summary>
    [Fact]
    public void Select_CountsTheUnreadClassesPastThree()
    {
        List<(string Path, byte[]? Bytes)> classes =
            [("a.class", new byte[1]), ("b.class", new byte[1]), ("c.class", new byte[1]), ("d.class", new byte[1])];

        var result = TravelsMapNameLiteral.Select(classes, 3, TestContext.Current.CancellationToken);

        Assert.Equal(
            "no class file of the MIDlet holds a list of 3 names; a.class, b.class, c.class and 1 more do not read as " +
            "class files", result.Refusal);
        Assert.Equal(4, result.UnreadableClasses.Length);
    }

    /// <summary>
    ///     F1: over a mounted layer, only the <c>.class</c> files are searched, in a subfolder too (the layer writes its
    ///     separator as a backslash); the class's 37 entries are the names. The class is named T, not the retail i, so a
    ///     search keyed on the class name would find nothing.
    /// </summary>
    [Fact]
    public void Find_SearchesTheClassFilesOfTheMount()
    {
        using var layer = new MemoryGameFileSystem("install",
            ("META-INF/MANIFEST.MF", Placeholder),
            ("sub/T.class", StringArrayClass("T", "n", ThirtySeven)),
            ("geomin.dat", Placeholder));

        var result = TravelsMapNameLiteral.Find(layer, 37, TestContext.Current.CancellationToken);

        Assert.Equal("sub\\T.class", result.ClassPath);
        Assert.Equal<string>(ThirtySeven, result.Names);
        Assert.Null(result.Refusal);
    }

    /// <summary>F2: a class one byte over 1 MiB is not handed over by the bounded read, so it is named as not read.</summary>
    [Fact]
    public void Find_NamesAClassOverTheReadLimit()
    {
        using var layer = new MemoryGameFileSystem("install", ("big.class", new byte[1_048_577]));

        var result = TravelsMapNameLiteral.Find(layer, 37, TestContext.Current.CancellationToken);

        Assert.Equal(
            "no class file of the MIDlet holds a list of 37 names; big.class does not read as a class file",
            result.Refusal);
        Assert.Equal("not readable, or larger than 1 MiB", Assert.Single(result.UnreadableClasses).Reason);
    }

    /// <summary>F3: an install with no class file at all.</summary>
    [Fact]
    public void Find_OverAnInstallWithoutClasses_FindsNoList()
    {
        using var layer = new MemoryGameFileSystem("install");

        var result = TravelsMapNameLiteral.Find(layer, 37, TestContext.Current.CancellationToken);

        Assert.Equal("no class file of the MIDlet holds a list of 37 names", result.Refusal);
        Assert.Empty(result.UnreadableClasses);
    }

    /// <summary>F4: a canceled token stops the search before a class is read.</summary>
    [Fact]
    public void Find_Canceled_Throws()
    {
        using var layer = new MemoryGameFileSystem("install", ("sub/T.class", StringArrayClass("T", "n", ThirtySeven)));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => TravelsMapNameLiteral.Find(layer, 37, cancellation.Token));
        Assert.Equal(0, layer.Reads);
    }

    /// <summary>F5a and F5b: a listing that throws an access or an I/O error is a refusal, not an exception.</summary>
    /// <param name="io">An I/O error, else an access error.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Find_OverAnInstallThatCannotBeListed_Refuses(bool io)
    {
        Exception error = io ? new IOException("gone") : new UnauthorizedAccessException("denied");
        using var layer = new UnlistableFileSystem(error);

        var result = TravelsMapNameLiteral.Find(layer, 37, TestContext.Current.CancellationToken);

        Assert.Equal("the install's files could not be listed, so its classes were not searched", result.Refusal);
        Assert.Null(result.ClassPath);
        Assert.Empty(result.UnreadableClasses);
    }

    /// <summary>F6: 10,001 listed files: the page is truncated, so no class is searched.</summary>
    [Fact]
    public void Find_OverTooManyFiles_Refuses()
    {
        var files = Enumerable.Range(0, 10_001)
            .Select(static i => (string.Create(CultureInfo.InvariantCulture, $"f{i:D5}.bin"), new byte[1]))
            .ToArray();
        using var layer = new MemoryGameFileSystem("install", files);

        var result = TravelsMapNameLiteral.Find(layer, 37, TestContext.Current.CancellationToken);

        Assert.Equal("the install lists more than 10,000 files, so its classes were not searched", result.Refusal);
        Assert.Equal(0, layer.Reads);
    }

    /// <summary>F6b: exactly 10,000 listed files are listed whole, so the search runs (the bound is "more than").</summary>
    [Fact]
    public void Find_OverTenThousandFiles_SearchesThem()
    {
        var files = Enumerable.Range(0, 10_000)
            .Select(static i => (string.Create(CultureInfo.InvariantCulture, $"f{i:D5}.bin"), new byte[1]))
            .ToArray();
        using var layer = new MemoryGameFileSystem("install", files);

        var result = TravelsMapNameLiteral.Find(layer, 37, TestContext.Current.CancellationToken);

        Assert.Equal("no class file of the MIDlet holds a list of 37 names", result.Refusal);
    }

    /// <summary>F7: 2,001 class files: none is read.</summary>
    [Fact]
    public void Find_OverTooManyClasses_Refuses()
    {
        var files = Enumerable.Range(0, 2_001)
            .Select(static i => (string.Create(CultureInfo.InvariantCulture, $"c{i:D4}.class"), new byte[1]))
            .ToArray();
        using var layer = new MemoryGameFileSystem("install", files);

        var result = TravelsMapNameLiteral.Find(layer, 37, TestContext.Current.CancellationToken);

        Assert.Equal("the install holds more than 2,000 class files, so they were not searched", result.Refusal);
        Assert.Equal(0, layer.Reads);
    }

    /// <summary>F8: a list of 2,000 class files is still searched (the bound is "more than").</summary>
    [Fact]
    public void Find_OverTwoThousandClasses_SearchesThem()
    {
        var files = Enumerable.Range(0, 2_000)
            .Select(static i => (string.Create(CultureInfo.InvariantCulture, $"c{i:D4}.class"), new byte[1]))
            .ToArray();
        using var layer = new MemoryGameFileSystem("install", files);

        var result = TravelsMapNameLiteral.Find(layer, 37, TestContext.Current.CancellationToken);

        Assert.StartsWith("no class file of the MIDlet holds a list of 37 names; c0000.class, c0001.class, " +
                          "c0002.class and 1997 more do not read as class files", result.Refusal, StringComparison.Ordinal);
        Assert.Equal(2_000, layer.Reads);
    }

    /// <summary>A layer whose listing throws (MemoryGameFileSystem is sealed and always lists).</summary>
    private sealed class UnlistableFileSystem(Exception error) : IGameFileSystem
    {
        public string Label => "unlistable";

        public bool Exists(string path)
        {
            return false;
        }

        public GameFileEntry? TryStat(string path)
        {
            return null;
        }

        public byte[]? TryReadAllBytes(string path)
        {
            return null;
        }

        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            return null;
        }

        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null)
        {
            throw error;
        }

        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries)
        {
            throw error;
        }

        public void Dispose()
        {
        }
    }
}
