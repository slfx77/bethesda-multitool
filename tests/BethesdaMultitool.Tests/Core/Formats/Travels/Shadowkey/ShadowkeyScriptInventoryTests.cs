using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     The script index the Shadowkey script records and their export list (<see cref="ShadowkeyScriptInventory" />),
///     over hand-made listings: no file system, the entries' paths separator-normalized as every file system lists them.
/// </summary>
public sealed class ShadowkeyScriptInventoryTests
{
    /// <summary>The keys of the first listing: the load rule, not the extension, decides; in ordinal order.</summary>
    private static readonly string[] KeysBelowTheRoot = ["azra.s", @"monsters\goblin.s", "odd.t"];

    /// <summary>The spellings kept for the first listing, as the install spells them.</summary>
    private static readonly string[] RelativePathsBelowTheRoot = ["Azra.s", @"monsters\Goblin.s", "odd.t"];

    /// <summary>The later spelling of the second listing's one key.</summary>
    private static readonly string[] LowerCaseSpelling = [@"monsters\goblin.s"];

    /// <summary>
    ///     Root <c>apps\6r51</c>: <c>Azra.s</c>, <c>monsters\Goblin.s</c> and <c>odd.t</c> are listed (keys
    ///     <c>azra.s</c>, <c>monsters\goblin.s</c>, <c>odd.t</c>, ordinal order); <c>notes.txt</c> fails the rule,
    ///     <c>apps\other\x.s</c> and <c>apps\6r51x\y.s</c> lie outside the root. Catches: filtering by ".s" (drops
    ///     odd.t); listing outside the root, or a prefix without its separator (takes 6r51x); unsorted output; a key in the
    ///     file's case.
    /// </summary>
    [Fact]
    public void OnlyPathsBelowTheRootThatPassTheLoadRuleAreListed()
    {
        List<GameFileEntry> entries =
        [
            Entry(@"apps\6r51\odd.t", 3),
            Entry(@"apps\6r51\monsters\Goblin.s", 2),
            Entry(@"apps\6r51\Azra.s", 1),
            Entry(@"apps\6r51\notes.txt", 4),
            Entry(@"apps\other\x.s", 5),
            Entry(@"apps\6r51x\y.s", 6)
        ];

        var files = ShadowkeyScriptInventory.FromEntries(
            entries, @"apps\6r51", 16, TestContext.Current.CancellationToken);

        Assert.Equal(KeysBelowTheRoot, files.Select(f => f.Key));
        Assert.Equal(RelativePathsBelowTheRoot, files.Select(f => f.RelativePath));
        Assert.Equal(@"apps\6r51\Azra.s", files[0].VirtualPath);
        Assert.Equal(1L, files[0].Size);
        Assert.Equal(2L, files[1].Size);
        Assert.All(files, f => Assert.Empty(f.OtherSpellings));
    }

    /// <summary>
    ///     <c>monsters\goblin.s</c> listed before <c>Monsters\Goblin.s</c>: one file, its spelling the ordinal-first
    ///     (<c>'M'</c> sorts before <c>'m'</c>), the other named in <c>OtherSpellings</c>. Catches: keeping the last or the
    ///     first listed; two files for one key; the kept spelling repeated among the others.
    /// </summary>
    [Fact]
    public void ASecondSpellingIsKeptOnTheFirst()
    {
        List<GameFileEntry> entries =
        [
            Entry(@"monsters\goblin.s", 7),
            Entry(@"Monsters\Goblin.s", 8)
        ];

        var file = Assert.Single(ShadowkeyScriptInventory.FromEntries(
            entries, "", 16, TestContext.Current.CancellationToken));

        Assert.Equal(@"monsters\goblin.s", file.Key);
        Assert.Equal(@"Monsters\Goblin.s", file.RelativePath);
        Assert.Equal(8L, file.Size);
        Assert.Equal(LowerCaseSpelling, file.OtherSpellings);
    }

    /// <summary>
    ///     Three script files under a bound of two are refused, naming the bound; under a bound of three they are listed.
    ///     Catches: a silent cut; an off-by-one bound.
    /// </summary>
    [Fact]
    public void MoreFilesThanTheBoundAreRefused()
    {
        List<GameFileEntry> entries =
        [
            Entry("a.s", 1),
            Entry("b.s", 1),
            Entry("c.s", 1)
        ];

        var error = Assert.Throws<InvalidDataException>(() => ShadowkeyScriptInventory.FromEntries(
            entries, "", 2, TestContext.Current.CancellationToken));

        Assert.Contains("more than the 2 script files", error.Message, StringComparison.Ordinal);
        Assert.Contains("refused rather than cut", error.Message, StringComparison.Ordinal);
        Assert.Equal(3, ShadowkeyScriptInventory.FromEntries(entries, "", 3, TestContext.Current.CancellationToken).Count);
    }

    /// <summary>
    ///     A cancelled token stops the listing with <see cref="OperationCanceledException" />. Catches: a listing that
    ///     never checks its token.
    /// </summary>
    [Fact]
    public void ACancelledTokenStopsTheListing()
    {
        List<GameFileEntry> entries = [Entry("a.s", 1)];
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.Throws<OperationCanceledException>(
            () => ShadowkeyScriptInventory.FromEntries(entries, "", 16, cancelled.Token));
    }

    private static GameFileEntry Entry(string path, long size)
    {
        return new GameFileEntry(path, size, "test");
    }
}
