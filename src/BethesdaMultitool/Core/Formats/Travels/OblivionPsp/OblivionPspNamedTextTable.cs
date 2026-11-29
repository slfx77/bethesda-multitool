using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The one walker of the Oblivion PSP rule and icon tables (<see cref="OblivionPspNamedTextLayout" />), and the parts the
///     item reader shares with it (<see cref="Walk" />: the 8-byte type header, the record array's fit and claim, hashed
///     names, pool strings and the findings), so that the three readers cannot drift. Every number is LITTLE-endian (the
///     PSP is little-endian, unlike the big-endian J2ME titles of the same family).
/// </summary>
/// <remarks>
///     <para>
///         Refused, in this order: every refusal of <see cref="OblivionPspBlockResource" />; a type word other than the
///         table's; a block shorter than the type header; no pair at block offset 4; an array pointer that names anything
///         but block offset 8 (a null one only with a count of 0); a pair at block offset 0; (items only) a count of 0;
///         an array that does not fit the block after the header; a pointer field without a pair; a string without a 0x00
///         or outside the block; then the claims (<see cref="OblivionPspBlockClaims.TryClose" />).
///     </para>
///     <para>
///         Read with a value finding, under the item study's check ids: C8 a null pointer in a record not named
///         UNDEFINED; C9 unwritten bytes other than CD CD; C10 a stored hash other than the add fold of the name's bytes
///         before its first 0x00 (always compared, an empty name included: Measured, every item, rule and icon name stores
///         that fold, 0 for an empty name, unlike the quest records that store 0 for some names); C11 a name buffer
///         holding bytes after its name, or no 0x00; C14 a name hash held by two records (items and rules; for icons a
///         content note when both names are equal: icon tables hold some names twice (Measured)); C16 a string or name holding a byte under 0x20
///         or at or above 0x7F. These counts are the reader's own, not the study's.
///     </para>
///     <para>
///         A count of 0 is read for rules and icons (no family is needed) with a null array pointer, the only form that
///         tiles; no retail table is empty, so how the build tool writes one is not measured (Inferred). Bounds: the count
///         is a u16, so a table holds at most 65,535 records; the fit is checked before any record list is allocated; every
///         loop runs over the count; the claims are bounded by <see cref="OblivionPspBlockClaims.MaximumClaims" />.
///     </para>
/// </remarks>
internal static class OblivionPspNamedTextTable
{
    private const byte UnwrittenByte = 0xCD;
    private const int UnwrittenLength = 2;
    private const int NameBufferLength = 32;
    private const string UndefinedName = "UNDEFINED";

    /// <summary>Reads the container of a table and checks its type word.</summary>
    /// <param name="payload">Exactly the wrapper's payload (<see cref="OblivionPspBlockPayload.Payload" />).</param>
    /// <param name="typeWord">The table's type word.</param>
    /// <param name="kind">What a record is, for the texts (<c>item</c>, <c>rule</c>, <c>icon</c>).</param>
    /// <param name="error">Why the payload is refused, or null.</param>
    /// <returns>The container, or null.</returns>
    internal static OblivionPspBlockResource? TryReadContainer(ReadOnlyMemory<byte> payload, uint typeWord, string kind,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(kind);
        var container = OblivionPspBlockResource.TryRead(payload.Span, out error);
        if (container is null)
        {
            return null;
        }

        if (container.TypeWord != typeWord)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The type word is 0x{container.TypeWord:X}; {Article(kind)} {kind} table holds 0x{typeWord:X}.");
            return null;
        }

