using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Subrecords.Vmad;

/// <summary>
///     Reads one VMAD payload under its game's layout (<see cref="VmadLayout" />), in the record's byte order. The
///     layout is xEdit's definitions measured on the masters (VMAD-PAPYRUS design D1, D2), not read from a game
///     program. Xbox 360 Skyrim is big-endian throughout, and its quest-stage, perk-index and scene-phase headers are
///     ONE 32-bit word in the record's byte order (measured 5,108, 9 and 686 of as many against the PC master; design
///     D3): the reader takes each as one word and splits it, which on a little-endian record gives exactly xEdit's
///     separate fields, so PC and console share one path (our rule, measured). Strings are UTF-8 (xEdit's
///     wbEncodingVMAD, Cited). Never throws on malformed input: what it cannot read is returned as
///     <see cref="VmadReadStatus.Partial" /> with the reason, where it stopped and the unread bytes, and nothing after
///     the failing element is guessed. Property types 6 and 16 occur in no retail VMAD and are refused, as is any
///     version or object format the game's masters do not hold.
/// </summary>
internal static class VmadReader
{
    /// <summary>The deepest struct nesting read (retail data nests one level).</summary>
    internal const int MaxStructDepth = 8;

    /// <summary>Reads <paramref name="data" />, a VMAD subrecord of a <paramref name="recordType" /> record.</summary>
    internal static VmadData Read(ReadOnlySpan<byte> data, string recordType, VmadLayout layout, bool bigEndian)
    {
        ArgumentNullException.ThrowIfNull(recordType);
        ArgumentNullException.ThrowIfNull(layout);
        return ReadCore(data, recordType, layout, bigEndian, null);
    }

    /// <summary>
    ///     The control of the opt-in retail tests only, never a view: reads every object in the order of
    ///     <paramref name="objectFormat" /> whatever the subrecord stores (1: FormID first; else FormID last), so a
    ///     test can count how many object FormIDs a wrong layout leaves outside the master. Both object layouts are 8
    ///     bytes, so a wrong one still reads every byte: only the FormIDs tell them apart (design D2).
    /// </summary>
    internal static VmadData ReadForcingObjectFormat(ReadOnlySpan<byte> data, string recordType, VmadLayout layout,
        bool bigEndian, short objectFormat)
    {
        ArgumentNullException.ThrowIfNull(recordType);
        ArgumentNullException.ThrowIfNull(layout);
        return ReadCore(data, recordType, layout, bigEndian, objectFormat);
    }

    private static VmadData ReadCore(ReadOnlySpan<byte> data, string recordType, VmadLayout layout, bool bigEndian,
        short? forcedObjectFormat)
    {
        var cursor = new VmadCursor(data, bigEndian);
        if (data.Length < 4)
        {
            // Nothing is invented: no version or format is reported for a header that is not there.
            return Partial(data, null, null, [], $"truncated header: {data.Length} of 4 bytes", 0);
        }

        var version = cursor.ReadInt16();
        var objectFormat = cursor.ReadInt16();
        if (!layout.AcceptsVersion(version))
        {
            return Partial(data, version, objectFormat, [],
                $"VMAD version {version} is not among the versions measured for {GameName(layout.Game)}: " +
                string.Join(", ", layout.Versions), 0);
        }

        if (forcedObjectFormat is null && !layout.AcceptsObjectFormat(objectFormat))
        {
            return Partial(data, version, objectFormat, [],
                $"object format {objectFormat} is not among the formats measured for {GameName(layout.Game)}: " +
                string.Join(", ", layout.ObjectFormats), 0);
        }

        var context = new ReadContext(layout, forcedObjectFormat ?? objectFormat, recordType);
        var scripts = new List<VmadScript>();

        // Where the last element the views show ends: the script count, then each completed script. A Partial read's
        // unread bytes start here, so the elements shown plus the unread bytes are the whole subrecord; a fragment
        // block that does not read is dropped whole and its bytes are unread.
        var shownEnd = cursor.Position;
        try
        {
            var count = cursor.ReadUInt16();
            shownEnd = cursor.Position;
            for (var i = 0; i < count; i++)
            {
                scripts.Add(ReadScript(ref cursor, context));
                shownEnd = cursor.Position;
            }

            VmadFragments? fragments = null;
            if (cursor.Remaining > 0)
            {
                fragments = ReadFragments(ref cursor, context);
            }

            return new VmadData(version, objectFormat, scripts, fragments, VmadReadStatus.Complete, null, data.Length,
                []);
        }
        catch (InvalidDataException ex)
        {
            // The reason names the failing byte; the unread bytes start where the shown elements end.
            return Partial(data, version, objectFormat, scripts, $"{ex.Message} at byte {cursor.Position}", shownEnd);
        }
    }

