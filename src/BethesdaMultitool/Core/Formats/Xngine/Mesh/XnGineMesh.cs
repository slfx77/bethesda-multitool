// Ported from daggerfall-unity's DaggerfallConnect API (MIT License),
//   https://github.com/Interkarma/daggerfall-unity — Assets/Scripts/API/Arch3dFile.cs (header,
//   plane list and point/normal readers, UV unpacking). License texts are collected centrally in
//   THIRD_PARTY_LICENSES.

using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Xngine.Mesh;

/// <summary>Version tag of an XnGine mesh record (the first four bytes).</summary>
internal enum XnGineMeshVersion
{
    V25,
    V26,
    V27
}

/// <summary>
///     Which game's plane-list layout a record uses. Both label themselves <c>v2.7</c>, so the
///     layout follows the SOURCE, never the version tag: Daggerfall's plane header is 8 bytes,
///     Battlespire's is 10 (measured on all 245 loose <c>.3D</c> files — none parses as 8).
/// </summary>
internal enum XnGineMeshLayout
{
    Daggerfall,
    Battlespire
}

/// <summary>
///     How <see cref="XnGineMesh.Parse" /> treats the stored int16 u and v of a plane's first three
///     corners.
///     <list type="bullet">
///         <item>
///             <see cref="Reference" /> applies the reference's packed-UV unfold
///             (<see cref="XnGineMesh.UnpackUv" />) to a Daggerfall-layout record whose object id is
///             below <see cref="XnGineMesh.PackedUvObjectIdLimit" />. It is the default, so every
///             legacy caller (the decomposer, the GLB exporter, the viewer) reads exactly what it read
///             before the mode existed. A Redguard <c>.3DC</c> frame is parsed <see cref="Stored" /> since
///             2026-10-28 (<c>Redguard3DcFile.MeshAt</c>): no Redguard record unfolds.
///         </item>
///         <item>
///             <see cref="Stored" /> keeps every value exactly as the record stores it, 14336 and above
///             included: no unfold on any corner, before any accumulation (the decomposer's, not the
///             parser's). This is the cut-1c <c>xngine.uv16</c> stream (plan D1).
///         </item>
///     </list>
///     Corners three and up, every corner of a Battlespire-layout record and every corner of a record with id 905 or
///     above read identically under both modes, because the unfold never touched them. <see cref="DaggerfallProgram" />
///     (2026-11-16) reads the values as <see cref="Stored" /> does and tells <see cref="XnGineMeshDecomposer" /> to
///     draw the planes by FALL.EXE's rule (<see cref="DaggerfallPlaneTextureRule" />); only a Daggerfall caller passes
///     it.
/// </summary>
internal enum XnGineUvHandling
{
    /// <summary>
    ///     The legacy reading: the packed-UV unfold (<see cref="XnGineMesh.UnpackUv" />) on the first three
    ///     corners of a Daggerfall-layout record whose object id is below
    ///     <see cref="XnGineMesh.PackedUvObjectIdLimit" />; every other value as stored.
    /// </summary>
    Reference,

    /// <summary>Every UV value exactly as the record stores it, on every corner and every id: no unfold anywhere.</summary>
    Stored,

    /// <summary>
    ///     DAGGERFALL ONLY: every UV value as stored (no unfold: FALL.EXE tests no object id), and the decomposer draws
    ///     each plane by FALL.EXE's texture rule, the 32-bit wrapped gradient
    ///     (<see cref="DaggerfallPlaneTextureRule" />). Refused on the Battlespire layout; Redguard never passes it.
    /// </summary>
    DaggerfallProgram
}

/// <summary>A point or normal in native units (1/256 of a world unit).</summary>
internal readonly record struct XnGineMeshPoint(int X, int Y, int Z);

/// <summary>
///     One vertex of a plane: an index into the mesh point list and the plane's per-point UV
///     values in 1/16 texel units. The first three UVs of a plane are DELTAS (each relative to
///     the previous), as the reference reads them; the decomposer accumulates them.
/// </summary>
internal readonly record struct XnGinePlanePoint(int PointIndex, int U, int V);

