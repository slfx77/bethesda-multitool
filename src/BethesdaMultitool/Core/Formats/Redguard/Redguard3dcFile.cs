using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Xngine;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     Redguard's animated mesh, <c>.3DC</c>: RG.EXE's own compiled image of a multi-frame <c>.3D</c> (RG-3DC,
///     2026-10-28, investigator and binding verifier, <c>TestOutput/re-wave-20261028/RG-3DC</c>;
///     docs/formats/redguard-rg-exe-3dc-20261028.md). Original RE: the MIT exporter (RGUnity/redguard-file-exporter)
///     carries a reader that its own comments admit does not work, so nothing here is ported.
///     <para>
///         <b>What the file is (C1, Read).</b> RG.EXE writes a <c>.3DC</c> under option 0x10 (0x3669A7 ORs 0x10 into
///         the preamble flags, 0x365516 writes <c>&lt;name&gt;.3dc</c>) and reads it back verbatim on the direct load
///         path that header +0x2C bit 0 selects (0x3668ED, 0x366A16), then runs 0x348262 and 0x36D121, which calls
///         0x348CB0. The 64-byte header and the plane (face) list are byte for byte the <c>.3D</c>'s, which is why a
///         <c>.3DC</c> parses as a <c>.3D</c> and yields wrong points rather than an error: the header's
///         point/normal/plane-data offsets at +48/+52/+24 are <b>frame 1's</b> on the 37 wide files (0x36D2CA leaves them
///         there) and name no frame on the 110 narrow ones. The real geometry is named by a FRAME TABLE after a six-dword
///         preamble at header +20 (64 on every retail file):
///     </para>
///     <list type="bullet">
///         <item>
///             Preamble +0 the frame table's offset (88 on 147 of 147), +4 the plane-list length, +8 the cell-index
///             length (<see cref="CellIndexLength" />), word +0xC the flags (<see cref="PreambleFlags" />: bit 0 narrow,
///             bit 1 uncompressed, 0x10 written as a .3dc, 0x1000/0x2000/0x4000/0x8000 the range class), word +0xE the key
///             frame (<see cref="KeyFrame" />), +0x10 the largest per-component |P_f - P_0| (<see cref="StoredMaximum" />,
///             0x36D2CA), byte +0x16 6 when compressed and byte +0x17 the delta shift (<see cref="DeltaShift" />).
///         </item>
///         <item>
///             The table holds <see cref="FrameCount" /> records of three dwords on a NARROW file and four on a WIDE one,
///             <c>(points, normals, plane data[, stale])</c>. The width is the flags' bit 0 (C2, Read: the expander
///             0x365D35 strides 12 or 16 on it); a file whose record width contradicts its flags is refused (none in
///             retail: 147 of 147 agree, 0x2011 on 110 narrow files and 0x4012 on 37 wide ones).
///         </item>
///         <item>
///             The expander (C2, Read + Emulated, 6,972 of 6,972 narrow and 2,218 of 2,218 wide frames): a NARROW file's
///             key frame K (word +0xE) is int32 points; every other frame is the key plus its own int16 deltas shifted
///             left by byte +0x17, per component in 32-bit wrap, added to the KEY and never accumulated frame to frame.
///             Its normals are one u32 a plane of three 10-bit fields (x bits 20..29, y 10..19, z 0..9, each sign
///             extended) and its plane data six int16 a plane, each shifted left 16. A WIDE file's frames are int32 points,
///             int32 normal triples and six int32 plane-data values verbatim. ⛔ Near misses: deltas accumulated frame to
///             frame differ on 6,749 frames of 109 of 109 narrow files with three or more frames; x and z swapped in the
///             normal word decode 0 of 6,972 frames. ⚠ Honoring the shift and ignoring it cannot be told apart on retail
///             (K = 0 and S = 0 on 110 of 110 narrow files); only a synthetic file can.
///         </item>
///         <item>
///             The plane data is not undecoded padding: it holds each frame's u and v gradients, which RG.EXE's builder
///             0x348363 makes from THAT frame's points and ONE shared pair of corner-1/corner-2 UV words per plane (C3b).
///             The corner-1 and corner-2 UV slots of the plane list hold what 0x348CB0 wrote there (P0·N and a plane-data
///             pointer, C3a), and corner 0's slot is stored shifted left 4 (0x34817F). <see cref="UvWords" /> recovers the
///             shared words (<see cref="Redguard3DcUvWords" />) and <see cref="MeshAt" /> feeds them to the <c>.3D</c> UV
///             rule, so every <c>.3DC</c> draws textured.
///         </item>
///         <item>
///             The one region the tiling leaves is the face query 0x34FF60's uniform-cube CELL INDEX (C5, Read), at header
///             +0x1C with header +0x20 its record count (<see cref="CellIndex" />); the fourth dword of a wide record is
///             stale (C4, Read: 0x34830C, 0x365D35, 0x365B00 and 0x36D2CA read only +0/+4/+8, and 0x36D130 writes only
///             those into a reused buffer).
///         </item>
///     </list>
///     <para>
///         ⛔ Do NOT gate acceptance on the header's Radius: a <c>.3DC</c> holds up to 228 poses, so "some frame matches
///         within 2%" happens by chance. Acceptance is EXACT TILING: header, frame block, face list and every frame's
///         three blocks must cover the file with no overlap and exactly the one declared cell-index region. All 147
///         retail files satisfy it; a file that does not is reported unparsed rather than decoded into plausible-looking
///         rubbish.
///     </para>
/// </summary>
internal sealed class Redguard3DcFile
{
    /// <summary>Bytes per point in a narrow file's key frame, and in every frame of a wide file.</summary>
    public const int WidePointLength = 12;

    /// <summary>Bytes per point in a narrow file's delta frame.</summary>
    public const int NarrowPointLength = 6;

    /// <summary>Dwords of frame-block preamble before the frame table.</summary>
    public const int PreambleDwords = 6;

    /// <summary>Bytes per plane in a wide file's per-frame normal block (int32 triples).</summary>
    public const int WideNormalLength = 12;

    /// <summary>
    ///     Bytes per plane in a narrow file's per-frame normal block: one u32 of three 10-bit fields, x bits 20..29, y
    ///     10..19, z 0..9, each sign extended (0x365D35: shl 2, shl 12, shl 22, then sar 22).
    /// </summary>
    public const int NarrowNormalLength = 4;

    /// <summary>Bytes per plane in a wide file's per-frame plane-data block: six int32 (Gu.x, Gu.y, Gu.z, Gv.x, Gv.y, Gv.z).</summary>
    public const int WidePlaneDataLength = 24;

    /// <summary>Bytes per plane in a narrow file's per-frame plane-data block: six int16, each shifted left 16 (0x365D35).</summary>
    public const int NarrowPlaneDataLength = 12;

    /// <summary>The preamble flags bit that marks a narrow (compressed) stack (C2: the expander's branch).</summary>
    public const int NarrowFlag = 0x0001;

    /// <summary>The largest delta shift the reader accepts (none in retail exceeds 0 on a narrow file).</summary>
    public const int MaximumDeltaShift = 16;

    /// <summary>The header offset of the cell index (C5: 0x36D081 restores it after 0x36D067 zeroes it).</summary>
    public const int CellIndexOffsetField = 0x1C;

    /// <summary>The header offset of the cell index's record count, as the face query reads it (0 on 64 retail files).</summary>
    public const int CellIndexCountField = 0x20;

    /// <summary>
    ///     Why a Redguard 3dfx (<c>fxart</c>) mesh is not read: its tag is <c>v4.0</c> or <c>v5.0</c> and its layout
    ///     (10-byte plane headers, point indices) is not the software one this reader walks (plan decision D8). The
    ///     model reader's decline (<c>XnGineModelFormatMetadata.FxartUnsupportedReason</c>) is this text.
    /// </summary>
    public const string FxartUnsupportedReason =
        "Redguard 3dfx mesh (10-byte plane header, point indices) not decoded: later cut";

    private readonly Dictionary<int, XnGineMesh> _meshes = [];
    private readonly Dictionary<int, XnGineMesh> _stills = [];
    private readonly Lock _meshLock = new();
    private readonly Lock _uvLock = new();
    private Redguard3DcUvWords? _uvWords;

    private Redguard3DcFile(
        string name,
        ReadOnlyMemory<byte> bytes,
        XnGineMesh storedMesh,
        IReadOnlyList<Redguard3DcFrame> frames,
        IReadOnlyList<Redguard3DcFrameTableRecord> frameTable,
        IReadOnlyList<int> preamble,
        Geometry geometry,
        int compiledFlag,
        int planeListEnd,
        Redguard3DcCellIndex? cellIndex,
        string? cellIndexReason)
    {
        Name = name;
        Bytes = bytes;
        StoredMesh = storedMesh;
        Frames = frames;
        FrameTable = frameTable;
        Preamble = preamble;
        WideFrames = geometry.Wide;
        FrameRecordDwords = geometry.RecordDwords;
        CellIndexLength = geometry.CellIndexLength;
        FrameBlockOffset = geometry.FrameBlockOffset;
        FrameTableOffset = geometry.TableOffset;
        PlaneListOffset = geometry.PlaneListOffset;
        PlaneListEnd = planeListEnd;
        PointCount = geometry.PointCount;
        PlaneCount = geometry.PlaneCount;
        CompiledFlag = compiledFlag;
        KeyFrameIndex = geometry.KeyFrame;
        CellIndex = cellIndex;
        CellIndexReason = cellIndexReason;
    }

    /// <summary>Source file name, for messages.</summary>
    public string Name { get; }

    /// <summary>The bytes the file was parsed from; every raw-span accessor slices into them.</summary>
    public ReadOnlyMemory<byte> Bytes { get; }

    /// <summary>
    ///     Frame 0 (the file's first frame) as a whole mesh: <see cref="MeshAt" /> of frame 0. On a narrow file whose key
    ///     frame is not 0 (none in retail) frame 0 is a delta frame, not the key frame.
    /// </summary>
    public XnGineMesh KeyframeMesh => MeshAt(0);

    /// <summary>
    ///     Frame 0's points, stored normals and plane list parsed with STORED UVs and no corner replacement: what the
    ///     plane list holds, the parse <see cref="Redguard3DcUvWords.Recover" /> reads its planes and corner slots from.
    /// </summary>
    internal XnGineMesh StoredMesh { get; }

    /// <summary>Every pose, frame 0 first.</summary>
    public IReadOnlyList<Redguard3DcFrame> Frames { get; }

    /// <summary>True when the preamble flags' bit 0 is clear: every frame stores int32 points (C2).</summary>
    public bool WideFrames { get; }

    /// <summary>Dwords per frame-table record: three (narrow) or four (wide).</summary>
    public int FrameRecordDwords { get; }

    /// <summary>
    ///     Preamble +8: the length of the cell index (C5), the one region the tiling leaves (0 on BEAMA001 alone of the
    ///     147 retail files).
    /// </summary>
    public int CellIndexLength { get; }

    /// <summary>Number of poses.</summary>
    public int FrameCount => Frames.Count;

    /// <summary>Header +4: points per pose.</summary>
    public int PointCount { get; }

    /// <summary>Header +8: planes.</summary>
    public int PlaneCount { get; }

    /// <summary>Header +20: where the frame block starts (64 on 147 of 147 retail files).</summary>
    public int FrameBlockOffset { get; }

    /// <summary>Frame-block dword 0: where the frame table starts (88 on 147 of 147 retail files).</summary>
    public int FrameTableOffset { get; }

    /// <summary>Header +60: where the plane list starts.</summary>
    public int PlaneListOffset { get; }

    /// <summary>One past the last byte of the plane list, found by the walk.</summary>
    public int PlaneListEnd { get; }

    /// <summary>
    ///     Header +44, raw: bit 0 marks a compiled <c>.3DC</c> (C1, Read: 0x36CF05 ORs it in, 0x3668ED sends the load
    ///     down the direct path on it). 1 on 147 of 147 retail files and on no static mesh.
    /// </summary>
    public int CompiledFlag { get; }

    /// <summary>
    ///     Preamble word +0xC: bit 0 narrow (compressed), bit 1 uncompressed, 0x10 written as a <c>.3dc</c> (0x3669A7),
    ///     0x1000/0x2000/0x4000/0x8000 the range class of <see cref="StoredMaximum" /> (0x36D2CA). 0x2011 on the 110
    ///     retail narrow files and 0x4012 on the 37 wide ones.
    /// </summary>
    public ushort PreambleFlags => (ushort)(Preamble[3] & 0xFFFF);

    /// <summary>
    ///     Preamble word +0xE, raw: on a NARROW file the key frame the expander copies as int32 points and adds every
    ///     other frame's deltas to (0 on 110 of 110 retail narrow files). The expander ignores it on a wide file, where it
    ///     varies (18 of 37 retail wide files); <see cref="KeyFrameIndex" /> is what the reader applies.
    /// </summary>
    public int KeyFrame => (Preamble[3] >> 16) & 0xFFFF;

    /// <summary>The key frame the reader applies: <see cref="KeyFrame" /> on a narrow file, 0 on a wide one.</summary>
    public int KeyFrameIndex { get; }

    /// <summary>
    ///     Preamble byte +0x17, raw: on a NARROW file the left shift every int16 delta takes (0 on 110 of 110 retail
    ///     narrow files). On a wide file it is <c>bsr - 14</c> of <see cref="StoredMaximum" /> (1 to 4 on every retail
    ///     wide file), which the expander does not apply.
    /// </summary>
    public int DeltaShift => (Preamble[5] >> 24) & 0xFF;

    /// <summary>Preamble +0x10: the largest per-component |P_f - P_0| over the frames and points (C1, 0x36D2CA).</summary>
    public int StoredMaximum => Preamble[4];

    /// <summary>The range class bits of <see cref="PreambleFlags" /> (0x1000, 0x2000, 0x4000 or 0x8000).</summary>
    public int RangeClass => PreambleFlags & 0xF000;

    /// <summary>
    ///     Frame-block dwords 0 to 5, raw: dword 0 the frame-table offset, dword 1 the plane-list length, dword 2 the
    ///     cell-index length, dword 3 <see cref="PreambleFlags" /> | <see cref="KeyFrame" /> &lt;&lt; 16 (8209 on every
    ///     narrow file, 16402 on 19 of the 37 wide ones), dword 4 <see cref="StoredMaximum" />, dword 5 a low word and
    ///     bytes +0x16 and +0x17 (<see cref="DeltaShift" />).
    /// </summary>
    public IReadOnlyList<int> Preamble { get; }

    /// <summary>
    ///     The frame table, one record per pose: where its point, normal and plane-data blocks start, and on a four-dword
    ///     table the fourth dword, which is stale (C4; null on a three-dword table).
    /// </summary>
    public IReadOnlyList<Redguard3DcFrameTableRecord> FrameTable { get; }

    /// <summary>The key pose: frame <see cref="KeyFrameIndex" />'s int32 points, the base every narrow delta is added to.</summary>
    public IReadOnlyList<XnGineMeshPoint> KeyPose => Frames[KeyFrameIndex].Points;

    /// <summary>
    ///     The face query's cell index (C5), decoded from header +0x1C, header +0x20 and <see cref="CellIndexLength" />, or
    ///     null (<see cref="CellIndexReason" /> says why). Descriptive only: never drawn, and the acceptance stays the
    ///     tiling.
    /// </summary>
    public Redguard3DcCellIndex? CellIndex { get; }

    /// <summary>Why <see cref="CellIndex" /> is null, or null when it decoded.</summary>
    public string? CellIndexReason { get; }

    /// <summary>
    ///     The shared corner-1 and corner-2 UV words of every textured plane, recovered from the stored gradients once per
    ///     file instance (<see cref="RecoverUvWords" /> with no token).
    /// </summary>
    public Redguard3DcUvWords UvWords => RecoverUvWords(CancellationToken.None);

    /// <summary>Content probe: a <c>.3DC</c> is exactly the file whose blocks tile under this reader.</summary>
    public static bool Is3dcFile(ReadOnlyMemory<byte> bytes)
    {
        return TryParse(bytes, "probe", out _, out _);
    }

    /// <summary>Parses the mesh, throwing <see cref="InvalidDataException" /> when it does not tile.</summary>
    public static Redguard3DcFile Parse(ReadOnlyMemory<byte> bytes, string name)
    {
        if (!TryParse(bytes, name, out var file, out var error))
        {
            throw new InvalidDataException(error);
        }

        return file;
    }

    /// <summary>
    ///     Parses the mesh, reporting why rather than throwing. The frame width is the preamble flags' bit 0 (R1, C2
    ///     Read); a file whose frame-table record width contradicts it is refused, and the exact tiling stays the
    ///     acceptance. ⛔ Near miss: "the width that tiles" (the reading this replaced) accepts a file whose flags say
    ///     otherwise.
    ///     <para>
    ///         A 3dfx tag (<c>v4.0</c>, <c>v5.0</c>) is refused first, with <see cref="FxartUnsupportedReason" />. The
    ///         1998 demo ships only 3dfx art, and its 57 <c>.3DC</c> are all <c>v4.0</c>.
    ///     </para>
    /// </summary>
    public static bool TryParse(
        ReadOnlyMemory<byte> bytes,
        string name,
        out Redguard3DcFile file,
        out string error)
    {
        file = null!;
        var span = bytes.Span;
        if (span.Length < XnGineMesh.HeaderLength)
        {
            error = $"{name}: {span.Length} bytes is shorter than the {XnGineMesh.HeaderLength}-byte header.";
            return false;
        }

        if (span[..4].SequenceEqual("v4.0"u8) || span[..4].SequenceEqual("v5.0"u8))
        {
            error = $"{name}: tag {Encoding.ASCII.GetString(span[..4])}: {FxartUnsupportedReason}.";
            return false;
        }

        var pointCount = BinaryPrimitives.ReadInt32LittleEndian(span[4..]);
        var planeCount = BinaryPrimitives.ReadInt32LittleEndian(span[8..]);
        var frameCount = BinaryPrimitives.ReadInt32LittleEndian(span[16..]);
        var frameBlockOffset = BinaryPrimitives.ReadInt32LittleEndian(span[20..]);
        var compiledFlag = BinaryPrimitives.ReadInt32LittleEndian(span[44..]);
        var planeListOffset = BinaryPrimitives.ReadInt32LittleEndian(span[60..]);

        if (pointCount <= 0 || planeCount <= 0 || frameCount <= 0)
        {
            error = $"{name}: {pointCount} points, {planeCount} planes and {frameCount} frames are not all positive.";
            return false;
        }

        if (frameBlockOffset < 0 || frameBlockOffset + PreambleDwords * 4 > span.Length)
        {
            error = $"{name}: the frame block at {frameBlockOffset} does not fit the file.";
            return false;
        }

        var preamble = new int[PreambleDwords];
        for (var i = 0; i < PreambleDwords; i++)
        {
            preamble[i] = BinaryPrimitives.ReadInt32LittleEndian(span[(frameBlockOffset + i * 4)..]);
        }

        var tableOffset = preamble[0];
        var cellIndexLength = preamble[2];
        if (tableOffset < 0 || tableOffset > planeListOffset || planeListOffset > span.Length)
        {
            error = $"{name}: the frame table at {tableOffset} does not precede the plane list at {planeListOffset}.";
            return false;
        }

        // The acceptance walk tiles the frame block and the frame table as ONE block, so a table that
        // started inside the six-dword preamble would still tile; requiring it to start where the
        // preamble ends keeps that block the union of the two areas DeclaredAreas() reports. Retail is
        // 88 = 64 + 24 on 147 of 147 files.
        var preambleEnd = frameBlockOffset + PreambleDwords * 4;
        if (tableOffset < preambleEnd)
        {
            error = $"{name}: the frame table at {tableOffset} starts inside the frame block's preamble " +
                    $"({frameBlockOffset} to {preambleEnd}).";
            return false;
        }

        var tableBytes = planeListOffset - tableOffset;
        if (tableBytes % (4 * frameCount) != 0)
        {
            error = $"{name}: {tableBytes} bytes of frame table do not divide into {frameCount} records.";
            return false;
        }

        var recordDwords = tableBytes / (4 * frameCount);
        if (recordDwords is < 3 or > 4)
        {
            error = $"{name}: a frame record of {recordDwords} dwords is neither of the two known shapes.";
            return false;
        }

        // R1: the width is the flags' bit 0 (the expander's branch, 0x365D35), never the reading that tiles.
        var flags = (ushort)(preamble[3] & 0xFFFF);
        var wide = (flags & NarrowFlag) == 0;
        if (recordDwords != (wide ? 4 : 3))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{name}: the preamble flags 0x{flags:X4} declare a {(wide ? "wide" : "narrow")} stack but the frame " +
                $"table has {recordDwords}-dword records.");
            return false;
        }

        var keyFrame = wide ? 0 : (preamble[3] >> 16) & 0xFFFF;
        var shift = wide ? 0 : (preamble[5] >> 24) & 0xFF;
        if (keyFrame >= frameCount)
        {
            error = $"{name}: the preamble names key frame {keyFrame} of a {frameCount}-frame narrow stack.";
            return false;
        }

        if (shift > MaximumDeltaShift)
        {
            error = $"{name}: the preamble's delta shift {shift} exceeds {MaximumDeltaShift}.";
            return false;
        }

        var table = new Redguard3DcFrameTableRecord[frameCount];
        for (var i = 0; i < frameCount; i++)
        {
            var at = tableOffset + i * recordDwords * 4;
            table[i] = new Redguard3DcFrameTableRecord(
                BinaryPrimitives.ReadInt32LittleEndian(span[at..]),
                BinaryPrimitives.ReadInt32LittleEndian(span[(at + 4)..]),
                BinaryPrimitives.ReadInt32LittleEndian(span[(at + 8)..]),
                recordDwords == 4 ? BinaryPrimitives.ReadInt32LittleEndian(span[(at + 12)..]) : null);
        }

        var geometry = new Geometry(pointCount, planeCount, frameCount, planeListOffset, frameBlockOffset, tableOffset,
            recordDwords, cellIndexLength, wide, keyFrame, shift);
        return TryBuild(bytes, name, geometry, table, preamble, compiledFlag, out file, out error);
    }

    /// <summary>
    ///     The pose of one frame as absolute points (R2): a wide frame's int32 points; on a narrow file the key frame's
    ///     int32 points, or the key frame plus that frame's own int16 deltas shifted left by <see cref="DeltaShift" /> (the
    ///     same list <see cref="Frames" /> holds).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="frame" /> is not a frame of this file.</exception>
    public IReadOnlyList<XnGineMeshPoint> Pose(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);
        return Frames[frame].Points;
    }

    /// <summary>
    ///     The int16 deltas a narrow file stores for one frame other than the key frame, exactly as stored and UNSHIFTED:
    ///     each point's (dx, dy, dz) relative to the KEY frame, never to the previous frame. <see cref="Pose" /> of the
    ///     same frame is <see cref="KeyPose" /> plus these shifted left by <see cref="DeltaShift" />, point for point.
    /// </summary>
    /// <exception cref="InvalidOperationException">The file is wide; its frames store poses, not deltas.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="frame" /> is the key frame (it has no deltas) or not a frame.</exception>
    public IReadOnlyList<XnGineMeshPoint> NarrowDeltas(int frame)
    {
        if (WideFrames)
        {
            throw new InvalidOperationException($"{Name}: a wide file stores int32 poses, not int16 deltas.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);
        if (frame == KeyFrameIndex)
        {
            throw new ArgumentOutOfRangeException(nameof(frame), frame, "The key frame stores int32 points, not deltas.");
        }

        var span = Bytes.Span;
        var offset = FrameTable[frame].PointOffset;
        var deltas = new XnGineMeshPoint[PointCount];
        for (var i = 0; i < deltas.Length; i++)
        {
            var at = offset + i * NarrowPointLength;
            deltas[i] = new XnGineMeshPoint(
                BinaryPrimitives.ReadInt16LittleEndian(span[at..]),
                BinaryPrimitives.ReadInt16LittleEndian(span[(at + 2)..]),
                BinaryPrimitives.ReadInt16LittleEndian(span[(at + 4)..]));
        }

        return deltas;
    }

    /// <summary>
    ///     One frame's stored per-plane normals, decoded as the expander does (R3): on a narrow file one u32 a plane of
    ///     three 10-bit fields, x bits 20..29, y 10..19, z 0..9, each sign extended (<see cref="DecodeNarrowNormal" />); on
    ///     a wide file the int32 triples verbatim. In the <c>.3D</c>'s normal units (256 = 1.0), but NOT unit length: of
    ///     the first three frames of every retail file 60,115 of 118,362 narrow normals lie in 248..264, 16,588 below 128
    ///     and one is zero, and 20,931 of 39,594 wide ones lie in 248..264 (design review D5; the static <c>.3D</c>
    ///     normals are 256 on 2,537 of 2,537). What magnitude RG.EXE's lighting takes from them is not traced.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="frame" /> is not a frame of this file.</exception>
    public IReadOnlyList<XnGineMeshPoint> Normals(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);
        return DecodeNormals(Bytes.Span, FrameTable[frame].NormalOffset, PlaneCount, WideFrames);
    }

    /// <summary>
    ///     One frame's normals for LIGHTING a still (design review D5): each stored normal (<see cref="Normals" />) scaled
    ///     to length 256, rounded half away from zero, and a zero normal replaced by that frame's Newell normal of the
    ///     plane's corners scaled the same way (zero when the corners span no area). A stated approximation: RG.EXE's use
    ///     of the stored magnitude is not traced.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="frame" /> is not a frame of this file.</exception>
    public IReadOnlyList<XnGineMeshPoint> LightingNormals(int frame)
    {
        var stored = Normals(frame);
        var pose = Pose(frame);
        var normals = new XnGineMeshPoint[stored.Count];
        for (var k = 0; k < normals.Length; k++)
        {
            var normal = stored[k];
            double x = normal.X, y = normal.Y, z = normal.Z;
            if (normal is { X: 0, Y: 0, Z: 0 })
            {
                (x, y, z) = Newell(StoredMesh.Planes[k], pose);
            }

            var length = Math.Sqrt(x * x + y * y + z * z);
            normals[k] = length <= 0
                ? new XnGineMeshPoint(0, 0, 0)
                : new XnGineMeshPoint(
                    (int)Math.Round(x / length * XnGineMesh.PointDivisor, MidpointRounding.AwayFromZero),
                    (int)Math.Round(y / length * XnGineMesh.PointDivisor, MidpointRounding.AwayFromZero),
                    (int)Math.Round(z / length * XnGineMesh.PointDivisor, MidpointRounding.AwayFromZero));
        }

        return normals;
    }

    /// <summary>
    ///     One frame's stored plane data decoded (R3): six values a plane, the u gradient then the v gradient, each the
    ///     stored int16 shifted left 16 on a narrow file, the stored int32 on a wide one. They are the gradients RG.EXE's
    ///     builder 0x348363 makes from that frame's points and the plane's shared corner-1/corner-2 words (C3b).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="frame" /> is not a frame of this file.</exception>
    public IReadOnlyList<Redguard3DcPlaneGradient> Gradients(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);
        var span = Bytes.Span;
        var offset = FrameTable[frame].PlaneDataOffset;
        var gradients = new Redguard3DcPlaneGradient[PlaneCount];
        for (var k = 0; k < gradients.Length; k++)
        {
            if (WideFrames)
            {
                var at = offset + k * WidePlaneDataLength;
                gradients[k] = new Redguard3DcPlaneGradient(
                    BinaryPrimitives.ReadInt32LittleEndian(span[at..]),
                    BinaryPrimitives.ReadInt32LittleEndian(span[(at + 4)..]),
                    BinaryPrimitives.ReadInt32LittleEndian(span[(at + 8)..]),
                    BinaryPrimitives.ReadInt32LittleEndian(span[(at + 12)..]),
                    BinaryPrimitives.ReadInt32LittleEndian(span[(at + 16)..]),
                    BinaryPrimitives.ReadInt32LittleEndian(span[(at + 20)..]));
            }
            else
            {
                var at = offset + k * NarrowPlaneDataLength;
                gradients[k] = new Redguard3DcPlaneGradient(
                    BinaryPrimitives.ReadInt16LittleEndian(span[at..]) << 16,
                    BinaryPrimitives.ReadInt16LittleEndian(span[(at + 2)..]) << 16,
                    BinaryPrimitives.ReadInt16LittleEndian(span[(at + 4)..]) << 16,
                    BinaryPrimitives.ReadInt16LittleEndian(span[(at + 6)..]) << 16,
                    BinaryPrimitives.ReadInt16LittleEndian(span[(at + 8)..]) << 16,
                    BinaryPrimitives.ReadInt16LittleEndian(span[(at + 10)..]) << 16);
            }
        }

        return gradients;
    }

    /// <summary>
    ///     The stored plane-data values of one frame as the file holds them, before the narrow left shift: six int16 a
    ///     plane on a narrow file (widened to int), six int32 on a wide one. What the UV-word recovery compares a
    ///     candidate's gradient with (R5: a narrow candidate reproduces a value when its arithmetic &gt;&gt; 16 equals it).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="frame" /> is not a frame of this file.</exception>
    internal int[] StoredPlaneDataValues(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);
        var span = Bytes.Span;
        var offset = FrameTable[frame].PlaneDataOffset;
        var values = new int[PlaneCount * 6];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = WideFrames
                ? BinaryPrimitives.ReadInt32LittleEndian(span[(offset + 4 * i)..])
                : BinaryPrimitives.ReadInt16LittleEndian(span[(offset + 2 * i)..]);
        }

        return values;
    }

    /// <summary>
    ///     One frame's three blocks as the frame table places them, with their raw bytes: the points (12 bytes a point
    ///     for the key frame and on a wide file, 6 on a narrow file's other frames), the per-plane normals (12 bytes a
    ///     plane wide, 4 narrow) and the per-plane plane data (24 wide, 12 narrow). <see cref="Normals" /> and
    ///     <see cref="Gradients" /> decode the latter two.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="frame" /> is not a frame of this file.</exception>
    public Redguard3DcFrameBlocks FrameBlocks(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);

        var record = FrameTable[frame];
        var points = new ByteArea($"frame:{frame}:points", record.PointOffset,
            record.PointOffset + PointCount * PointLength(frame));
        var normals = new ByteArea($"frame:{frame}:normals", record.NormalOffset,
            record.NormalOffset + PlaneCount * (WideFrames ? WideNormalLength : NarrowNormalLength));
        var planeData = new ByteArea($"frame:{frame}:plane-data", record.PlaneDataOffset,
            record.PlaneDataOffset + PlaneCount * (WideFrames ? WidePlaneDataLength : NarrowPlaneDataLength));
        return new Redguard3DcFrameBlocks(frame, points, normals, planeData,
            Bytes.Slice(points.Start, points.Length),
            Bytes.Slice(normals.Start, normals.Length),
            Bytes.Slice(planeData.Start, planeData.Length));
    }

    /// <summary>Bytes per point in frame <paramref name="frame" />'s point block: 12 for the key frame and on a wide file, else 6.</summary>
    public int PointLength(int frame)
    {
        return WideFrames || frame == KeyFrameIndex ? WidePointLength : NarrowPointLength;
    }

    /// <summary>
    ///     Every byte area the file declares, named as the cut-1c coverage elements are: <c>header</c>,
    ///     <c>frame-block</c> (the preamble), <c>frame-table</c>, <c>planes</c>, then per frame <c>frame:{i}:points</c>,
    ///     <c>frame:{i}:normals</c> and <c>frame:{i}:plane-data</c>. Tiling the file with them leaves exactly the one
    ///     cell-index region of <see cref="CellIndexLength" /> bytes (or nothing when it is 0).
    /// </summary>
    public IReadOnlyList<ByteArea> DeclaredAreas()
    {
        var areas = new List<ByteArea>(4 + 3 * FrameCount)
        {
            new("header", 0, XnGineMesh.HeaderLength),
            new("frame-block", FrameBlockOffset, FrameTableOffset),
            new("frame-table", FrameTableOffset, PlaneListOffset),
            new("planes", PlaneListOffset, PlaneListEnd)
        };

        for (var i = 0; i < FrameCount; i++)
        {
            var blocks = FrameBlocks(i);
            areas.Add(blocks.Points);
            areas.Add(blocks.Normals);
            areas.Add(blocks.PlaneData);
        }

        return areas;
    }

    /// <summary>Tiles the file with <see cref="DeclaredAreas" />; the one gap, if any, is the cell index.</summary>
    public ByteAreaTiling Tiling()
    {
        return ByteAreaTiling.Compute(Bytes.Length, DeclaredAreas());
    }

    /// <summary>
    ///     The shared corner-1 and corner-2 UV words, recovered once per file instance (R5,
    ///     <see cref="Redguard3DcUvWords.Recover" />). A canceled or failed recovery is not kept, so the next call starts
    ///     again; concurrent callers wait for the one recovery. Readers holding a token call this before
    ///     <see cref="MeshAt" />.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken" /> was canceled.</exception>
    internal Redguard3DcUvWords RecoverUvWords(CancellationToken cancellationToken)
    {
        lock (_uvLock)
        {
            return _uvWords ??= Redguard3DcUvWords.Recover(this, cancellationToken);
        }
    }

    /// <summary>
    ///     One frame as a whole mesh (R6), cached per frame: the frame's points (<see cref="Pose" />) and stored normals
    ///     (<see cref="Normals" />) over the plane list parsed with STORED UVs, every textured plane's first three corners
    ///     taking corner 0 decoded from its slot and the recovered corner-1 and corner-2 words
    ///     (<see cref="Redguard3DcUvWords.CornerUvs" />, the <c>.3D</c> convention: corner 1 relative to corner 0, corner 2
    ///     to corner 1).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="frame" /> is not a frame of this file.</exception>
    public XnGineMesh MeshAt(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);
        var corners = UvWords.CornerUvs;
        lock (_meshLock)
        {
            if (!_meshes.TryGetValue(frame, out var mesh))
            {
                mesh = (frame == 0
                        ? StoredMesh
                        : XnGineMesh.Parse(Bytes, 0, XnGineMeshLayout.Daggerfall, Pose(frame), Normals(frame),
                            XnGineUvHandling.Stored))
                    .WithCornerUvs(corners);
                _meshes.Add(frame, mesh);
            }

            return mesh;
        }
    }

    /// <summary>
    ///     One frame as a still (R9), cached per frame: <see cref="MeshAt" />'s mesh with the frame's
    ///     <see cref="LightingNormals" /> in place of the stored ones (design review D5).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="frame" /> is not a frame of this file.</exception>
    public XnGineMesh StillMeshAt(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);
        var corners = UvWords.CornerUvs;
        lock (_meshLock)
        {
            if (!_stills.TryGetValue(frame, out var mesh))
            {
                mesh = XnGineMesh.Parse(Bytes, 0, XnGineMeshLayout.Daggerfall, Pose(frame), LightingNormals(frame),
                    XnGineUvHandling.Stored).WithCornerUvs(corners);
                _stills.Add(frame, mesh);
            }

            return mesh;
        }
    }

    /// <summary>
    ///     One line stating what a consumer that draws this file as a single still shows: the frame, and how its UVs were
    ///     found (corner 0 from its slot, corners 1 and 2 recovered from the stored gradients, with the recovery's totals).
    ///     <c>classic mesh export</c> prints it and the Assets pane shows it as a source note, so the two say the same
    ///     thing.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="frame" /> is not a frame of this file.</exception>
    public string PoseNote(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);
        var words = UvWords;
        return string.Create(CultureInfo.InvariantCulture,
            $"frame {frame} of {FrameCount}; UVs: corner 0 from its slot (>> 4), corners 1 and 2 recovered from the " +
            $"stored gradients ({words.ExactPlanes} of {words.TexturedPlanes} textured planes exact on every frame, " +
            $"{words.PartialPlanes} partial, {words.UnrecoveredPlanes} unrecovered)");
    }

    /// <summary>
    ///     A narrow normal word decoded (R3): x = bits 20..29, y = bits 10..19, z = bits 0..9, each sign extended from 10
    ///     bits (0x365D35: shl 2 / shl 12 / shl 22, then sar 22).
    /// </summary>
    internal static XnGineMeshPoint DecodeNarrowNormal(uint word)
    {
        return new XnGineMeshPoint((int)(word << 2) >> 22, (int)(word << 12) >> 22, (int)(word << 22) >> 22);
    }

    /// <summary>
    ///     Corner 0's UV (R4): the stored dword (u in the low half, v in the high half) shifted right 4, arithmetic
    ///     (0x34817F shifts it left 4; the arithmetic inverse is Inferred), then u the low and v the high signed half.
    /// </summary>
    internal static (int U, int V) DecodeCornerZero(int storedU, int storedV)
    {
        var dword = (int)((uint)(ushort)storedU | ((uint)(ushort)storedV << 16));
        var shifted = dword >> 4;
        return ((short)(shifted & 0xFFFF), (short)(shifted >> 16));
    }

    private static bool TryBuild(
        ReadOnlyMemory<byte> bytes,
        string name,
        Geometry geometry,
        Redguard3DcFrameTableRecord[] table,
        int[] preamble,
        int compiledFlag,
        out Redguard3DcFile file,
        out string error)
    {
        file = null!;
        var span = bytes.Span;

        // The plane walk is Daggerfall's, and its end is one of the tiling's blocks.
        if (!TryWalkPlaneList(span, geometry, out var planeListEnd, out var planeStarts, out error))
        {
            return false;
        }

        var blocks = new List<(int Start, int End)>
        {
            (0, XnGineMesh.HeaderLength),
            (geometry.FrameBlockOffset, geometry.PlaneListOffset),
            (geometry.PlaneListOffset, planeListEnd)
        };

        for (var i = 0; i < geometry.FrameCount; i++)
        {
            var pointLength = geometry.Wide || i == geometry.KeyFrame ? WidePointLength : NarrowPointLength;
            var normalLength = geometry.Wide ? WideNormalLength : NarrowNormalLength;
            var planeDataLength = geometry.Wide ? WidePlaneDataLength : NarrowPlaneDataLength;
            blocks.Add((table[i].PointOffset, table[i].PointOffset + geometry.PointCount * pointLength));
            blocks.Add((table[i].NormalOffset, table[i].NormalOffset + geometry.PlaneCount * normalLength));
            blocks.Add((table[i].PlaneDataOffset, table[i].PlaneDataOffset + geometry.PlaneCount * planeDataLength));
        }

        if (!Tiles(blocks, span.Length, geometry.CellIndexLength, name, out var gapStart, out error))
        {
            return false;
        }

        var frames = new Redguard3DcFrame[geometry.FrameCount];
        var key = ReadInt32Points(span, geometry, table[geometry.KeyFrame].PointOffset);
        for (var i = 0; i < geometry.FrameCount; i++)
        {
            XnGineMeshPoint[] points;
            if (geometry.Wide)
            {
                points = ReadInt32Points(span, geometry, table[i].PointOffset);
            }
            else if (i == geometry.KeyFrame)
            {
                points = key;
            }
            else
            {
                points = ReadDeltaFrame(span, geometry, table[i].PointOffset, key, geometry.Shift);
            }

            frames[i] = new Redguard3DcFrame(i, table[i].PointOffset, points);
        }

        var normals = DecodeNormals(span, table[0].NormalOffset, geometry.PlaneCount, geometry.Wide);
        var mesh = XnGineMesh.Parse(bytes, 0, XnGineMeshLayout.Daggerfall, frames[0].Points, normals,
            XnGineUvHandling.Stored);
        var cellIndex = Redguard3DcCellIndex.TryRead(span,
            BinaryPrimitives.ReadInt32LittleEndian(span[CellIndexOffsetField..]), geometry.CellIndexLength,
            BinaryPrimitives.ReadInt32LittleEndian(span[CellIndexCountField..]), gapStart, planeStarts,
            out var cellIndexReason);
        file = new Redguard3DcFile(name, bytes, mesh, frames, table, preamble, geometry, compiledFlag, planeListEnd,
            cellIndex, cellIndexReason);
        error = string.Empty;
        return true;
    }

    /// <summary>
    ///     Walks the plane list to find where it ends and where each plane starts (relative to the plane list, as the cell
    ///     index stores its entries); the reader itself is shared.
    /// </summary>
    private static bool TryWalkPlaneList(ReadOnlySpan<byte> span, Geometry geometry, out int end,
        out HashSet<int> starts, out string error)
    {
        const int planeHeaderLength = 8;
        const int planePointLength = 8;
        end = geometry.PlaneListOffset;
        starts = [];
        for (var i = 0; i < geometry.PlaneCount; i++)
        {
            if (end + planeHeaderLength > span.Length)
            {
                error = $"the plane list ends inside plane {i}'s header.";
                return false;
            }

            starts.Add(end - geometry.PlaneListOffset);
            end += planeHeaderLength + span[end] * planePointLength;
            if (end > span.Length)
            {
                error = $"plane {i} runs past the end of the file.";
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    /// <summary>
    ///     The acceptance gate: every block must tile the file, leaving only the one region the frame block declares.
    ///     Overlap is rejected outright: it is what a wrong frame width produces. <paramref name="gapStart" /> is where
    ///     the one region starts, or -1 when there is none.
    /// </summary>
    private static bool Tiles(
        List<(int Start, int End)> blocks,
        int length,
        int declared,
        string name,
        out int gapStart,
        out string error)
    {
        gapStart = -1;
        foreach (var (start, blockEnd) in blocks)
        {
            if (start < 0 || blockEnd > length)
            {
                error = $"{name}: a block at {start}..{blockEnd} lies outside the {length}-byte file.";
                return false;
            }
        }

        blocks.Sort((a, b) => a.Start.CompareTo(b.Start));
        var cursor = 0;
        var gaps = 0;
        var uncovered = 0;
        foreach (var (start, blockEnd) in blocks)
        {
            if (start > cursor)
            {
                gaps++;
                uncovered += start - cursor;
                gapStart = cursor;
            }
            else if (start < cursor)
            {
                error = $"{name}: blocks overlap at {start} (covered to {cursor}).";
                return false;
            }

            cursor = Math.Max(cursor, blockEnd);
        }

        if (cursor < length)
        {
            gaps++;
            uncovered += length - cursor;
            gapStart = cursor;
        }

        if (gaps > 1 || uncovered != declared)
        {
            error = $"{name}: {uncovered} bytes in {gaps} gaps, but the file declares one region of {declared}.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static XnGineMeshPoint[] ReadInt32Points(ReadOnlySpan<byte> span, Geometry geometry, int offset)
    {
        var points = new XnGineMeshPoint[geometry.PointCount];
        for (var i = 0; i < points.Length; i++)
        {
            var at = offset + i * WidePointLength;
            points[i] = new XnGineMeshPoint(
                BinaryPrimitives.ReadInt32LittleEndian(span[at..]),
                BinaryPrimitives.ReadInt32LittleEndian(span[(at + 4)..]),
                BinaryPrimitives.ReadInt32LittleEndian(span[(at + 8)..]));
        }

        return points;
    }

    /// <summary>
    ///     A narrow frame (R2, C2 Read + Emulated): the KEY frame plus the frame's int16 deltas shifted left by
    ///     <paramref name="shift" />, per component in 32-bit wrap (the expander's 32-bit add). Accumulating the deltas
    ///     frame to frame instead makes the mesh drift on every retail file with three or more frames.
    /// </summary>
    private static XnGineMeshPoint[] ReadDeltaFrame(
        ReadOnlySpan<byte> span,
        Geometry geometry,
        int offset,
        XnGineMeshPoint[] key,
        int shift)
    {
        var points = new XnGineMeshPoint[geometry.PointCount];
        for (var i = 0; i < points.Length; i++)
        {
            var at = offset + i * NarrowPointLength;
            points[i] = unchecked(new XnGineMeshPoint(
                key[i].X + (BinaryPrimitives.ReadInt16LittleEndian(span[at..]) << shift),
                key[i].Y + (BinaryPrimitives.ReadInt16LittleEndian(span[(at + 2)..]) << shift),
                key[i].Z + (BinaryPrimitives.ReadInt16LittleEndian(span[(at + 4)..]) << shift)));
        }

        return points;
    }

    /// <summary>A frame's normal block decoded (R3, see <see cref="Normals" />).</summary>
    private static XnGineMeshPoint[] DecodeNormals(ReadOnlySpan<byte> span, int offset, int planeCount, bool wide)
    {
        var normals = new XnGineMeshPoint[planeCount];
        for (var k = 0; k < normals.Length; k++)
        {
            if (wide)
            {
                var at = offset + k * WideNormalLength;
                normals[k] = new XnGineMeshPoint(
                    BinaryPrimitives.ReadInt32LittleEndian(span[at..]),
                    BinaryPrimitives.ReadInt32LittleEndian(span[(at + 4)..]),
                    BinaryPrimitives.ReadInt32LittleEndian(span[(at + 8)..]));
            }
            else
            {
                normals[k] = DecodeNarrowNormal(
                    BinaryPrimitives.ReadUInt32LittleEndian(span[(offset + k * NarrowNormalLength)..]));
            }
        }

        return normals;
    }

    /// <summary>A plane's Newell normal over one pose (the zero-normal fallback of <see cref="LightingNormals" />).</summary>
    private static (double X, double Y, double Z) Newell(XnGinePlane plane, IReadOnlyList<XnGineMeshPoint> pose)
    {
        double x = 0, y = 0, z = 0;
        var corners = plane.Points;
        for (var q = 0; q < corners.Count; q++)
        {
            var a = pose[corners[q].PointIndex];
            var b = pose[corners[(q + 1) % corners.Count].PointIndex];
            x += (a.Y - (double)b.Y) * (a.Z + (double)b.Z);
            y += (a.Z - (double)b.Z) * (a.X + (double)b.X);
            z += (a.X - (double)b.X) * (a.Y + (double)b.Y);
        }

        return (x, y, z);
    }

    /// <summary>Everything the tiling and the readers need that the header and preamble settle.</summary>
    private readonly record struct Geometry(
        int PointCount,
        int PlaneCount,
        int FrameCount,
        int PlaneListOffset,
        int FrameBlockOffset,
        int TableOffset,
        int RecordDwords,
        int CellIndexLength,
        bool Wide,
        int KeyFrame,
        int Shift);
}

/// <summary>One pose of a <see cref="Redguard3DcFile" />, already resolved to absolute points.</summary>
/// <param name="Index">Position in the frame table.</param>
/// <param name="Offset">Where the frame's own bytes start, for diagnostics.</param>
/// <param name="Points">The pose, in native units, deltas already applied.</param>
internal readonly record struct Redguard3DcFrame(int Index, int Offset, IReadOnlyList<XnGineMeshPoint> Points);

/// <summary>
///     One frame-table record of a <see cref="Redguard3DcFile" />: where the pose's three blocks start, plus the fourth
///     dword a four-dword table carries.
/// </summary>
/// <param name="PointOffset">Where the frame's point block starts.</param>
/// <param name="NormalOffset">Where the frame's per-plane normal block starts.</param>
/// <param name="PlaneDataOffset">Where the frame's per-plane plane-data block starts.</param>
/// <param name="FourthDword">
///     The fourth dword, raw; null on a three-dword table. It is STALE (C4, Read): 0x34830C, 0x365D35, 0x365B00 and
///     0x36D2CA read only +0/+4/+8, and 0x36D130 writes only those into a reused buffer ("never read anywhere" is Inferred
///     beyond those readers). Over the 2,218 retail wide records: 1,512 distinct values, 141 zero, an in-file offset on 0
///     of 37 files.
/// </param>
internal readonly record struct Redguard3DcFrameTableRecord(
    int PointOffset,
    int NormalOffset,
    int PlaneDataOffset,
    int? FourthDword);

/// <summary>One frame's three blocks of a <see cref="Redguard3DcFile" />, as areas and as raw bytes.</summary>
/// <param name="Frame">Position in the frame table.</param>
/// <param name="Points">The point block: <c>frame:{i}:points</c>.</param>
/// <param name="Normals">The per-plane normal block: <c>frame:{i}:normals</c>.</param>
/// <param name="PlaneData">The per-plane plane-data block: <c>frame:{i}:plane-data</c>.</param>
/// <param name="PointBytes">The point block's bytes.</param>
/// <param name="NormalBytes">The normal block's bytes, as stored (<see cref="Redguard3DcFile.Normals" /> decodes them).</param>
/// <param name="PlaneDataBytes">The plane-data block's bytes, as stored (<see cref="Redguard3DcFile.Gradients" /> decodes them).</param>
internal sealed record Redguard3DcFrameBlocks(
    int Frame,
    ByteArea Points,
    ByteArea Normals,
    ByteArea PlaneData,
    ReadOnlyMemory<byte> PointBytes,
    ReadOnlyMemory<byte> NormalBytes,
    ReadOnlyMemory<byte> PlaneDataBytes);

/// <summary>
///     One plane's decoded plane data in one frame (R3): the u gradient (<see cref="Ux" />, <see cref="Uy" />,
///     <see cref="Uz" />) and the v gradient, as RG.EXE's builder 0x348363 writes them (C3b).
/// </summary>
internal readonly record struct Redguard3DcPlaneGradient(int Ux, int Uy, int Uz, int Vx, int Vy, int Vz);