    private static VmadData Partial(ReadOnlySpan<byte> data, short? version, short? objectFormat,
        List<VmadScript> scripts, string problem, int bytesRead)
    {
        return new VmadData(version, objectFormat, scripts, null, VmadReadStatus.Partial, problem, bytesRead,
            data[bytesRead..].ToArray());
    }

    /// <summary>The game's name in a refusal's text.</summary>
    private static string GameName(BethesdaGame game) => game switch
    {
        BethesdaGame.Fallout4 => "Fallout 4",
        BethesdaGame.Fallout76 => "Fallout 76",
        _ => game.ToString()
    };

    /// <summary>A script count, then the scripts; each completed script is added to <paramref name="into" />.</summary>
    private static void ReadScripts(ref VmadCursor cursor, ReadContext context, List<VmadScript> into)
    {
        var count = cursor.ReadUInt16();
        for (var i = 0; i < count; i++)
        {
            into.Add(ReadScript(ref cursor, context));
        }
    }

    private static VmadScript ReadScript(ref VmadCursor cursor, ReadContext context)
    {
        var name = cursor.ReadLengthString();
        var status = cursor.ReadByte();
        var count = cursor.ReadUInt16();
        return new VmadScript(name, status, ReadProperties(ref cursor, context, count, 0));
    }

    private static List<VmadProperty> ReadProperties(ref VmadCursor cursor, ReadContext context, long count,
        int depth)
    {
        // A property is at least a length word, a type and a status: 4 bytes.
        RequireCount(ref cursor, count, 4, "property");
        var properties = new List<VmadProperty>();
        for (var i = 0L; i < count; i++)
        {
            properties.Add(ReadProperty(ref cursor, context, depth));
        }

        return properties;
    }

    private static VmadProperty ReadProperty(ref VmadCursor cursor, ReadContext context, int depth)
    {
        var name = cursor.ReadLengthString();
        var type = cursor.ReadByte();
        var status = cursor.ReadByte();
        return new VmadProperty(name, (VmadPropertyType)type, status, ReadValue(ref cursor, context, type, depth));
    }

    private static VmadValue ReadValue(ref VmadCursor cursor, ReadContext context, byte type, int depth)
    {
        switch (type)
        {
            case 0:
                return new VmadNoneValue();
            case 1:
                return ReadObject(ref cursor, context);
            case 2:
                return new VmadStringValue(cursor.ReadLengthString());
            case 3:
                return new VmadIntValue(cursor.ReadInt32());
            case 4:
                return new VmadFloatValue(cursor.ReadSingle());
            case 5:
                return new VmadBoolValue(cursor.ReadByte());
            case 7 when context.Layout.HasStructs:
                return ReadStruct(ref cursor, context, depth + 1);
            case >= 11 and <= 15:
            case 17 when context.Layout.HasStructs:
                return ReadArray(ref cursor, context, type, depth);
            default:
                // 6 and 16 (Variable) occur in no retail VMAD of any game; 7 and 17 are not Skyrim's; the rest are
                // not property types at all. Refused, never read by a guess.
                throw new InvalidDataException(
                    $"property type {type} is not decoded for {GameName(context.Layout.Game)}");
        }
    }