/// <summary>One polygon of an XnGine mesh.</summary>
internal sealed class XnGinePlane
{
    /// <summary>Position in the plane list.</summary>
    public required int Index { get; init; }

    /// <summary>Byte after the point count (unread by the reference).</summary>
    public required byte Unknown1 { get; init; }

    /// <summary>The u16 at plane header +2 — Daggerfall's packed texture reference: archive in the high 9 bits, record in the low 7.</summary>
    public required ushort TextureBits { get; init; }

    /// <summary>
    ///     The plane's texture key as its game reads it. Daggerfall: <see cref="TextureBits" />.
    ///     Battlespire: the 32-bit dword at +2 (GAME.EXE <c>FUN_00087E40</c> reads
    ///     <c>*(uint*)(plane + 2)</c>), a base-40 encoding of the BSI stem — see
    ///     <c>BattlespireTextureName</c>. On Battlespire <see cref="TextureBits" /> is only its low word.
    /// </summary>
    public required uint TextureKey { get; init; }

    /// <summary>
    ///     Daggerfall: the TEXTURE.nnn archive number (<c>TextureBits &gt;&gt; 7</c>). Battlespire: the
    ///     key's HIGH word, so that (archive, record) still identifies one material and a
    ///     Battlespire resolver can rebuild the key as <c>(archive &lt;&lt; 16) | record</c>.
    /// </summary>
    public required int TextureArchive { get; init; }

    /// <summary>Daggerfall: the record within the archive (<c>TextureBits &amp; 0x7F</c>). Battlespire: the key's LOW word.</summary>
    public required int TextureRecord { get; init; }

    /// <summary>
    ///     The bytes after the texture reference: four on Daggerfall, six on Battlespire. Neither
    ///     reference interprets them; on Battlespire's loose meshes the last four are always zero.
    /// </summary>
    public required ReadOnlyMemory<byte> HeaderTail { get; init; }

    /// <summary>The first four bytes of <see cref="HeaderTail" /> as a word.</summary>
    public uint Unknown2 => HeaderTail.Length >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(HeaderTail.Span) : 0;

    /// <summary>Plane normal from the normal list, in native units.</summary>
    public required XnGineMeshPoint Normal { get; init; }

    /// <summary>The plane's vertices in authored order.</summary>
    public required IReadOnlyList<XnGinePlanePoint> Points { get; init; }

    /// <summary>The plane's 24-byte plane-data block, or empty when the record has none for it.</summary>
    public required ReadOnlyMemory<byte> PlaneData { get; init; }
}

/// <summary>
///     An XnGine 3D mesh record as stored in Daggerfall's <c>ARCH3D.BSA</c> (versions v2.5, v2.6
///     and v2.7 — the same family Battlespire and Redguard <c>.3D</c> files belong to). A 64-byte
///     header names the point, normal, plane-list and plane-data areas; each plane list entry is
///     an 8-byte header followed by 8 bytes per point (i32 point offset, i16 u, i16 v). The point
///     offset is a BYTE offset into the 12-byte-per-point list, except in v2.5 where it is stored
///     divided by three.
///     <para>
///         Retail ARCH3D.BSA (measured 2026-09-03): 10,251 records — 10,109 v2.7, 134 v2.6, 8 v2.5;
///         every point offset resolves inside its point list; 10 object ids are duplicated; the
///         areas are NOT laid out sequentially (normals do not follow points in 10,244 records),
///         so the header offsets are the only truth.
///     </para>
/// </summary>
internal sealed class XnGineMesh
{
    /// <summary>Bytes in the fixed header.</summary>
    public const int HeaderLength = 64;

    /// <summary>Native units per world unit.</summary>
    public const float PointDivisor = 256f;

    /// <summary>UV units per texel.</summary>
    public const float TextureDivisor = 16f;

    private const int PointLength = 12;
    private const int DaggerfallPlaneHeaderLength = 8;
    private const int BattlespirePlaneHeaderLength = 10;
    private const int PlanePointLength = 8;
    private const int PlaneDataLength = 24;

