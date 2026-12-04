using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     BMT's name rule for the script a menu name names (<see cref="ShadowkeyMenuNames" />): separator runs collapse to one
///     backslash, ASCII letters fold to lower case, ".s" is appended once, and the key is looked up, never guessed. Every
///     name and key is an invented literal.
/// </summary>
public sealed class ShadowkeyMenuNamesTests
{
    private static readonly HashSet<string> Keys =
        new([@"almatheaconvo.s", @"broken1\cagedoor.s", @"glcrcrwl\loot3.s"], StringComparer.Ordinal);

    /// <summary>
    ///     <c>AlmatheaConvo</c>, <c>broken1\\cagedoor</c> (two backslashes as read), <c>Broken1//CageDoor</c> and
    ///     <c>glcrcrwl\loot3.s</c> resolve to the three keys, the last without a second ".s". Catches: no collapse (the
    ///     doubled names); an exact-case lookup; ".s" appended twice.
    /// </summary>
    [Theory]
    [InlineData("AlmatheaConvo", @"almatheaconvo.s")]
    [InlineData(@"broken1\\cagedoor", @"broken1\cagedoor.s")]
    [InlineData("Broken1//CageDoor", @"broken1\cagedoor.s")]
    [InlineData(@"glcrcrwl\loot3.s", @"glcrcrwl\loot3.s")]
    [InlineData(@"Broken1\/\CageDoor.S", @"broken1\cagedoor.s")]
    public void SeparatorRunsCollapseAndCaseFolds(string nameAsRead, string key)
    {
        Assert.Equal(key, ShadowkeyMenuNames.KeyOf(nameAsRead));
        Assert.Equal(key, ShadowkeyMenuNames.Resolve(nameAsRead, Keys));
    }

    /// <summary>
    ///     <c>lothna\\Entrance</c> over keys without it: Resolve gives null, KeyOf <c>lothna\entrance.s</c>. Catches: a
    ///     nearest match; a key that keeps the doubled backslash.
    /// </summary>
    [Fact]
    public void AMissingFileIsKeptNotGuessed()
    {
        Assert.Null(ShadowkeyMenuNames.Resolve(@"lothna\\Entrance", Keys));
        Assert.Equal(@"lothna\entrance.s", ShadowkeyMenuNames.KeyOf(@"lothna\\Entrance"));
    }

    [Theory]
    [InlineData("\"Dir\\\\\\\\Page\"", @"Dir\Page")]
    [InlineData("\"Dir\\\\\\\\\\Page\"", @"Dir\Page")]
    [InlineData("\"Dir//Page\"", "Dir//Page")]
    [InlineData("\"Dir\\\\nPage\"", "Dir\nPage")]
    [InlineData("\"Dir\\\\tPage\"", "Dir\tPage")]
    [InlineData("\"Dir\\nPage\"", "DirnPage")]
    [InlineData("\"A\\\\\"B\"", "A\"B")]
    [InlineData("\"unfinished", null)]
    public void RawQuotedInputRunsThroughBothLexersOnce(string stored, string? decoded)
    {
        Assert.Equal(decoded, ShadowkeyMenuNames.DecodeStoredName(stored));
    }

    [Theory]
    [InlineData(@"Folder\Book.Page.s", @"Folder\Book.Page.s.s", "BookBack")]
    [InlineData("MiX/Book", "MiX/Book.s", "MiX/BookBack")]
    [InlineData(@"Folder\.Hidden", @"Folder\.Hidden.s", "Back")]
    public void LoaderAndBackRetainTheStoredSpelling(string decoded, string path, string back)
    {
        Assert.Equal(path, ShadowkeyMenuNames.RequestedPath(decoded));
        Assert.Equal(back, ShadowkeyMenuNames.BackName(path));
    }
}
