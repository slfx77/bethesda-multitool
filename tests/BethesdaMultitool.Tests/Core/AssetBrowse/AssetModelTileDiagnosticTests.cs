// SPDX-License-Identifier: 0BSD
using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     MODEL-PREVIEWS (design 6.1 tests 9 and 10): the text beside a model tile, its tooltip and accessibility help
///     text, carries the incomplete-geometry warning, the stated-backdrop label, both, or nothing, resolved through the
///     application's English resources as the window resolves them.
/// </summary>
public sealed class AssetModelTileDiagnosticTests
{
    private static readonly EnglishResourceCatalog Catalog = new(CultureInfo.InvariantCulture);

    /// <summary>The app catalog resolves the waiting tile's accessibility text after the gallery replaces the shared catalog.</summary>
    [Fact]
    public void WaitingTileUsesTheSharedEnglishLabel()
    {
        const string key = "Thumbnail.Waiting";
        var culture = CultureInfo.GetCultureInfo("en-US");
        var shared = Slfx77.Multitool.Core.Localization.SharedStrings.Create(culture).GetString(key);
        Assert.NotEqual(key, shared);
        Assert.Equal(shared, ApplicationStrings.Create(culture).GetString(key));
    }

    /// <summary>Near miss: labeling a transparent tile that has no warning.</summary>
    [Fact]
    public void NoBackdropNoWarningIsNull()
    {
        Assert.Null(AssetModelTileDiagnostic.For(false, null));
    }

    /// <summary>The warning alone resolves to itself, never through the catalog.</summary>
    [Fact]
    public void WarningAloneIsRaw()
    {
        var text = AssetModelTileDiagnostic.For(false, "2 of 3 meshes");
        Assert.NotNull(text);
        Assert.Equal("2 of 3 meshes", text.Resolve(Catalog));
    }

    /// <summary>The backdrop alone resolves to the English label.</summary>
    [Fact]
    public void BackdropAloneIsTheLabel()
    {
        var text = AssetModelTileDiagnostic.For(true, null);
        Assert.NotNull(text);
        Assert.Equal(EnglishResources.All[AssetModelTileDiagnostic.StatedBackdropKey], text.Resolve(Catalog));
    }

    /// <summary>
    ///     A backdrop tile with an incomplete-geometry warning carries both, the warning first. Near miss: dropping the
    ///     warning when the backdrop label is present.
    /// </summary>
    [Fact]
    public void BackdropAndWarningCarryBoth()
    {
        var text = AssetModelTileDiagnostic.For(true, "2 of 3 meshes");
        Assert.NotNull(text);
        var resolved = text.Resolve(Catalog);
        Assert.StartsWith("2 of 3 meshes ", resolved, StringComparison.Ordinal);
        Assert.EndsWith(EnglishResources.All[AssetModelTileDiagnostic.StatedBackdropKey], resolved,
            StringComparison.Ordinal);
    }

    /// <summary>Each key exists in the English resources, is not blank and uses no em or en dash.</summary>
    /// <param name="key">A resource key this package adds.</param>
    [Theory]
    [InlineData(AssetModelTileDiagnostic.StatedBackdropKey)]
    [InlineData(AssetModelTileDiagnostic.StatedBackdropWithWarningKey)]
    [InlineData("Cli_ModelNative_StatedBackdrop")]
    public void TheLabelsExistInEnglish(string key)
    {
        Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
    }
}