    /// <summary>
    ///     Object ids below this use a packed UV encoding on their first three plane points that the reference unpacks
    ///     (its <c>UVunpack</c>). ⛔ Not Daggerfall's: FALL.EXE has no id test on its plane texture path (DF-PLANE-UV,
    ///     2026-11-16), so a Daggerfall read uses <see cref="XnGineUvHandling.DaggerfallProgram" />; only the legacy
    ///     Reference reading (Redguard's ROB segments by index) still applies it.
    /// </summary>
    public const uint PackedUvObjectIdLimit = 905;

    private XnGineMesh()
    {
    }

    /// <summary>The archive record id the mesh came from.</summary>
    public required uint ObjectId { get; init; }

    /// <summary>Which game's plane-list layout the record was read with.</summary>
    public required XnGineMeshLayout Layout { get; init; }

    /// <summary>How the first three corners' stored UV values were read (see <see cref="XnGineUvHandling" />).</summary>
    public required XnGineUvHandling UvHandling { get; init; }

    /// <summary>
    ///     How many stored u or v values the packed-UV unfold changed while parsing: always 0 under
    ///     <see cref="XnGineUvHandling.Stored" /> and <see cref="XnGineUvHandling.DaggerfallProgram" />, and under
    ///     <see cref="XnGineUvHandling.Reference" /> the number of first-three-corner values outside <c>(-14336,
    ///     14336)</c> or equal to <c>-7168</c> on a Daggerfall-layout record with id below
    ///     <see cref="PackedUvObjectIdLimit" /> (every such value is moved by a non-zero multiple of 8192). Measured
    ///     2026-09-28: 539 over the 520 ARCH3D records below id 905, 0 over the rest (whose 320 fold-range values the
    ///     gate leaves alone), and 113,017 over the 147 Redguard <c>.3DC</c> keyframes the former reference-UV keyframe
    ///     parse unfolded through their id of 0 (retired 2026-10-28: a <c>.3DC</c> frame is now parsed with stored UVs
    ///     and takes its decoded corner words, <c>Redguard3DcFile.MeshAt</c>).
    /// </summary>
    public required int UnfoldedUvValueCount { get; init; }

    /// <summary>Parsed version.</summary>
    public required XnGineMeshVersion Version { get; init; }

    /// <summary>The literal four-byte tag ("v2.7").</summary>
    public required string VersionTag { get; init; }

    /// <summary>Bounding radius in native units.</summary>
    public required uint Radius { get; init; }

    /// <summary>Bounding radius in world units.</summary>
    public float RadiusUnits => Radius / PointDivisor;

    /// <summary>Header offset of the plane-data area.</summary>
    public required int PlaneDataOffset { get; init; }

    /// <summary>Header offset of the (undecoded) object-data area.</summary>
    public required int ObjectDataOffset { get; init; }

    /// <summary>Header count of object-data entries.</summary>
    public required int ObjectDataCount { get; init; }

    /// <summary>Header u32 at 36.</summary>
    public required uint Unknown2 { get; init; }

    /// <summary>Header u32 at 56.</summary>
    public required uint Unknown3 { get; init; }

    /// <summary>Header offset of the point list.</summary>
    public required int PointListOffset { get; init; }

    /// <summary>Header offset of the normal list (one per plane).</summary>
    public required int NormalListOffset { get; init; }

    /// <summary>Header offset of the plane list.</summary>
    public required int PlaneListOffset { get; init; }

    /// <summary>
    ///     One past the last byte of the plane list: where the walk of <see cref="Planes" /> stopped.
    ///     The header does not store it, so this is the only place the <c>planes</c> area's end exists.
    /// </summary>
    public required int PlaneListEnd { get; init; }

    /// <summary>The length in bytes of the record that was parsed.</summary>
    public required int RecordLength { get; init; }

    /// <summary>All points in the point list.</summary>
    public required IReadOnlyList<XnGineMeshPoint> Points { get; init; }

    /// <summary>All planes in list order.</summary>
    public required IReadOnlyList<XnGinePlane> Planes { get; init; }

    /// <summary>Distinct (archive, record) texture references in first-use order.</summary>
    public required IReadOnlyList<(int Archive, int Record)> UniqueTextures { get; init; }

