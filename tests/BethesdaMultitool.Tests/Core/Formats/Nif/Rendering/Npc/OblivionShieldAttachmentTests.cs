using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

public sealed class OblivionShieldAttachmentTests
{
    private const string ParentName = "Bip01 L ForearmTwist";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PrnReader_ResolvesInlineAndStringTableExtraData(bool inline)
    {
        var (data, info) = CreateSource(inline);
        Assert.Equal(ParentName, NifBlockParsers.ReadParentNodeExtraData(data, info.Blocks[0], info));
    }

    [Fact]
    public void AuthoredParent_WinsOverGenericWristWithoutCompensatingParentTransform()
    {
        var (data, info) = CreateSource(true);
        var original = data.ToArray();
        var expected = Matrix4x4.CreateRotationX(0.7f) * Matrix4x4.CreateTranslation(-18f, 2f, 82f);
        var bones = GenericBones();
        bones[ParentName] = expected;

        Assert.True(NpcWeaponAttachmentResolver.TryResolveEquipmentAttachmentTransform(
            Shield(), data, info, bones, out var name, out var transform, out var reason), reason);
        Assert.Equal(ParentName, name);
        Assert.Equal(expected, transform); // The source's nonidentity root must not be baked into this parent twice.
        Assert.Equal(original, data);
    }

    [Theory]
    [InlineData("UPB")]
    [InlineData("")]
    [InlineData("prn")]
    [InlineData("PRN")]
    public void MissingPrn_DoesNotUseGenericWristOrOtherStringMetadata(string extraName)
    {
        var (data, info) = CreateSource(true, extraName);
        Assert.False(NpcWeaponAttachmentResolver.TryResolveEquipmentAttachmentTransform(
            Shield(), data, info, GenericBones(), out var name, out _, out var reason));
        Assert.Empty(name);
        Assert.Contains("Prn", reason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MalformedPrn_DoesNotUseGenericWrist(bool wrongType)
    {
        var (data, info) = CreateSource(true);
        if (wrongType)
        {
            info.Blocks[1].TypeName = "NiIntegerExtraData";
        }
        else
        {
            var valueOffset = info.Blocks[1].DataOffset + 4 + "Prn".Length;
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(valueOffset), 1000u);
        }
        Assert.False(NpcWeaponAttachmentResolver.TryResolveEquipmentAttachmentTransform(
            Shield(), data, info, GenericBones(), out _, out _, out var reason));
        Assert.Contains("Prn", reason);
    }

    [Fact]
    public void MissingNamedParent_DoesNotFallBackToForearm()
    {
        var (data, info) = CreateSource(true);
        Assert.False(NpcWeaponAttachmentResolver.TryResolveEquipmentAttachmentTransform(
            Shield(), data, info, GenericBones(), out _, out _, out var reason));
        Assert.Contains(ParentName, reason);
    }

    [Fact]
    public void AmbiguousRoots_DoNotPickTheFirstPrn()
    {
        var (data, info) = CreateSource(true);
        var root = info.Blocks[0];
        info.Blocks.Add(new BlockInfo
        {
            Index = 2, TypeName = "NiNode", DataOffset = root.DataOffset, Size = root.Size
        });
        Assert.False(NpcWeaponAttachmentResolver.TryResolveEquipmentAttachmentTransform(
            Shield(), data, info, GenericBones(), out _, out _, out var reason));
        Assert.Contains("unambiguous", reason);
    }

    [Fact]
    public void AuthoredParent_RequiresExactCaseDespiteDictionaryComparer()
    {
        var (data, info) = CreateSource(true);
        var bones = GenericBones();
        bones[ParentName.ToLowerInvariant()] = Matrix4x4.Identity;
        Assert.False(NpcWeaponAttachmentResolver.TryResolveEquipmentAttachmentTransform(
            Shield(), data, info, bones, out _, out _, out var reason));
        Assert.Contains(ParentName, reason);
    }

    [Fact]
    public void StandaloneShapeRoot_ReadsItsOwnPrn()
    {
        var (data, info) = CreateSource(true, rootType: "NiTriShape");
        var bones = GenericBones();
        bones[ParentName] = Matrix4x4.CreateTranslation(7f, 8f, 9f);
        Assert.True(NpcWeaponAttachmentResolver.TryResolveEquipmentAttachmentTransform(
            Shield(), data, info, bones, out var name, out var transform, out var reason), reason);
        Assert.Equal(ParentName, name);
        Assert.Equal(bones[ParentName], transform);
    }

    [Fact]
    public void NodeAndUnparentedShape_DoNotShareOneRootPrn()
    {
        var (data, info) = CreateSource(true);
        var (shapeData, shapeInfo) = CreateSource(true, rootType: "NiTriShape");
        var offset = data.Length;
        data = [.. data, .. shapeData.AsSpan(0, shapeInfo.Blocks[0].Size).ToArray()];
        info.Blocks.Add(new BlockInfo
        {
            Index = 2, TypeName = "NiTriShape", DataOffset = offset, Size = shapeInfo.Blocks[0].Size
        });
        var bones = GenericBones();
        bones[ParentName] = Matrix4x4.Identity;
        Assert.False(NpcWeaponAttachmentResolver.TryResolveEquipmentAttachmentTransform(
            Shield(), data, info, bones, out _, out _, out var reason));
        Assert.Contains("unambiguous", reason);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(2)]
    public void InvalidChildReference_IsRejectedBeforeRootSelection(int child)
    {
        var (data, info) = CreateSource(true);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(info.Blocks[0].Size - 8), child);
        Assert.False(NpcWeaponAttachmentResolver.TryResolveEquipmentAttachmentTransform(
            Shield(), data, info, GenericBones(), out _, out _, out var reason));
        Assert.Contains("child reference", reason);
    }