    private static VmadObjectValue ReadObject(ref VmadCursor cursor, ReadContext context)
    {
        // Object format 1 (Skyrim's older records): FormID, alias, unused. Any other format: unused, alias, FormID
        // (Cited: wbDefinitionsCommon.pas 2050-2070 selects "Object v1" on 1 only). The SUBRECORD's format decides
        // for every object, quest aliases included.
        if (context.ObjectFormat == 1)
        {
            var formId = cursor.ReadUInt32();
            var alias = cursor.ReadInt16();
            cursor.ReadUInt16();
            return new VmadObjectValue(formId, alias);
        }

        cursor.ReadUInt16();
        var aliasLast = cursor.ReadInt16();
        return new VmadObjectValue(cursor.ReadUInt32(), aliasLast);
    }

    private static VmadStructValue ReadStruct(ref VmadCursor cursor, ReadContext context, int depth)
    {
        if (depth > MaxStructDepth)
        {
            throw new InvalidDataException($"struct nesting deeper than {MaxStructDepth}");
        }

        var members = cursor.ReadUInt32();
        return new VmadStructValue(ReadProperties(ref cursor, context, members, depth));
    }

    private static VmadArrayValue ReadArray(ref VmadCursor cursor, ReadContext context, byte type, int depth)
    {
        var count = cursor.ReadUInt32();
        var minimum = type switch
        {
            11 => 8,
            12 => 2,
            13 or 14 => 4,
            15 => 1,
            _ => 4
        };

        // Checked before anything is allocated: a count the remaining bytes cannot hold is refused.
        RequireCount(ref cursor, count, minimum, "array element");
        var elements = new List<VmadValue>();
        for (var i = 0L; i < count; i++)
        {
            elements.Add(type == 17
                ? ReadStruct(ref cursor, context, depth + 1)
                : ReadValue(ref cursor, context, (byte)(type - 10), depth));
        }

        return new VmadArrayValue(elements);
    }

    private static void RequireCount(ref VmadCursor cursor, long count, int minimumSize, string what)
    {
        if (count > cursor.Remaining / minimumSize)
        {
            throw new InvalidDataException(
                $"{count} {what}s cannot fit in the {cursor.Remaining} bytes left");
        }
    }

    private static VmadFragments ReadFragments(ref VmadCursor cursor, ReadContext context)
    {
        var layout = context.Layout;
        if (layout.FragmentKindOf(context.RecordType) is not { } kind)
        {
            throw new InvalidDataException(
                $"{cursor.Remaining} bytes follow the scripts; {context.RecordType} has no fragment block in " +
                $"{GameName(layout.Game)}'s layout");
        }

        var fragments = kind switch
        {
            VmadFragmentKind.Quest => ReadQuestFragments(ref cursor, context),
            VmadFragmentKind.Indexed => ReadIndexedFragments(ref cursor, context),
            _ => ReadFlagFragments(ref cursor, context, kind)
        };

        if (cursor.Remaining == 0)
        {
            return fragments;
        }

        if (!layout.KeepsTrailingUnknown(context.RecordType))
        {
            throw new InvalidDataException($"{cursor.Remaining} bytes follow the fragments");
        }

        return fragments with { TrailingUnknown = cursor.ReadBytes(cursor.Remaining) };
    }

    /// <summary>The fragment block's head: Skyrim a file name, Fallout 4 and later a whole script entry.</summary>
    private static VmadScript ReadHead(ref VmadCursor cursor, ReadContext context)
    {
        return context.Layout.FragmentHeadIsScript
            ? ReadScript(ref cursor, context)
            : new VmadScript(cursor.ReadLengthString(), 0, []);
    }