    /// <summary>Smallest coordinates over the point list (native units).</summary>
    public required XnGineMeshPoint Min { get; init; }

    /// <summary>Largest coordinates over the point list (native units).</summary>
    public required XnGineMeshPoint Max { get; init; }

    /// <summary>Extent in world units.</summary>
    public (float X, float Y, float Z) Size => (
        (Max.X - Min.X) / PointDivisor,
        (Max.Y - Min.Y) / PointDivisor,
        (Max.Z - Min.Z) / PointDivisor);

    /// <summary>
    ///     Parses one mesh record in the given game's plane-list layout.
    ///     <para>
    ///         <paramref name="suppliedPoints" /> and <paramref name="suppliedNormals" /> replace the
    ///         lists the header points at. Redguard's animated <c>.3DC</c> needs both: its geometry
    ///         is named by a frame table rather than by the header (whose offsets are frame 1's), and
    ///         its per-frame normals are decoded from the frame's own normal block (RG.EXE's expander
    ///         0x365D35, <c>Redguard3DcFile.Normals</c>); <c>Redguard3DcFile.MeshAt</c> passes both and
    ///         then replaces the first three corners' UVs with the words recovered from the stored
    ///         gradients (<see cref="WithCornerUvs" />). Everything else (the header, the plane walk and
    ///         the UV handling) is identical, so it stays shared.
    ///     </para>
    ///     <para>
    ///         <paramref name="uvHandling" /> selects whether the first three corners' UVs take the
    ///         reference's packed-UV unfold (the default, unchanged legacy reading) or stay exactly as stored
    ///         (<see cref="XnGineUvHandling.Stored" />, the cut-1c <c>xngine.uv16</c> stream), or stay as stored for
    ///         Daggerfall's own rule (<see cref="XnGineUvHandling.DaggerfallProgram" />, Daggerfall layout only).
    ///     </para>
    /// </summary>
    /// <exception cref="ArgumentException">
    ///     <see cref="XnGineUvHandling.DaggerfallProgram" /> with the Battlespire layout.
    /// </exception>
    public static XnGineMesh Parse(
        ReadOnlyMemory<byte> bytes,
        uint objectId,
        XnGineMeshLayout layout = XnGineMeshLayout.Daggerfall,
        IReadOnlyList<XnGineMeshPoint>? suppliedPoints = null,
        IReadOnlyList<XnGineMeshPoint>? suppliedNormals = null,
        XnGineUvHandling uvHandling = XnGineUvHandling.Reference)
    {
        if (uvHandling == XnGineUvHandling.DaggerfallProgram && layout != XnGineMeshLayout.Daggerfall)
        {
            throw new ArgumentException(
                $"Mesh {objectId}: Daggerfall's plane texture rule applies only to the Daggerfall layout.",
                nameof(uvHandling));
        }

        var planeHeaderLength = layout == XnGineMeshLayout.Battlespire
            ? BattlespirePlaneHeaderLength
            : DaggerfallPlaneHeaderLength;
        var span = bytes.Span;
        if (span.Length < HeaderLength)
        {
            throw new InvalidDataException(
                $"Mesh {objectId}: {span.Length} bytes is shorter than the {HeaderLength}-byte header.");
        }

        var tag = ReadTag(span[..4]);
        var version = tag switch
        {
            "v2.5" => XnGineMeshVersion.V25,
            "v2.6" => XnGineMeshVersion.V26,
            "v2.7" => XnGineMeshVersion.V27,
            _ => throw new InvalidDataException($"Mesh {objectId}: unknown version tag '{tag}'.")
        };

        var pointCount = BinaryPrimitives.ReadInt32LittleEndian(span[4..]);
        var planeCount = BinaryPrimitives.ReadInt32LittleEndian(span[8..]);
        var radius = BinaryPrimitives.ReadUInt32LittleEndian(span[12..]);
        var planeDataOffset = BinaryPrimitives.ReadInt32LittleEndian(span[24..]);
        var objectDataOffset = BinaryPrimitives.ReadInt32LittleEndian(span[28..]);
        var objectDataCount = BinaryPrimitives.ReadInt32LittleEndian(span[32..]);
        var unknown2 = BinaryPrimitives.ReadUInt32LittleEndian(span[36..]);
        var pointListOffset = BinaryPrimitives.ReadInt32LittleEndian(span[48..]);
        var normalListOffset = BinaryPrimitives.ReadInt32LittleEndian(span[52..]);
        var unknown3 = BinaryPrimitives.ReadUInt32LittleEndian(span[56..]);
        var planeListOffset = BinaryPrimitives.ReadInt32LittleEndian(span[60..]);

        if (suppliedPoints is null &&
            (pointCount < 0 || pointListOffset < 0 || pointListOffset + (long)pointCount * PointLength > span.Length))
        {
            throw new InvalidDataException(
                $"Mesh {objectId}: {pointCount} points at {pointListOffset} do not fit in {span.Length} bytes.");
        }

        if (suppliedNormals is null &&
            (planeCount < 0 || normalListOffset < 0 || normalListOffset + (long)planeCount * PointLength > span.Length))
        {
            throw new InvalidDataException(
                $"Mesh {objectId}: {planeCount} normals at {normalListOffset} do not fit in {span.Length} bytes.");
        }

        if (suppliedPoints is not null && suppliedPoints.Count != pointCount)
        {
            throw new InvalidDataException(
                $"Mesh {objectId}: {suppliedPoints.Count} supplied points contradict the header's {pointCount}.");
        }

        if (suppliedNormals is not null && suppliedNormals.Count != planeCount)
        {
            throw new InvalidDataException(
                $"Mesh {objectId}: {suppliedNormals.Count} supplied normals contradict the header's {planeCount}.");
        }

        if (planeListOffset < 0 || planeListOffset > span.Length)
        {
            throw new InvalidDataException(
                $"Mesh {objectId}: plane list offset {planeListOffset} lies outside the record.");
        }

        var points = new XnGineMeshPoint[pointCount];
        for (var i = 0; i < pointCount; i++)
        {
            points[i] = suppliedPoints is not null
                ? suppliedPoints[i]
                : ReadPoint(span[(pointListOffset + i * PointLength)..]);
        }

        var context = new PlaneContext(bytes, objectId, layout, version, planeHeaderLength, pointCount,
            planeDataOffset, normalListOffset, suppliedNormals, uvHandling, new UnfoldTally());
        var planes = new XnGinePlane[planeCount];
        var textures = new List<(int Archive, int Record)>();
        var position = planeListOffset;
        for (var k = 0; k < planeCount; k++)
        {
            planes[k] = ReadPlane(context, k, ref position);
            var texture = (Archive: planes[k].TextureArchive, Record: planes[k].TextureRecord);
            if (!textures.Contains(texture))
            {
                textures.Add(texture);
            }
        }

        var (min, max) = Bounds(points);
        return new XnGineMesh
        {
            ObjectId = objectId,
            Layout = layout,
            UvHandling = uvHandling,
            UnfoldedUvValueCount = context.Tally.Changed,
            Version = version,
            VersionTag = tag,
            Radius = radius,
            PlaneDataOffset = planeDataOffset,
            ObjectDataOffset = objectDataOffset,
            ObjectDataCount = objectDataCount,
            Unknown2 = unknown2,
            Unknown3 = unknown3,
            PointListOffset = pointListOffset,
            NormalListOffset = normalListOffset,
            PlaneListOffset = planeListOffset,
            PlaneListEnd = position,
            RecordLength = span.Length,
            Points = points,
            Planes = planes,
            UniqueTextures = textures,
            Min = min,
            Max = max
        };
    }

