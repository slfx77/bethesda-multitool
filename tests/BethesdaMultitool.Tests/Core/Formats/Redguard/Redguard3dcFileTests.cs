using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     Synthetic vectors for Redguard's animated <c>.3DC</c> mesh, shaped after the retail set
///     measured by independent Python walks 2026-09-06: 147 files, all tiling exactly, 110 with
///     three-dword frame records and 37 with four — and the record width predicts the frame width,
///     so the same 37 store full int32 poses while 110 store int16 deltas.
///     <para>
///         The trap these pin is that a <c>.3DC</c> is a VALID <c>.3D</c> byte-for-byte in its header
///         and plane list, so a <c>.3D</c> reader parses one without complaint and returns the wrong
///         geometry — the header's point offset is frame 1's, not the mesh's. Only the frame table
///         gives the real poses.
///     </para>
/// </summary>
public sealed class Redguard3dcFileTests
{
    private const int PointCount = 3;
    private const int PlaneCount = 1;

    /// <summary>
    ///     Builds a minimal two-frame mesh that tiles exactly: header, frame block (its flags word, preamble +0xC, the
    ///     retail 0x2011 narrow or 0x4012 wide, RG-3DC R1), frame table, plane list, then each frame's
    ///     point/normal/plane-data blocks back to back. Frame 0's narrow normal word is <paramref name="normalWord" />.
    /// </summary>
    private static byte[] Mesh(bool wide, int trailingRegion = 0, int[]? keyframe = null, short[]? deltas = null,
        uint normalWord = 0)
    {
        keyframe ??= [0, 0, 0, 256, 0, 0, 0, 256, 0];
        deltas ??= [1, 2, 3, 4, 5, 6, 7, 8, 9];

        const int frameCount = 2;
        const int frameBlockOffset = 64;
        var tableOffset = frameBlockOffset + Redguard3DcFile.PreambleDwords * 4;
        var recordDwords = wide ? 4 : 3;
        var planeListOffset = tableOffset + frameCount * recordDwords * 4;
        var planeListEnd = planeListOffset + 8 + PointCount * 8;

        var laterPoints = PointCount * (wide ? Redguard3DcFile.WidePointLength : Redguard3DcFile.NarrowPointLength);
        var normalLength = PlaneCount * (wide ? 12 : 4);
        var planeDataLength = PlaneCount * (wide ? 24 : 12);

        var f0Points = planeListEnd;
        var f0Normals = f0Points + PointCount * Redguard3DcFile.WidePointLength;
        var f0PlaneData = f0Normals + normalLength;
        var f1Points = f0PlaneData + planeDataLength;
        var f1Normals = f1Points + laterPoints;
        var f1PlaneData = f1Normals + normalLength;
        var size = f1PlaneData + planeDataLength + trailingRegion;

        var b = new byte[size];
        Encoding.ASCII.GetBytes("v2.6").CopyTo(b, 0);
        Write(b, 4, PointCount);
        Write(b, 8, PlaneCount);
        Write(b, 12, 256); // radius — deliberately NOT the acceptance gate
        Write(b, 16, frameCount);
        Write(b, 20, frameBlockOffset);
        Write(b, 24, f1PlaneData); // the header carries FRAME 1's offsets, not the mesh's
        Write(b, 48, f1Points);
        Write(b, 52, f1Normals);
        Write(b, 60, planeListOffset);

        Write(b, frameBlockOffset, tableOffset); // preamble[0]: where the table starts
        Write(b, frameBlockOffset + 8, trailingRegion); // preamble[2]: the one declared region (the cell index)
        Write(b, frameBlockOffset + 12, wide ? 0x4012 : 0x2011); // preamble word +0xC: the flags, bit 0 narrow

        Write(b, tableOffset, f0Points);
        Write(b, tableOffset + 4, f0Normals);
        Write(b, tableOffset + 8, f0PlaneData);
        Write(b, tableOffset + recordDwords * 4, f1Points);
        Write(b, tableOffset + recordDwords * 4 + 4, f1Normals);
        Write(b, tableOffset + recordDwords * 4 + 8, f1PlaneData);

        b[planeListOffset] = PointCount; // one plane over all three points
        for (var q = 0; q < PointCount; q++)
        {
            Write(b, planeListOffset + 8 + q * 8, q * Redguard3DcFile.WidePointLength);
        }

        for (var i = 0; i < PointCount * 3; i++)
        {
            Write(b, f0Points + i * 4, keyframe[i]);
        }

        if (!wide)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(f0Normals), normalWord);
        }

        for (var i = 0; i < PointCount * 3; i++)
        {
            if (wide)
            {
                Write(b, f1Points + i * 4, keyframe[i] + deltas[i]);
            }
            else
            {
                BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(f1Points + i * 2), deltas[i]);
            }
        }

        return b;
    }

    private static void Write(byte[] bytes, int offset, int value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), value);
    }

    [Fact]
    public void Parse_ReadsBothFramesFromTheFrameTable()
    {
        var file = Redguard3DcFile.Parse(Mesh(false), "T.3DC");

        Assert.Equal(2, file.FrameCount);
        Assert.Equal(3, file.FrameRecordDwords);
        Assert.False(file.WideFrames);
        Assert.Equal(new XnGineMeshPointTriple(0, 0, 0), Triple(file, 0, 0));
        Assert.Equal(new XnGineMeshPointTriple(256, 0, 0), Triple(file, 0, 1));
    }

    [Fact]
    public void Parse_AddsANarrowFramesDeltasToTheKeyframe_NotToItsPredecessor()
    {
        // ⚠ THE animation trap. Measured on all 91 retail files with ten or more frames:
        // accumulating frame-to-frame makes the mesh drift, every time. Frame 1 here is the
        // keyframe plus its own deltas and nothing else.
        var file = Redguard3DcFile.Parse(Mesh(false), "T.3DC");

        Assert.Equal(new XnGineMeshPointTriple(0 + 1, 0 + 2, 0 + 3), Triple(file, 1, 0));
        Assert.Equal(new XnGineMeshPointTriple(256 + 4, 0 + 5, 0 + 6), Triple(file, 1, 1));
        Assert.Equal(new XnGineMeshPointTriple(0 + 7, 256 + 8, 0 + 9), Triple(file, 1, 2));
    }

    [Fact]
    public void Parse_ReadsAWideFilesLaterFramesAsFullPoints()
    {
        var file = Redguard3DcFile.Parse(Mesh(true), "W.3DC");

        Assert.True(file.WideFrames);
        Assert.Equal(4, file.FrameRecordDwords);
        Assert.Equal(new XnGineMeshPointTriple(256 + 4, 0 + 5, 0 + 6), Triple(file, 1, 1));
    }

    [Fact]
    public void Parse_AcceptsTheOneUnaccountedRegionTheFrameBlockDeclares()
    {
        // The reference reads that dword as its vertex base ("endFaceData + u3"), which is why it
        // works only when the region happens to sit before the frames. Here it is simply declared.
        var file = Redguard3DcFile.Parse(Mesh(false, 40), "R.3DC");

        Assert.Equal(40, file.CellIndexLength);
    }

    /// <summary>
    ///     R1: the width is the flags' bit 0, not the reading that tiles. A three-dword table under the wide flags 0x4012
    ///     is refused with both named, although its narrow blocks tile (the reading this replaced accepted it).
    /// </summary>
    [Fact]
    public void Parse_RefusesFlagsThatContradictTheRecordWidth()
    {
        var bytes = Mesh(false);
        Write(bytes, 64 + 12, 0x4012);

        var error = Assert.Throws<InvalidDataException>(() => Redguard3DcFile.Parse(bytes, "FLAGS.3DC"));
        Assert.Contains("flags 0x4012 declare a wide stack but the frame table has 3-dword records", error.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_RejectsAFileWhoseBlocksDoNotAccountForIt()
    {
        // An undeclared trailing region is the failure mode a looser reader would swallow.
        var bytes = Mesh(false, 40);
        Write(bytes, 64 + 8, 0);

        var error = Assert.Throws<InvalidDataException>(() => Redguard3DcFile.Parse(bytes, "BAD.3DC"));
        Assert.Contains("one region of 0", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_RejectsAFrameTableThatDoesNotDivide()
    {
        var bytes = Mesh(false);
        Write(bytes, 60, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(60)) + 4);

        Assert.Throws<InvalidDataException>(() => Redguard3DcFile.Parse(bytes, "BAD.3DC"));
    }

    /// <summary>
    ///     Frame 0's mesh carries frame 0's points and its STORED normal (R3, the expander 0x365D35's 10-bit fields), not
    ///     one computed from the geometry: the word stores (3, -5, 250). Near miss: the Newell normal of the same points
    ///     (they lie in z = 0 wound counter-clockwise) is (0, 0, 256), which the reader computed before RG-3DC.
    /// </summary>
    [Fact]
    public void KeyframeMesh_CarriesTheKeyframePointsAndTheirStoredNormal()
    {
        var word = (3u & 0x3FF) << 20 | (uint)(-5 & 0x3FF) << 10 | (250u & 0x3FF);
        var file = Redguard3DcFile.Parse(Mesh(false, normalWord: word), "T.3DC");
        var mesh = file.KeyframeMesh;

        Assert.Equal(PointCount, mesh.Points.Count);
        Assert.Single(mesh.Planes);
        Assert.Equal(256, mesh.Points[1].X);

        var normal = mesh.Planes[0].Normal;
        Assert.Equal((3, -5, 250), (normal.X, normal.Y, normal.Z));
        Assert.NotEqual((0, 0, 256), (normal.X, normal.Y, normal.Z));
    }

    [Fact]
    public void Is3dcFile_AcceptsOnlyWhatTiles()
    {
        Assert.True(Redguard3DcFile.Is3dcFile(Mesh(false)));
        Assert.False(Redguard3DcFile.Is3dcFile("v2.6 but nothing else"u8.ToArray()));
    }

    /// <summary>
    ///     A 3dfx tag is refused with the 3dfx reason before the structural walk, even on bytes that would tile: the
    ///     1998 demo's 57 <c>.3DC</c> are all <c>v4.0</c>, and the walk used to call them a frame-table fault.
    /// </summary>
    [Fact]
    public void Parse_RefusesA3dfxTagWithTheReason_EvenWhenTheBytesWouldTile()
    {
        var retagged = Mesh(false);
        "v4.0"u8.CopyTo(retagged);

        var error = Assert.Throws<InvalidDataException>(() => Redguard3DcFile.Parse(retagged, "CYRSA001.3DC"));

        Assert.Contains("tag v4.0", error.Message, StringComparison.Ordinal);
        Assert.Contains(Redguard3DcFile.FxartUnsupportedReason, error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The demo's shape (the plane list at 64, ahead of the frame table): a software tag still gets the structural
    ///     message, the same bytes tagged <c>v5.0</c> get the 3dfx reason instead.
    /// </summary>
    [Fact]
    public void Parse_ReportsTheDemoShapeStructurallyOnlyForASoftwareTag()
    {
        var demoShaped = Mesh(false);
        Write(demoShaped, 60, 64);

        Assert.False(Redguard3DcFile.TryParse(demoShaped, "soft.3DC", out _, out var structural));
        Assert.Contains("does not precede the plane list at 64", structural, StringComparison.Ordinal);

        "v5.0"u8.CopyTo(demoShaped);
        Assert.False(Redguard3DcFile.TryParse(demoShaped, "fx.3DC", out _, out var fxart));
        Assert.Contains(Redguard3DcFile.FxartUnsupportedReason, fxart, StringComparison.Ordinal);
    }

    private static XnGineMeshPointTriple Triple(Redguard3DcFile file, int frame, int point)
    {
        var p = file.Frames[frame].Points[point];
        return new XnGineMeshPointTriple(p.X, p.Y, p.Z);
    }

    /// <summary>A comparable stand-in so failures print the coordinates.</summary>
    private readonly record struct XnGineMeshPointTriple(int X, int Y, int Z);
}
