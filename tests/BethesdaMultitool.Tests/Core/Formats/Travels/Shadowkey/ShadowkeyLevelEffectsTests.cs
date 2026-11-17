using System.Text;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     What a level script's Init gives <see cref="ShadowkeyLevelEffects" />: its Level.CreateEffect calls with their
///     status and values, and the calls it names and does not place, each from a script text literal against its near
///     miss. The Init body starts on line 4 of every script built here.
/// </summary>
public sealed class ShadowkeyLevelEffectsTests
{
    /// <summary>crypt1's first call (m1.txt <c>M1C|crypt1|1</c>).</summary>
    private const string Crypt1First = "Level.CreateEffect(181, 192, 1, 26600, 21239, -1152, 128, 0, 512, 40);";

    /// <summary>A call with ten small literals.</summary>
    private const string Plain = "Level.CreateEffect(3, 5, 1, 384, 640, 64, 128, 0, 256, 40);";

    /// <summary>
    ///     One call, Read, with its ten values as written (-1152 folded), its line, both flags and no extra argument. Near
    ///     misses: a swapped argument order, an unfolded -1152, every member read as Init (the same text under EnterZone
    ///     gives no call and the outside-Init note).
    /// </summary>
    [Fact]
    public void TheInitCall_IsReadWithItsTenLiterals()
    {
        var effects = InInit(Crypt1First);
        var outside = ShadowkeyLevelEffects.FromScript(Parse("{\n EnterZone[ (s)\n {\n" + Crypt1First + "\n } ]\n}\n"),
            "level.s");

        var call = Assert.Single(effects.Calls);
        Assert.Equal(ShadowkeyEffectCallStatus.Read, call.Status);
        Assert.Null(call.Problem);
        Assert.Equal((181, 192, (short)1, 26600, 21239, (short)-1152, 128, 0, 512, 40),
            (call.First, call.Last, call.Mode, call.X, call.Y, call.Z, call.Rate, call.Life, call.FactorX, call.FactorY));
        Assert.Equal((0, 4, true, true, 0), (call.Ordinal, call.Line, call.HasFrames, call.HasPlace, call.ExtraArguments));
        Assert.Equal("Level.CreateEffect(181, 192, 1, 26600, 21239, -1152, 128, 0, 512, 40)", call.Text);
        Assert.Equal("level.s", effects.Script);
        Assert.Null(effects.Unread);
        Assert.False(effects.NoInit);
        Assert.Empty(effects.Notes);

        Assert.Empty(outside.Calls);
        Assert.True(outside.NoInit);
        Assert.Equal("1 CreateEffect call outside Init runs only in play", Assert.Single(outside.Notes));
    }

    /// <summary>A call behind // and one inside /* */ give no call; the uncommented call gives one (catches comments kept).</summary>
    [Fact]
    public void ACommentedCall_IsNotRead()
    {
        var commented = InInit("// " + Plain + "\n/* " + Plain + " */");

        Assert.Empty(commented.Calls);
        Assert.Empty(commented.Notes);
        Assert.Single(InInit(Plain).Calls);

        // The shape of retail's one commented-out CreateEffect (blaze.s, a line comment in a member other than Init):
        // no call and no outside-Init note (a reader that counted the text would note it).
        var other = ShadowkeyLevelEffects.FromScript(
            Parse("{\n Init[ ()\n {\n } ]\n HitTarget[ (target)\n {\n// " + Plain + "\n } ]\n}\n"), "level.s");
        Assert.Empty(other.Calls);
        Assert.Empty(other.Notes);
    }

    /// <summary>A call under a braced if is Conditional with its sentence; outside the block it is Read (catches a condition ignored).</summary>
    [Fact]
    public void AConditionalCall_IsNotRun()
    {
        var call = Assert.Single(InInit("if( x = 1 )\n{\n" + Plain + "\n}").Calls);

        Assert.Equal(ShadowkeyEffectCallStatus.Conditional, call.Status);
        Assert.Contains("inside a conditional block; it is not placed: the view is the zone at load", call.Problem,
            StringComparison.Ordinal);
        Assert.Equal(ShadowkeyEffectCallStatus.Read, Assert.Single(InInit(Plain).Calls).Status);
    }

