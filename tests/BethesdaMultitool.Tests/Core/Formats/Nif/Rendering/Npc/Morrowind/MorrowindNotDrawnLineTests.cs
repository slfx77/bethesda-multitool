using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The one "not drawn" line under a Morrowind actor (MW-ACTORS-VIEW, ruling 2, delta item 13): what the actor
///     carries and the view leaves out, by kind, in a fixed order, never the composition's own bookkeeping.
/// </summary>
public sealed class MorrowindNotDrawnLineTests
{
    private static readonly MorrowindActorNote[] OrdinatorNotes =
    [
        new(MorrowindActorNoteKind.LightNotEquippedByRecordWalk, "torch_infinite_time"),
        new(MorrowindActorNoteKind.HairRemovedByHelmet, "indoril helmet"),
        new(MorrowindActorNoteKind.WeaponNotDrawnAtRest, "ebony mace"),
        new(MorrowindActorNoteKind.EvictedByLaterItem, "a by b"),
        new(MorrowindActorNoteKind.LeveledListNotRolled, "random gold"),
        new(MorrowindActorNoteKind.WeaponNotDrawnAtRest, "EBONY MACE")
    ];

    private static readonly MorrowindNotDrawnKind[] OrdinatorKinds =
    [
        MorrowindNotDrawnKind.WeaponAtRest,
        MorrowindNotDrawnKind.Light,
        MorrowindNotDrawnKind.LeveledList
    ];

    /// <summary>
    ///     The ordinator's notes give weapons, then lights, then leveled lists (the enum order, not the notes'), the
    ///     mace once (ignoring case); a removed hair and an eviction say how the actor was composed and are left out.
    ///     Near misses: the notes' own order (light first); every note kind listed; the mace twice.
    /// </summary>
    [Fact]
    public void GroupsTheCarriedKindsInAFixedOrder()
    {
        var groups = MorrowindNotDrawnLine.Groups(OrdinatorNotes);

        Assert.Equal(OrdinatorKinds, groups.Select(group => group.Kind));
        Assert.Equal("ebony mace", groups[0].NamesText);
        Assert.Equal("torch_infinite_time", groups[1].NamesText);
        Assert.Equal("random gold", groups[2].NamesText);
    }

    /// <summary>A kind names at most three ids, then "..."; no note of a shown kind gives no line at all.</summary>
    [Fact]
    public void AKindNamesAtMostThreeIds()
    {
        MorrowindActorNote[] notes =
        [
            new(MorrowindActorNoteKind.NotChosenByAutoEquip, "a"),
            new(MorrowindActorNoteKind.NotChosenByAutoEquip, "b"),
            new(MorrowindActorNoteKind.NotChosenByAutoEquip, "c"),
            new(MorrowindActorNoteKind.NotChosenByAutoEquip, "d")
        ];

        var group = Assert.Single(MorrowindNotDrawnLine.Groups(notes));

        Assert.Equal("a, b, c, ...", group.NamesText);
        Assert.True(group.More);
        Assert.Empty(MorrowindNotDrawnLine.Groups([new(MorrowindActorNoteKind.FemalePartFromMale, "Chest")]));
    }

    /// <summary>
    ///     Fix B2 and B10: the skipped parts come LAST as "missing parts", by label (a planned light's skip is left
    ///     out: its note already says it), and every id passes through the display-name lookup ("torch_infinite_time"
    ///     shows as "Torch"). Near misses: skips invisible (no group); record ids on the line; the light twice.
    /// </summary>
    [Fact]
    public void SkippedPartsComeLastAsMissingPartsAndItemsShowTheirNames()
    {
        MorrowindSceneSkip[] skips =
        [
            new(MorrowindSceneSkipKind.PartModelMissing, @"meshes\a\pauldron.nif", "indoril pauldron left"),
            new(MorrowindSceneSkipKind.SlotNodeMissing, "Tail", "Tail"),
            new(MorrowindSceneSkipKind.LightNotPlaced, "torch_infinite_time", "torch_infinite_time")
        ];

        var groups = MorrowindNotDrawnLine.Groups(OrdinatorNotes, skips,
            id => id switch
            {
                "torch_infinite_time" => "Torch",
                "indoril pauldron left" => "Indoril Left Pauldron",
                _ => id
            });

        Assert.Equal(MorrowindNotDrawnKind.MissingParts, groups[^1].Kind);
        Assert.Equal("Indoril Left Pauldron, Tail", groups[^1].NamesText);
        Assert.Equal("Torch", Assert.Single(groups, group => group.Kind == MorrowindNotDrawnKind.Light).NamesText);
        Assert.Equal("NpcBrowser_MorrowindNotDrawn_MissingParts",
            MorrowindNotDrawnLine.ResourceKey(MorrowindNotDrawnKind.MissingParts));
    }
}
