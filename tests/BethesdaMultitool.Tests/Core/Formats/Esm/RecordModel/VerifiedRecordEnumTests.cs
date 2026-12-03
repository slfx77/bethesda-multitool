using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

public sealed class VerifiedRecordEnumTests
{
    [Theory]
    [InlineData(1, "Missile")]
    [InlineData(2, "Lobber")]
    [InlineData(4, "Beam")]
    [InlineData(8, "Flame")]
    [InlineData(16, "Cone")]
    [InlineData(32, "Barrier")]
    [InlineData(64, "Arrow")]
    [InlineData(3, null)]
    public void SkyrimProjectileTypeStartsAfterTheFlags(int value, string? label)
    {
        byte[] data = [4, 0, (byte)value, 0];
        var tree = Decode(BethesdaGame.Skyrim, "PROJ", "DATA", data);
        var type = Assert.Single(Assert.Single(tree).Children, n => n.Label == "Type");
        Assert.Equal((long)value, Assert.IsType<long>(type.RawValue));
        Assert.Equal(label, type.CodeMeaning);
    }

    [Theory]
    [InlineData(0x23F678C3u, "Palette track")]
    [InlineData(0x6ED7E048u, "Single track")]
    [InlineData(0xA1A9C4D5u, "Silent track")]
    [InlineData(0x80000000u, null)]
    public void MusicClassIsAnUnsignedCodeInEachSupportedGame(uint value, string? label)
    {
        var data = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        foreach (var game in new[] { BethesdaGame.Skyrim, BethesdaGame.Fallout4, BethesdaGame.Starfield })
        {
            var node = Assert.Single(Decode(game, "MUST", "CNAM", data));
            Assert.Equal((long)value, Assert.IsType<long>(node.RawValue));
            Assert.Equal(label, node.CodeMeaning);
        }
    }

    [Theory]
    [InlineData(0x18837B4Fu, "Delay effect")]
    [InlineData(0x864804BEu, "Overdrive")]
    [InlineData(0xEF575F7Fu, "State-variable filter")]
    [InlineData(0x23F678C3u, null)]
    public void Fallout4EffectClassComesFromItsOwnKnam(uint value, string? label)
    {
        var data = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        var tree = Decode(BethesdaGame.Fallout4, "AECH", "KNAM", data);
        var node = Assert.Single(Walk(tree), n => n.Signature == "KNAM");
        Assert.Equal((long)value, Assert.IsType<long>(node.RawValue));
        Assert.Equal(label, node.CodeMeaning);
    }

    private static IReadOnlyList<DecodedNode> Decode(BethesdaGame game, string record, string sub, byte[] data)
    {
        var schema = EsmSchemas.IndexForGame(game)![record];
        return SchemaRecordDecoder.Decode(schema, [new RawSubrecord(sub, data)], game: game);
    }

    internal static IEnumerable<DecodedNode> Walk(IReadOnlyList<DecodedNode> tree)
    {
        foreach (var node in tree)
        {
            yield return node;
            foreach (var child in Walk(node.Children))
            {
                yield return child;
            }
        }
    }
}