    /// <summary>
    ///     A brace-less if or else: the reader joins the keyword to the receiver ('if(x=1)Level', 'elseLevel'), so no row
    ///     is made and each is named in a note with that receiver; the braced form gives a Conditional row. Catches a
    ///     brace-less conditional call run, or dropped silently.
    /// </summary>
    [Fact]
    public void ABraceLessCondition_IsNamedNotDropped()
    {
        var effects = InInit("if( x = 1 ) " + Plain + "\nelse " + Plain);

        Assert.Empty(effects.Calls);
        Assert.Equal(2, effects.Notes.Count);
        Assert.Contains("its receiver is 'if(x=1)Level', not Level", effects.Notes[0], StringComparison.Ordinal);
        Assert.StartsWith("line 4: ", effects.Notes[0], StringComparison.Ordinal);
        Assert.Contains("its receiver is 'elseLevel', not Level", effects.Notes[1], StringComparison.Ordinal);
        Assert.StartsWith("line 5: ", effects.Notes[1], StringComparison.Ordinal);
        Assert.Equal(ShadowkeyEffectCallStatus.Conditional,
            Assert.Single(InInit("if( x = 1 ) {\n" + Plain + "\n}").Calls).Status);
    }

    /// <summary>Nine arguments: TooFewArguments with its sentence (catches missing arguments taken as 0); ten: Read.</summary>
    [Fact]
    public void ACallWithNineArguments_IsNotRun()
    {
        var call = Assert.Single(InInit("Level.CreateEffect(3, 5, 1, 384, 640, 64, 128, 0, 256);").Calls);

        Assert.Equal(ShadowkeyEffectCallStatus.TooFewArguments, call.Status);
        Assert.StartsWith("the call passes 9 arguments; Level.CreateEffect takes ten", call.Problem, StringComparison.Ordinal);
        Assert.Equal(ShadowkeyEffectCallStatus.Read, Assert.Single(InInit(Plain).Calls).Status);
    }

    /// <summary>An eleventh argument is counted and the call stays Read; ten arguments count none.</summary>
    [Fact]
    public void AnEleventhArgument_IsCounted()
    {
        var call = Assert.Single(InInit("Level.CreateEffect(3, 5, 1, 384, 640, 64, 128, 0, 256, 40, 9);").Calls);

        Assert.Equal(ShadowkeyEffectCallStatus.Read, call.Status);
        Assert.Equal(1, call.ExtraArguments);
        Assert.Equal(0, Assert.Single(InInit(Plain).Calls).ExtraArguments);
    }

    /// <summary>
    ///     Random(1, 2) as the first argument, a variable as x and 1.5 as kx: each NotLiteral, naming the argument (1-based,
    ///     "of ten") and its text; the unknown value is 0 and the flags follow (catches an expression taken as 0 and run).
    ///     An integer in each place: Read.
    /// </summary>
    [Fact]
    public void ANonLiteralArgument_IsNotRun()
    {
        var random = Assert.Single(InInit("Level.CreateEffect(Random(1, 2), 5, 1, 384, 640, 64, 128, 0, 256, 40);").Calls);
        var variable = Assert.Single(InInit("Level.CreateEffect(3, 5, 1, x, 640, 64, 128, 0, 256, 40);").Calls);
        var fraction = Assert.Single(InInit("Level.CreateEffect(3, 5, 1, 384, 640, 64, 128, 0, 1.5, 40);").Calls);

        Assert.Equal(ShadowkeyEffectCallStatus.NotLiteral, random.Status);
        Assert.StartsWith("argument 1 of ten (Random(1, 2)) is not a decimal integer literal", random.Problem,
            StringComparison.Ordinal);
        Assert.Equal((0, false, true), (random.First, random.HasFrames, random.HasPlace));
        Assert.Equal(ShadowkeyEffectCallStatus.NotLiteral, variable.Status);
        Assert.StartsWith("argument 4 of ten (x) is not a decimal integer literal", variable.Problem,
            StringComparison.Ordinal);
        Assert.Equal((0, true, false), (variable.X, variable.HasFrames, variable.HasPlace));
        Assert.Equal(ShadowkeyEffectCallStatus.NotLiteral, fraction.Status);
        Assert.StartsWith("argument 9 of ten (1.5) is not a decimal integer literal", fraction.Problem,
            StringComparison.Ordinal);
        Assert.Equal(0, fraction.FactorX);
        Assert.False(fraction.HasAllValues);
        var last = Assert.Single(InInit("Level.CreateEffect(3, 5, 1, 384, 640, 64, 128, 0, 256, ky);").Calls);
        Assert.Equal(ShadowkeyEffectCallStatus.NotLiteral, last.Status);
        Assert.StartsWith("argument 10 of ten (ky) is not a decimal integer literal", last.Problem,
            StringComparison.Ordinal);
        Assert.Equal(ShadowkeyEffectCallStatus.Read, Assert.Single(InInit(Plain).Calls).Status);
        Assert.True(Assert.Single(InInit(Plain).Calls).HasAllValues);
    }

