using System.Text;
using BethesdaMultitool.Core.Formats.SaveGame.Decoding;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>
///     Checks changed NPC_ and CREA records against the order the game writes them in. All records here are made up.
/// </summary>
public class ActorBaseDecodingTests
{
    private const byte Pipe = 0x7C;
    private const byte Npc = 10;
    private const byte Creature = 11;
    private const uint Spell = 0x0015DA;
    private const uint Race = 0x000019;
    private const uint OriginalRace = 0x00424A;
    private const uint Hair = 0x05DC73;
    private const uint Eyes = 0x004254;
    private const uint HeadPart = 0x0B6DE4;

    [Fact]
    public void SpellsAreReadBeforeTheAttributesAndTheAiData()
    {
        var data = new Writer().FormFlags(0x40000).BaseData(7).Spells(Spell).Attributes(5, 6, 5, 4, 8, 7, 5).AiData(3)
            .Text("Juno Marsh").Build();

        var decoded = Decode(Npc, 0x0000003F, data);

        Assert.True(decoded.FullyDecoded);
        Assert.Equal(
            ["FORM_FLAGS", "ACTOR_BASE_DATA", "ACTOR_BASE_SPELLLIST", "ACTOR_BASE_ATTRIBUTES", "ACTOR_BASE_AIDATA",
                "ACTOR_BASE_FULLNAME"],
            decoded.Fields.Select(field => field.Name));
        Assert.Equal(0x40000u, Field(decoded, "FORM_FLAGS").Value);
        Assert.Contains("Level=7", Field(decoded, "ACTOR_BASE_DATA").DisplayValue, StringComparison.Ordinal);
        Assert.Equal("0x0015DA", Assert.Single(Field(decoded, "ACTOR_BASE_SPELLLIST").Children!).DisplayValue);
        Assert.Equal([5, 6, 5, 4, 8, 7, 5], Assert.IsType<byte[]>(Field(decoded, "ACTOR_BASE_ATTRIBUTES").Value));
        Assert.StartsWith("Aggr=3,", Field(decoded, "ACTOR_BASE_AIDATA").DisplayValue, StringComparison.Ordinal);
        Assert.Equal("Juno Marsh", Field(decoded, "ACTOR_BASE_FULLNAME").Value);
    }

