using BethesdaMultitool.Core;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     Pins the per-call-site flip table for this round: no production call site has been admitted to the normalized
///     writer, and the WebView compatibility preview can never be moved off the native writer.
/// </summary>
public sealed class NifGlbExportDefaultsTests
{
    /// <summary>Every defined call site, by name.</summary>
    public static TheoryData<string> CallSites()
    {
        var data = new TheoryData<string>();
        foreach (var callSite in Enum.GetNames<NifGlbExportCallSite>())
        {
            data.Add(callSite);
        }

        return data;
    }

    /// <summary>A new call site must be added to the table and to this list deliberately.</summary>
    [Fact]
    public void TheCallSiteSetIsExactlyTheFourPlannedEntryPoints()
    {
        Assert.Equal(
            new[] { "CliExportNif", "GuiNifViewerExport", "CliExportSpt", "ViewerCompatibilityPreview" },
            Enum.GetNames<NifGlbExportCallSite>());
    }

    /// <summary>No call site is admitted in this round, so every default and every unset resolution is Native.</summary>
    [Theory]
    [MemberData(nameof(CallSites))]
    public void EveryCallSiteDefaultsToTheNativeWriter(string callSiteName)
    {
        var callSite = Enum.Parse<NifGlbExportCallSite>(callSiteName);

        Assert.Equal(NifGlbWriterPreference.Native, NifGlbExportDefaults.For(callSite));
        Assert.Equal(NifGlbWriterPreference.Native, NifGlbExportRouting.ResolvePreference(null, null, callSite));
    }

    /// <summary>Only the WebView compatibility preview is pinned to the native writer.</summary>
    [Theory]
    [MemberData(nameof(CallSites))]
    public void OnlyTheCompatibilityPreviewIsPinned(string callSiteName)
    {
        var callSite = Enum.Parse<NifGlbExportCallSite>(callSiteName);

        Assert.Equal(callSiteName == "ViewerCompatibilityPreview", NifGlbExportDefaults.IsPinnedNative(callSite));
    }

    /// <summary>Neither an explicit option nor the environment moves the compatibility preview off Native.</summary>
    [Theory]
    [InlineData(null, null)]
    [InlineData(NifGlbWriterPreference.Normalized, null)]
    [InlineData(NifGlbWriterPreference.Auto, "auto")]
    [InlineData(null, "normalized")]
    [InlineData(NifGlbWriterPreference.Normalized, "normalized")]
    internal void TheCompatibilityPreviewIsAlwaysNative(NifGlbWriterPreference? explicitOption, string? environmentValue)
    {
        Assert.Equal(NifGlbWriterPreference.Native, NifGlbExportRouting.ResolvePreference(
            explicitOption, environmentValue, NifGlbExportCallSite.ViewerCompatibilityPreview));
    }

    /// <summary>The same option and environment values do move an unpinned call site, so the pin is what holds it.</summary>
    [Fact]
    public void TheSameInputsMoveAnUnpinnedCallSite()
    {
        Assert.Equal(NifGlbWriterPreference.Normalized, NifGlbExportRouting.ResolvePreference(
            NifGlbWriterPreference.Normalized, null, NifGlbExportCallSite.GuiNifViewerExport));
        Assert.Equal(NifGlbWriterPreference.Normalized, NifGlbExportRouting.ResolvePreference(
            null, "normalized", NifGlbExportCallSite.CliExportNif));
    }

    /// <summary>An undefined call site is an argument error in both table lookups.</summary>
    [Fact]
    public void AnUndefinedCallSiteIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => NifGlbExportDefaults.For((NifGlbExportCallSite)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => NifGlbExportDefaults.IsPinnedNative((NifGlbExportCallSite)9));
    }

    /// <summary>The documented environment variable name is BMT_GLB_WRITER.</summary>
    [Fact]
    public void TheEnvironmentVariableNameIsPinned()
    {
        Assert.Equal("BMT_GLB_WRITER", EnvironmentVariables.Cli.GlbWriter);
    }
}
