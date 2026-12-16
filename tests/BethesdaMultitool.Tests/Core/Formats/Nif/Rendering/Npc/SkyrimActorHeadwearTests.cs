using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Hats, hoods and masks hide the same parts of a Skyrim head as in the game.</summary>
public sealed class SkyrimActorHeadwearTests
{
    private const uint Head = 1u << 0;
    private const uint Hair = 1u << 1;
    private const uint LongHair = 1u << 11;
    private const uint Ears = 1u << 13;
    private const uint Circlet = 1u << 12;
    private static readonly ushort[] First = [0, 1, 2];
    private static readonly ushort[] Second = [1, 3, 2];
    private static readonly ushort[] Both = [0, 1, 2, 1, 3, 2];

    /// <summary>The fixture's shape has two parts; a hat takes the top of the hair, a hood the long hair and the ears as well.</summary>
    [Theory]
    [InlineData(131, 141, true, Hair, Hair, "second")]                           // a hat over hair
    [InlineData(131, 141, true, Hair | Circlet, Hair | LongHair | Ears, "")]     // a hood over hair
    [InlineData(230, 143, false, Hair | Circlet, Hair | LongHair | Ears, "first")] // the ears of the face below the hood
    [InlineData(130, 131, false, Hair, Hair, "both")]                            // only hair loses the part of the hair
    [InlineData(131, 141, true, Circlet, Circlet, "none worn")]                  // a circlet covers nothing
    [InlineData(1, 131, true, Hair, Hair, "first")]                              // a child's hair
    public void HeadwearHidesThePartsItCovers(int firstPart, int secondPart, bool isHair, uint armor, uint model, string seen)
    {
        var headwear = SkyrimActorHeadwear.Create(Plan(isHair, Piece(armor, model)));
        if (seen == "none worn")
        {
            Assert.Null(headwear);
            return;
        }
        Assert.False(Assert.IsType<SkyrimActorHeadwear>(headwear).HidesHead);
        ushort[] expected = seen switch
        {
            "first" => First,
            "second" => Second,
            "both" => Both,
            _ => []
        };
        Assert.Equal(expected, Show(headwear, (ushort)firstPart, (ushort)secondPart));
    }

    /// <summary>The armor record's slot decides about the whole head, not a slot of its model.</summary>
    [Theory]
    [InlineData(Head | Hair, Head, true)]
    [InlineData(Hair, Head | Hair, false)]
    public void APieceInTheHeadSlotHidesTheWholeHead(uint armor, uint model, bool hidden) =>
        Assert.Equal(hidden, SkyrimActorHeadwear.Create(Plan(true, Piece(armor, model)))!.HidesHead);

    /// <summary>A race without head slots, such as an animal's, keeps its head whatever it wears.</summary>
    [Fact]
    public void ARaceWithoutHeadSlotsLosesNothing()
    {
        Assert.Null(SkyrimActorHeadwear.Create(Plan(true, Piece(Head | Hair, Head | Hair), new SkyrimHeadSlots(-1, -1))));
        Assert.Null(SkyrimActorHeadwear.Create(Plan(true, Piece(Head | Hair, Head | Hair), null)));
    }

    /// <summary>A gown that a person wears besides the hat adds nothing, as it is another model.</summary>
    [Fact]
    public void OnlyTheModelOverTheHairCoversFurtherParts()
    {
        var plan = Plan(true, Piece(Hair, Hair));
        var withGown = new NpcCompositionPlan
        {
            Appearance = plan.Appearance,
            Options = plan.Options,
            Head = plan.Head,
            BodyEquipment = [.. plan.BodyEquipment, Piece(LongHair, LongHair, addon: 9)]
        };
        Assert.Equal(Second, Show(SkyrimActorHeadwear.Create(withGown)!, 131, 141));
    }

    private static ushort[] Show(SkyrimActorHeadwear headwear, ushort firstPart, ushort secondPart)
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene(firstPart, secondPart);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var part = Assert.Single(NifExportExtractor.Extract(bytes, info, preserveDismemberPartitions: true).MeshParts);
        return headwear.Show(part, "meshes/baked.nif", bytes, info);
    }

    /// <summary>A person whose head part, named as the fixture's shape, is hair or is not.</summary>
    private static NpcCompositionPlan Plan(bool isHair, EquippedItem piece) => Plan(isHair, piece, new SkyrimHeadSlots(0, 1));

    private static NpcCompositionPlan Plan(bool isHair, EquippedItem piece, SkyrimHeadSlots? race) => new()
    {
        Appearance = new NpcAppearance
        {
            Game = BethesdaGame.Skyrim,
            SkyrimHeadSlots = race,
            HeadParts =
            [
                new NpcHeadPartSource(7, default!, new HdptScanEntry
                {
                    EditorId = "Body",
                    PartType = isHair ? SkyrimHeadPartType.Hair : SkyrimHeadPartType.Face
                }, null)
            ]
        },
        Options = new NpcCompositionOptions(),
        Head = new NpcHeadCompositionPlan(),
        BodyEquipment = [piece]
    };

    private static EquippedItem Piece(uint armor, uint model, uint addon = 2) => new()
    {
        BipedFlags = model,
        MeshPath = $"hat{addon}.nif",
        SkyrimArmature = new OriginalSkyrimArmature(1, addon, model, armor, 1, 2, $"hat{addon}.nif", null, false, true, null)
    };
}
