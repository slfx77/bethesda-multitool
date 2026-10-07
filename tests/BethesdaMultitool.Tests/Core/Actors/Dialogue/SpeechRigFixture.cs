using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>
///     A two-part synthetic actor for the speech rig and probe tests: a four-vertex head quad and a three-vertex left eye,
///     both lying in the X-Z plane so a front view sees them. The eye sits 0.25 in front of the head (larger y) and
///     inside its outline, so a depth test decides which part a shared pixel shows. The NIFs are laid out with the
///     repository's nif.xml transcription (<see cref="NifTestFileBuilder" />), the TRIs byte by byte here; neither uses a
///     production writer.
/// </summary>
/// <remarks>
///     <para>
///         The head NIF holds two geometry-data blocks with four vertices each: block 2 (the decoy, at x + 5) and block 4
///         (the face). The decoy's two triangles are wound the other way unless <c>decoyMatches</c> is set, so exactly one
///         block carries the head TRI's oriented topology. The TRI's base coordinates sit 0.5 above the NIF's in y, so a
///         rig that took its rest pose from the TRI instead of the bound NIF block would be off by 0.5 in y.
///     </para>
///     <para>
///         Every delta is a multiple of 0.25 and every weight in the tests a multiple of 0.25, so every expected
///         coordinate is exact in single precision and independent of summation order.
///     </para>
/// </remarks>
internal static class SpeechRigFixture
{
    /// <summary>The bound head block.</summary>
    internal const int HeadFaceBlock = 4;

    /// <summary>The head decoy block.</summary>
    internal const int HeadDecoyBlock = 2;

    /// <summary>The only eye geometry block.</summary>
    internal const int EyeBlock = 2;

    /// <summary>The head face block's NIF positions, which are the head's rest pose.</summary>
    internal static readonly Vector3[] HeadRest = [new(0, 0, 0), new(1, 0, 0), new(1, 0, 1), new(0, 0, 1)];

    /// <summary>The eye block's NIF positions, which are the eye's rest pose.</summary>
    internal static readonly Vector3[] EyeRest =
        [new(0.25f, 0.25f, 0.25f), new(0.75f, 0.25f, 0.25f), new(0.5f, 0.25f, 0.75f)];

    /// <summary>The renderer's documented background, (24, 24, 28), pinned as a literal rather than read from it.</summary>
    internal static readonly (byte R, byte G, byte B) BackgroundColor = (24, 24, 28);

    /// <summary>
    ///     The head quad's pixel color, worked by hand in single precision from the renderer's documented shading
    ///     (flat, lit from the camera side): the quad lies in a plane of constant y, so its unit normal is the y axis; the
    ///     light direction (0, 1, 0.35) normalizes to y = 0.94385833, so the shade is 0.3 + 0.7 x 0.94385833 = 0.9607008,
    ///     and the head's base color (214, 170, 140) times that rounds to (206, 163, 134). The closest call is blue,
    ///     134.498, 0.0019 from a half, two orders of magnitude above any single-precision rounding difference.
    ///     (TestOutput/phasef-speech-rig-v2-20261006: scripts/hand_shades.py, receipts/hand-shades.json.txt.)
    /// </summary>
    internal static readonly (byte R, byte G, byte B) HeadColor = (206, 163, 134);

    /// <summary>The eye triangle's pixel color by the same rule: its base color (226, 228, 236) times 0.9607008 rounds to (217, 219, 227).</summary>
    internal static readonly (byte R, byte G, byte B) EyeColor = (217, 219, 227);

    private static readonly ushort[] _faceTriangles = [0, 1, 2, 0, 2, 3];
    private static readonly ushort[] _reversedFaceTriangles = [0, 2, 1, 0, 3, 2];

