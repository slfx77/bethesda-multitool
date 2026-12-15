using BethesdaMultitool.Core.Formats.Audio.Wwise;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio.Wwise;

/// <summary>
///     The codebooks Wwise leaves out of a sound, found in a program and written back in the standard's form. The
///     program is hand-built (<see cref="WwiseFixture" />).
/// </summary>
public sealed class WwiseCodebookLibraryTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-wwise-books-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     Each packed form comes out as the specification writes it: ordered lengths, plain lengths with a lookup
    ///     table, and sparse ones. The last book is found at its place only when the one that ends on a byte boundary
    ///     is followed by a whole byte, as the game stores it.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(597)]
    public void ACodebookIsWrittenInTheStandardForm(int number)
    {
        var library = WwiseFixture.Library(TestContext.Current.CancellationToken);
        var expected = new WwiseFixture.BitList();
        WwiseFixture.AddStandard(expected, number);
        var written = new WwiseBitWriter();

        library.WriteStandard(number, written);

        Assert.Equal(expected.ToBytes(), written.ToArray());
    }

    /// <summary>A number outside the library is refused, never read as another book.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(598)]
    [InlineData(1023)]
    public void ANumberTheLibraryDoesNotHoldIsRefused(int number)
    {
        var library = WwiseFixture.Library(TestContext.Current.CancellationToken);

        var refused = Assert.Throws<InvalidDataException>(() => library.WriteStandard(number, new WwiseBitWriter()));

        Assert.Contains($"codebook {number};", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The run is found wherever it lies: at the start, and over the end of the first mebibyte, which is how much
    ///     is searched at a time. A broken run before it, 300 books and then other bytes, is passed over.
    /// </summary>
    [Fact]
    public void TheRunIsFoundWhereverItLies()
    {
        var token = TestContext.Current.CancellationToken;
        foreach (var before in new[] { 0, 1, (1 << 20) - 8, (1 << 20) - 3, 1 << 20, (1 << 20) + 1 })
        {
            Assert.True(WwiseCodebookLibrary.TryRead(new MemoryStream(WwiseFixture.Program(before)), token) is not null,
                $"after {before} bytes");
        }

        byte[] second = [.. WwiseFixture.Program(10, 300), .. WwiseFixture.Program(10)];
        Assert.NotNull(WwiseCodebookLibrary.TryRead(new MemoryStream(second), token));
    }

    /// <summary>
    ///     A program without a whole run has no codebooks: an empty one, one cut inside them, one short of a book.
    /// </summary>
    [Fact]
    public void AProgramWithoutAWholeRunHasNone()
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Null(WwiseCodebookLibrary.TryRead(new MemoryStream(), token));
        Assert.Null(WwiseCodebookLibrary.TryRead(new MemoryStream(new byte[5_000]), token));
        Assert.Null(WwiseCodebookLibrary.TryRead(new MemoryStream(WwiseFixture.Program()[..2_000]), token));
        Assert.Null(WwiseCodebookLibrary.TryRead(
            new MemoryStream(WwiseFixture.Program(books: WwiseFixture.BookCount - 1)), token));
    }

    /// <summary>
    ///     The program is looked for in the source's folder and the ones above it, the nearest first: an archive in
    ///     Data finds the game's beside Data. The editor's is taken where the game's is missing or holds none. A path
    ///     that is not a full one names no place, and a program written anew is read anew.
    /// </summary>
    [Fact]
    public void TheNearestProgramAboveTheSourceIsTaken()
    {
        var token = TestContext.Current.CancellationToken;
        var data = Directory.CreateDirectory(Path.Combine(_folder, "Game", "Data")).FullName;
        var archive = Path.Combine(data, "Starfield - Voices01.ba2");
        File.WriteAllBytes(archive, [0]);
        var game = Path.Combine(_folder, "Game", "Starfield.exe");
        var editor = Path.Combine(_folder, "Game", "CreationKit.exe");

        Assert.Null(WwiseCodebookLibrary.FindFor(archive, token));

        File.WriteAllBytes(editor, WwiseFixture.Program());
        var fromEditor = Assert.IsType<WwiseCodebookLibrary>(WwiseCodebookLibrary.FindFor(archive, token));
        File.WriteAllBytes(game, new byte[2_000]);
        Assert.Same(fromEditor, WwiseCodebookLibrary.FindFor(archive, token));

        File.WriteAllBytes(game, WwiseFixture.Program());
        var fromGame = Assert.IsType<WwiseCodebookLibrary>(WwiseCodebookLibrary.FindFor(archive, token));
        Assert.NotSame(fromEditor, fromGame);
        Assert.Same(fromGame, WwiseCodebookLibrary.FindFor(data, token));
        Assert.Same(fromGame, WwiseCodebookLibrary.FindFor(Path.Combine(data, "sound", "gone.wem"), token));

        Assert.Null(WwiseCodebookLibrary.FindFor("Starfield - Voices01.ba2", token));
        Assert.Null(WwiseCodebookLibrary.FindFor("", token));
    }
}
