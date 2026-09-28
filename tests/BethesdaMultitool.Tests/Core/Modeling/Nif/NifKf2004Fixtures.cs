using System.Text;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     A hand-written little-endian 20.0.0.4 (user 11, BS 11) <c>.kf</c> fixture for the legacy header-layout and
///     decoder tests (cut 2, TestOutput/cut2-prep-20260928/kf2004): the five-block shape the FNV-shipped files use,
///     written field by field from nif.xml's 20.0.0.4 conditions (never through the reader's own decoder):
///     0 NiControllerSequence 'Idle2004' with one controlled block whose palette offsets name 'Bip01',
///     1 NiTransformInterpolator (identity transform, Data at 3), 2 NiStringPalette ('Bip01' + NUL),
///     3 NiTransformData (one LINEAR rotation key and one LINEAR translation key), 4 NiTextKeyExtraData
///     ('start' at 0, 'end' at 1), and a one-root footer. <c>NifTestFileBuilder</c> cannot write this
///     layout: it builds 20.2.0.7 headers (Block Size array, string table, indexed strings).
/// </summary>
/// <remarks>
///     The parameters exist for the decline controls: a changed BS or user version must keep the decoder's
///     <see cref="NotSupportedException" /> refusal, and an over-declared controlled-block count corrupts the legacy
///     measure walk, which must refuse the whole block list rather than emit wrong offsets. Strings here are inline
///     SizedStrings (nif.xml <c>string</c> until 20.0.0.5); the header has no Block Size array and no string table.
/// </remarks>
internal static class NifKf2004Fixtures
{
    /// <summary>The sequence block's name.</summary>
    public const string SequenceName = "Idle2004";

    /// <summary>The palette's only entry, the controlled block's target and the accum root.</summary>
    public const string TargetName = "Bip01";

    /// <summary>The five header block types, in block order (each block uses its own type).</summary>
    public static readonly string[] BlockTypes =
    [
        "NiControllerSequence", "NiTransformInterpolator", "NiStringPalette", "NiTransformData", "NiTextKeyExtraData"
    ];

    /// <summary>
    ///     Builds the fixture. The defaults build the valid file; every parameter change is a named decline control.
    /// </summary>
    /// <param name="version">The binary version field (the header line always names 20.0.0.4).</param>
    /// <param name="userVersion">The header User Version.</param>
    /// <param name="bsVersion">The BSStreamHeader BS Version.</param>
    /// <param name="declaredControlledBlocks">
    ///     The Num Controlled Blocks the sequence declares; one block is always written, so any other value corrupts
    ///     the sequence body and must abort the legacy measure walk.
    /// </param>
    public static byte[] Build(
        uint version = 0x14000004,
        uint userVersion = 11,
        uint bsVersion = 11,
        uint declaredControlledBlocks = 1)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Latin1, leaveOpen: true);

        // Header (nif.xml Header at 20.0.0.4: no Block Size array, no string table).
        writer.Write(Encoding.ASCII.GetBytes("Gamebryo File Format, Version 20.0.0.4\n"));
        writer.Write(version);
        writer.Write((byte)1); // little-endian
        writer.Write(userVersion);
        writer.Write(5u); // Num Blocks
        writer.Write(bsVersion); // BSStreamHeader (user version 3..11 at 10.1.0.0..20.0.0.4)
        WriteExportString(writer, "bmt");
        WriteExportString(writer, ""); // Process Script (BS < 131)
        WriteExportString(writer, ""); // Export Script
        writer.Write((ushort)BlockTypes.Length);
        foreach (var type in BlockTypes)
        {
            WriteSizedString(writer, type);
        }

        for (ushort i = 0; i < 5; i++)
        {
            writer.Write(i); // Block Type Index: block i uses type i
        }

        writer.Write(0u); // Num Groups

        // Block 0: NiControllerSequence (NiSequence fields, then the 20.0.0.4 tail).
        WriteSizedString(writer, SequenceName);
        writer.Write(declaredControlledBlocks);
        writer.Write(1u); // Array Grow By
        writer.Write(1); // ControlledBlock.Interpolator -> block 1
        writer.Write(-1); // Controller
        writer.Write((byte)7); // Priority (vercond #BSSTREAM#)
        writer.Write(2); // String Palette -> block 2
        writer.Write(0u); // Node Name Offset -> 'Bip01'
        writer.Write(0xFFFFFFFFu); // Property Type Offset (empty sentinel)
        writer.Write(0xFFFFFFFFu); // Controller Type Offset
        writer.Write(0xFFFFFFFFu); // Controller ID Offset
        writer.Write(0xFFFFFFFFu); // Interpolator ID Offset
        writer.Write(1f); // Weight
        writer.Write(4); // Text Keys -> block 4
        writer.Write(2u); // Cycle Type CYCLE_CLAMP
        writer.Write(1f); // Frequency
        writer.Write(0f); // Start Time
        writer.Write(1f); // Stop Time
        writer.Write(-1); // Manager
        WriteSizedString(writer, TargetName); // Accum Root Name (inline at 20.0.0.4)
        writer.Write(2); // String Palette (since 10.1.0.113 until 20.1.0.0) -> block 2

        // Block 1: NiTransformInterpolator (NiQuatTransform without TRS Valid, then Data).
        writer.Write(0f);
        writer.Write(0f);
        writer.Write(0f); // Translation
        writer.Write(1f);
        writer.Write(0f);
        writer.Write(0f);
        writer.Write(0f); // Rotation (w, x, y, z)
        writer.Write(1f); // Scale
        writer.Write(3); // Data -> block 3

        // Block 2: NiStringPalette ('Bip01' + NUL, then the repeated length).
        var palette = Encoding.ASCII.GetBytes(TargetName + "\0");
        writer.Write((uint)palette.Length);
        writer.Write(palette);
        writer.Write((uint)palette.Length);

        // Block 3: NiTransformData (one LINEAR rotation key, one LINEAR translation key, no scales).
        writer.Write(1u); // Num Rotation Keys
        writer.Write(1u); // Rotation Type LINEAR_KEY
        writer.Write(0f); // QuatKey.Time
        writer.Write(1f);
        writer.Write(0f);
        writer.Write(0f);
        writer.Write(0f); // QuatKey.Value (w, x, y, z)
        writer.Write(1u); // Translations.Num Keys
        writer.Write(1u); // Translations.Interpolation LINEAR_KEY
        writer.Write(0f); // Key.Time
        writer.Write(2f);
        writer.Write(3f);
        writer.Write(4f); // Key.Value
        writer.Write(0u); // Scales.Num Keys

        // Block 4: NiTextKeyExtraData (empty NiExtraData.Name, two inline-string keys).
        WriteSizedString(writer, "");
        writer.Write(2u); // Num Text Keys
        writer.Write(0f);
        WriteSizedString(writer, "start");
        writer.Write(1f);
        WriteSizedString(writer, "end");

        // Footer.
        writer.Write(1u); // Num Roots
        writer.Write(0); // Roots[0] -> the sequence

        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteSizedString(BinaryWriter writer, string value)
    {
        var bytes = Encoding.ASCII.GetBytes(value);
        writer.Write((uint)bytes.Length);
        writer.Write(bytes);
    }

    private static void WriteExportString(BinaryWriter writer, string value)
    {
        var bytes = Encoding.ASCII.GetBytes(value + "\0");
        writer.Write((byte)bytes.Length);
        writer.Write(bytes);
    }
}
