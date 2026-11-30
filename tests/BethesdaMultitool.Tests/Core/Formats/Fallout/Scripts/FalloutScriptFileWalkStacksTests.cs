using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;

/// <summary>
///     <c>walkStacks: false</c>, the Dialogue view's reading: TryParse and TryReadScript give the same instructions,
///     procedures, tables and linear conditions as the default, and none of the stack walk's outputs (its conditions,
///     the leaked-result condition, <see cref="FalloutScriptFile.LeakedResults" />). The near miss is the default on
///     the same bytes, whose walk reports a leaked result and a call with another argument count: a flag that still
///     ran the walk, or was not passed on, fails here.
/// </summary>
public sealed class FalloutScriptFileWalkStacksTests
{
    [Fact]
    public void WithoutTheWalkAScriptReadsTheSameAndHoldsNoneOfTheWalksOutputs()
    {
        var bytes = Script();

        Assert.True(FalloutScriptFile.TryParse(bytes, "W.INT", BethesdaGame.Fallout1, out var walked, out var error),
            error);
        Assert.True(FalloutScriptFile.TryParse(bytes, "W.INT", BethesdaGame.Fallout1, out var unwalked, out error,
            walkStacks: false), error);

        // The near miss: the default walks, and finds the leak and the short call.
        Assert.Equal(1, walked.LeakedResults);
        Assert.Contains(walked.Conditions, c => c.Kind == FalloutScriptConditionKind.LeakedResult);
        Assert.Contains(walked.Conditions, c => c.Kind == FalloutScriptConditionKind.CallArgumentCount);

        Assert.Equal(walked.Instructions, unwalked.Instructions);
        Assert.Equal(walked.Procedures, unwalked.Procedures);
        Assert.Equal(walked.Strings.Entries.OrderBy(e => e.Key), unwalked.Strings.Entries.OrderBy(e => e.Key));
        Assert.Equal(walked.Identifiers.Entries.OrderBy(e => e.Key),
            unwalked.Identifiers.Entries.OrderBy(e => e.Key));
        Assert.Contains("x", unwalked.Strings.Entries.Values);
        Assert.Equal((walked.CodeStart, walked.InitEnd), (unwalked.CodeStart, unwalked.InitEnd));

        Assert.Equal(0, unwalked.LeakedResults);
        Assert.DoesNotContain(unwalked.Conditions, c => c.Kind is FalloutScriptConditionKind.LeakedResult
            or FalloutScriptConditionKind.CallArgumentCount);

        // Every other condition stays, in its order: the table's (a bodiless procedure) and the linear look's (an
        // operand that names no entry).
        var walkOnly = FalloutScriptStackWalk.Run(unwalked).Conditions;
        Assert.Equal(walked.Conditions.Where(c => c.Kind != FalloutScriptConditionKind.LeakedResult
                                                   && !walkOnly.Contains(c)), unwalked.Conditions);
        Assert.Contains(unwalked.Conditions, c => c.Kind == FalloutScriptConditionKind.BodyOffsetZero);
        Assert.Contains(unwalked.Conditions, c => c.Kind == FalloutScriptConditionKind.OperandOutsideTable);
    }

    [Fact]
    public void TryReadScriptPassesTheFlagOn()
    {
        using var files = new MemoryGameFileSystem("memory", (@"SCRIPTS\W.INT", Script()));
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout1, files);
        var source = Assert.Single(install.ListScripts(TestContext.Current.CancellationToken));

        Assert.True(install.TryReadScript(source, out var walked, out var error), error);
        Assert.True(install.TryReadScript(source, out var unwalked, out error, walkStacks: false), error);

        Assert.Equal(1, walked.LeakedResults);
        Assert.Contains(walked.Conditions, c => c.Kind == FalloutScriptConditionKind.CallArgumentCount);
        Assert.Equal(0, unwalked.LeakedResults);
        Assert.DoesNotContain(unwalked.Conditions, c => c.Kind is FalloutScriptConditionKind.LeakedResult
            or FalloutScriptConditionKind.CallArgumentCount);
        Assert.Equal(walked.Instructions, unwalked.Instructions);
    }

    /// <summary>
    ///     start leaves a result on one side of an if (DCCRAPS) and shows an operand that names no entry; caller calls
    ///     getArmedPartyMember with 0 of its 1 argument (SCCOP) and shows "x"; surf01 has no body (SURF).
    /// </summary>
    private static byte[] Script()
    {
        return new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Target("end").Int(0).Word(0x80C1).Word(0x802F)
                .Int(1).Word(0x80C1).Label("end").StringOperand(0x7777).Word(0x80B8).Return())
            .Procedure("caller", body => body.Begin().Call(3, 0).String("x").Word(0x80B8).Return())
            .Procedure("getArmedPartyMember", body => body.Begin().Return(), arguments: 1)
            .Bodiless("surf01")
            .Build();
    }
}
