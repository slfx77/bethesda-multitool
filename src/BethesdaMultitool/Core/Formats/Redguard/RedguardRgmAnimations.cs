using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     A Redguard map's animation table: every RAHD object's RAAN animation meshes and RAGR groups, and the frame each
///     actor first shows (RG-3DC, 2026-10-28; docs/formats/redguard-rg-exe-3dc-20261028.md).
/// </summary>
/// <remarks>
///     <para>
///         <b>Layout</b> (Measured, design D-1, on all 27 retail maps). A RAHD object record (165 bytes after the 8-byte
///         header) holds its label at +4 (9 bytes, NUL-padded), its RAAN entry count at +33, the entries' byte length at
///         +37, their RAAN offset at +41 and its RAGR offset at +49. RAAN entries (u32 planes, u8 frames, u8 flag, a C
///         string path) start at +41, which equals the running position on 213 of 213 animated objects, and span +37
///         bytes on 213 of 213. RAGR records start at +49: a u16 size, then u16 id, u16 word 2, u16 word 3, u16 n and n
///         3-byte entries (size = 8 + 3n on 8,353 of 8,353), ended by a u16 0; the walks of every object tile the chunk
///         exactly on 27 of 27 maps (walking only the animated objects leaves gaps on 27 of 27). A table that breaks any
///         of these is refused WHOLE with the reason (no partial table): the map still draws, without actors.
///     </para>
///     <para>
///         <b>Group lookup and the delay byte (Read, 0x9225D, design review D13).</b> RG.EXE stores each RAGR record's
///         group block at the slot of its id (word +2): an id above 0xB1 is fatal (0x441) and an id seen twice is fatal
///         (0x442). The block's first byte is the record's word 2's low byte, the delay 0x1A0D7 adds (<see
///         cref="RedguardRgmAnimationGroup.DelayByte" />). Group 0 is the record whose id is 0 (the first record on 212 of
///         212 retail animated objects).
///     </para>
///     <para>
///         <b>The rest frame (C6, Read; <see cref="RestFrame" />).</b> 0x9225D converts each kind-0 entry's flat index
///         through the frame table 0x912C4 builds (one item per RAAN frame, entry by entry in RAAN order), sets the
///         current group to 0xFFFF and calls 0x1A0D7(obj, 0, 0), which queues group 0 and calls 0x1A434: under a fresh
///         state a kind-3 entry advances the index by one (it is consumed, 0x1AABC), and the first kind-0 entry
///         (0x1A89A) writes the handle and the frame (+0x220, +0x21E at 0x1A8E3) that 0xAFCB9 hands Man3dBuildFrame
///         0x1168F. 192 of the 212 retail actors do not rest on (entry 0, frame 0). ⚠ Open (O-3): a per-actor script
///         (hooks 0x62ED6, 0x498EE, run first in the same tick) that might start another group before the first tick; BMT
///         runs no script.
///     </para>
///     <para>
///         <b>Rows.</b> An MPOB row is matched to its object by label, ordinal and exact (BMT's rule, Inferred: RAHD labels
///         are unique on 27 of 27 maps and every MPOB object name matches one exactly, design review D14); a table whose
///         labels repeat is refused.
///     </para>
/// </remarks>
internal static class RedguardRgmAnimations
{
    /// <summary>Bytes of the <c>RAHD</c> header before its records.</summary>
    public const int ObjectTableHeaderLength = 8;

    /// <summary>Bytes in one <c>RAHD</c> record.</summary>
    public const int ObjectRecordLength = 165;

    /// <summary>The largest group id RG.EXE accepts (0x9225D: above it, fatal error 0x441).</summary>
    public const int MaximumGroupId = 0xB1;

    /// <summary>The entry kind that names a frame through the flat frame table (0x1A89A).</summary>
    public const int FrameEntryKind = 0;

    /// <summary>The entry kind a fresh state steps over (0x1AABC).</summary>
    public const int StepEntryKind = 3;

