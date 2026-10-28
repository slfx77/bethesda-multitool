using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     InitLevel's script rule and the one index every BMT path resolves a field through
///     (<see cref="ShadowkeyScriptFiles" />, review D-10).
/// </summary>
public sealed class ShadowkeyScriptFilesTests
{
    /// <summary>
    ///     A field loads when its character two before the end is '.': <c>monsters\Goblin.s</c> loads, <c>door</c> and
    ///     <c>goblin.txt</c> do not (near miss: "contains a dot" would load goblin.txt), nor a one-character field.
    /// </summary>
    [Fact]
    public void TheRule_IsTheCharacterTwoBeforeTheEnd()
    {
        Assert.True(ShadowkeyScriptFiles.LoadsScript(@"monsters\Goblin.s"));
        Assert.False(ShadowkeyScriptFiles.LoadsScript("door"));
        Assert.False(ShadowkeyScriptFiles.LoadsScript("goblin.txt"));
        Assert.False(ShadowkeyScriptFiles.LoadsScript("s"));
    }

    /// <summary>
    ///     The key folds the separator and ASCII case: <c>MONSTERS/Goblin.S</c> is <c>monsters\goblin.s</c> (near miss: an
    ///     ordinal lookup of the field misses the file).
    /// </summary>
    [Fact]
    public void TheKey_FoldsSeparatorAndCase()
    {
        Assert.Equal(@"monsters\goblin.s", ShadowkeyScriptFiles.Normalize("MONSTERS/Goblin.S"));
        Assert.NotEqual("MONSTERS/Goblin.S", ShadowkeyScriptFiles.Normalize("MONSTERS/Goblin.S"));
    }

    /// <summary>
    ///     Two spellings of one key keep the ordinal-first path and name the other in a note; a file the rule does not
    ///     load is not indexed (near miss: a last-wins dictionary would keep <c>monsters/goblin.s</c>).
    /// </summary>
    [Fact]
    public void TwoSpellings_KeepTheOrdinalFirst()
    {
        var entries = new (string RelativePath, int Value)[]
        {
            ("monsters/goblin.s", 2), ("Monsters/Goblin.s", 1), ("models.huge", 3), ("door.s", 4)
        };

        var index = ShadowkeyScriptFiles.Index(entries, out var shadowed);

        Assert.Equal(2, index.Count);
        Assert.Equal(1, index[@"monsters\goblin.s"]);
        Assert.NotEqual(2, index[@"monsters\goblin.s"]);
        Assert.Equal(4, index["door.s"]);
        var note = Assert.Single(shadowed);
        Assert.Contains("monsters/goblin.s", note, StringComparison.Ordinal);
    }
}