    [Fact]
    public void WrongTypePrn_CannotBeBypassedByLaterStringPrn()
    {
        var (data, info) = CreateSource(true);
        // Replace the one existing reference with two references and relocate later block metadata.
        var countOffset = 4 + "Shield".Length;
        var insertOffset = countOffset + 8;
        data = [.. data.AsSpan(0, insertOffset).ToArray(), 2, 0, 0, 0, .. data.AsSpan(insertOffset).ToArray()];
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(countOffset), 2);
        info.Blocks[0].Size += 4;
        info.Blocks[1].DataOffset += 4;
        var first = info.Blocks[1];
        first.TypeName = "NiIntegerExtraData";
        info.Blocks.Add(new BlockInfo
        {
            Index = 2, TypeName = "NiStringExtraData", DataOffset = first.DataOffset, Size = first.Size
        });
        var bones = GenericBones();
        bones[ParentName] = Matrix4x4.Identity;
        Assert.False(NpcWeaponAttachmentResolver.TryResolveEquipmentAttachmentTransform(
            Shield(), data, info, bones, out _, out _, out var reason));
        Assert.Contains("Prn", reason);
    }

    [Fact]
    public void GenericWrist_StillUsesItsExistingFallbackWithoutPrn()
    {
        var (data, info) = CreateSource(true, "UPB");
        var item = new EquippedItem { MeshPath = "pipboy.nif", AttachmentMode = EquipmentAttachmentMode.LeftWristRigid };
        Assert.True(NpcWeaponAttachmentResolver.TryResolveEquipmentAttachmentTransform(
            item, data, info, GenericBones(), out var name, out _, out var reason), reason);
        Assert.Equal("Bip01 L ForeTwist", name);
    }

    private static EquippedItem Shield() => new()
    {
        MeshPath = @"meshes\armor\iron\shield.nif",
        BipedFlags = 0x2000,
        AttachmentMode = EquipmentAttachmentMode.AuthoredParentRigid
    };

    private static Dictionary<string, Matrix4x4> GenericBones() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["Bip01 L ForeTwist"] = Matrix4x4.CreateRotationZ(1f),
        ["Bip01 L Forearm"] = Matrix4x4.CreateRotationY(2f),
        ["Bip01 L Hand"] = Matrix4x4.CreateTranslation(1f, 2f, 3f)
    };

    private static (byte[] Data, NifInfo Info) CreateSource(
        bool inline, string extraName = "Prn", string rootType = "NiNode")
    {
        var info = new NifInfo
        {
            BinaryVersion = inline ? 0x14000004u : 0x14020007u,
            HasInlineStrings = inline,
            BsVersion = inline ? 11u : 83u,
            BlockCount = 2
        };
        info.Strings.AddRange(["Shield", extraName, ParentName]);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, true);
        Name("Shield", 0);
        writer.Write(1u);
        writer.Write(1);
        writer.Write(-1);
        if (inline) writer.Write((ushort)0); else writer.Write(0u);
        writer.Write(1f); writer.Write(2f); writer.Write(3f);
        // Authored 90-degree rotation and scale 2; attachment must not cancel either.
        foreach (var value in new[] { 0f, -1f, 0f, 1f, 0f, 0f, 0f, 0f, 1f }) writer.Write(value);
        writer.Write(2f);
        if (inline) writer.Write(0u); // Property count, absent in BS83.
        writer.Write(-1); // Collision object.
        if (rootType == "NiNode")
        {
            writer.Write(1u); // One empty child slot is valid NiNode metadata.
            writer.Write(-1);
            writer.Write(0u); // Effects.
        }
        else
        {
            writer.Write(-1); // Nullable geometry data reference.
            writer.Write(-1); // No skin instance.
            writer.Write((byte)0); // No shader (TES4).
        }
        var rootEnd = (int)stream.Position;
        Name(extraName, 1);
        Name(ParentName, 2);
        info.Blocks.Add(new BlockInfo { Index = 0, TypeName = rootType, DataOffset = 0, Size = rootEnd });
        info.Blocks.Add(new BlockInfo
        {
            Index = 1, TypeName = "NiStringExtraData", DataOffset = rootEnd, Size = (int)stream.Position - rootEnd
        });
        return (stream.ToArray(), info);

        void Name(string value, int index)
        {
            if (!inline) { writer.Write(index); return; }
            var bytes = Encoding.ASCII.GetBytes(value);
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }
    }
}