    /// <summary>
    ///     The byte areas the header and the plane walk declare, for <see cref="ByteAreaTiling" />:
    ///     <c>header</c>, <c>points</c>, <c>normals</c>, <c>planes</c> (ending at
    ///     <see cref="PlaneListEnd" />) and <c>plane-data</c> when its offset is positive and
    ///     <c>plane count x 24</c> bytes fit inside the record. This is the gate-1c oracle's M-T rule; the
    ///     residue of tiling <see cref="RecordLength" /> with these areas is what defines the
    ///     <c>unclaimed:*</c> coverage elements (plan section 3.3), never the object-data offset, whose
    ///     area has no stated length (the gap starts there on 19,689 of the 19,722 gapped retail meshes and
    ///     elsewhere on 33).
    ///     <para>
    ///         ⚠ For a record parsed with supplied points and normals (a <c>.3DC</c> keyframe) the header's
    ///         point and normal offsets are frame 1's, so this list describes that frame's blocks, not the
    ///         mesh's; tile a <c>.3DC</c> through <c>Redguard3DcFile.DeclaredAreas</c> instead.
    ///     </para>
    /// </summary>
    public IReadOnlyList<ByteArea> DeclaredAreas()
    {
        var areas = new List<ByteArea>
        {
            new("header", 0, HeaderLength),
            new("points", PointListOffset, PointListOffset + Points.Count * PointLength),
            new("normals", NormalListOffset, NormalListOffset + Planes.Count * PointLength),
            new("planes", PlaneListOffset, PlaneListEnd)
        };

        var planeDataLength = (long)Planes.Count * PlaneDataLength;
        if (PlaneDataOffset > 0 && PlaneDataOffset + planeDataLength <= RecordLength)
        {
            areas.Add(new ByteArea("plane-data", PlaneDataOffset, PlaneDataOffset + (int)planeDataLength));
        }

        return areas;
    }

