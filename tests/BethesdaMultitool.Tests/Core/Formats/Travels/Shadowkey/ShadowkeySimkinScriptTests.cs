using System.Text;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     The literal-only Simkin reader (<see cref="ShadowkeySimkinScript" />) and the arrival pairing
///     (<see cref="ShadowkeyArrival" />) on hand-written scripts (docs/formats/shadowkey-6r51-script-state-20261028.md),
///     each rule beside the near miss it must refuse.
/// </summary>
public sealed class ShadowkeySimkinScriptTests
{
    /// <summary>
    ///     <c>// SetSkin(0);</c> above <c>SetSkin(2);</c> leaves one SetSkin call, 2 (near miss: a tokenizer that kept the
    ///     comment would read SetSkin(0) first); a <c>//</c> inside a string survives; <c>/* SetModel(5); */</c> drops the
    ///     call, and the block comment's two lines still count (the next call is on line 6).
    /// </summary>
    [Fact]
    public void Comments_AreDroppedOutsideStrings_AndKeptInside()
    {
        var script = Parse("{\n Init[ (s)\n {\n  // SetSkin(0);\n  SetSkin(2); /* SetModel(5);\n */ SetText(\"a//b\");\n } ]\n}\n");

        Assert.True(script.IsParsed);
        var calls = Assert.Single(script.Methods).Calls;
        Assert.Equal(new[] { "SetSkin", "SetText" }, calls.Select(static call => call.Method));
        Assert.Equal(2, calls[0].Arguments[0].Value);
        Assert.NotEqual(0, calls[0].Arguments[0].Value);
        Assert.Equal("a//b", calls[1].Arguments[0].Text);
        Assert.Equal(6, calls[1].Line);
        Assert.DoesNotContain(calls, static call => call.Method == "SetModel");
    }

    /// <summary>
    ///     <c>0 + 512</c> folds to the integer 512 (two retail arrivals); near miss: a literals-only reading would keep it
    ///     an expression, and <c>Random(206, 306)</c> stays an expression with its text.
    /// </summary>
    [Fact]
    public void SumsOfLiterals_Fold_AndCallsStayExpressions()
    {
        var calls = Assert.Single(Parse("{ Init[ () { A(0 + 512, -3, 7 - 10); SetScale( Random( 206, 306 ) ); } ] }")
            .Methods).Calls;

        Assert.All(calls[0].Arguments, static argument => Assert.Equal(ShadowkeySimkinArgumentKind.Integer, argument.Kind));
        Assert.Equal(new[] { 512L, -3L, -3L }, calls[0].Arguments.Select(static argument => argument.Value));
        Assert.Equal(ShadowkeySimkinArgumentKind.Expression, calls[1].Arguments[0].Kind);
        Assert.Equal("Random(206, 306)", calls[1].Arguments[0].Text);
    }

    /// <summary>
    ///     A call under <c>if( saved_X = 1 )</c> is conditional, one in the body is not (near miss: counting both
    ///     unconditional); <c>False</c> in any case is a boolean (review D-17: retail writes <c>ShowEntity(false)</c>).
    /// </summary>
    [Fact]
    public void ConditionalCalls_AndBooleans_AreTold()
    {
        var calls = Assert.Single(Parse("{ Init[ () { if( saved_X = 1 ) { SetSkin(1); } ShowEntity(False); } ] }")
            .Methods).Calls;

        var skin = Assert.Single(calls, static call => call.Method == "SetSkin");
        var show = Assert.Single(calls, static call => call.Method == "ShowEntity");
        Assert.True(skin.IsConditional);
        Assert.False(show.IsConditional);
        Assert.Equal(ShadowkeySimkinArgumentKind.Boolean, show.Arguments[0].Kind);
        Assert.Equal(0, show.Arguments[0].Value);
        Assert.Equal(new[] { "if( saved_X = 1 )" }, skin.OuterGuards);
    }