    /// <summary>
    ///     Reads the table from the three chunks' payloads (any may be empty). A map whose objects own no RAAN entries
    ///     reads as an empty, valid table without walking RAGR (RAGR then stays a native span, as before).
    /// </summary>
    /// <param name="rahd">The RAHD payload.</param>
    /// <param name="raan">The RAAN payload.</param>
    /// <param name="ragr">The RAGR payload.</param>
    /// <param name="cancellationToken">Cancels between objects.</param>
    /// <returns>The table, or a refused table with its reason.</returns>
    public static RedguardRgmAnimationTable Read(ReadOnlySpan<byte> rahd, ReadOnlySpan<byte> raan,
        ReadOnlySpan<byte> ragr, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var culture = CultureInfo.InvariantCulture;
        if (rahd.Length < ObjectTableHeaderLength)
        {
            return RedguardRgmAnimationTable.Refused(string.Create(culture,
                $"RAHD is {rahd.Length} bytes, shorter than its header"));
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(rahd);
        if (ObjectTableHeaderLength + (long)count * ObjectRecordLength != rahd.Length)
        {
            return RedguardRgmAnimationTable.Refused(string.Create(culture,
                $"RAHD declares {count} objects of {ObjectRecordLength} bytes, which do not tile its {rahd.Length} bytes"));
        }

        var records = new List<(string Label, int MeshCount, int MeshBytes, int MeshOffset, int GroupOffset)>((int)count);
        var labels = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var record = rahd.Slice(ObjectTableHeaderLength + i * ObjectRecordLength, ObjectRecordLength);
            var label = PaddedName(record.Slice(4, 9));
            if (!labels.Add(label))
            {
                return RedguardRgmAnimationTable.Refused(string.Create(culture,
                    $"RAHD object {i} repeats the label '{label}', so an MPOB row cannot name one object"));
            }

            records.Add((label, BinaryPrimitives.ReadInt32LittleEndian(record[33..]),
                BinaryPrimitives.ReadInt32LittleEndian(record[37..]), BinaryPrimitives.ReadInt32LittleEndian(record[41..]),
                BinaryPrimitives.ReadInt32LittleEndian(record[49..])));
        }

        if (!records.Any(static record => record.MeshCount > 0))
        {
            return new RedguardRgmAnimationTable([], null);
        }

        var meshes = new List<RedguardRgmAnimationMesh>[records.Count];
        var position = 0;
        for (var i = 0; i < records.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (label, meshCount, meshBytes, meshOffset, _) = records[i];
            meshes[i] = [];
            if (meshCount <= 0)
            {
                continue;
            }

            if (meshOffset != position)
            {
                return RedguardRgmAnimationTable.Refused(string.Create(culture,
                    $"object {label}'s RAAN offset {meshOffset} is not the running position {position}"));
            }

            for (var k = 0; k < meshCount; k++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (position + 6 > raan.Length)
                {
                    return RedguardRgmAnimationTable.Refused(string.Create(culture,
                        $"RAAN runs out at object {label}'s entry {k}"));
                }

                var end = raan[(position + 6)..].IndexOf((byte)0);
                if (end < 0)
                {
                    return RedguardRgmAnimationTable.Refused(string.Create(culture,
                        $"object {label}'s RAAN entry {k} has no terminated path"));
                }

                var path = Encoding.ASCII.GetString(raan.Slice(position + 6, end));
                meshes[i].Add(new RedguardRgmAnimationMesh(i, path,
                    (int)BinaryPrimitives.ReadUInt32LittleEndian(raan[position..]), raan[position + 4],
                    (char)raan[position + 5]));
                position += 6 + end + 1;
            }

            if (position - meshOffset != meshBytes)
            {
                return RedguardRgmAnimationTable.Refused(string.Create(culture,
                    $"object {label}'s RAAN entries span {position - meshOffset} bytes, not the {meshBytes} RAHD +37 declares"));
            }
        }

        if (position != raan.Length)
        {
            return RedguardRgmAnimationTable.Refused(string.Create(culture,
                $"RAAN entries end at {position} of {raan.Length} bytes"));
        }

        // Check disjoint, complete walks before allocating any group entry arrays. This also runs in the
        // memory-estimate pre-pass, where source bytes alone must bound work and retained data.
        if (ValidateGroupWalks(records, ragr, cancellationToken) is { } groupReason)
        {
            return RedguardRgmAnimationTable.Refused(groupReason);
        }

        var groups = new List<RedguardRgmAnimationGroup>[records.Count];
        for (var i = 0; i < records.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (label, _, _, _, at) = records[i];
            groups[i] = [];
            if (at < 0 || at > ragr.Length)
            {
                return RedguardRgmAnimationTable.Refused(string.Create(culture,
                    $"object {label}'s RAGR offset {at} lies outside the {ragr.Length}-byte chunk"));
            }

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (at + 2 > ragr.Length)
                {
                    return RedguardRgmAnimationTable.Refused(string.Create(culture,
                        $"object {label}'s RAGR records run past the chunk's end without a terminating u16 0"));
                }

                var size = BinaryPrimitives.ReadUInt16LittleEndian(ragr[at..]);
                if (size == 0)
                {
                    at += 2;
                    break;
                }

                if (size < 8 || at + 2 + size > ragr.Length)
                {
                    return RedguardRgmAnimationTable.Refused(string.Create(culture,
                        $"object {label}'s RAGR record at {at} declares {size} bytes, outside the chunk or below its 8-byte head"));
                }

                var id = BinaryPrimitives.ReadUInt16LittleEndian(ragr[(at + 2)..]);
                var word2 = BinaryPrimitives.ReadUInt16LittleEndian(ragr[(at + 4)..]);
                var word3 = BinaryPrimitives.ReadUInt16LittleEndian(ragr[(at + 6)..]);
                var entryCount = BinaryPrimitives.ReadUInt16LittleEndian(ragr[(at + 8)..]);
                if (size != 8 + 3 * entryCount)
                {
                    return RedguardRgmAnimationTable.Refused(string.Create(culture,
                        $"object {label}'s RAGR record at {at} declares {size} bytes for {entryCount} entries (8 + 3n is {8 + 3 * entryCount})"));
                }

                var entries = new int[entryCount];
                for (var k = 0; k < entryCount; k++)
                {
                    var entry = at + 10 + 3 * k;
                    entries[k] = BinaryPrimitives.ReadUInt16LittleEndian(ragr[entry..]) | (ragr[entry + 2] << 16);
                }

                groups[i].Add(new RedguardRgmAnimationGroup(id, word2, word3, entries));
                at += 2 + size;
            }

        }

