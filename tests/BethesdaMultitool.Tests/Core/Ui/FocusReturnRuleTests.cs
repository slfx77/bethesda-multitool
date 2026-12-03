using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>Exercises ownership and focus displacement across a Settings reopen using control identities.</summary>
public sealed class FocusReturnRuleTests
{
    private sealed record Element(string Name, Element? Parent = null);

    /// <summary>Walk and the lens use sibling Settings panels. Focus outside those panels cannot start a return.</summary>
    [Fact]
    public void OnlyFocusInTheRemovedSettingsContentStartsAReturn()
    {
        var window = new Element("window");
        var host = new Element("world host", window);
        var native = new Element("native Settings", host);
        var travels = new Element("Travels Settings", host);
        var lens = new Element("Game lens", travels);

        FocusReturnRule? Begin(Element? initial) =>
            FocusReturnRule.TryBegin(initial, lens, travels, native, static element => element.Parent);

        Assert.NotNull(Begin(new Element("Walk box", new Element("camera settings", native))));
        Assert.NotNull(Begin(new Element("Fog switch", travels)));
        Assert.NotNull(Begin(lens));
        Assert.NotNull(Begin(new Element("toggle template part", lens)));
        Assert.Null(Begin(new Element("catalog tree", host)));
        Assert.Null(Begin(new Element("catalog search", host)));
        Assert.Null(Begin(new Element("Settings selector", host)));
        Assert.Null(Begin(new Element("view mode", host)));
        Assert.Null(Begin(new Element("Keyboard shortcuts", window)));
        Assert.Null(Begin(null));
    }

    /// <summary>M03's clear can report the same Walk box before focus moves to the first tab stop.</summary>
    [Fact]
    public void DeferredClearAllowsNullWalkAndFirstTabStop()
    {
        var walk = new Element("Walk box", new Element("native Settings"));
        var lens = new Element("Game lens", new Element("Travels Settings"));
        var first = new Element("Keyboard shortcuts");
        var other = new Element("catalog search");
        var rule = Begin(walk, lens);
        rule.CaptureFallback(walk, () => first);

        Assert.True(rule.MayRestore(null, disposed: false, interrupted: false, isCurrent: true));
        Assert.True(rule.MayRestore(walk, disposed: false, interrupted: false, isCurrent: true));
        Assert.True(rule.MayRestore(first, disposed: false, interrupted: false, isCurrent: true));
        Assert.False(rule.MayRestore(other, disposed: false, interrupted: false, isCurrent: true));
    }

    /// <summary>The native Settings ancestor establishes eligibility. The Walk box identifies the displaced control.</summary>
    [Fact]
    public void NestedWalkBoxRetainsItsOwnIdentityAcrossTheClear()
    {
        var native = new Element("native Settings");
        var camera = new Element("camera panel", native);
        var walkBox = new Element("Walk box", camera);
        var travels = new Element("Travels Settings");
        var lens = new Element("Game lens", travels);
        var first = new Element("Keyboard shortcuts");
        var other = new Element("catalog search");

        var rule = Assert.IsType<FocusReturnRule>(FocusReturnRule.TryBegin(
            walkBox, lens, travels, native, static element => element.Parent));
        rule.CaptureFallback(walkBox, () => first);

        Assert.True(rule.MayRestore(first, disposed: false, interrupted: false, isCurrent: true));
        Assert.False(rule.MayRestore(native, disposed: false, interrupted: false, isCurrent: true));
        Assert.False(rule.MayRestore(other, disposed: false, interrupted: false, isCurrent: true));
    }

    /// <summary>Only a deferred relocation admits the window's first tab stop as a fallback.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DeferredFocusMayLandOnTheFirstTabStop(bool clearedToNull)
    {
        var walk = new Element("Walk", new Element("native Settings"));
        var lens = new Element("lens");
        var first = new Element("Keyboard shortcuts");
        var rule = Begin(walk, lens);
        rule.CaptureFallback(clearedToNull ? null : walk, () => first);

        Assert.True(rule.MayRestore(first, disposed: false, interrupted: false, isCurrent: true));
        Assert.False(rule.MayRestore(first with { }, disposed: false, interrupted: false, isCurrent: true));
        Assert.False(rule.MayRestore(new Element("catalog"), disposed: false, interrupted: false, isCurrent: true));
    }

    /// <summary>An observed fallback, the target and an unclaimed focus remain eligible. Another control keeps focus.</summary>
    [Fact]
    public void FocusMovedToADifferentControlAfterAnImmediateFallbackStaysThere()
    {
        var walk = new Element("Walk", new Element("native Settings"));
        var lens = new Element("lens");
        var first = new Element("Keyboard shortcuts");
        var fallback = new Element("observed fallback");
        var rule = Begin(walk, lens);
        rule.CaptureFallback(fallback, () => first);

        Assert.True(rule.MayRestore(fallback, disposed: false, interrupted: false, isCurrent: true));
        Assert.True(rule.MayRestore(lens, disposed: false, interrupted: false, isCurrent: true));
        Assert.True(rule.MayRestore(null, disposed: false, interrupted: false, isCurrent: true));
        Assert.False(rule.MayRestore(first, disposed: false, interrupted: false, isCurrent: true));
        Assert.False(rule.MayRestore(walk, disposed: false, interrupted: false, isCurrent: true));
        Assert.False(rule.MayRestore(fallback with { }, disposed: false, interrupted: false, isCurrent: true));
    }

    /// <summary>Disposal, new physical input and a superseding request each suppress even a recognized fallback.</summary>
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public void IneligibleRequestLeavesEvenTheFallbackAlone(bool disposed, bool interrupted, bool isCurrent)
    {
        var lens = new Element("lens");
        var fallback = new Element("Keyboard shortcuts");
        var rule = Begin(lens, lens);
        rule.CaptureFallback(fallback, () => null);

        Assert.False(rule.MayRestore(fallback, disposed, interrupted, isCurrent));
        Assert.False(rule.MayRestore(null, disposed, interrupted, isCurrent));
    }

    private static FocusReturnRule Begin(Element initial, Element target) =>
        Assert.IsType<FocusReturnRule>(FocusReturnRule.TryBegin(initial, target, target.Parent, initial.Parent,
            static element => element.Parent));
}