    /// <summary>
    ///     An EnterZone handler's <c>if( s = "door1" )</c> block with a load then SetCameraStart gives one arrival into beta
    ///     with guard label "door1", z cast to s16 and the receivers kept; the SetCameraStart in a SIBLING block (not the
    ///     load's) is not paired, so the second load has no arrival (near miss: pairing within the method).
    /// </summary>
    [Fact]
    public void AnArrival_PairsWithTheLoadInItsOwnBlock_Only()
    {
        var script = Parse("{ EnterZone[ (s) {\n" +
                           " if( s = \"door1\" ) { Level.LoadLevel(\"beta\"); GetPlayer().SetCameraStart(1, 2, 70000, 0, 16384, 0); }\n" +
                           " if( s = \"door2\" ) { LoadLevel(\"gamma\"); }\n" +
                           " if( s = \"door3\" ) { GetPlayer().SetCameraStart(5, 6, 7, 0, 0, 0); }\n" +
                           "} ] }");

        var loads = ShadowkeyArrival.FindLoads(script, "alpha.s", out var notes);

        Assert.Empty(notes);
        Assert.Equal(2, loads.Count);
        var arrival = loads[0].Arrival;
        Assert.NotNull(arrival);
        Assert.Equal(("beta", "door1", "s", "Level"), (arrival.Destination, arrival.GuardLabel, arrival.GuardParameter,
            arrival.LoadReceiver));
        Assert.Equal((1, 2, (short)4464, 16384), (arrival.X, arrival.Y, arrival.Z, arrival.Yaw));
        Assert.True(arrival.AsksToConfirm);
        Assert.Null(loads[1].Arrival);
        Assert.Equal(("gamma", "door2", ""), (loads[1].Destination, loads[1].GuardLabel, loads[1].Receiver));
        Assert.Single(ShadowkeyArrival.Find(script, "alpha.s"));
    }

    /// <summary>
    ///     The arrival's facing (R13): at a = 25600 the forward is (sin a, cos a) = (0.6344, -0.7730) and the map heading a -
    ///     pi/2; the three scored rivals give other directions (review D-4: a = 16384 cannot tell (sin, cos) from (sin, -cos)).
    /// </summary>
    [Fact]
    public void TheYaw_FacesSinCos_AndTheMapHeadingIsAMinusHalfPi()
    {
        var arrival = Assert.Single(ShadowkeyArrival.Find(
            Parse("{ M[ () { LoadLevel(\"a\"); GetPlayer().SetCameraStart(0, 0, 0, 0, 25600, 0); } ] }"), "x.s"));
        var a = Math.Tau * 25600 / 65536;

        Assert.Equal(0.6344, arrival.ForwardRaw.X, 4);
        Assert.Equal(-0.7730, arrival.ForwardRaw.Y, 4);
        Assert.NotEqual(-Math.Sin(a), arrival.ForwardRaw.X, 3);
        Assert.NotEqual(Math.Cos(a), arrival.ForwardRaw.X, 3);
        Assert.NotEqual(-Math.Cos(a), arrival.ForwardRaw.Y, 3);
        Assert.Equal(a - Math.PI / 2, arrival.MapHeading, 12);
        Assert.NotEqual(a + Math.PI / 2, arrival.MapHeading, 3);
    }

    /// <summary>
    ///     A method whose body does not close before its <c>]</c> parses with a Tolerated note (one retail file carries one,
    ///     crypt2\pedestal_entity.s); a file missing its final <c>]</c> and <c>}</c> is refused as simkin.dll refuses it
    ///     (two retail files: docs/formats/reference/shadowkey.md, "How the game reads a script file"); a stub with no
    ///     method is not parsed and says why; a file past the 64 KiB budget is refused unread.
    /// </summary>
    [Fact]
    public void MalformedFiles_AreToleratedOrRefused()
    {
        var tolerated = Parse("{\n Init[ ()\n {\n  SetSkin(1);\n ]\n}\n");
        var unclosed = Parse("{\n Init[ ()\n {\n  SetSkin(1);\n }\n");
        var stub = Parse("{ Name[ \"x\" ] }");
        var large = ShadowkeySimkinScript.Parse(new byte[ShadowkeySimkinScript.MaximumBytes + 1], "big.s");

        Assert.True(tolerated.IsParsed);
        Assert.True(tolerated.IsTolerated);
        Assert.NotNull(tolerated.Method("init"));
        Assert.False(unclosed.IsParsed);
        Assert.StartsWith(ShadowkeySimkinScript.GameRefusalPrefix, unclosed.Refusal, StringComparison.Ordinal);
        Assert.False(stub.IsParsed);
        Assert.Equal("the member list holds no method", stub.Refusal);
        Assert.False(large.IsParsed);
        Assert.Contains("65536-byte budget", large.Refusal, StringComparison.Ordinal);
    }

    private static ShadowkeySimkinScript Parse(string text)
    {
        return ShadowkeySimkinScript.Parse(Encoding.Latin1.GetBytes(text), "test.s");
    }
}
