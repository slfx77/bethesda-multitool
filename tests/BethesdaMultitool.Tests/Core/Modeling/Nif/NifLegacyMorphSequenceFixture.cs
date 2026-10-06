using System.Text;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Writes a small 20.0.0.4/user11/BS11 scene directly from the retained nif.xml layouts.
///     The sequence uses palette offsets; the morph names are inline Latin-1 bytes. No production writer is used.
/// </summary>
internal static class NifLegacyMorphSequenceFixture
{
    /// <summary>The deliberately non-ASCII name whose exact bytes join the palette to morph frame two.</summary>
    public const string KeyedName = "K\u00e9yed";

    /// <summary>Creates twelve blocks, returning independently recorded write extents and the footer position.</summary>
    public static FileBytes Build(bool swapBindingNames = false, bool unresolvedNames = false)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Latin1, leaveOpen: true);
        string[] types = ["NiNode", "NiTriShape", "NiTriShapeData", "NiGeomMorpherController", "NiMorphData",
            "NiFloatInterpolator", "NiFloatData", "NiControllerManager", "NiControllerSequence", "NiStringPalette"];
        ushort[] indices = [0, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 9];
        writer.Write(Encoding.ASCII.GetBytes("Gamebryo File Format, Version 20.0.0.4\n"));
        writer.Write(0x14000004u);
        writer.Write((byte)1);
        writer.Write(11u);
        writer.Write(12u);
        writer.Write(11u);
        for (var index = 0; index < 3; index++)
        {
            writer.Write((byte)1);
            writer.Write((byte)0);
        }
        writer.Write((ushort)types.Length);
        foreach (var type in types)
        {
            Text(writer, type);
        }
        foreach (var index in indices)
        {
            writer.Write(index);
        }
        writer.Write(0u); // Num Groups. No size array or header string table exists on this identity.

        var extents = new List<(int Offset, int Bytes)>();
        Block(writer, extents, static w =>
        {
            Av(w, "Root", 9);
            w.Write(1u);
            w.Write(1);
            w.Write(0u);
        });
        Block(writer, extents, static w =>
        {
            Av(w, "Face", 3);
            w.Write(2);
            w.Write(-1);
            w.Write((byte)0);
        });
        Block(writer, extents, Geometry);
        Block(writer, extents, static w =>
        {
            // Prefix 37; three four-byte references, never modern reference/weight pairs.
            Time(w, 1, 44, 2, 0.25f, 0, 2);
            w.Write((ushort)0);
            w.Write(4);
            w.Write((byte)0);
            w.Write(3u);
            w.Write(5);
            w.Write(6);
            w.Write(7);
            w.Write(2u); // Independent legacy tail count, not the morph count.
            w.Write(0u);
            w.Write(0u);
        });
        Block(writer, extents, static w =>
        {
            w.Write(3u);
            w.Write(3u);
            w.Write((byte)1);
            Text(w, "Base");
            Floats(w, 0, 0, 0, 1, 0, 0, 0, 1, 0);
            Text(w, "Static");
            Floats(w, 1, 0, 0, 1, 0, 0, 1, 0, 0);
            Text(w, KeyedName);
            Floats(w, 0, 2, 0, 0, 2, 0, 0, 2, 0);
        });
        Block(writer, extents, static w => { w.Write(0xff7fffffu); w.Write(-1); });
        Block(writer, extents, static w => { w.Write(0x80000000u); w.Write(-1); });
        Block(writer, extents, static w => { w.Write(0xff7fffffu); w.Write(8); });
        Block(writer, extents, static w =>
        {
            w.Write(2u);
            w.Write(2u); // QUADRATIC: time/value/Forward/Backward; exact signed-zero Forward0.
            w.Write(0u);
            w.Write(0u);
            w.Write(0x80000000u);
            w.Write(0x40000000u);
            Floats(w, 2, 1, 1.5f, 0);
        });
        Block(writer, extents, static w =>
        {
            Time(w, 0, 12, 1, 0, 0, 2);
            w.Write((byte)0);
            w.Write(1u);
            w.Write(10);
            w.Write(-1);
        });
        Block(writer, extents, w =>
        {
            Text(w, "Talk");
            w.Write(2u);
            w.Write(1u);
            // Palette literal below: Face at 0, controller type at 5, Keyed at 29, Static at 35.
            // Order is intentionally Keyed then Static, unlike the morph array's Static then Keyed.
            Controlled(w, 7, unresolvedNames ? 1u : swapBindingNames ? 35u : 29u);
            Controlled(w, 6, unresolvedNames ? 1u : swapBindingNames ? 29u : 35u);
            w.Write(1f);
            w.Write(-1);
            w.Write(2u);
            Floats(w, 3, 0, 2);
            w.Write(9);
            Text(w, "Root");
            w.Write(11);
        });
        Block(writer, extents, static w =>
        {
            var palette = Encoding.Latin1.GetBytes("Face\0NiGeomMorpherController\0K\u00e9yed\0Static\0");
            w.Write((uint)palette.Length);
            w.Write(palette);
            w.Write((uint)palette.Length);
        });
        var footer = checked((int)stream.Position);
        writer.Write(1u);
        writer.Write(0);
        writer.Flush();
        return new FileBytes(stream.ToArray(), extents, footer);
    }

    /// <summary>The original bytes and write-time spans; parser output never supplies these expected extents.</summary>
    internal sealed record FileBytes(byte[] Bytes, IReadOnlyList<(int Offset, int Bytes)> Blocks, int FooterOffset);

    /// <summary>Records one exact body extent around its independent literal writer.</summary>
    private static void Block(BinaryWriter writer, List<(int Offset, int Bytes)> extents, Action<BinaryWriter> write)
    {
        var start = checked((int)writer.BaseStream.Position);
        write(writer);
        extents.Add((start, checked((int)writer.BaseStream.Position - start)));
    }

    /// <summary>One legacy controlled block, with raw palette offsets and a source controller reference.</summary>
    private static void Controlled(BinaryWriter writer, int interpolator, uint frameNameOffset)
    {
        writer.Write(interpolator);
        writer.Write(3);
        writer.Write((byte)7);
        writer.Write(11);
        writer.Write(0u);
        writer.Write(uint.MaxValue);
        writer.Write(5u);
        writer.Write(uint.MaxValue);
        writer.Write(frameNameOffset);
    }

    /// <summary>Legacy NiTimeController; the clock here differs from the sequence's clock.</summary>
    private static void Time(BinaryWriter writer, int target, ushort flags, float frequency, float phase,
        float start, float stop)
    {
        writer.Write(-1);
        writer.Write(flags);
        Floats(writer, frequency, phase, start, stop);
        writer.Write(target);
    }

    /// <summary>NiObjectNET plus NiAVObject at BS11, with inline name and no properties.</summary>
    private static void Av(BinaryWriter writer, string name, int controller)
    {
        Text(writer, name);
        writer.Write(0u);
        writer.Write(controller);
        writer.Write((ushort)14);
        Floats(writer, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 1);
        writer.Write(0u);
        writer.Write(-1);
    }

    /// <summary>Three vertices and normals, one triangle, no texture/color streams or additional data.</summary>
    private static void Geometry(BinaryWriter writer)
    {
        writer.Write(0u);
        writer.Write((ushort)3);
        writer.Write((byte)0);
        writer.Write((byte)0);
        writer.Write((byte)1);
        Floats(writer, 0, 0, 0, 1, 0, 0, 0, 1, 0);
        writer.Write((ushort)0);
        writer.Write((byte)1);
        Floats(writer, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0.5f, 0.5f, 0, 1);
        writer.Write((byte)0);
        writer.Write((ushort)0);
        writer.Write(-1);
        writer.Write((ushort)1);
        writer.Write(3u);
        writer.Write((byte)1);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)2);
        writer.Write((ushort)0);
    }

    /// <summary>Writes exact Latin-1 bytes preceded by their byte count.</summary>
    private static void Text(BinaryWriter writer, string value)
    {
        var bytes = Encoding.Latin1.GetBytes(value);
        writer.Write((uint)bytes.Length);
        writer.Write(bytes);
    }

    /// <summary>Writes the explicitly authored scalar words in order.</summary>
    private static void Floats(BinaryWriter writer, params float[] values)
    {
        foreach (var value in values)
        {
            writer.Write(value);
        }
    }
}