    /// <summary>INFO, PACK and SCEN: Begin, End (and PACK's Change) by flag bit, then SCEN's phases.</summary>
    private static VmadFragments ReadFlagFragments(ref VmadCursor cursor, ReadContext context, VmadFragmentKind kind)
    {
        var extra = cursor.ReadSByte();
        var flags = cursor.ReadByte();
        var bits = kind == VmadFragmentKind.Package ? 3 : 2;
        var mask = (1 << bits) - 1;
        if ((flags & ~mask) != 0)
        {
            throw new InvalidDataException($"fragment flags 0x{flags:X2} hold bits outside {context.RecordType}'s " +
                                           $"0x{mask:X2}");
        }

        var head = ReadHead(ref cursor, context);
        var items = new List<VmadFragment>();
        for (var bit = 0; bit < bits; bit++)
        {
            if ((flags & (1 << bit)) == 0)
            {
                continue;
            }

            // The slot comes from the bit, never from the function's name (retail INFO 0x0002C2FB: Begin runs
            // Fragment_1).
            cursor.ReadSByte();
            var script = cursor.ReadLengthString();
            var function = cursor.ReadLengthString();
            var slot = bit switch
            {
                0 => VmadFragmentSlot.Begin,
                1 => VmadFragmentSlot.End,
                _ => VmadFragmentSlot.Change
            };
            items.Add(new VmadFragment(slot, -1, 0, script, function));
        }

        if (kind == VmadFragmentKind.Scene)
        {
            var phases = cursor.ReadUInt16();
            for (var i = 0; i < phases; i++)
            {
                var phaseFlag = cursor.ReadByte();
                // One word in the record's byte order; the phase index is its low byte (design D3).
                var word = cursor.ReadUInt32();
                cursor.ReadSByte();
                var script = cursor.ReadLengthString();
                var function = cursor.ReadLengthString();
                var slot = phaseFlag switch
                {
                    1 => VmadFragmentSlot.PhaseStart,
                    2 => VmadFragmentSlot.PhaseCompletion,
                    _ => VmadFragmentSlot.PhaseOther
                };
                var entry = slot == VmadFragmentSlot.PhaseOther ? phaseFlag : 0;
                items.Add(new VmadFragment(slot, (int)(word & 0xFF), entry, script, function));
            }
        }

        return new VmadFragments(kind, extra, head, items, [], []);
    }

    /// <summary>QUST: the stage fragments, then the alias scripts.</summary>
    private static VmadFragments ReadQuestFragments(ref VmadCursor cursor, ReadContext context)
    {
        var extra = cursor.ReadSByte();
        var count = cursor.ReadUInt16();
        VmadScript head;
        if (context.Layout.FragmentHeadIsScript)
        {
            // Fallout 4 and later: a script name, and only when it is not empty a status and properties.
            var name = cursor.ReadLengthString();
            if (name.Length == 0)
            {
                head = new VmadScript(name, 0, []);
            }
            else
            {
                var status = cursor.ReadByte();
                var properties = cursor.ReadUInt16();
                head = new VmadScript(name, status, ReadProperties(ref cursor, context, properties, 0));
            }
        }
        else
        {
            head = new VmadScript(cursor.ReadLengthString(), 0, []);
        }

        var items = new List<VmadFragment>();
        for (var i = 0; i < count; i++)
        {
            // One word in the record's byte order: the stage is its low half (design D3).
            var word = cursor.ReadUInt32();
            var logEntry = cursor.ReadInt32();
            cursor.ReadSByte();
            var script = cursor.ReadLengthString();
            var function = cursor.ReadLengthString();
            items.Add(new VmadFragment(VmadFragmentSlot.Stage, (int)(word & 0xFFFF), logEntry, script, function));
        }

        var aliases = new List<VmadQuestAlias>();
        var aliasCount = cursor.ReadUInt16();
        for (var i = 0; i < aliasCount; i++)
        {
            var alias = ReadObject(ref cursor, context);
            var aliasVersion = cursor.ReadInt16();
            var aliasFormat = cursor.ReadInt16();
            var scripts = new List<VmadScript>();
            ReadScripts(ref cursor, context, scripts);
            aliases.Add(new VmadQuestAlias(alias, aliasVersion, aliasFormat, scripts));
        }

        return new VmadFragments(VmadFragmentKind.Quest, extra, head, items, aliases, []);
    }

