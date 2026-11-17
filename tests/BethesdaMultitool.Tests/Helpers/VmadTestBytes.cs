using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Writes a VMAD payload field by field in one byte order (little-endian as the PC masters, big-endian as the Xbox
///     360 Skyrim master), so each test states its bytes as the layout reads them. Strings are a u16 length then ASCII.
///     <see cref="Record" /> lays a whole record out as the file holds it and serves it through a
///     <see cref="DecodedTreeSource" />, as the schema parser attaches one.
/// </summary>
internal sealed class VmadTestBytes(bool bigEndian = false)
{
    private const int HeaderSize = 24;
    private readonly List<byte> _bytes = [];

    public int Length => _bytes.Count;

    public VmadTestBytes Byte(byte value)
    {
        _bytes.Add(value);
        return this;
    }

    public VmadTestBytes SByte(sbyte value) => Byte(unchecked((byte)value));

    public VmadTestBytes Int16(short value)
    {
        var buffer = new byte[2];
        if (bigEndian)
        {
            BinaryPrimitives.WriteInt16BigEndian(buffer, value);
        }
        else
        {
            BinaryPrimitives.WriteInt16LittleEndian(buffer, value);
        }

        return Raw(buffer);
    }

    public VmadTestBytes UInt16(ushort value)
    {
        var buffer = new byte[2];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(buffer, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(buffer, value);
        }

        return Raw(buffer);
    }

    public VmadTestBytes Int32(int value) => UInt32(unchecked((uint)value));

    public VmadTestBytes UInt32(uint value)
    {
        var buffer = new byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(buffer, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        }

        return Raw(buffer);
    }

    public VmadTestBytes Single(float value) => UInt32(BitConverter.SingleToUInt32Bits(value));

    public VmadTestBytes Str(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var bytes = Encoding.ASCII.GetBytes(text);
        return UInt16((ushort)bytes.Length).Raw(bytes);
    }

    public VmadTestBytes Raw(params byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        _bytes.AddRange(bytes);
        return this;
    }

    /// <summary>Version, object format, script count.</summary>
    public VmadTestBytes Header(short version, short objectFormat, ushort scripts) =>
        Int16(version).Int16(objectFormat).UInt16(scripts);

    /// <summary>A script entry's head: name, status, property count.</summary>
    public VmadTestBytes Script(string name, byte status, ushort properties) =>
        Str(name).Byte(status).UInt16(properties);

    /// <summary>A property's head: name, type, status (1, as retail stores almost every property).</summary>
    public VmadTestBytes Property(string name, byte type, byte status = 1) => Str(name).Byte(type).Byte(status);

    /// <summary>An object in format 2's order: unused u16, alias s16, FormID u32.</summary>
    public VmadTestBytes ObjectV2(uint formId, short alias = -1) => UInt16(0).Int16(alias).UInt32(formId);

    /// <summary>An object in format 1's order: FormID u32, alias s16, unused u16.</summary>
    public VmadTestBytes ObjectV1(uint formId, short alias = -1) => UInt32(formId).Int16(alias).UInt16(0);

    public byte[] ToArray() => [.. _bytes];

    /// <summary>
    ///     A record of <paramref name="recordType" /> laid out as the file holds it (a 24-byte header, then signature,
    ///     u16 length and data per subrecord, in the given byte order), served by a <see cref="DecodedTreeSource" />
    ///     decoding with <paramref name="definitions" /> (empty: no tree, as a Starfield record that lists by name).
    /// </summary>
    public static (GenericEsmRecord Record, RecordParserContext Context) Record(string recordType, uint formId,
        bool bigEndian, IReadOnlyDictionary<string, RecordDef> definitions, string? editorId,
        params (string Signature, byte[] Data)[] subrecords)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var file = EsmTestRecordBuilder.BuildRecordBytes(formId, recordType, bigEndian, subrecords);
        var context = new RecordParserContext(
            new EsmRecordScanResult(), null, new ByteArrayMemoryAccessor(file), file.Length, null);
        var descriptor = new DetectedMainRecord(recordType, (uint)(file.Length - HeaderSize), 0, formId, 0, bigEndian)
        {
            HeaderSize = HeaderSize
        };
        var source = new DecodedTreeSource(context,
            new Dictionary<string, RecordDef>(definitions, StringComparer.Ordinal));
        var record = new GenericEsmRecord
        {
            FormId = formId,
            RecordType = recordType,
            EditorId = editorId,
            TreeSource = source,
            Descriptor = descriptor,
            IsBigEndian = bigEndian
        };
        return (record, context);
    }
}