    /// <summary>The head NIF: a root, the decoy shape and data (blocks 1-2), the face shape and data (blocks 3-4).</summary>
    internal static byte[] HeadNif(bool decoyMatches = false)
    {
        var builder = new NifTestFileBuilder(false, 34);
        var root = builder.AddString("Root");
        var decoy = builder.AddString("Decoy");
        var face = builder.AddString("Face");
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, root, [1, 3]));
        builder.AddBlock("NiTriShape", writer => NifTestBlockLayouts.GeometryShape(writer, 34, decoy, HeadDecoyBlock));
        builder.AddBlock("NiTriShapeData", writer =>
        {
            NifTestBlockLayouts.GeometryData(writer, Streams([5, 0, 0, 6, 0, 0, 6, 0, 1, 5, 0, 1]));
            NifTestBlockLayouts.TriShapeDataTail(writer, decoyMatches ? _faceTriangles : _reversedFaceTriangles);
        });
        builder.AddBlock("NiTriShape", writer => NifTestBlockLayouts.GeometryShape(writer, 34, face, HeadFaceBlock));
        builder.AddBlock("NiTriShapeData", writer =>
        {
            NifTestBlockLayouts.GeometryData(writer, Streams([0, 0, 0, 1, 0, 0, 1, 0, 1, 0, 0, 1]));
            NifTestBlockLayouts.TriShapeDataTail(writer, _faceTriangles);
        });
        return builder.Build();
    }

    /// <summary>The eye NIF: a root, one shape and its data (block 2).</summary>
    internal static byte[] EyeNif()
    {
        var builder = new NifTestFileBuilder(false, 34);
        var root = builder.AddString("Root");
        var eye = builder.AddString("Eye");
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, root, [1]));
        builder.AddBlock("NiTriShape", writer => NifTestBlockLayouts.GeometryShape(writer, 34, eye, EyeBlock));
        builder.AddBlock("NiTriShapeData", writer =>
        {
            NifTestBlockLayouts.GeometryData(writer,
                Streams([0.25f, 0.25f, 0.25f, 0.75f, 0.25f, 0.25f, 0.5f, 0.25f, 0.75f]));
            NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
        });
        return builder.Build();
    }

    /// <summary>
    ///     The head TRI. Differential morphs, scale 0.25: Aah moves vertices 0 and 1 by (0, 0, -0.5); Ee moves 1 and 2 by
    ///     (0.25, 0, 0); BrowUpLeft moves 2 and 3 by (0, 0, 0.25); Anger (an expression no LIP channel drives) moves 0 by
    ///     (1, 0, 0). Statistical: BlinkLeft takes vertex 3 to (0, 0.5, 0.5), a delta of (0, 0, -0.5) in the unshaped
    ///     domain; LookLeft affects no vertex. <paramref name="duplicateAah" /> adds a second differential labeled "aah";
    ///     <paramref name="canonicalEee" /> adds a differential labeled "Eee" that moves vertex 0 by (0, 0, 0.25).
    /// </summary>
    internal static byte[] HeadTri(bool duplicateAah = false, bool canonicalEee = false, int extraVertices = 0)
    {
        var vertexCount = 4 + extraVertices;
        var vertices = new List<Vector3> { new(0, 0.5f, 0), new(1, 0.5f, 0), new(1, 0.5f, 1), new(0, 0.5f, 1) };
        for (var extra = 0; extra < extraVertices; extra++)
        {
            vertices.Add(new Vector3(9, 9, 9));
        }

        var differential = new List<(string, short[])>
        {
            ("Aah", Packed(vertexCount, (0, 0, 0, -2), (1, 0, 0, -2))),
            ("Ee", Packed(vertexCount, (1, 1, 0, 0), (2, 1, 0, 0))),
            ("BrowUpLeft", Packed(vertexCount, (2, 0, 0, 1), (3, 0, 0, 1))),
            ("Anger", Packed(vertexCount, (0, 4, 0, 0)))
        };
        if (duplicateAah)
        {
            differential.Add(("aah", Packed(vertexCount, (3, 0, 0, -2))));
        }

        if (canonicalEee)
        {
            differential.Add(("Eee", Packed(vertexCount, (0, 0, 0, 1))));
        }

        return Tri([.. vertices], [new Vector3(0, 0.5f, 0.5f)], [0, 1, 2, 0, 2, 3], differential,
            [("BlinkLeft", [3]), ("LookLeft", [])]);
    }

    /// <summary>The eye TRI: one statistical LookLeft that moves every vertex by (-0.25, 0, 0).</summary>
    internal static byte[] EyeTri()
    {
        Vector3[] targets = [.. EyeRest.Select(static vertex => vertex + new Vector3(-0.25f, 0, 0))];
        return Tri(EyeRest, targets, [0, 1, 2], [], [("LookLeft", [0, 1, 2])]);
    }

    /// <summary>The head part source over <see cref="HeadNif" /> and <see cref="HeadTri" />.</summary>
    internal static ActorSpeechPartSource Head(byte[]? nif = null, byte[]? tri = null, int? block = null,
        ActorSpeechShape? shape = null) =>
        new(ActorSpeechPartKind.Head, nif ?? HeadNif(), "synthetic::head.nif", tri ?? HeadTri(), "synthetic::head.tri",
            block, shape);

    /// <summary>The left eye part source over <see cref="EyeNif" /> and <see cref="EyeTri" />.</summary>
    internal static ActorSpeechPartSource EyeLeft() =>
        new(ActorSpeechPartKind.EyeLeft, EyeNif(), "synthetic::eye.nif", EyeTri(), "synthetic::eye.tri");

    /// <summary>A 33-weight sample with the named LIP tracks set and every other track zero.</summary>
    internal static float[] Sample(params (string Track, float Weight)[] weights)
    {
        var sample = new float[33];
        foreach (var (track, weight) in weights)
        {
            var index = LipTimeline.Tracks.Single(candidate => candidate.Name == track).Index;
            sample[index] = weight;
        }

        return sample;
    }

    /// <summary>Positions with +Y normals; no colors or UVs.</summary>
    private static NifTestGeometryStreams Streams(float[] positions)
    {
        var normals = new float[positions.Length];
        for (var vertex = 0; vertex < positions.Length / 3; vertex++)
        {
            normals[vertex * 3 + 1] = 1f;
        }

        return new NifTestGeometryStreams { Vertices = positions, Normals = normals };
    }

    /// <summary>Dense packed deltas for every vertex, with the listed (vertex, x, y, z) entries set.</summary>
    private static short[] Packed(int vertexCount, params (int Vertex, short X, short Y, short Z)[] entries)
    {
        var packed = new short[vertexCount * 3];
        foreach (var (vertex, x, y, z) in entries)
        {
            packed[vertex * 3] = x;
            packed[vertex * 3 + 1] = y;
            packed[vertex * 3 + 2] = z;
        }

        return packed;
    }

    /// <summary>
    ///     Writes an FRTRI003 document field by field: nine header counts (the extension flags after the sixth), sixteen
    ///     reserved bytes, V then K vertices, the triangles, then each differential (NUL-terminated label, scale 0.25, V x 3
    ///     shorts) and each statistical record (NUL-terminated label, count, indices). No quads, labels or UVs.
    /// </summary>
    private static byte[] Tri(Vector3[] vertices, Vector3[] targets, int[] triangles,
        IReadOnlyList<(string Label, short[] Packed)> differential, IReadOnlyList<(string Label, int[] Indices)> statistical)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write("FRTRI003"u8);
        int[] counts = [vertices.Length, triangles.Length / 3, 0, 0, 0, 0];
        foreach (var count in counts)
        {
            writer.Write(count);
        }

        writer.Write(0u);
        writer.Write(differential.Count);
        writer.Write(statistical.Count);
        writer.Write(targets.Length);
        writer.Write(new byte[16]);
        foreach (var vertex in vertices.Concat(targets))
        {
            writer.Write(vertex.X);
            writer.Write(vertex.Y);
            writer.Write(vertex.Z);
        }

        foreach (var index in triangles)
        {
            writer.Write(index);
        }

        foreach (var (label, packed) in differential)
        {
            WriteLabel(writer, label);
            writer.Write(0.25f);
            foreach (var value in packed)
            {
                writer.Write(value);
            }
        }

        foreach (var (label, indices) in statistical)
        {
            WriteLabel(writer, label);
            writer.Write(indices.Length);
            foreach (var index in indices)
            {
                writer.Write(index);
            }
        }

        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>Writes a NUL-terminated Latin-1 label with its length, the terminator included.</summary>
    private static void WriteLabel(BinaryWriter writer, string label)
    {
        var bytes = Encoding.Latin1.GetBytes(label);
        writer.Write(bytes.Length + 1);
        writer.Write(bytes);
        writer.Write((byte)0);
    }
}