    /// <summary>PERK, TERM and TMLM: fragments by index.</summary>
    private static VmadFragments ReadIndexedFragments(ref VmadCursor cursor, ReadContext context)
    {
        var extra = cursor.ReadSByte();
        var head = ReadHead(ref cursor, context);
        var count = cursor.ReadUInt16();
        var items = new List<VmadFragment>();
        for (var i = 0; i < count; i++)
        {
            // One word in the record's byte order: the index is its low half (design D3).
            var word = cursor.ReadUInt32();
            cursor.ReadSByte();
            var script = cursor.ReadLengthString();
            var function = cursor.ReadLengthString();
            items.Add(new VmadFragment(VmadFragmentSlot.Indexed, (int)(word & 0xFFFF), 0, script, function));
        }

        return new VmadFragments(VmadFragmentKind.Indexed, extra, head, items, [], []);
    }

    /// <summary>What every step of one read shares: layout, the object format followed, record type.</summary>
    private sealed record ReadContext(VmadLayout Layout, short ObjectFormat, string RecordType);

    /// <summary>
    ///     A forward cursor in the record's byte order. A read that would pass the end throws
    ///     <see cref="InvalidDataException" />, caught only by <see cref="ReadCore" />, which turns it into a Partial
    ///     result at <see cref="Position" />.
    /// </summary>
    private ref struct VmadCursor
    {
        private readonly ReadOnlySpan<byte> _data;
        private readonly bool _bigEndian;

        internal VmadCursor(ReadOnlySpan<byte> data, bool bigEndian)
        {
            _data = data;
            _bigEndian = bigEndian;
            Position = 0;
        }

        internal int Position { get; private set; }

        internal readonly int Remaining => _data.Length - Position;

        internal byte ReadByte() => Take(1)[0];

        internal sbyte ReadSByte() => unchecked((sbyte)Take(1)[0]);

        internal short ReadInt16()
        {
            var span = Take(2);
            return _bigEndian
                ? BinaryPrimitives.ReadInt16BigEndian(span)
                : BinaryPrimitives.ReadInt16LittleEndian(span);
        }

        internal ushort ReadUInt16()
        {
            var span = Take(2);
            return _bigEndian
                ? BinaryPrimitives.ReadUInt16BigEndian(span)
                : BinaryPrimitives.ReadUInt16LittleEndian(span);
        }

        internal int ReadInt32()
        {
            var span = Take(4);
            return _bigEndian
                ? BinaryPrimitives.ReadInt32BigEndian(span)
                : BinaryPrimitives.ReadInt32LittleEndian(span);
        }

        internal uint ReadUInt32()
        {
            var span = Take(4);
            return _bigEndian
                ? BinaryPrimitives.ReadUInt32BigEndian(span)
                : BinaryPrimitives.ReadUInt32LittleEndian(span);
        }

        internal float ReadSingle()
        {
            var span = Take(4);
            return _bigEndian
                ? BinaryPrimitives.ReadSingleBigEndian(span)
                : BinaryPrimitives.ReadSingleLittleEndian(span);
        }

        /// <summary>A u16 length in the record's byte order, then that many UTF-8 bytes.</summary>
        internal string ReadLengthString()
        {
            var length = ReadUInt16();
            return Encoding.UTF8.GetString(Take(length));
        }

        internal byte[] ReadBytes(int count) => Take(count).ToArray();

        private ReadOnlySpan<byte> Take(int count)
        {
            if (count > Remaining)
            {
                throw new InvalidDataException(
                    $"truncated: {count} bytes needed, {Remaining} left");
            }

            var span = _data.Slice(Position, count);
            Position += count;
            return span;
        }
    }
}