    /// <summary>
    ///     0x10 as kx: the reader folds decimal literals only (an optional sign, then ASCII digits, joined by + or -), so
    ///     the call is NotLiteral, named and not placed, and its text says decimal; whether Simkin reads 0x10 as 16 is not
    ///     read. Catches a text that calls 0x10 "not an integer literal" and a hexadecimal value taken as 0 and placed.
    /// </summary>
    [Fact]
    public void AHexadecimalLookingArgument_IsNotDecimal()
    {
        var call = Assert.Single(InInit("Level.CreateEffect(3, 5, 1, 384, 640, 64, 128, 0, 0x10, 40);").Calls);

        Assert.Equal(ShadowkeyEffectCallStatus.NotLiteral, call.Status);
        Assert.Equal("argument 9 of ten (0x10) is not a decimal integer literal or a sum or difference of them; its " +
                     "value is not known", call.Problem);
        Assert.False(call.HasAllValues);
        Assert.Equal(0, call.FactorX);
    }

    /// <summary>
    ///     A receiver-less CreateEffect, GetPlayer().CreateEffect, level.CreateEffect and Level.createeffect give no row and
    ///     one note each (receiver '', 'GetPlayer()', 'level'; the method spelled 'createeffect'); Level.CreateEffect gives
    ///     a row. Catches a receiver-less call placed (as LoadLevel is admitted) and case folded silently.
    /// </summary>
    [Fact]
    public void OtherReceivers_AreNamed()
    {
        var effects = InInit(
            "CreateEffect(3, 5, 1, 384, 640, 64, 128, 0, 256, 40);\n" +
            "GetPlayer().CreateEffect(3, 5, 1, 384, 640, 64, 128, 0, 256, 40);\n" +
            "level.CreateEffect(3, 5, 1, 384, 640, 64, 128, 0, 256, 40);\n" +
            "Level.createeffect(3, 5, 1, 384, 640, 64, 128, 0, 256, 40);");

        Assert.Empty(effects.Calls);
        Assert.Equal(4, effects.Notes.Count);
        Assert.Contains(
            "line 4: CreateEffect(3, 5, 1, 384, 640, 64, 128, 0, 256, 40) is not placed: its receiver is ''",
            effects.Notes[0], StringComparison.Ordinal);
        Assert.Contains("its receiver is 'GetPlayer()', not Level", effects.Notes[1], StringComparison.Ordinal);
        Assert.Contains("its receiver is 'level', not Level", effects.Notes[2], StringComparison.Ordinal);
        Assert.Contains("is not placed: the method is spelled 'createeffect', not CreateEffect", effects.Notes[3],
            StringComparison.Ordinal);
        Assert.Single(InInit(Plain).Calls);
    }

    /// <summary>CreateSprite(5) in Init is named, not placed; a script without one has no note (catches another creator dropped).</summary>
    [Fact]
    public void OtherCreators_AreNamed()
    {
        var effects = InInit("CreateSprite(5);");

        Assert.Empty(effects.Calls);
        Assert.Equal("line 4: CreateSprite(5) creates a billboard the view does not place (it needs the calling entity " +
                     "or exists only in play)", Assert.Single(effects.Notes));
        Assert.Empty(InInit(Plain).Notes);
    }

    /// <summary>
    ///     Mode 65537 reads 1 and z 70000 reads 4,464 (16-bit stores); the 32-bit value 70,000 is the near miss. x 70000
    ///     and y 100000 stay 32-bit values (a 16-bit cast gives 4,464 and -31,072).
    /// </summary>
    [Fact]
    public void ModeAndHeight_AreSixteenBits()
    {
        var call = Assert.Single(InInit("Level.CreateEffect(3, 5, 65537, 384, 640, 70000, 128, 0, 256, 40);").Calls);

        Assert.Equal((short)1, call.Mode);
        Assert.Equal((short)4464, call.Z);
        Assert.NotEqual(70000, (int)call.Z);
        var wide = Assert.Single(InInit("Level.CreateEffect(3, 5, 1, 70000, 100000, 64, 128, 0, 256, 40);").Calls);
        Assert.Equal((70000, 100000), (wide.X, wide.Y));
    }

