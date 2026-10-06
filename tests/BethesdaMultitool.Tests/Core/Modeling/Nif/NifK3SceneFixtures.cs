using System.Text;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Independent old-layout scene with two shapes sharing geometry but carrying different tangent attachments.</summary>
internal static class NifK3SceneFixtures
{
    /// <summary>The exact opaque tangent name, written independently of the production constant.</summary>
    public const string TangentName = "Tangent space (binormal & tangent vectors)";

    /// <summary>Writes a complete scene, with no production writer or schema decoder.</summary>
    public static byte[] Build(uint version = 0x14000004, uint user = 11, bool duplicateAttachment = false,
        bool wrongName = false, string materialName = "Ordinary", bool twoTextures = false)
    {
        string[] types = ["NiNode", "NiTriShape", "NiTriShapeData", "NiMaterialProperty", "NiTexturingProperty",
            "NiSourceTexture", "NiBinaryExtraData"];
        ushort[] indices = twoTextures ? [0, 1, 1, 2, 3, 4, 5, 6, 6, 4, 5] : [0, 1, 1, 2, 3, 4, 5, 6, 6];
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Latin1, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes($"Gamebryo File Format, Version 20.0.0.{version & 255}\n"));
        writer.Write(version);
        writer.Write((byte)1);
        writer.Write(user);
        writer.Write((uint)indices.Length);
        writer.Write(11u);
        for (var export = 0; export < 3; export++)
        {
            writer.Write((byte)1);
            writer.Write((byte)0);
        }

        writer.Write((ushort)types.Length);
        foreach (var type in types)
        {
            NifK3PropertyFixtures.String(writer, type);
        }

        foreach (var typeIndex in indices)
        {
            writer.Write(typeIndex);
        }

        writer.Write(0u); // Groups; no size or string table.
        AvObject(writer, "Root", [], []);
        writer.Write(2u); writer.Write(1); writer.Write(2); writer.Write(0u); // Children and Effects.
        Shape(writer, "First", [4, 5], duplicateAttachment ? [7, 8] : [7]);
        Shape(writer, "Second", twoTextures ? [4, 9] : [4, 5], [8]);

        // Block 3: old NiTriShapeData, authored normal +Z and two distinct UV sets.
        writer.Write(0u); writer.Write((ushort)3); writer.Write((byte)0); writer.Write((byte)0);
        writer.Write((byte)1);
        Floats(writer, 0, 0, 0, 2, 0, 0, 0, 3, 0);
        writer.Write((ushort)2); // Two UV sets; no inline tangent bit.
        writer.Write((byte)1);
        Floats(writer, 0, 0, 1, 0, 0, 1, 0, 0, 1);
        Floats(writer, 1, 1.5f, 0, 2);
        writer.Write((byte)0); // Colors absent.
        Floats(writer, 0, 0, 1, 0, 0, 1); // UV0.
        Floats(writer, 0.25f, 0.5f, 0.75f, 0.5f, 0.25f, 1); // UV1.
        writer.Write((ushort)0); writer.Write(-1); // Consistency, additional data.
        writer.Write((ushort)1); writer.Write(3u); writer.Write((byte)1); // Triangle count, points, Has Triangles.
        writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)2);
        writer.Write((ushort)0); // Match Groups.

        NifK3PropertyFixtures.ObjectNet(writer, materialName); // Block 4.
        Floats(writer, 0.2f, 0.3f, 0.4f, 0.6f, 0.7f, 0.8f, 0.9f, 0.8f, 0.7f, 0, 0, 0, 17, 1);
        Texturing(writer, 6); // Block 5.
        Texture(writer, "textures/a.dds"); // Block 6.
        Tangent(writer, wrongName ? "Tangent space typo" : TangentName, 2, 4); // Block 7.
        Tangent(writer, TangentName, -3, 5); // Block 8: shared geometry, distinct basis.
        if (twoTextures)
        {
            Texturing(writer, 10);
            Texture(writer, "textures/b.dds");
        }

        writer.Write(1u); writer.Write(0); // Footer.
        return stream.ToArray();
    }

    private static void Shape(BinaryWriter writer, string name, int[] properties, int[] extras)
    {
        AvObject(writer, name, properties, extras);
        writer.Write(3); writer.Write(-1); writer.Write((byte)0); // Data, Skin Instance, Has Shader.
    }

    private static void AvObject(BinaryWriter writer, string name, int[] properties, int[] extras)
    {
        NifK3PropertyFixtures.String(writer, name);
        writer.Write((uint)extras.Length);
        foreach (var extra in extras)
        {
            writer.Write(extra);
        }

        writer.Write(-1); writer.Write((ushort)0x0E);
        Floats(writer, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 1);
        writer.Write((uint)properties.Length);
        foreach (var property in properties)
        {
            writer.Write(property);
        }

        writer.Write(-1);
    }

    private static void Texturing(BinaryWriter writer, int texture)
    {
        NifK3PropertyFixtures.ObjectNet(writer, "Texture");
        writer.Write(2u); writer.Write(7u); writer.Write((byte)1); writer.Write(texture);
        writer.Write(2u); writer.Write(5u); writer.Write(1u); writer.Write((byte)0);
        for (var absent = 0; absent < 6; absent++)
        {
            writer.Write((byte)0);
        }

        writer.Write(0u);
    }

    private static void Texture(BinaryWriter writer, string path)
    {
        NifK3PropertyFixtures.ObjectNet(writer, "Image");
        writer.Write((byte)1); NifK3PropertyFixtures.String(writer, path); writer.Write(-1);
        writer.Write(6u); writer.Write(1u); writer.Write(3u); writer.Write((byte)1); writer.Write((byte)1);
    }

    private static void Tangent(BinaryWriter writer, string name, float u, float v)
    {
        NifK3PropertyFixtures.String(writer, name);
        writer.Write(72u);
        Floats(writer, 0, v, 0, 0, v, 0, 0, v, 0); // All +V first.
        Floats(writer, u, 0, 0, u, 0, 0, u, 0, 0); // All +U second.
    }

    private static void Floats(BinaryWriter writer, params float[] values)
    {
        foreach (var value in values)
        {
            writer.Write(value);
        }
    }
}