    /// <summary>Tiles the record with <see cref="DeclaredAreas" />; the gaps are the <c>unclaimed:*</c> ranges.</summary>
    public ByteAreaTiling Tiling()
    {
        return ByteAreaTiling.Compute(RecordLength, DeclaredAreas());
    }

    /// <summary>
    ///     A copy of the mesh whose plane <c>k</c> takes the UVs of <c>corners[k]</c> on its first
    ///     <c>corners[k].Length</c> corners (each corner keeps its point index; every later corner keeps its stored
    ///     values), or is shared unchanged when <c>corners[k]</c> is null. Every other property is shared. Only
    ///     Redguard's <c>.3DC</c> calls it (<c>Redguard3DcFile.MeshAt</c>): its corner-1 and corner-2 UV slots hold
    ///     what RG.EXE's 0x348CB0 wrote there (the plane distance and a plane-data pointer), not UVs, and its corner-0
    ///     slot is stored shifted left 4 (0x34817F), so the words a <c>.3D</c> reader would take from them are
    ///     replaced by the decoded corner 0 and the recovered corner-1 and corner-2 words. No Daggerfall or Battlespire
    ///     reading changes.
    /// </summary>
    /// <param name="corners">One entry per plane: the replacement UVs of its first corners, or null to keep the plane.</param>
    /// <returns>The copy.</returns>
    /// <exception cref="ArgumentException">
    ///     The list does not hold one entry per plane, or an entry holds more UVs than its plane has corners.
    /// </exception>
    internal XnGineMesh WithCornerUvs(IReadOnlyList<(int U, int V)[]?> corners)
    {
        ArgumentNullException.ThrowIfNull(corners);
        if (corners.Count != Planes.Count)
        {
            throw new ArgumentException(
                $"Mesh {ObjectId}: {corners.Count} corner UV entries for {Planes.Count} planes.", nameof(corners));
        }

        var planes = new XnGinePlane[Planes.Count];
        for (var k = 0; k < planes.Length; k++)
        {
            var plane = Planes[k];
            if (corners[k] is not { } replacement)
            {
                planes[k] = plane;
                continue;
            }

            if (replacement.Length > plane.Points.Count)
            {
                throw new ArgumentException(
                    $"Mesh {ObjectId}: plane {k} has {plane.Points.Count} corners, fewer than its {replacement.Length} UVs.",
                    nameof(corners));
            }

            var points = new XnGinePlanePoint[plane.Points.Count];
            for (var q = 0; q < points.Length; q++)
            {
                var corner = plane.Points[q];
                points[q] = q < replacement.Length
                    ? new XnGinePlanePoint(corner.PointIndex, replacement[q].U, replacement[q].V)
                    : corner;
            }

            planes[k] = new XnGinePlane
            {
                Index = plane.Index,
                Unknown1 = plane.Unknown1,
                TextureBits = plane.TextureBits,
                TextureKey = plane.TextureKey,
                TextureArchive = plane.TextureArchive,
                TextureRecord = plane.TextureRecord,
                HeaderTail = plane.HeaderTail,
                Normal = plane.Normal,
                Points = points,
                PlaneData = plane.PlaneData
            };
        }

        return new XnGineMesh
        {
            ObjectId = ObjectId,
            Layout = Layout,
            UvHandling = UvHandling,
            UnfoldedUvValueCount = UnfoldedUvValueCount,
            Version = Version,
            VersionTag = VersionTag,
            Radius = Radius,
            PlaneDataOffset = PlaneDataOffset,
            ObjectDataOffset = ObjectDataOffset,
            ObjectDataCount = ObjectDataCount,
            Unknown2 = Unknown2,
            Unknown3 = Unknown3,
            PointListOffset = PointListOffset,
            NormalListOffset = NormalListOffset,
            PlaneListOffset = PlaneListOffset,
            PlaneListEnd = PlaneListEnd,
            RecordLength = RecordLength,
            Points = Points,
            Planes = planes,
            UniqueTextures = UniqueTextures,
            Min = Min,
            Max = Max
        };
    }