    /// <summary>
    ///     1,025 calls: the first 1,024 are rows and one note counts the rest; 1,024 give no note. Catches a call list
    ///     without a bound and a bound off by one.
    /// </summary>
    [Fact]
    public void CallsPastTheBudget_AreCounted_NotRead()
    {
        const string one = "Level.CreateEffect(1,1,1,1,1,1,1,1,1,1);\n";
        var over = InInit(string.Concat(Enumerable.Repeat(one, ShadowkeyLevelEffects.MaximumCalls + 1)));
        var full = InInit(string.Concat(Enumerable.Repeat(one, ShadowkeyLevelEffects.MaximumCalls)));

        Assert.Equal(1024, over.Calls.Count);
        Assert.Equal(1023, over.Calls[^1].Ordinal);
        Assert.Equal("1 more Level.CreateEffect calls are past the reader's budget of 1,024", Assert.Single(over.Notes));
        Assert.Equal(1024, full.Calls.Count);
        Assert.Empty(full.Notes);
    }

    /// <summary>0 + 512 as kx reads 512 (catches a sum refused); 512 * 2 is NotLiteral (the reader folds sums only).</summary>
    [Fact]
    public void FoldedLiterals_AreRead()
    {
        var sum = Assert.Single(InInit("Level.CreateEffect(3, 5, 1, 384, 640, 64, 128, 0, 0 + 512, 40);").Calls);
        var product = Assert.Single(InInit("Level.CreateEffect(3, 5, 1, 384, 640, 64, 128, 0, 512 * 2, 40);").Calls);

        Assert.Equal(ShadowkeyEffectCallStatus.Read, sum.Status);
        Assert.Equal(512, sum.FactorX);
        Assert.Equal(ShadowkeyEffectCallStatus.NotLiteral, product.Status);
    }

    /// <summary>
    ///     A parsed script with no Init member: NoInit, Unread null, no call; a script with an empty Init: NoInit false.
    ///     Catches "no Init" reported as unread.
    /// </summary>
    [Fact]
    public void AScriptWithoutInit_SaysSo()
    {
        var none = ShadowkeyLevelEffects.FromScript(Parse("{ EnterZone[ (s) { } ] }"), "level.s");
        var empty = ShadowkeyLevelEffects.FromScript(Parse("{ Init[ () { } ] }"), "level.s");

        Assert.True(none.NoInit);
        Assert.Null(none.Unread);
        Assert.Empty(none.Calls);
        Assert.False(empty.NoInit);
        Assert.Null(empty.Unread);
    }

    /// <summary>
    ///     A script that does not parse: Unread names it and the refusal, NoInit false; a parsed script: Unread null.
    ///     Catches an unparsed script read as "no call". The install without a script reads the same way.
    /// </summary>
    [Fact]
    public void AnUnparsedScript_SaysSo()
    {
        var unparsed = ShadowkeyLevelEffects.FromScript(Parse("{ Field[ 1 ] }"), "level.s");
        var absent = ShadowkeyLevelEffects.Absent("crypt1");

        Assert.Equal("the level script level.s yields no method (the member list holds no method)", unparsed.Unread);
        Assert.False(unparsed.NoInit);
        Assert.Empty(unparsed.Calls);
        Assert.Null(InInit(Plain).Unread);
        Assert.Equal("the install holds no level script crypt1.s", absent.Unread);
        Assert.Null(absent.Script);
    }

    /// <summary>
    ///     20 receiver-less calls give 16 notes, the last "and 5 more calls of Init are named in no note"; 3 give 3.
    ///     Catches an unbounded note list.
    /// </summary>
    [Fact]
    public void Notes_AreBounded()
    {
        var many = InInit(string.Concat(Enumerable.Repeat("CreateEffect(1);\n", 20)));
        var few = InInit(string.Concat(Enumerable.Repeat("CreateEffect(1);\n", 3)));

        Assert.Equal(ShadowkeyLevelEffects.MaximumNotes, many.Notes.Count);
        Assert.Equal("and 5 more calls of Init are named in no note", many.Notes[^1]);
        Assert.Equal(3, few.Notes.Count);
    }

    /// <summary>A script whose Init body is <paramref name="body" />, starting on line 4.</summary>
    private static ShadowkeyLevelEffects InInit(string body)
    {
        return ShadowkeyLevelEffects.FromScript(Parse("{\n Init[ ()\n {\n" + body + "\n } ]\n}\n"), "level.s");
    }

    private static ShadowkeySimkinScript Parse(string text)
    {
        return ShadowkeySimkinScript.Parse(Encoding.Latin1.GetBytes(text), "level.s");
    }
}
