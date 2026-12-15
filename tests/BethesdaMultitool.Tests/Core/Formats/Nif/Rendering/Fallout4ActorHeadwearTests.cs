using System.Buffers.Binary;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>The slots and segments are those of HumanRace and of Paladin Danse's hair (slot 31 first, then 30).</summary>
public sealed class Fallout4ActorHeadwearTests
{
    private const uint Cap = 0x10001, Hood = 0x10003, Glasses = 0x20000, Helmet = 0x7, Mask = 0xC0000;
    private static readonly NifSubIndexSegment[] HairSegments = [new(31, 0, 1), new(30, 3, 2)];

    [Theory]
    [InlineData(Cap, new ushort[] { 0, 1, 2 })]
    [InlineData(Glasses, new ushort[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 })]
    [InlineData(Hood, null)]
    public void HeadwearHidesTheHairOfItsSlots(uint worn, ushort[]? left)
    {
        var mesh = Mesh("Hair");
        var shown = Create(worn)?.Show(mesh, "Hair", HairSegments) ?? (worn == Glasses ? mesh : null);
        Assert.Equal(left, shown?.Triangles);
        Assert.Equal(9, mesh.Triangles.Length);
    }

    [Theory]
    [InlineData(Cap, true)]
    [InlineData(Hood, false)]
    public void HairWithoutSegmentsFollowsTheLastSlotAsked(uint worn, bool visible)
    {
        Assert.Equal(visible, Create(worn)!.Show(Mesh("Hair"), "Hair", []) is not null);
    }

    [Fact]
    public void AnExtraPartOfTheHairIsHiddenWithIt()
    {
        Assert.Null(Create(Cap)!.Show(Mesh("Hairline"), "Hairline", [new(30, 0, 3)]));
    }

    [Fact]
    public void AMaskHidesTheWholeBeardAndNothingElse()
    {
        var headwear = Create(Mask)!;
        Assert.Null(headwear.Show(Mesh("Beard"), "Beard", [new(32, 0, 2), new(33, 6, 1)]));
        Assert.Equal(9, headwear.Show(Mesh("Hair"), "Hair", HairSegments)!.Triangles.Length);
        Assert.Equal(9, headwear.Show(Mesh("Face"), "Face", [new(32, 0, 3)])!.Triangles.Length);
        Assert.False(headwear.HidesHead);
    }

    [Fact]
    public void AClosedHelmetHidesTheHead()
    {
        Assert.True(Create(Helmet)!.HidesHead);
        Assert.Null(Create(0x18));
    }

    [Fact]
    public void ARaceWithoutASlotHidesNothingThere()
    {
        Assert.Null(Create(Mask, new Fallout4HeadSlots(2, 0, -1)));
        Assert.Null(Fallout4ActorHeadwear.Create(new NpcAppearance { EquippedItems = [Worn(Hood)] }));
    }

    [Fact]
    public void SegmentsAreReadBehindTheTriangles()
    {
        // Danse's beard: two segments of one sub-segment each, with the bone hash and no cut offsets.
        uint[] fields =
        [
            5, 2, 4,
            0, 3, 0, 1, /**/ 0, 3, 0, 0,
            9, 2, 0, 1, /**/ 9, 2, 1, 0,
            2, 4, 0, 2,
            0, uint.MaxValue, 0, /**/ 32, 0x86B72980, 0, /**/ 1, uint.MaxValue, 0, /**/ 33, 0x0155094F, 1, 0x3F800000
        ];
        var bytes = new byte[fields.Length * 4];
        for (var index = 0; index < fields.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(index * 4), fields[index]);
        }
        Assert.Equal([new NifSubIndexSegment(32, 0, 3), new NifSubIndexSegment(33, 9, 2)],
            NifSubIndexSegments.Read(bytes, 5, false));
        Assert.Empty(NifSubIndexSegments.Read(bytes.AsSpan(0, bytes.Length - 8), 5, false));
        Assert.Empty(NifSubIndexSegments.Read(bytes, 4, false));
        Assert.Empty(NifSubIndexSegments.Read([], 5, false));
    }

    private static Fallout4ActorHeadwear? Create(uint worn, Fallout4HeadSlots? slots = null) =>
        Fallout4ActorHeadwear.Create(new NpcAppearance
        {
            Fallout4HeadSlots = slots ?? new Fallout4HeadSlots(2, 0, 18),
            EquippedItems = [Worn(worn)],
            HeadParts =
            [
                Part(1, "Hair", SkyrimHeadPartType.Hair, 2), Part(2, "Hairline", SkyrimHeadPartType.Misc),
                Part(3, "Beard", SkyrimHeadPartType.FacialHair), Part(4, "Face", SkyrimHeadPartType.Face)
            ]
        });

    /// <summary>The mesh stores one slot only: the armor record decides.</summary>
    private static EquippedItem Worn(uint slots) => new()
    {
        MeshPath = "worn.nif",
        BipedFlags = 1,
        FalloutArmature = new FalloutActorArmature(1, 2, null, null) { ArmorBipedFlags = slots }
    };

    private static NpcHeadPartSource Part(uint id, string name, SkyrimHeadPartType type, params uint[] extras) => new(id,
        AssetRecordOwner.Unavailable("HDPT", id),
        new HdptScanEntry { EditorId = name, PartType = type, ExtraPartFormIds = extras }, null);

    private static RenderableSubmesh Mesh(string name) => new()
    {
        ShapeName = name,
        Positions = new float[27],
        Triangles = [0, 1, 2, 3, 4, 5, 6, 7, 8]
    };
}
