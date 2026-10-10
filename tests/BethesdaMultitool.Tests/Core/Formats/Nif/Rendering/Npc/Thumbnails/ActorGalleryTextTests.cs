using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins an actor tile's caption (FormID, Editor ID, race or creature type) and metadata through the application's own
///     English resources, so a missing or renamed resource fails here rather than showing its key on a tile.
/// </summary>
public sealed class ActorGalleryTextTests
{
    private const uint HispanicRace = 0x00004FB6;
    private static readonly EnglishResourceCatalog English = new(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>An NPC caption is FormID, Editor ID and the race's display name.</summary>
    [Fact]
    public void AnNpcCaptionIsFormIdEditorIdAndRaceName()
    {
        var boone = new NpcListItem(0x00092BD2, "CraigBoone", "Boone", false, HispanicRace);

        Assert.Equal("00092BD2 · CraigBoone · Hispanic", ActorGalleryText.Caption(boone, Races, English));
    }

    /// <summary>A race the records do not name shows its FormID; a row without a race says so.</summary>
    [Fact]
    public void AnUnnamedRaceFallsBackToItsFormIdThenToUnknown()
    {
        var withRace = new NpcListItem(0x00000010, "Settler", null, false, 0x00000019);
        var withoutRace = new NpcListItem(0x00000011, "RuntimeOnly", null, false, null);

        Assert.Equal("00000010 · Settler · race 00000019", ActorGalleryText.Caption(withRace, Races, English));
        Assert.Equal("00000011 · RuntimeOnly · race unknown", ActorGalleryText.Caption(withoutRace, Races, English));
    }

    /// <summary>A row without an Editor ID says so instead of leaving a gap.</summary>
    [Fact]
    public void AMissingEditorIdIsSaidPlainly()
    {
        var actor = new NpcListItem(0x00000012, null, "Named", true, HispanicRace);

        Assert.Equal("00000012 · no Editor ID · Hispanic", ActorGalleryText.Caption(actor, Races, English));
    }

    /// <summary>NPC metadata lists every field on its own line; the race falls back the same way, to its FormID or unknown.</summary>
    [Fact]
    public void NpcMetadataListsEveryFieldOnItsOwnLine()
    {
        var boone = new NpcListItem(0x00092BD2, "CraigBoone", "Boone", false, HispanicRace);
        var formOnly = new NpcListItem(0x00000010, "Settler", null, false, 0x00000019);
        var unknown = new NpcListItem(0x00000011, "RuntimeOnly", null, false, null);

        Assert.Equal("Name: Boone\nFormID: 00092BD2\nEditor ID: CraigBoone\nRace: Hispanic",
            ActorGalleryText.Metadata(boone, "Boone", Races, English).ReplaceLineEndings("\n"));
        Assert.EndsWith("\nRace: 00000019",
            ActorGalleryText.Metadata(formOnly, "Settler", Races, English).ReplaceLineEndings("\n"),
            StringComparison.Ordinal);
        Assert.EndsWith("\nRace: unknown",
            ActorGalleryText.Metadata(unknown, "RuntimeOnly", Races, English).ReplaceLineEndings("\n"),
            StringComparison.Ordinal);
    }

    /// <summary>A creature shows its type, and its metadata says why the tile is a placeholder until creatures render.</summary>
    [Fact]
    public void ACreatureShowsItsTypeAndWhyItHasNoArtwork()
    {
        var daedroth = new NpcListItem(0x000ABCDE, "CreatureDaedroth", "Daedroth", @"creatures\daedroth\body.nif",
            "Daedra");

        Assert.Equal("000ABCDE · CreatureDaedroth · Daedra", ActorGalleryText.Caption(daedroth, Races, English));
        Assert.Equal(
            "Name: Daedroth\nFormID: 000ABCDE\nEditor ID: CreatureDaedroth\nCreature type: Daedra\n" +
            "Creature thumbnails are not drawn yet; this tile shows a placeholder.",
            ActorGalleryText.Metadata(daedroth, "Daedroth", Races, English).ReplaceLineEndings("\n"));
    }

    /// <summary>Every name, tooltip and reason the Actors gallery shows outside these formats is authored in English.</summary>
    [Theory]
    [InlineData("ActorGallery_Toggle.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name")]
    [InlineData("ActorGallery_Toggle.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip")]
    [InlineData("ActorGallery_View.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name")]
    [InlineData("ActorGallery_ViewName")]
    [InlineData("ActorGallery_RenderFailed")]
    [InlineData(NpcSpriteActorTileProducer.CreaturePendingReason)]
    [InlineData(NpcSpriteActorTileProducer.NoGeometryReason)]
    public void TheGallerysNamesAndReasonsAreAuthored(string key)
    {
        Assert.True(EnglishResources.All.TryGetValue(key, out var value), $"Missing resource {key}.");
        Assert.False(string.IsNullOrWhiteSpace(value));
    }

    private static string? Races(uint raceFormId)
    {
        return raceFormId == HispanicRace ? "Hispanic" : null;
    }
}