        var objects = new List<RedguardRgmAnimatedObject>();
        for (var i = 0; i < records.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (meshes[i].Count == 0)
            {
                continue;
            }

            var rest = RestFrame(meshes[i], groups[i], out var reason, cancellationToken);
            objects.Add(new RedguardRgmAnimatedObject(i, records[i].Label, meshes[i], groups[i], rest, reason));
        }

        return new RedguardRgmAnimationTable(objects, null);
    }

    /// <summary>
    ///     Validates RAGR framing and exact tiling without allocating entry arrays. Sorted starts make an overlapping
    ///     walk fail before it can be decoded again; successful walks visit each byte range once.
    /// </summary>
    /// <param name="records">The decoded RAHD records, in object order.</param>
    /// <param name="ragr">The borrowed RAGR payload.</param>
    /// <param name="cancellationToken">Cancels between walks and group records.</param>
    /// <returns>The existing table-refusal reason, or null for complete, disjoint walks.</returns>
    private static string? ValidateGroupWalks(
        IReadOnlyList<(string Label, int MeshCount, int MeshBytes, int MeshOffset, int GroupOffset)> records,
        ReadOnlySpan<byte> ragr, CancellationToken cancellationToken)
    {
        var culture = CultureInfo.InvariantCulture;
        var cursor = 0;
        foreach (var record in records.OrderBy(static record => record.GroupOffset))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var at = record.GroupOffset;
            if (at < 0 || at > ragr.Length)
            {
                return string.Create(culture,
                    $"object {record.Label}'s RAGR offset {at} lies outside the {ragr.Length}-byte chunk");
            }

            if (at != cursor)
            {
                return string.Create(culture,
                    $"the objects' RAGR walks leave a gap or overlap at {Math.Min(at, cursor)} (covered to {cursor})");
            }

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (at + 2 > ragr.Length)
                {
                    return string.Create(culture,
                        $"object {record.Label}'s RAGR records run past the chunk's end without a terminating u16 0");
                }

                var size = BinaryPrimitives.ReadUInt16LittleEndian(ragr[at..]);
                if (size == 0)
                {
                    cursor = at + 2;
                    break;
                }

                if (size < 8 || at + 2 + size > ragr.Length)
                {
                    return string.Create(culture,
                        $"object {record.Label}'s RAGR record at {at} declares {size} bytes, outside the chunk or below its 8-byte head");
                }

                var entryCount = BinaryPrimitives.ReadUInt16LittleEndian(ragr[(at + 8)..]);
                if (size != 8 + 3 * entryCount)
                {
                    return string.Create(culture,
                        $"object {record.Label}'s RAGR record at {at} declares {size} bytes for {entryCount} entries (8 + 3n is {8 + 3 * entryCount})");
                }

                at += 2 + size;
            }
        }

        return cursor == ragr.Length
            ? null
            : string.Create(culture, $"the objects' RAGR walks end at {cursor} of the chunk's {ragr.Length} bytes");
    }

    /// <summary>
    ///     R8: the frame an actor first shows, through group 0's first frame entry and the flat frame table (see the type
    ///     remarks), or null with the reason. Refused, each with a reason (none in retail): no group 0; a group id above
    ///     0xB1 or a repeated id (fatal in RG.EXE, 0x441 and 0x442); a group 0 whose delay byte is 0 (the "advance one
    ///     entry" branch is not read); another kind before the first frame entry; no frame entry; a flat index past the
    ///     table.
    /// </summary>
    /// <param name="meshes">The object's RAAN entries, in RAAN order.</param>
    /// <param name="groups">The object's RAGR records, in stored order.</param>
    /// <param name="reason">Why the result is null, or null.</param>
    /// <param name="cancellationToken">Cancels group, entry and mesh scans; no expanded frame table is allocated.</param>
    /// <returns>The rest frame, or null.</returns>
    internal static RedguardRgmRestFrame? RestFrame(IReadOnlyList<RedguardRgmAnimationMesh> meshes,
        IReadOnlyList<RedguardRgmAnimationGroup> groups, out string? reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(meshes);
        ArgumentNullException.ThrowIfNull(groups);
        cancellationToken.ThrowIfCancellationRequested();
        var culture = CultureInfo.InvariantCulture;
        var ids = new HashSet<int>();
        RedguardRgmAnimationGroup? first = null;
        foreach (var group in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (group.Id > MaximumGroupId)
            {
                reason = string.Create(culture,
                    $"group id {group.Id} is above 0xB1, which RG.EXE refuses at load (0x9225D, error 0x441)");
                return null;
            }

            if (!ids.Add(group.Id))
            {
                reason = string.Create(culture,
                    $"group id {group.Id} is stored twice, which RG.EXE refuses at load (0x9225D, error 0x442)");
                return null;
            }

            if (group.Id == 0)
            {
                first = group;
            }
        }

        if (first is null)
        {
            reason = "the object has RAAN meshes but no RAGR group 0, so nothing names the frame it first shows (O-7)";
            return null;
        }

        if (first.DelayByte == 0)
        {
            reason = "group 0's delay byte is 0, which takes 0x1A0D7's unread advance-one-entry branch";
            return null;
        }

        for (var index = 0; index < first.Entries.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = first.Entries[index];
            var kind = entry & 0xF;
            if (kind == StepEntryKind)
            {
                continue;
            }

            if (kind != FrameEntryKind)
            {
                reason = string.Create(culture,
                    $"group 0's entry {index} is kind {kind}, before any frame entry; only kind 3 is read there (0x1AABC)");
                return null;
            }

            var flat = entry >> 4;
            long remaining = flat;
            for (var mesh = 0; mesh < meshes.Count; mesh++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var frames = meshes[mesh].FrameCount;
                if (remaining < frames)
                {
                    reason = null;
                    return new RedguardRgmRestFrame(mesh, Stem(meshes[mesh].Path), (int)remaining, flat);
                }

                remaining -= frames;
            }

            reason = string.Create(culture,
                $"group 0's first frame entry names flat frame {flat}, past the object's {flat - remaining}-frame table");
            return null;
        }

        reason = "group 0 holds no frame entry (kind 0)";
        return null;
    }

    /// <summary>
    ///     The mesh stem a RAAN path names: its file name up to the first dot, the path's backslashes read as separators
    ///     (<c>3dart\avika001.3d</c> is <c>avika001</c>), as stored.
    /// </summary>
    public static string Stem(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var normalized = path.Replace('\\', '/');
        var name = normalized[(normalized.LastIndexOf('/') + 1)..];
        var dot = name.IndexOf('.');
        return dot < 0 ? name : name[..dot];
    }

    private static string PaddedName(ReadOnlySpan<byte> field)
    {
        var end = field.IndexOf((byte)0);
        return Encoding.ASCII.GetString(end < 0 ? field : field[..end]);
    }
}

