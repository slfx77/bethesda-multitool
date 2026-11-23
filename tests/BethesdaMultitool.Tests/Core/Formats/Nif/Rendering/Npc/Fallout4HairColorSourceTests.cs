using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

public sealed class Fallout4HairColorSourceTests
{
    [Fact]
    public void OriginalPiperColorResolvesAsPaletteCoordinateNotPackedTint()
    {
        var index = ActorWithColor();
        Read(index, "CLFM", 0x19EE5E, ("EDID", Encoding.ASCII.GetBytes("HairColor11WarmBlack\0")),
            ("CNAM", U32(0x3F2CCCCD)), ("FNAM", U32(3)));
        var appearance = Build(index);
        Assert.Empty(appearance.SourcePreparationIssues);
        var color = Assert.IsType<Fallout4HairColorSource>(appearance.Fallout4HairColor);
        Assert.Equal(0x19EE5Eu, color.FormId);
        Assert.Equal("HairColor11WarmBlack", color.EditorId);
        Assert.Equal(0.675f, color.RemappingIndex);
        Assert.Null(color.PackedColor);
        Assert.False(color.UsesExtendedLookup);
        Assert.Null(appearance.HairColor);
        Assert.Same(color, appearance.CloneWithTextureVariant(null, "variant").Fallout4HairColor);
        Assert.True(NpcAppearanceIndexBuilder.IsAppearanceRecord("CLFM", BethesdaGame.Fallout4));
        Assert.False(NpcAppearanceIndexBuilder.IsAppearanceRecord("CLFM", BethesdaGame.FalloutNewVegas));
    }

    [Fact]
    public void PackedColorRemainsBytesEvenWhenSameBitsAreAValidFloat()
    {
        var index = ActorWithColor();
        Read(index, "CLFM", 0x19EE5E, ("CNAM", U32(0x3F2CCCCD)), ("FNAM", U32(1)));
        var color = Assert.IsType<Fallout4HairColorSource>(Build(index).Fallout4HairColor);
        Assert.Equal(0x3F2CCCCDu, color.PackedColor);
        Assert.Null(color.RemappingIndex);
    }

