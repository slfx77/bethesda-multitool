using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>
///     GAME.EXE's light-ramp binding in load order on a synthetic load order (lighting doc section 11: the loader writes
///     its ramp pointer only when a texture carries an HTBL, so an HTBL-less texture draws through the ramp of the last
///     texture LOADED before it, and a texture already loaded is not loaded again).
/// </summary>
public sealed class Bs6SceneRampInheritanceTests
{
    private static readonly string[] LoadOrderNames = ["a", "b", "c", "d", "e"];
    private static readonly int[] LoadOrdinals = [0, 1, 2, 3, 4];

    private static BsiLightRamp Ramp(int seed)
    {
        var chunk = new byte[BsiLightRamp.Length];
        for (var i = 0; i < chunk.Length; i += 2)
        {
            chunk[i] = (byte)(seed + i);
        }

        return Assert.IsType<BsiLightRamp>(BsiLightRamp.TryRead(chunk));
    }

    /// <summary>
    ///     Load order a (HTBL), b (none), c (HTBL), d (none), a again, e (none): b takes a's ramp, d and e take c's. The
    ///     control is e: a was USED after c, but it was already loaded, so the pointer still holds c's ramp; "the last
    ///     texture used" would give e a's ramp. a's second bind returns its first binding.
    /// </summary>
    [Fact]
    public void HtblLessTextures_InheritTheLastLoadedRamp()
    {
        var inheritance = new Bs6SceneRampInheritance();
        var rampA = Ramp(1);
        var rampC = Ramp(2);

        var a = inheritance.Bind("a:1", "a", rampA, null);
        var b = inheritance.Bind("b:2", "b", null, null);
        var c = inheritance.Bind("c:3", "c", rampC, null);
        var d = inheritance.Bind("d:4", "d", null, null);
        var again = inheritance.Bind("a:1", "a", rampA, null);
        var e = inheritance.Bind("e:5", "e", null, null);

        Assert.False(a.Inherited);
        Assert.Same(rampA, a.Ramp);
        Assert.True(b.Inherited);
        Assert.Same(rampA, b.Ramp);
        Assert.Equal("a", b.RampSource);
        Assert.Same(rampC, c.Ramp);
        Assert.Same(rampC, d.Ramp);
        Assert.Equal("c", d.RampSource);
        Assert.Same(a, again);
        Assert.Same(rampC, e.Ramp);
        Assert.NotSame(rampA, e.Ramp);
        Assert.Equal(LoadOrderNames, inheritance.LoadOrder.Select(static binding => binding.Name));
        Assert.Equal(LoadOrdinals, inheritance.LoadOrder.Select(static binding => binding.LoadOrdinal));
    }

    /// <summary>A texture without an HTBL loaded before any texture with one has no ramp; an inherited binding is kept.</summary>
    [Fact]
    public void FirstHtblLessTexture_HasNoRamp_AndKeepsItsFirstBinding()
    {
        var inheritance = new Bs6SceneRampInheritance();

        var first = inheritance.Bind("metl:1", "metl", null, null);
        inheritance.Bind("wall:2", "wall", Ramp(3), null);
        var again = inheritance.Bind("metl:1", "metl", null, null);

        Assert.True(first.Inherited);
        Assert.Null(first.Ramp);
        Assert.Null(first.RampSource);
        Assert.Same(first, again);
    }
}