/// <summary>A map's animation table (<see cref="RedguardRgmAnimations.Read" />).</summary>
/// <param name="Objects">Every RAHD object that owns RAAN entries, in RAHD order; empty when the table is refused.</param>
/// <param name="Reason">Why the table is refused, or null.</param>
internal sealed record RedguardRgmAnimationTable(IReadOnlyList<RedguardRgmAnimatedObject> Objects, string? Reason)
{
    /// <summary>Whether the table was refused (then <see cref="Objects" /> is empty).</summary>
    public bool IsRefused => Reason is not null;

    /// <summary>A refused table with its reason.</summary>
    public static RedguardRgmAnimationTable Refused(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new RedguardRgmAnimationTable([], reason);
    }

    /// <summary>The animated object a label names (ordinal, exact), or null.</summary>
    public RedguardRgmAnimatedObject? Find(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        foreach (var animated in Objects)
        {
            if (string.Equals(animated.Label, label, StringComparison.Ordinal))
            {
                return animated;
            }
        }

        return null;
    }

    /// <summary>
    ///     The actor a placement row draws (R9): the animated object its row names when the row names no mesh, or null
    ///     (a row naming a mesh keeps it; no animated object's row names one on retail, design D-2).
    /// </summary>
    public RedguardRgmAnimatedObject? ActorFor(RedguardRgmPlacement row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.HasMesh && row.MeshStem.Length > 0 ? null : Find(row.ObjectName);
    }
}