    [Fact]
    public void ExtendedLookupIsRetainedWithoutSubstitutingAnOrdinaryPalette()
    {
        var index = ActorWithColor();
        Read(index, "CLFM", 0x19EE5E, ("CNAM", U32(0)), ("FNAM", U32(7)));
        var color = Assert.IsType<Fallout4HairColorSource>(Build(index).Fallout4HairColor);
        Assert.Equal(0f, color.RemappingIndex);
        Assert.True(color.UsesExtendedLookup);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-0.1f)]
    [InlineData(1.1f)]
    public void InvalidPaletteCoordinateCannotBecomeAnUntintedSuccess(float coordinate)
    {
        var index = ActorWithColor();
        Read(index, "CLFM", 0x19EE5E, ("CNAM", U32(BitConverter.SingleToUInt32Bits(coordinate))), ("FNAM", U32(3)));
        var appearance = Build(index);
        Assert.Null(appearance.Fallout4HairColor);
        Assert.Contains(appearance.SourcePreparationIssues,
            issue => issue.Contains("invalid remapping coordinate", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("CNAM", false)]
    [InlineData("CNAM", true)]
    [InlineData("FNAM", false)]
    [InlineData("FNAM", true)]
    public void DuplicateOrTruncatedColorFieldsRemainExplicit(string signature, bool duplicate)
    {
        var index = ActorWithColor();
        var fields = new List<(string Signature, byte[] Data)>
        {
            ("CNAM", U32(0x3F2CCCCD)), ("FNAM", U32(3))
        };
        if (duplicate)
        {
            fields.Add((signature, U32(0)));
        }
        else
        {
            fields[signature == "CNAM" ? 0 : 1] = (signature, new byte[3]);
        }
        Read(index, "CLFM", 0x19EE5E, fields.ToArray());
        var appearance = Build(index);
        Assert.Null(appearance.Fallout4HairColor);
        Assert.Contains(appearance.SourcePreparationIssues,
            issue => issue.Contains(signature, StringComparison.Ordinal));
    }

    [Fact]
    public void SelectedColorReferenceAndRecordRebaseTogether()
    {
        var source = ActorWithColor();
        Read(source, "CLFM", 0x19EE5E, ("CNAM", U32(0x3F2CCCCD)), ("FNAM", U32(3)));
        var target = new NpcAppearanceIndex { Game = BethesdaGame.Fallout4 };
        static uint Map(uint value) => value == 0 ? 0 : value | 0x03000000;
        NpcAppearanceSelection.Append(target, source, Map);
        var appearance = new NpcAppearanceFactory(target).Build(Map(1), target.Npcs[Map(1)], "Faces.esp");
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Equal(Map(0x19EE5E), appearance.Fallout4HairColor!.FormId);
        Assert.Equal(0.675f, appearance.Fallout4HairColor.RemappingIndex);
        NpcAppearanceSelection.Append(target, source, Map, value => value != 0x19EE5E);
        appearance = new NpcAppearanceFactory(target).Build(Map(1), target.Npcs[Map(1)], "Faces.esp");
        Assert.Contains(appearance.SourcePreparationIssues,
            issue => issue.Contains("hair color reference is clamped", StringComparison.Ordinal));
    }

    [Fact]
    public void UnavailableReferencedColorIsNotAWhiteFallback()
    {
        var appearance = Build(ActorWithColor());
        Assert.Null(appearance.Fallout4HairColor);
        Assert.Contains(appearance.SourcePreparationIssues,
            issue => issue.Contains("hair color 0019EE5E is unavailable", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MalformedHairColorReferenceDoesNotReuseEarlierValue(bool duplicate)
    {
        var index = ActorWithColor();
        var fields = new List<(string Signature, byte[] Data)>
        {
            ("ACBS", new byte[20]), ("RNAM", U32(2)), ("DOFT", U32(4)),
            ("HCLF", duplicate ? U32(0x19EE5E) : new byte[3])
        };
        if (duplicate)
        {
            fields.Add(("HCLF", U32(0x19EE5E)));
        }
        Read(index, "NPC_", 1, fields.ToArray());
        var appearance = Build(index);
        Assert.Null(appearance.Fallout4HairColor);
        Assert.Contains(appearance.SourcePreparationIssues,
            issue => issue.Contains("HCLF", StringComparison.Ordinal));
    }

    [Fact]
    public void InvalidWinningColorRemovesOldValueAndValidReplacementClearsIssue()
    {
        var source = ActorWithColor();
        var target = new NpcAppearanceIndex { Game = BethesdaGame.Fallout4 };
        Read(source, "CLFM", 0x19EE5E, ("CNAM", U32(0x3F2CCCCD)), ("FNAM", U32(3)));
        NpcAppearanceSelection.Append(target, source, static value => value);
        Assert.NotNull(Build(target).Fallout4HairColor);
        Read(source, "CLFM", 0x19EE5E, ("CNAM", U32(0)), ("FNAM", U32(8)));
        NpcAppearanceSelection.Append(target, source, static value => value);
        Assert.Null(Build(target).Fallout4HairColor);
        Assert.NotEmpty(Build(target).SourcePreparationIssues);
        Read(source, "CLFM", 0x19EE5E, ("CNAM", U32(0x3F800000)), ("FNAM", U32(3)));
        NpcAppearanceSelection.Append(target, source, static value => value);
        Assert.Equal(1f, Build(target).Fallout4HairColor!.RemappingIndex);
        Assert.Empty(Build(target).SourcePreparationIssues);
    }

    [Fact]
    public void NpcWithoutColorReferenceDoesNotInheritAnEarlierSelection()
    {
        var source = ActorWithColor();
        var target = new NpcAppearanceIndex { Game = BethesdaGame.Fallout4 };
        NpcAppearanceSelection.Append(target, source, static value => value);
        Assert.NotEmpty(Build(target).SourcePreparationIssues);
        Read(source, "NPC_", 1, ("ACBS", new byte[20]), ("RNAM", U32(2)), ("DOFT", U32(4)));
        NpcAppearanceSelection.Append(target, source, static value => value);
        Assert.False(target.Fallout4NpcHairColorIds.ContainsKey(1));
        Assert.Null(Build(target).Fallout4HairColor);
        Assert.Empty(Build(target).SourcePreparationIssues);
    }

    private static NpcAppearanceIndex ActorWithColor()
    {
        var index = Fallout4AppearanceSourceTests.Actor();
        var acbs = new byte[20];
        acbs[0] = 1;
        Read(index, "NPC_", 1, ("ACBS", acbs), ("RNAM", U32(2)), ("DOFT", U32(4)), ("HCLF", U32(0x19EE5E)));
        return index;
    }

    private static NpcAppearance Build(NpcAppearanceIndex index) =>
        new NpcAppearanceFactory(index).Build(1, index.Npcs[1], "Fallout4.esm");

    private static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static void Read(NpcAppearanceIndex index, string signature, uint formId,
        params (string Signature, byte[] Data)[] fields)
    {
        var bytes = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE(signature, formId, fields);
        var record = new AnalyzerRecordInfo
        {
            Signature = signature, FormId = formId, Flags = 0, DataSize = (uint)bytes.Length - 24,
            Offset = 0, TotalSize = (uint)bytes.Length
        };
        Assert.True(FalloutActorAppearanceRecordScanner.Process(index, bytes, false, record, null, false));
    }
}
