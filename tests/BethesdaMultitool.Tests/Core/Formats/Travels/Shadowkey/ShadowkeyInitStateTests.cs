using System.Text;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     What an Init method's literal calls set (<see cref="ShadowkeyInitState" />, R2 to R9 of
///     docs/formats/shadowkey-6r51-script-state-20261028.md), each against its near miss.
/// </summary>
public sealed class ShadowkeyInitStateTests
{
    /// <summary>Two SetSkin calls (1 then 3) give 3: the last store wins (near miss: first-wins gives 1).</summary>
    [Fact]
    public void TheLastLiteral_Wins()
    {
        var state = Init("SetSkin(1); SetSkin(3);");

        Assert.Equal((byte)3, state.Skin);
        Assert.NotEqual((byte)1, state.Skin);
    }

    /// <summary>
    ///     SetScale(Random(1, 2)) keeps no scale and records its text; SetScale(70000) stores the 16-bit 4464 (near miss: the
    ///     int 70000); SetSkin(300) stores the byte 44 (entity case 46's strb, emulated 300 -> 44).
    /// </summary>
    [Fact]
    public void TheStores_AreTheGamesWidths()
    {
        var random = Init("SetScale( Random( 1, 2 ) );");
        var wide = Init("SetScale(70000); SetSkin(300);");

        Assert.Null(random.Scale);
        Assert.Equal("Random(1, 2)", random.ScaleExpression);
        Assert.Equal((short)4464, wide.Scale);
        Assert.NotEqual(70000, (int)wide.Scale!.Value);
        Assert.Equal((byte)44, wide.Skin);
    }

    /// <summary>
    ///     SetName("x") is refused with the game's message and stores nothing (case 20); SetName(5) after it stores 5 and
    ///     clears the refusal; ShowEntity(false) hides; conditional and recorded-only calls are notes, not state.
    /// </summary>
    [Fact]
    public void Names_Hiding_AndNotes()
    {
        var refused = Init("SetName(\"x\");");
        var named = Init("SetName(\"x\"); SetName(5); ShowEntity(false); if( saved_A = 1 ) { SetSkin(2); } SetMob(4);");

        Assert.Equal(ShadowkeyInitState.StringNameRefusal, refused.NameRefusal);
        Assert.Null(refused.NameId);
        Assert.Equal((ushort)5, named.NameId);
        Assert.Null(named.NameRefusal);
        Assert.True(named.Hidden);
        Assert.Null(named.Skin);
        Assert.Equal(2, named.Notes.Count);
        Assert.Contains(named.Notes, static note => note.Contains("conditional", StringComparison.Ordinal));
        Assert.Contains(named.Notes, static note => note.StartsWith("SetMob(4)", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Only Init's receiver-less calls count: a call on another receiver and a call in another method set nothing
    ///     (near miss: an any-method reading takes umbra_keth.s's SetScale method's literal); no Init is noted.
    /// </summary>
    [Fact]
    public void OnlyInitsOwnCalls_Count()
    {
        var script = ShadowkeySimkinScript.Parse(Encoding.Latin1.GetBytes(
            "{ Scale[ () { SetScale(512); } ] Init[ () { GetPlayer().SetSkin(2); PlayAnimation(1); } ] }"), "t.s");
        var none = ShadowkeyInitState.FromScript(ShadowkeySimkinScript.Parse(Encoding.Latin1.GetBytes(
            "{ OnUse[ () { SetSkin(1); } ] }"), "u.s"));

        var state = ShadowkeyInitState.FromScript(script);

        Assert.Null(state.Scale);
        Assert.Null(state.Skin);
        Assert.Equal(1, state.PlayAnimation);
        Assert.False(none.SetsAnything);
        Assert.Equal("the script has no Init member", Assert.Single(none.Notes));
    }

    private static ShadowkeyInitState Init(string body)
    {
        return ShadowkeyInitState.FromScript(ShadowkeySimkinScript.Parse(
            Encoding.Latin1.GetBytes("{ Init[ (s) { " + body + " } ] }"), "init.s"));
    }
}