        return container;
    }

    /// <summary>Reads a rule or icon table (see the type remarks).</summary>
    /// <param name="payload">Exactly the wrapper's payload.</param>
    /// <param name="typeWord">The table's type word.</param>
    /// <param name="kind">What a record is, for the texts (<c>rule</c>, <c>icon</c>).</param>
    /// <param name="textLabel">What the pointer at +0x24 names, for the texts (<c>text</c>, <c>picture name</c>).</param>
    /// <param name="repeatedNamesAreContentNotes">Whether a name hash held twice is a content note (icons) or a value finding (rules).</param>
    /// <param name="error">Why the payload is refused, or null.</param>
    /// <returns>The table, or null.</returns>
    internal static Table? TryRead(ReadOnlyMemory<byte> payload, uint typeWord, string kind, string textLabel,
        bool repeatedNamesAreContentNotes, out string? error)
    {
        ArgumentNullException.ThrowIfNull(textLabel);
        var container = TryReadContainer(payload, typeWord, kind, out error);
        if (container is null)
        {
            return null;
        }

        var walk = new Walk(container, kind);
        if (!walk.TryTypeHeader(false, out var count, out var headerFill, out error)
            || !walk.TryArray(count, OblivionPspNamedTextLayout.RecordSize, out error))
        {
            return null;
        }

        var entries = new List<Entry>(count);
        for (var index = 0; index < count; index++)
        {
            var offset = OblivionPspNamedTextLayout.ArrayStart + index * OblivionPspNamedTextLayout.RecordSize;
            walk.Claims.DeclarePointerField(offset + OblivionPspNamedTextLayout.TextOffset);
            var name = walk.HashedName(index, offset, OblivionPspNamedTextLayout.NameOffset, "name");
            if (!walk.TryString(index, name.Name, offset, OblivionPspNamedTextLayout.TextOffset, textLabel, out var text,
                    out error))
            {
                return null;
            }

            entries.Add(new Entry(index, offset, name, text));
        }

        walk.CheckRepeatedNames(entries.Select(static entry => (entry.Index, entry.BlockOffset, entry.Name)).ToList(),
            repeatedNamesAreContentNotes);
        if (!walk.Claims.TryClose(out error))
        {
            return null;
        }

        return new Table(container, entries.AsReadOnly(), walk.Findings, headerFill);
    }

    private static string Article(string kind)
    {
        return kind.Length > 0 && "aeiouAEIOU".Contains(kind[0]) ? "an" : "a";
    }

    /// <summary>One record of a rule or icon table.</summary>
    /// <param name="Index">The array index.</param>
    /// <param name="BlockOffset">The record's block offset.</param>
    /// <param name="Name">The hashed name at +0x00.</param>
    /// <param name="Text">The string the pointer at +0x24 names, or null for a null pointer.</param>
    internal sealed record Entry(int Index, int BlockOffset, OblivionPspHashedName Name, string? Text);

    /// <summary>A read rule or icon table.</summary>
    /// <param name="Container">The block container.</param>
    /// <param name="Entries">The records, array order.</param>
    /// <param name="Findings">The findings, walking order.</param>
    /// <param name="HeaderFill">The type header's two unwritten bytes.</param>
    internal sealed record Table(
        OblivionPspBlockResource Container,
        IReadOnlyList<Entry> Entries,
        IReadOnlyList<OblivionPspFinding> Findings,
        ReadOnlyMemory<byte> HeaderFill);

    /// <summary>The state of one read of an item, rule or icon table: the claims, the findings, the strings checked.</summary>
    internal sealed class Walk
    {
        private readonly OblivionPspBlockResource _container;
        private readonly string _kind;
        private readonly List<OblivionPspFinding> _findings = [];
        private readonly HashSet<int> _checkedStrings = [];

        /// <summary>Starts a read.</summary>
        /// <param name="container">The container.</param>
        /// <param name="kind">What a record is, for the texts (<c>item</c>, <c>rule</c>, <c>icon</c>).</param>
        public Walk(OblivionPspBlockResource container, string kind)
        {
            ArgumentNullException.ThrowIfNull(container);
            ArgumentNullException.ThrowIfNull(kind);
            _container = container;
            _kind = kind;
            Block = container.Block;
            Claims = new OblivionPspBlockClaims(container);
        }

        /// <summary>The container's block.</summary>
        public ReadOnlyMemory<byte> Block { get; }

        /// <summary>The claims of this read.</summary>
        public OblivionPspBlockClaims Claims { get; }

        /// <summary>The findings so far, walking order.</summary>
        public ReadOnlyCollection<OblivionPspFinding> Findings => _findings.AsReadOnly();

        /// <summary>
        ///     Checks and claims the 8-byte type header: the count, the array pointer (its pair names block offset 8; a null
        ///     one only with a count of 0), no pair at block offset 0, and (when asked) a count above 0; the two unwritten
        ///     bytes give a C9 finding when they are not CD CD.
        /// </summary>
        /// <param name="refuseEmpty">Whether a count of 0 is refused (items: no family can be named).</param>
        /// <param name="count">The u16 count.</param>
        /// <param name="headerFill">The two unwritten bytes.</param>
        /// <param name="error">Why the header is refused, or null.</param>
        /// <returns>Whether the header holds.</returns>
        public bool TryTypeHeader(bool refuseEmpty, out int count, out ReadOnlyMemory<byte> headerFill, out string? error)
        {
            count = 0;
            headerFill = ReadOnlyMemory<byte>.Empty;
            if (_container.BlockLength < OblivionPspNamedTextLayout.TypeHeaderLength)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"The {_container.BlockLength}-byte block is shorter than the {OblivionPspNamedTextLayout.TypeHeaderLength}-byte type header of {Article(_kind)} {_kind} table.");
                return false;
            }

            count = BinaryPrimitives.ReadUInt16LittleEndian(Block.Span[OblivionPspNamedTextLayout.CountOffset..]);
            if (!_container.TryGetFixup(OblivionPspNamedTextLayout.ArrayPointerOffset, out var pointer))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"The {_kind} table has no array pointer at block offset {OblivionPspNamedTextLayout.ArrayPointerOffset}.");
                return false;
            }

            var start = pointer.TargetOffset;
            var nullWhenEmpty = count == 0 && start is null;
            if (start != OblivionPspNamedTextLayout.ArrayStart && !nullWhenEmpty)
            {
                var named = start is { } target ? (uint)target : OblivionPspBlockResource.NullTarget;
                error = string.Create(CultureInfo.InvariantCulture,
                    $"The array pointer at block offset {OblivionPspNamedTextLayout.ArrayPointerOffset} names 0x{named:X}; the array follows the {OblivionPspNamedTextLayout.TypeHeaderLength}-byte header at 0x{OblivionPspNamedTextLayout.ArrayStart:X}.");
                return false;
            }

            if (_container.TryGetFixup(OblivionPspNamedTextLayout.CountOffset, out _))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"The {_kind} table has a pointer at block offset {OblivionPspNamedTextLayout.CountOffset}; its header holds the count there.");
                return false;
            }

            if (count == 0 && refuseEmpty)
            {
                error = "The " + _kind + " table holds 0 records, which names no layout.";
                return false;
            }

            headerFill = Block.Slice(OblivionPspNamedTextLayout.HeaderFillOffset, UnwrittenLength);
            CheckFill(OblivionPspNamedTextLayout.HeaderFillOffset, headerFill.Span);
            Claims.DeclarePointerField(OblivionPspNamedTextLayout.ArrayPointerOffset);
            return Claims.TryClaim(0, OblivionPspNamedTextLayout.TypeHeaderLength, "type header", out error);
        }

        /// <summary>Checks that <paramref name="count" /> records fit the block after the header, then claims the array.</summary>
        /// <param name="count">The record count.</param>
        /// <param name="recordSize">The record size.</param>
        /// <param name="error">Why the array is refused, or null.</param>
        /// <returns>Whether the array was claimed.</returns>
        public bool TryArray(int count, int recordSize, out string? error)
        {
            var arrayLength = (long)count * recordSize;
            if (OblivionPspNamedTextLayout.ArrayStart + arrayLength > _container.BlockLength)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{count} records of {recordSize} bytes do not fit the {_container.BlockLength}-byte block after its {OblivionPspNamedTextLayout.TypeHeaderLength}-byte header.");
                return false;
            }

            return Claims.TryClaim(OblivionPspNamedTextLayout.ArrayStart, (int)arrayLength, _kind + " array", out error);
        }

        /// <summary>
        ///     Reads the hashed name at <paramref name="recordOffset" /> + <paramref name="field" /> (a u32, then 32 bytes),
        ///     with its C10, C11 and C16 findings.
        /// </summary>
        /// <param name="index">The record's index, for the texts.</param>
        /// <param name="recordOffset">The record's block offset.</param>
        /// <param name="field">The name's record offset.</param>
        /// <param name="label">What the name is, for the texts (<c>name</c>, <c>class</c>).</param>
        /// <returns>The name.</returns>
        public OblivionPspHashedName HashedName(int index, int recordOffset, int field, string label)
        {
            var at = recordOffset + field;
            var hash = BinaryPrimitives.ReadUInt32LittleEndian(Block.Span[at..]);
            var buffer = Block.Slice(at + sizeof(uint), NameBufferLength);
            var span = buffer.Span;
            var name = OblivionPspFixedText.Read(span, out var terminated);
            var end = span.IndexOf((byte)0);
            var nameBytes = terminated ? span[..end] : span;
            var fold = OblivionPspKeyHash.AddFold31(nameBytes);
            if (fold != hash)
            {
                ValueFinding("C10", string.Create(CultureInfo.InvariantCulture,
                    $"Record {index}: the stored hash 0x{hash:X8} of the {label} \"{name}\" is not the fold of its name, 0x{fold:X8}; the stored hash is used."), recordOffset);
            }

            if (!terminated)
            {
                ValueFinding("C11", string.Create(CultureInfo.InvariantCulture,
                    $"Record {index}: the {label} buffer holds no 0x00; its {NameBufferLength} bytes are read as the name."), recordOffset);
            }
            else
            {
                var after = span[(end + 1)..];
                if (after.IndexOfAnyExcept((byte)0) >= 0)
                {
                    ValueFinding("C11", string.Create(CultureInfo.InvariantCulture,
                        $"Record {index}: the {label} buffer holds bytes after its name ({OblivionPspBlockResource.HexBytes(after)}); every measured buffer is zero there."), recordOffset);
                }
            }

            CheckPrintable(at + sizeof(uint), nameBytes);
            return new OblivionPspHashedName(hash, name, terminated, buffer);
        }

        /// <summary>
        ///     Reads the pool string a pointer field names through its pair (never through the stored word): null for a null
        ///     pair (a C8 finding unless the record is named UNDEFINED); refused when the field has no pair or the string
        ///     cannot be claimed. Each string start is checked for C16 once.
        /// </summary>
        /// <param name="index">The record's index, for the texts.</param>
        /// <param name="recordName">The record's name, for the texts and the C8 rule.</param>
        /// <param name="recordOffset">The record's block offset.</param>
        /// <param name="field">The pointer's record offset.</param>
        /// <param name="label">What the string is, for the texts (<c>asset</c>, <c>rule1</c>, <c>text</c>).</param>
        /// <param name="text">The string, or null.</param>
        /// <param name="error">Why the string is refused, or null.</param>
        /// <returns>Whether the field was read.</returns>
        public bool TryString(int index, string recordName, int recordOffset, int field, string label, out string? text,
            out string? error)
        {
            text = null;
            var at = recordOffset + field;
            if (!_container.TryGetFixup(at, out var pair))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"The pointer field at block offset 0x{at:X} has no fixup pair.");
                return false;
            }

            if (pair.TargetOffset is not { } target)
            {
                if (!string.Equals(recordName, UndefinedName, StringComparison.Ordinal))
                {
                    ValueFinding("C8", string.Create(CultureInfo.InvariantCulture,
                        $"Record {index} ({recordName}) has a null {label} pointer; every measured null pointer is in a record named UNDEFINED."), recordOffset);
                }

                error = null;
                return true;
            }

            var what = string.Create(CultureInfo.InvariantCulture, $"{label} of record {index}");
            if (!Claims.TryClaimString(target, what, out var value, out error))
            {
                return false;
            }

            if (_checkedStrings.Add(target))
            {
                CheckPrintable(target, Block.Span.Slice(target, value.Length));
            }

            text = value;
            return true;
        }

        /// <summary>A C9 finding when two unwritten bytes are not CD CD.</summary>
        /// <param name="blockOffset">The bytes' block offset.</param>
        /// <param name="bytes">The two bytes.</param>
        public void CheckFill(int blockOffset, ReadOnlySpan<byte> bytes)
        {
            if (bytes.IndexOfAnyExcept(UnwrittenByte) < 0)
            {
                return;
            }

            ValueFinding("C9", string.Create(CultureInfo.InvariantCulture,
                $"The two unwritten bytes at block 0x{blockOffset:X} are {OblivionPspBlockResource.HexBytes(bytes)}; every measured resource holds CD CD."), blockOffset);
        }

        /// <summary>
        ///     A C14 finding for every record whose stored name hash an earlier record holds: a value finding (items, rules)
        ///     or a content note of the stored facts (icons whose two names are equal; two different icon names of one
        ///     hash are a value finding naming both). Both records stay in the model.
        /// </summary>
        /// <param name="records">The records' index, block offset and name, array order.</param>
        /// <param name="asContentNotes">Whether the finding is a content note.</param>
        public void CheckRepeatedNames(List<(int Index, int BlockOffset, OblivionPspHashedName Name)> records,
            bool asContentNotes)
        {
            ArgumentNullException.ThrowIfNull(records);
            var first = new Dictionary<uint, (int Index, string Name)>(records.Count);
            foreach (var (index, offset, name) in records)
            {
                if (!first.TryGetValue(name.StoredHash, out var earlier))
                {
                    first.Add(name.StoredHash, (index, name.Name));
                    continue;
                }

                var sameName = string.Equals(earlier.Name, name.Name, StringComparison.Ordinal);
                if (asContentNotes && sameName)
                {
                    _findings.Add(new OblivionPspFinding(OblivionPspFindingClass.ContentNote, "C14",
                        string.Create(CultureInfo.InvariantCulture,
                            $"Records {earlier.Index} and {index} both hold \"{name.Name}\" (0x{name.StoredHash:X8})."), offset));
                }
                else if (asContentNotes)
                {
                    ValueFinding("C14", string.Create(CultureInfo.InvariantCulture,
                        $"Records {earlier.Index} (\"{earlier.Name}\") and {index} (\"{name.Name}\") share the name hash 0x{name.StoredHash:X8}; every measured icon name held twice is the same name."), offset);
                }
                else
                {
                    ValueFinding("C14", string.Create(CultureInfo.InvariantCulture,
                        $"Records {earlier.Index} and {index} share the name hash 0x{name.StoredHash:X8}; every measured item and rule table holds each once."), offset);
                }
            }
        }

        private void CheckPrintable(int blockOffset, ReadOnlySpan<byte> bytes)
        {
            foreach (var value in bytes)
            {
                if (value is < 0x20 or >= 0x7F)
                {
                    ValueFinding("C16", string.Create(CultureInfo.InvariantCulture,
                        $"The string at block 0x{blockOffset:X} holds the byte 0x{value:X2}; every measured string is printable ASCII."), blockOffset);
                    return;
                }
            }
        }

        private void ValueFinding(string check, string text, int blockOffset)
        {
            _findings.Add(new OblivionPspFinding(OblivionPspFindingClass.ValueFinding, check, text, blockOffset));
        }
    }
}
