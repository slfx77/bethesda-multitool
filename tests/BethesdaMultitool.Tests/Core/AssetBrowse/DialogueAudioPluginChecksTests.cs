using BethesdaMultitool.Core.Media.Audio.Dialogue;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The Plugins list's checks (owner, 2026-12-08: "a dropdown or flyout with a list of checkboxes"): every plugin
///     starts checked, a cleared check stays cleared while the same list is offered again for the next response, and a
///     different list starts all checked. Near misses walked: checks reset on every response of one load order; a check
///     for a plugin the list does not offer.
/// </summary>
public sealed class DialogueAudioPluginChecksTests
{
    /// <summary>A new list offers every plugin checked, in its order.</summary>
    [Fact]
    public void EveryPluginStartsChecked()
    {
        var checks = DialogueAudioPluginChecks.None.For(["FalloutNV.esm", "DeadMoney.esm"]);

        Assert.Empty(DialogueAudioPluginChecks.None.Plugins);
        Assert.Equal(["FalloutNV.esm", "DeadMoney.esm"], checks.Plugins);
        Assert.Equal(["FalloutNV.esm", "DeadMoney.esm"], checks.Checked);
        Assert.True(checks.IsChecked("deadmoney.esm"));
        Assert.False(checks.IsChecked("HonestHearts.esm"));
    }

    /// <summary>A cleared check limits Checked, survives the same list (case ignored) and is undone by checking it.</summary>
    [Fact]
    public void AClearedCheckStaysWhileTheListStaysTheSame()
    {
        var checks = DialogueAudioPluginChecks.None.For(["FalloutNV.esm", "DeadMoney.esm"]).With("DeadMoney.esm", false);

        Assert.Equal(["FalloutNV.esm"], checks.Checked);
        Assert.False(checks.IsChecked("DeadMoney.esm"));
        Assert.Same(checks, checks.For(["falloutnv.esm", "DEADMONEY.ESM"]));
        Assert.Equal(["FalloutNV.esm", "DeadMoney.esm"], checks.With("deadmoney.esm", true).Checked);
    }

    /// <summary>Another list starts all checked again; an unchanged or unknown check returns the same value.</summary>
    [Fact]
    public void AnotherListStartsAllCheckedAndNoOpsKeepTheValue()
    {
        var checks = DialogueAudioPluginChecks.None.For(["FalloutNV.esm", "DeadMoney.esm"]).With("FalloutNV.esm", false);
        var other = checks.For(["FalloutNV.esm", "DeadMoney.esm", "HonestHearts.esm"]);

        Assert.Equal(["FalloutNV.esm", "DeadMoney.esm", "HonestHearts.esm"], other.Checked);
        Assert.Same(checks, checks.With("FalloutNV.esm", false));
        Assert.Same(checks, checks.With("HonestHearts.esm", false));
        Assert.Empty(checks.With("DeadMoney.esm", false).Checked);
    }
}