    /// <summary>Reads one plane's header and points, advancing <paramref name="position" />.</summary>
    private static XnGinePlane ReadPlane(PlaneContext context, int index, ref int position)
    {
        var span = context.Bytes.Span;
        if (position + context.PlaneHeaderLength > span.Length)
        {
            throw new InvalidDataException($"Mesh {context.ObjectId}: plane list ends inside plane {index}'s header.");
        }

        var planePointCount = span[position];
        var unknown1 = span[position + 1];
        var textureBits = BinaryPrimitives.ReadUInt16LittleEndian(span[(position + 2)..]);
        var headerTail = context.Bytes.Slice(position + 4, context.PlaneHeaderLength - 4);

        // Battlespire's texture field is a 32-bit dword whose high word sits where Daggerfall's
        // header ends; splitting it into (high, low) words keeps the material identity a pair.
        uint textureKey;
        int textureArchive, textureRecord;
        if (context.Layout == XnGineMeshLayout.Battlespire)
        {
            textureKey = BinaryPrimitives.ReadUInt32LittleEndian(span[(position + 2)..]);
            textureArchive = (int)(textureKey >> 16);
            textureRecord = (int)(textureKey & 0xFFFF);
        }
        else
        {
            textureKey = textureBits;
            textureArchive = textureBits >> 7;
            textureRecord = textureBits & 0x7F;
        }

        position += context.PlaneHeaderLength;

        var planePoints = new XnGinePlanePoint[planePointCount];
        for (var q = 0; q < planePointCount; q++)
        {
            if (position + PlanePointLength > span.Length)
            {
                throw new InvalidDataException(
                    $"Mesh {context.ObjectId}: plane {index} point {q} lies past the record.");
            }

            var offset = BinaryPrimitives.ReadInt32LittleEndian(span[position..]);
            int u = BinaryPrimitives.ReadInt16LittleEndian(span[(position + 4)..]);
            int v = BinaryPrimitives.ReadInt16LittleEndian(span[(position + 6)..]);
            position += PlanePointLength;

            var byteOffset = context.Version == XnGineMeshVersion.V25 ? offset * 3L : offset;
            if (byteOffset < 0 || byteOffset % PointLength != 0 || byteOffset / PointLength >= context.PointCount)
            {
                throw new InvalidDataException(
                    $"Mesh {context.ObjectId}: plane {index} point {q} offset {offset} does not address one of the {context.PointCount} points.");
            }

            // The reference's packed-UV unfold, on the Daggerfall layout's low object ids (which
            // Redguard's ROB segments reach through their index). Stored mode skips it, keeping the
            // record's own values (the cut-1c xngine.uv16 stream), and so does DaggerfallProgram:
            // FALL.EXE tests no object id (DF-PLANE-UV, 2026-11-16).
            if (context.Layout == XnGineMeshLayout.Daggerfall && q < 3 && context.ObjectId < PackedUvObjectIdLimit
                && context.UvHandling == XnGineUvHandling.Reference)
            {
                var unpackedU = UnpackUv(u);
                var unpackedV = UnpackUv(v);
                context.Tally.Changed += (unpackedU != u ? 1 : 0) + (unpackedV != v ? 1 : 0);
                u = unpackedU;
                v = unpackedV;
            }

            planePoints[q] = new XnGinePlanePoint((int)(byteOffset / PointLength), u, v);
        }

        var planeDataStart = context.PlaneDataOffset + (long)index * PlaneDataLength;
        var planeData = context.PlaneDataOffset >= 0 && planeDataStart + PlaneDataLength <= span.Length
            ? context.Bytes.Slice((int)planeDataStart, PlaneDataLength)
            : ReadOnlyMemory<byte>.Empty;

        return new XnGinePlane
        {
            Index = index,
            Unknown1 = unknown1,
            TextureBits = textureBits,
            TextureKey = textureKey,
            TextureArchive = textureArchive,
            TextureRecord = textureRecord,
            HeaderTail = headerTail,
            Normal = context.SuppliedNormals is { } normals
                ? normals[index]
                : ReadPoint(span[(context.NormalListOffset + index * PointLength)..]),
            Points = planePoints,
            PlaneData = planeData
        };
    }

