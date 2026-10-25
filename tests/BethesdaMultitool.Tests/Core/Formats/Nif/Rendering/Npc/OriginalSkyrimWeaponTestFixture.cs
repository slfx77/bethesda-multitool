using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Independent BS83 rigid weapon layout with distinguishable root, blade and scabbard transforms.</summary>
internal static class OriginalSkyrimWeaponTestFixture
{
    /// <summary>Authors two visible triangles, one root Prn and a nonidentity root rotation/scale.</summary>
    internal static byte[] Create(string? parent = "WeaponSword", uint rootFlags = 0x0E)
    {
        var builder = new NifTestFileBuilder(false, 83, 12);
        var root = builder.AddString("SwordSource");
        var blade = builder.AddString("Blade");
        var scabbard = builder.AddString("Scb");
        var prn = builder.AddString("Prn");
        var target = builder.AddString(parent ?? "Absent");
        builder.AddBlock("NiNode", writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, root, parent is null ? [] : [4]);
            writer.U32(rootFlags).F32s(3, 4, 5).F32s(0, -1, 0, 1, 0, 0, 0, 0, 1).F32(2).Ref(-1);
            NifTestBlockLayouts.NodeTail(writer, [1, 2]);
        });
        builder.AddBlock("NiTriShape", writer => Shape(writer, blade, 1, 2, 3));
        builder.AddBlock("NiTriShape", writer => Shape(writer, scabbard, 7, 8, 9));
        builder.AddBlock("NiTriShapeData", writer =>
        {
            writer.I32(0).U16(3).U8(0).U8(0).Bool(true).F32s(0, 0, 0, 2, 0, 0, 0, 3, 0);
            writer.U16(0).U32(0).Bool(true).F32s(0, 0, 1, 0, 0, 1, 0, 0, 1);
            writer.F32s(1, 1, 0, 2).Bool(false).U16(0x4000).Ref(-1);
            NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
        });
        builder.AddBlock("NiStringExtraData", writer => writer.StringIndex(prn).StringIndex(target));
        builder.AddBlock("BSLightingShaderProperty", writer =>
        {
            writer.U32(0); // Default shader type.
            NifTestBlockLayouts.ObjectNet(writer, -1);
            writer.U32(0).U32(0x20).F32s(0, 0, 1, 1).Ref(6);
            writer.F32s(0, 0, 0, 1).U32(3).F32s(1, 0, 1);
            writer.F32s(1, 1, 1, 1).F32s(0, 0);
        });
        builder.AddBlock("BSShaderTextureSet", writer => NifTestBlockLayouts.TextureSet(writer,
            @"textures\weapon-test.dds", "", "", "", "", "", "", "", ""));
        return builder.Build();
    }

    /// <summary>Writes a visible original BS83 NiTriShape with shared triangle data and a lighting shader, without skin.</summary>
    private static void Shape(NifTestBlockWriter writer, int name, float x, float y, float z)
    {
        NifTestBlockLayouts.ObjectNet(writer, name);
        writer.U32(0x0E).F32s(x, y, z).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1);
        writer.Ref(3).Ref(-1).U32(0).I32(-1).Bool(false).Ref(5).Ref(-1);
    }
}
