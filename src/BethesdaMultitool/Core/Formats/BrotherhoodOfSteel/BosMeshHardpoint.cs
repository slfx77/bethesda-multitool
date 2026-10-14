using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     One entry of an actor mesh's hardpoint table (TestOutput/bos-anm-re-20261013 section 4, the verifier's section 5;
///     the Xbox: TestOutput/bos-xbox-hardpoints-re-20261013 and its independent verification, binding): an i32 bone and a
///     3 x 4 frame {X, Y, Z, T}, f32 each, 0x34 bytes, 32 entries per table on both consoles. The PS2 table is at the
///     wearer mesh's <c>+0x22</c> x 16, the Xbox table at its <c>+0xA5</c> x 16; a held weapon's mesh byte
///     <c>+0x13</c> (<see cref="IndexOffset" />) names the entry on both.
/// </summary>
/// <remarks>
///     <para>
///         Read [C, PS2]: a held weapon whose mesh byte <c>+0x13</c> is not 0xFF names the entry (<c>lb</c>, signed);
///         0x001749E8 uploads the entry's bone x 4 and the rows (X.x, Y.x, Z.x, T.x), (X.y, Y.y, Z.y, T.y), (X.z, Y.z, Z.z,
///         T.z), and VU1 program 26 composes new_k = sum_i H_ik Q_i with the bone's composed rows Q (program 12: Q = object
///         x M_bone), so a weapon vertex lands at object(M_bone(H v)) with H = [X | Y | Z | T] as COLUMNS
///         (<see cref="Frame" />). 0x001747B0, which reads the same entries for points, uses the identity for a bone
///         outside 0..63.
///     </para>
///     <para>
///         Read [C, Xbox, default.xbe]: 0x00077C70 reads the weapon mesh's <c>+0x13</c> at 0x00077CA2, skips the
///         attachment on 0xFF (0x00077CA8), sign-extends it (<c>movsx</c>, 0x00077CB4) and locates the wearer's table at
///         <c>16 x +0xA5</c> (0x00077CB7; 0x00076CED in the point reader 0x00076CE0, the only other reader of the byte);
///         it uploads (H x P_bone) x (object x view-projection) through 0x00064F80 and 0x000767C0, the entry's 12 floats
///         acting as the row-vector rows X, Y, Z, T, which is the PS2's H as columns: the same <see cref="Frame" />, no
///         transpose. [E] The shipped code, run unmodified on synthetic owners (verifier, 64 runs), uploads the entry
///         +0x13 names on 64 of 64, the decoy tables at 16 x +0xA4 and 16 x +0xA6 on 0; the upload equals S H P C within
///         4.2e-06 on 64 of 64 and every rival (H transposed, the reversed order, P transposed, no 1/16 scale) scores 0.
///         The Xbox reads the bone with no range check; this reader's identity for a bone outside 0..63 is a choice
///         (retail bones run 0..56).
///     </para>
///     <para>
///         ⚑ Extent [M]: 32 entries on both consoles. Plausible entries (bone 0..63, orthonormal or uniformly scaled
///         axes) occur only at indices 0..31 of the 598 PS2 tables and the 599 Xbox tables; the bytes after the 32nd
///         entry are a non-hardpoint block identical across the consoles on 598 of 598 twins; 32 entries fit before the
///         next structure on 599 of 599 Xbox tables (33 on only 244) and before the first submesh on 598 of 598 PS2
///         tables. ⛔ S9c's first bound ("the entry must end before the first submesh") admitted up to 122 entries, 90
///         of them in that shared block, on 585 of 598 PS2 tables; no retail weapon reaches past index 31 (the largest
///         <c>+0x13</c> is 22, among first weapons 6), so no drawn weapon changes with the cap.
///     </para>
///     <para>
///         ⚑ H against its transpose, settled on data (verifier section 5, and on the Xbox through the executed code):
///         with each wearer posed at frame 0 of its rest animation, the off hand reaches the 7 two-handed long guns under
///         H on 7 of 7 (1.07 to 3.79 units from the weapon against 5.36 to 15.39 for the transpose and 18.83 to 120.38
///         for the reversed order). ⚑ The 32-entry tables of both consoles are byte-identical on 598 of 598 twins (4,762
///         non-empty entries, 4,748 orthonormal); the <c>+0xA5</c> locator places 598, the best rival byte 43. Census over
///         the placed actor meshes, 32 entries: PS2 300 meshes, 45 without a table, 1,505 non-empty entries (1,495
///         orthonormal within 0.01, 676 with a symmetric 3 x 3), 6,655 empty; Xbox 288, 37, 1,482 (1,474, 661), 6,550,
///         the 251 Xbox tables equal to their PS2 twins'; the bones run 0..56.
///     </para>
/// </remarks>
/// <param name="Index">The entry's index (the weapon mesh's <c>+0x13</c>).</param>
/// <param name="Bone">The i32 bone, raw.</param>
/// <param name="X">f1..f3, the X axis.</param>
/// <param name="Y">f4..f6, the Y axis.</param>
/// <param name="Z">f7..f9, the Z axis.</param>
/// <param name="T">f10..f12, the origin.</param>
internal sealed record BosMeshHardpoint(
    int Index,
    int Bone,
    (float X, float Y, float Z) X,
    (float X, float Y, float Z) Y,
    (float X, float Y, float Z) Z,
    (float X, float Y, float Z) T)
{
    /// <summary>Bytes per entry.</summary>
    public const int EntryLength = 0x34;

    /// <summary>Entries per table, on both consoles (see the type remarks).</summary>
    public const int TableEntries = 32;

    /// <summary>
    ///     Offset of the byte a held weapon's mesh names its entry with, on both consoles (<see cref="BosPs2Mesh.HardpointOffset" />,
    ///     <see cref="BosXboxMesh.HardpointOffset" />).
    /// </summary>
    public const int IndexOffset = 0x13;

    /// <summary>Offset of the PS2 table's u8 qword index (<see cref="BosPs2Mesh.HardpointTableQwordOffset" />).</summary>
    public const int TableQwordOffset = BosPs2Mesh.HardpointTableQwordOffset;

    /// <summary>Offset of the Xbox table's u8 qword index (<see cref="BosXboxMesh.HardpointTableQwordOffset" />).</summary>
    public const int XboxTableQwordOffset = BosXboxMesh.HardpointTableQwordOffset;

    /// <summary>Bytes per qword (a table index counts 16-byte units).</summary>
    public const int QwordLength = 16;

    /// <summary>The bones 0x001747B0 reads from the palette; any other bone takes the identity.</summary>
    public const int PaletteBones = 64;

    /// <summary>A mesh <c>+0x13</c> that names no hardpoint (both consoles attach only a mesh whose byte is not 0xFF).</summary>
    public const byte NoIndex = 0xFF;

    /// <summary>True for an all-zero entry (bone 0, every float 0): H = 0 collapses a weapon to the bone's point.</summary>
    public bool IsEmpty => Bone == 0 && IsZero(X) && IsZero(Y) && IsZero(Z) && IsZero(T);

    /// <summary>True when the bone lies outside the 64 palette bones, so the entry takes the identity.</summary>
    public bool UsesIdentity => Bone is < 0 or >= PaletteBones;

    /// <summary>H = [X | Y | Z | T] as columns, in double.</summary>
    public BosBoneMatrix Frame => new(
        X.X, Y.X, Z.X, T.X,
        X.Y, Y.Y, Z.Y, T.Y,
        X.Z, Y.Z, Z.Z, T.Z);

    /// <summary>Reads entry <paramref name="index" /> of the wearer mesh's table on <paramref name="platform" />.</summary>
    /// <param name="platform">The console the section comes from.</param>
    /// <param name="section">The wearer mesh section.</param>
    /// <param name="index">The entry index (a weapon mesh's <c>+0x13</c>).</param>
    /// <param name="hardpoint">The entry, on success.</param>
    /// <param name="error">Why not.</param>
    /// <returns>True when the entry reads.</returns>
    public static bool TryRead(BosPlatform platform, ReadOnlySpan<byte> section, int index,
        out BosMeshHardpoint hardpoint, out string error)
    {
        return platform == BosPlatform.Xbox
            ? TryReadXbox(section, index, out hardpoint, out error)
            : TryRead(section, index, out hardpoint, out error);
    }

    /// <summary>
    ///     Reads entry <paramref name="index" /> of a PS2 mesh's hardpoint table, or says why not: the table lies at
    ///     <c>+0x22</c> x 16, after the submesh offset table; the index must lie in 0..31 and the entry must end at or
    ///     before the first submesh.
    /// </summary>
    /// <param name="section">The wearer mesh section.</param>
    /// <param name="index">The entry index (a weapon mesh's <c>+0x13</c>).</param>
    /// <param name="hardpoint">The entry, on success.</param>
    /// <param name="error">Why not.</param>
    /// <returns>True when the entry reads.</returns>
    public static bool TryRead(ReadOnlySpan<byte> section, int index, out BosMeshHardpoint hardpoint, out string error)
    {
        var culture = CultureInfo.InvariantCulture;
        hardpoint = null!;
        if (!BosPs2Mesh.TryReadLayout(section, section.Length, out var offsets, out error))
        {
            return false;
        }

        var tableEnd = BosPs2Mesh.SubmeshTableOffset + 4 * offsets.Length;
        var table = QwordLength * section[TableQwordOffset];
        if (table < tableEnd)
        {
            error = string.Create(culture,
                $"the mesh holds no hardpoint table (+0x22 x 16 = {table} lies inside the {tableEnd}-byte header)");
            return false;
        }

        if (!IsTableIndex(index, out error))
        {
            return false;
        }

        var at = table + (long)EntryLength * index;
        if (at + EntryLength > offsets[0])
        {
            error = string.Create(culture,
                $"hardpoint {index} at {at} does not end before the first submesh at {offsets[0]}");
            return false;
        }

        hardpoint = Decode(section, (int)at, index);
        error = string.Empty;
        return true;
    }

    /// <summary>
    ///     Reads entry <paramref name="index" /> of an Xbox mesh's hardpoint table, or says why not (see the type remarks):
    ///     the segment table must read (<see cref="BosXboxMesh.TryReadSegments" />); the table lies at <c>+0xA5</c> x 16,
    ///     refused when <c>+0xA5</c> is 0 or the table starts before the segment table's end; the index must lie in 0..31;
    ///     the 32-entry table must end at or before the next structure (the shadow header at <c>+0xA7</c> x 16 when that
    ///     byte is not 0, else the index buffer at <c>+0x1C</c>) and inside the section.
    /// </summary>
    /// <param name="section">The wearer mesh section.</param>
    /// <param name="index">The entry index (a weapon mesh's <c>+0x13</c>).</param>
    /// <param name="hardpoint">The entry, on success.</param>
    /// <param name="error">Why not.</param>
    /// <returns>True when the entry reads.</returns>
    public static bool TryReadXbox(ReadOnlySpan<byte> section, int index, out BosMeshHardpoint hardpoint,
        out string error)
    {
        var culture = CultureInfo.InvariantCulture;
        hardpoint = null!;
        if (!BosXboxMesh.TryReadSegments(section, out var segments, out error))
        {
            return false;
        }

        var qword = section[XboxTableQwordOffset];
        if (qword == 0)
        {
            error = "the mesh holds no hardpoint table (+0xA5 is 0)";
            return false;
        }

        var table = QwordLength * qword;
        var segmentEnd = BosXboxMesh.SegmentTableOffset + 4 * segments.Length;
        if (table < segmentEnd)
        {
            error = string.Create(culture,
                $"the hardpoint table at {table} (+0xA5 x 16) starts before the segment table's end {segmentEnd}");
            return false;
        }

        if (!IsTableIndex(index, out error))
        {
            return false;
        }

        var shadow = section[BosXboxMesh.ShadowSlotOffset];
        var next = shadow != 0
            ? QwordLength * (long)shadow
            : BinaryPrimitives.ReadInt32LittleEndian(section[BosXboxMesh.IndexBufferPointerOffset..]);
        var end = table + (long)EntryLength * TableEntries;
        if (end > next || end > section.Length)
        {
            var structure = shadow != 0 ? "the shadow header at +0xA7 x 16" : "the index buffer at +0x1C";
            error = string.Create(culture,
                $"the {TableEntries}-entry hardpoint table at {table} ends at {end}, past {structure} ({next}) or the {section.Length}-byte section");
            return false;
        }

        hardpoint = Decode(section, table + EntryLength * index, index);
        error = string.Empty;
        return true;
    }

    /// <summary>The index refusal both consoles share: 0..31, the 32 entries of a table.</summary>
    private static bool IsTableIndex(int index, out string error)
    {
        if (index is < 0 or >= TableEntries)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"hardpoint index {index} is past the {TableEntries}-entry table (0..{TableEntries - 1}; both consoles sign-extend +0x13, so 0x80..0xFE would index backwards)");
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static BosMeshHardpoint Decode(ReadOnlySpan<byte> section, int at, int index)
    {
        var entry = section[at..];
        return new BosMeshHardpoint(index, BinaryPrimitives.ReadInt32LittleEndian(entry), Vector(entry, 4),
            Vector(entry, 16), Vector(entry, 28), Vector(entry, 40));
    }

    private static (float X, float Y, float Z) Vector(ReadOnlySpan<byte> entry, int at)
    {
        return (BinaryPrimitives.ReadSingleLittleEndian(entry[at..]),
            BinaryPrimitives.ReadSingleLittleEndian(entry[(at + 4)..]),
            BinaryPrimitives.ReadSingleLittleEndian(entry[(at + 8)..]));
    }

#pragma warning disable S1244 // An all-zero entry is a stored pattern, compared as stored (0.0 and -0.0 alike).
    private static bool IsZero((float X, float Y, float Z) v)
    {
        return v.X == 0f && v.Y == 0f && v.Z == 0f;
    }
#pragma warning restore S1244
}
