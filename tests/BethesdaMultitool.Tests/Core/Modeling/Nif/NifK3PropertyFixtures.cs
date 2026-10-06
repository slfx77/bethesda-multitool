using System.Text;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Independent field-by-field old property layouts from nif.xml. No schema walker or production view writes
///     these bytes. Each file has one block, an exact footer and no invented block-size or string table.
/// </summary>
internal static class NifK3PropertyFixtures
{
    /// <summary>Writes one legacy property or source-texture block.</summary>
    public static byte[] Build(string type, Action<BinaryWriter> body, uint version = 0x14000004,
        uint userVersion = 11)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Latin1, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes($"Gamebryo File Format, Version 20.0.0.{version & 255}\n"));
        writer.Write(version);
        writer.Write((byte)1);
        writer.Write(userVersion);
        writer.Write(1u); // Num Blocks
        writer.Write(11u); // BS version
        writer.Write((byte)1); writer.Write((byte)0); // Author ExportString
        writer.Write((byte)1); writer.Write((byte)0); // Process ExportString
        writer.Write((byte)1); writer.Write((byte)0); // Export ExportString
        writer.Write((ushort)1); // Num Block Types
        String(writer, type);
        writer.Write((ushort)0); // Block Type Index
        writer.Write(0u); // Num Groups, no block sizes or string table
        ObjectNet(writer, "Property-\u00e9");
        body(writer);
        writer.Write(1u); writer.Write(0); // Footer root
        return stream.ToArray();
    }

    /// <summary>Old NiObjectNET: inline name, empty extra-data list and null controller.</summary>
    public static void ObjectNet(BinaryWriter writer, string name)
    {
        String(writer, name);
        writer.Write(0u);
        writer.Write(-1);
    }

    /// <summary>Writes one exact Latin-1 SizedString, including non-ASCII bytes.</summary>
    public static void String(BinaryWriter writer, string value)
    {
        var bytes = Encoding.Latin1.GetBytes(value);
        writer.Write((uint)bytes.Length);
        writer.Write(bytes);
    }

    /// <summary>
    ///     Old texture property: separate Apply Mode, then Base, Dark, Detail, Gloss, Glow, Bump and Decal 0 flags.
    ///     The optional planted map uses the shorter modern flags layout and must fail an old-version decode.
    /// </summary>
    public static void Texturing(BinaryWriter writer, bool modernMap = false, uint uvSet = 0x1234,
        uint clamp = 2, uint filter = 5, uint apply = 4)
    {
        writer.Write(apply);
        writer.Write(7u);
        writer.Write((byte)1); // Has Base
        writer.Write(-1); // Source
        if (modernMap)
        {
            writer.Write((ushort)0x2534);
        }
        else
        {
            writer.Write(clamp);
            writer.Write(filter);
            writer.Write(uvSet);
        }

        writer.Write((byte)1); // Has Texture Transform
        writer.Write(0.25f); writer.Write(-0.5f);
        writer.Write(2f); writer.Write(3f);
        writer.Write(0.75f);
        writer.Write(1u); // TransformMethod MAYA_DEPRECATED
        writer.Write(0.125f); writer.Write(0.875f);
        for (var absent = 0; absent < 6; absent++)
        {
            writer.Write((byte)0);
        }

        writer.Write(0u); // Num Shader Textures
    }

    /// <summary>Old stencil layout has one enable byte and seven independent uint values, no Flags field.</summary>
    public static void Stencil(BinaryWriter writer, uint function = 5, uint fail = 3)
    {
        writer.Write((byte)1);
        writer.Write(function);
        writer.Write(0x12345678u);
        writer.Write(0xABCDEF01u);
        writer.Write(fail);
        writer.Write(4u);
        writer.Write(2u);
        writer.Write(2u);
    }

    /// <summary>External source with inline path bytes, null pixels and explicit format preferences.</summary>
    public static void SourceTexture(BinaryWriter writer)
    {
        writer.Write((byte)1);
        String(writer, "textures/caf\u00e9.dds");
        writer.Write(-1);
        writer.Write(0u); writer.Write(1u); writer.Write(2u); // Format Prefs
        writer.Write((byte)1); // Is Static
        writer.Write((byte)1); // Direct Render, no Persist Render Data at 20.0.0.x
    }
}