/// <summary>One RAHD object that owns RAAN entries.</summary>
/// <param name="Index">The object's RAHD position.</param>
/// <param name="Label">Its 8-character engine label.</param>
/// <param name="Meshes">Its RAAN entries, in RAAN order.</param>
/// <param name="Groups">Its RAGR records, in stored order.</param>
/// <param name="RestFrame">The frame it first shows (R8), or null.</param>
/// <param name="RestFrameReason">Why <paramref name="RestFrame" /> is null, or null.</param>
internal sealed record RedguardRgmAnimatedObject(
    int Index,
    string Label,
    IReadOnlyList<RedguardRgmAnimationMesh> Meshes,
    IReadOnlyList<RedguardRgmAnimationGroup> Groups,
    RedguardRgmRestFrame? RestFrame,
    string? RestFrameReason);

/// <summary>One RAGR record: a group's id, its two head words and its 24-bit entries (kind = low 4 bits, value = &gt;&gt; 4).</summary>
/// <param name="Id">Word +2: the group's id (its slot in 0x9225D).</param>
/// <param name="Word2">Word +4: its low byte is the delay 0x1A0D7 adds.</param>
/// <param name="Word3">Word +6, kept raw.</param>
/// <param name="Entries">The entries, u16 | u8 &lt;&lt; 16.</param>
internal sealed record RedguardRgmAnimationGroup(ushort Id, ushort Word2, ushort Word3, IReadOnlyList<int> Entries)
{
    /// <summary>The delay byte: word 2's low byte, the group block's first byte (0x9225D).</summary>
    public int DelayByte => Word2 & 0xFF;
}

/// <summary>An actor's rest frame (R8).</summary>
/// <param name="MeshEntry">The RAAN entry it names, by its position among the object's entries.</param>
/// <param name="Stem">That entry's mesh stem, as the path spells it (lower case on retail).</param>
/// <param name="Frame">The frame of that mesh.</param>
/// <param name="FlatIndex">The flat frame-table index group 0's first frame entry names.</param>
internal sealed record RedguardRgmRestFrame(int MeshEntry, string Stem, int Frame, int FlatIndex);