    /// <summary>
    ///     The reference's <c>UVunpack</c>: values outside (-14336, 14336), or exactly -7168, are
    ///     folded back by the nearest multiple of 8192 above or below.
    /// </summary>
    public static int UnpackUv(int value)
    {
        if (value > -14336 && value < 14336 && value != -7168)
        {
            return value;
        }

        var nextMultiple = (((value - 1) >> 13) + 1) << 13;
        var previousMultiple = nextMultiple - 8192;
        var multiple = value - previousMultiple < nextMultiple - value ? previousMultiple : nextMultiple;
        return value - multiple;
    }

    private static string ReadTag(ReadOnlySpan<byte> bytes)
    {
        var end = bytes.IndexOf((byte)0);
        return Encoding.ASCII.GetString(end < 0 ? bytes : bytes[..end]);
    }

    private static XnGineMeshPoint ReadPoint(ReadOnlySpan<byte> bytes)
    {
        return new XnGineMeshPoint(
            BinaryPrimitives.ReadInt32LittleEndian(bytes),
            BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]),
            BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]));
    }

    private static (XnGineMeshPoint Min, XnGineMeshPoint Max) Bounds(XnGineMeshPoint[] points)
    {
        if (points.Length == 0)
        {
            return (default, default);
        }

        int minX = points[0].X, minY = points[0].Y, minZ = points[0].Z;
        int maxX = minX, maxY = minY, maxZ = minZ;
        foreach (var point in points)
        {
            minX = Math.Min(minX, point.X);
            minY = Math.Min(minY, point.Y);
            minZ = Math.Min(minZ, point.Z);
            maxX = Math.Max(maxX, point.X);
            maxY = Math.Max(maxY, point.Y);
            maxZ = Math.Max(maxZ, point.Z);
        }

        return (new XnGineMeshPoint(minX, minY, minZ), new XnGineMeshPoint(maxX, maxY, maxZ));
    }

    /// <summary>Counts the stored UV values the packed-UV unfold changed during one parse.</summary>
    private sealed class UnfoldTally
    {
        /// <summary>Values changed so far.</summary>
        public int Changed { get; set; }
    }

    /// <summary>Everything <see cref="ReadPlane" /> needs that does not change between planes.</summary>
    private readonly record struct PlaneContext(
        ReadOnlyMemory<byte> Bytes,
        uint ObjectId,
        XnGineMeshLayout Layout,
        XnGineMeshVersion Version,
        int PlaneHeaderLength,
        int PointCount,
        int PlaneDataOffset,
        int NormalListOffset,
        IReadOnlyList<XnGineMeshPoint>? SuppliedNormals,
        XnGineUvHandling UvHandling,
        UnfoldTally Tally);
}