    [Fact]
    public void CreaturesUseTheSameOrder()
    {
        var data = new Writer().Spells(Spell).Attributes(1, 2, 3, 4, 5, 6, 7).Byte(40).Byte(10).Byte(25).Build();

        var decoded = Decode(Creature, 0x00000214, data);

        Assert.True(decoded.FullyDecoded);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], Assert.IsType<byte[]>(Field(decoded, "ACTOR_BASE_ATTRIBUTES").Value));
        Assert.Equal("Combat=40, Magic=10, Stealth=25", Field(decoded, "CREATURE_SKILLS").DisplayValue);
    }

    [Fact]
    public void RaceComesBeforeTheFaceAsTwoRecordsAndTheSexComesLast()
    {
        var data = new Writer().Ref(Race).Ref(OriginalRace).Face(0, [HeadPart]).Byte(1).Build();

        var decoded = Decode(Npc, 0x03000800, data);

        Assert.True(decoded.FullyDecoded);
        Assert.Equal(["NPC_RACE", "NPC_ORIGINAL_RACE", "NPC_FACE", "NPC_GENDER"],
            decoded.Fields.Select(field => field.Name));
        Assert.Equal(Race, Link(Field(decoded, "NPC_RACE")));
        Assert.Equal(OriginalRace, Link(Field(decoded, "NPC_ORIGINAL_RACE")));
        Assert.Equal("Female", Field(decoded, "NPC_GENDER").DisplayValue);
    }

    [Fact]
    public void TheFaceGivesItsValuesHairEyesAndHeadParts()
    {
        var data = new Writer().Face(0, [HeadPart, Eyes]).Build();

        var face = Field(Decode(Npc, 0x00000800, data), "NPC_FACE").Children!;

        var shape = Assert.IsType<float[]>(face.Single(field => field.Name == "FACE_SHAPE").Value);
        var asymmetry = Assert.IsType<float[]>(face.Single(field => field.Name == "FACE_ASYMMETRY").Value);
        var skin = Assert.IsType<float[]>(face.Single(field => field.Name == "FACE_SKIN").Value);
        Assert.Equal(Enumerable.Range(0, 130).Select(Writer.FaceValue), shape.Concat(asymmetry).Concat(skin));
        Assert.Equal((50, 30, 50), (shape.Length, asymmetry.Length, skin.Length));
        Assert.Equal(Hair, Link(face.Single(field => field.Name == "FACE_HAIR")));
        Assert.Equal(Eyes, Link(face.Single(field => field.Name == "FACE_EYES")));
        Assert.Equal(0.6f, face.Single(field => field.Name == "FACE_HAIR_LENGTH").Value);
        Assert.Equal(0x00203A5Cu, face.Single(field => field.Name == "FACE_HAIR_COLOR").Value);
        Assert.Equal("#5C3A20 (92, 58, 32)", face.Single(field => field.Name == "FACE_HAIR_COLOR").DisplayValue);
        Assert.Equal([HeadPart, Eyes], face.Single(field => field.Name == "FACE_HEAD_PARTS").Children!.Select(Link));
    }

    [Fact]
    public void ACutFaceKeepsWhatItHasAndSaysHowMuchIsMissing()
    {
        var data = new Writer().Face(1, []).Build()[..(2 + 5 * 60)];

        var decoded = Decode(Npc, 0x00000800, data);

        var face = Field(decoded, "NPC_FACE");
        Assert.Equal("Alternate face values", face.DisplayValue);
        Assert.Equal(["50 values", "10 of 30 values", "0 of 50 values"],
            face.Children!.Take(3).Select(field => field.DisplayValue));
        Assert.Empty(decoded.Warnings);
    }

    private static DecodedFormData Decode(byte type, uint flags, byte[] data) =>
        ChangedFormDecoder.Decode(new ChangedForm { ChangeType = type, ChangeFlags = flags, Data = data }, [])!;

    private static DecodedField Field(DecodedFormData decoded, string name) =>
        decoded.Fields.Single(field => field.Name == name);

    private static uint Link(DecodedField field) => Assert.IsType<SaveRefId>(field.Value).ResolveFormId([]);

    /// <summary>Writes the parts of a record the way the game does: each value is followed by a pipe.</summary>
    private sealed class Writer
    {
        private readonly MemoryStream _stream = new();
        private readonly BinaryWriter _writer;

        internal Writer() => _writer = new BinaryWriter(_stream, Encoding.ASCII);

        internal static float FaceValue(int index) => (index * 37 % 41 - 20) / 20f;

        internal byte[] Build() => _stream.ToArray();

        internal Writer Byte(byte value) => Piped(() => _writer.Write(value));

        internal Writer FormFlags(uint value) => Piped(() => _writer.Write(value));

        internal Writer Ref(uint formId) => Piped(() =>
        {
            var raw = 0x400000u | formId; // kind 1: the record ID itself, high byte first
            _writer.Write([(byte)(raw >> 16), (byte)(raw >> 8), (byte)raw]);
        });

        internal Writer Text(string value)
        {
            Piped(() => _writer.Write((ushort)value.Length));
            return Piped(() => _writer.Write(Encoding.ASCII.GetBytes(value)));
        }

        internal Writer BaseData(ushort level) => Piped(() =>
        {
            _writer.Write(0u);
            _writer.Write([50, 0, 0, 0]);
            _writer.Write(level);
            _writer.Write([1, 0, 1, 0, 100, 0]);
            _writer.Write(120f);
            _writer.Write([50, 0, 0, 0]);
        });

        internal Writer Attributes(params byte[] values) => Piped(() => _writer.Write(values));

        internal Writer AiData(byte aggression) => Piped(() =>
        {
            _writer.Write(aggression);
            _writer.Write(new byte[19]);
        });

        internal Writer Spells(uint spell) => Count(1).Ref(spell).Count(0);

        internal Writer Face(byte alternate, uint[] headParts)
        {
            Byte(alternate);
            for (var index = 0; index < 130; index++)
            {
                var value = FaceValue(index);
                Piped(() => _writer.Write(value));
            }

            Ref(Hair).Ref(Eyes).Piped(() => _writer.Write(0.6f)).Piped(() => _writer.Write(0x00203A5Cu));
            Count(headParts.Length);
            foreach (var part in headParts)
            {
                Ref(part);
            }

            return this;
        }

        private Writer Count(int value) => Byte((byte)(value << 2));

        private Writer Piped(Action write)
        {
            write();
            _writer.Write(Pipe);
            return this;
        }
    }
}
