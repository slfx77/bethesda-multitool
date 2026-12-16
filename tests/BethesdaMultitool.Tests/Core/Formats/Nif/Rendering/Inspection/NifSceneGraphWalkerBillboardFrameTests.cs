using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Inspection;

/// <summary>
///     FIRE-1 part C in the scene-graph walk: a TES4 billboard mode is the stored value &amp; 7 (Oblivion.exe tests the
///     in-memory mode &amp; 7 at 0x00721BCF and LoadBinary forces bit 3 on), and a TES4 shape under a rotate-about-up
///     billboard (modes 1 and 5) records the node's unstripped model-space frame. The bake itself is unchanged.
/// </summary>
public sealed class NifSceneGraphWalkerBillboardFrameTests
{
    private const float Cos40 = 0.76604444f;
    private const float Sin40 = 0.64278764f;

    // Rz(40 degrees), stored row-major in the engine's column-vector convention.
    private static readonly float[] Rz40 = [Cos40, -Sin40, 0, Sin40, Cos40, 0, 0, 0, 1];
    private static readonly float[] Identity3 = [1, 0, 0, 0, 1, 0, 0, 0, 1];

    // The parser's row-vector matrix of the node: rows are the stored rotation's columns, then the translation.
    private static readonly Matrix4x4 NodeFrame = new(
        Cos40, Sin40, 0, 0,
        -Sin40, Cos40, 0, 0,
        0, 0, 1, 0,
        5, 0, 2, 1);

    [Fact]
    public void Tes4_StoredNine_FacesAsRotateAboutUpAndRecordsTheNodeFrame()
    {
        var (shapes, frames, world) = Walk(true, 9, false);

        Assert.Equal(NifBillboardMode.RotateAboutUp, shapes[2]);
        MatrixAssert.Equal(NodeFrame, frames[2], 1e-6f);
        // The bake is today's: the node's rotation is stripped, its translation and scale kept.
        MatrixAssert.Equal(Matrix4x4.CreateTranslation(5, 0, 2), world[2], 1e-6f);
    }

    [Fact]
    public void Tes4_StoredThirteen_FacesAsModeFiveWithTheNodeFrame()
    {
        var (shapes, frames, _) = Walk(true, 13, false);

        Assert.Equal(NifBillboardMode.BsRotateAboutUp, shapes[2]);
        MatrixAssert.Equal(NodeFrame, frames[2], 1e-6f);
    }

    [Fact]
    public void Tes4_StoredTwelve_FacesAsModeFourWithoutAFrame()
    {
        var (shapes, frames, _) = Walk(true, 12, false);

        // Mode 4 keeps BMT's minimum-arc route (approximation A-11); only modes 1 and 5 face in the node frame.
        Assert.Equal(NifBillboardMode.RigidFaceCenter, shapes[2]);
        Assert.Empty(frames);
    }

    [Fact]
    public void Tes4_RootBillboard_RecordsItsOwnTransform()
    {
        var (shapes, frames, world) = Walk(true, 1, true);

        Assert.Equal(NifBillboardMode.RotateAboutUp, shapes[1]);
        MatrixAssert.Equal(NodeFrame, frames[1], 1e-6f);
        MatrixAssert.Equal(Matrix4x4.CreateTranslation(5, 0, 2), world[1], 1e-6f);
    }

    // Near misses: a 20.2.0.7 stream (string-table names, u32 flags) keeps the unmasked mode and records no frame.
    [Fact]
    public void Fallout3Era_StoredNine_StaysRotateAboutUp2WithoutAFrame()
    {
        var (shapes, frames, _) = Walk(false, 9, false);

        Assert.Equal(NifBillboardMode.RotateAboutUp2, shapes[2]);
        Assert.Empty(frames);
    }

    [Fact]
    public void Fallout3Era_StoredOne_RecordsNoFrame()
    {
        var (shapes, frames, _) = Walk(false, 1, false);

        Assert.Equal(NifBillboardMode.RotateAboutUp, shapes[2]);
        Assert.Empty(frames);
    }

    /// <summary>The rigid modes of Skyrim take the camera's axes: the frame is the place that the vertices are baked in.</summary>
    [Theory]
    [InlineData(2, true)]
    [InlineData(4, true)]
    [InlineData(1, false)]
    [InlineData(3, false)]
    public void Skyrim_RigidModesRecordTheBakedFrame(ushort storedMode, bool recorded)
    {
        var (shapes, frames, world) = Walk(false, storedMode, false, 100);

        Assert.Equal((NifBillboardMode)storedMode, shapes[2]);
        Assert.Equal(recorded, frames.ContainsKey(2));
        if (recorded)
        {
            MatrixAssert.Equal(Matrix4x4.CreateTranslation(5, 0, 2), frames[2], 1e-6f);
            MatrixAssert.Equal(world[2], frames[2], 1e-6f);
        }
    }

    [Fact]
    public void Fallout3Era_StoredFour_RecordsNoFrame()
    {
        Assert.Empty(Walk(false, 4, false).Frames);
    }

    [Fact]
    public void WithoutBillboardCollection_NoFrameIsRecorded()
    {
        var (data, nif, children) = Build(true, 9, false);
        var world = new Dictionary<int, Matrix4x4>();
        var frames = new Dictionary<int, Matrix4x4>();

        NifSceneGraphWalker.ComputeWorldTransforms(data, nif, children, world, billboardNodeFrames: frames);

        Assert.Empty(frames);
        // The legacy bake keeps the billboard node's full transform.
        MatrixAssert.Equal(NodeFrame, world[2], 1e-6f);
    }

    private static (Dictionary<int, NifBillboardMode> Shapes, Dictionary<int, Matrix4x4> Frames,
        Dictionary<int, Matrix4x4> World) Walk(bool tes4, ushort storedMode, bool billboardIsRoot, uint laterStream = 34)
    {
        var (data, nif, children) = Build(tes4, storedMode, billboardIsRoot, laterStream);
        var world = new Dictionary<int, Matrix4x4>();
        var shapes = new Dictionary<int, NifBillboardMode>();
        var frames = new Dictionary<int, Matrix4x4>();

        NifSceneGraphWalker.ComputeWorldTransforms(data, nif, children, world, billboardShapes: shapes,
            billboardNodeFrames: frames);
        return (shapes, frames, world);
    }

    /// <summary>
    ///     Root NiNode (identity) -> NiBillboardNode (Rz(40), (5, 0, 2), stored mode) -> NiTriShape (identity), or a
    ///     root NiBillboardNode -> NiTriShape. TES4: 20.0.0.4 / BS 11, inline names, u16 flags; otherwise 20.2.0.7 /
    ///     BS 34 or another stream, string-table names, u32 flags (Tes4RootTransformTests' two layouts).
    /// </summary>
    private static (byte[] Data, NifInfo Nif, Dictionary<int, List<int>> Children) Build(
        bool tes4, ushort storedMode, bool billboardIsRoot, uint laterStream = 34)
    {
        var nif = new NifInfo
        {
            IsBigEndian = false,
            BinaryVersion = tes4 ? 0x14000004u : 0x14020007u,
            BsVersion = tes4 ? 11u : laterStream,
            HasInlineStrings = tes4
        };
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, true);
        if (!billboardIsRoot)
        {
            AddBlock("NiNode", () => WriteAvObject(writer, tes4, Vector3.Zero, Identity3));
        }

        AddBlock("NiBillboardNode", () =>
        {
            WriteAvObject(writer, tes4, new Vector3(5, 0, 2), Rz40);
            writer.Write(storedMode); // NiBillboardNode's own field, the block's last u16 from 10.1.0.0
        });
        AddBlock("NiTriShape", () => WriteAvObject(writer, tes4, Vector3.Zero, Identity3));
        writer.Flush();

        var children = billboardIsRoot
            ? new Dictionary<int, List<int>> { [0] = [1] }
            : new Dictionary<int, List<int>> { [0] = [1], [1] = [2] };
        return (stream.ToArray(), nif, children);

        void AddBlock(string type, Action write)
        {
            var start = checked((int)stream.Position);
            write();
            writer.Flush();
            nif.Blocks.Add(new BlockInfo
            {
                Index = nif.Blocks.Count,
                TypeName = type,
                DataOffset = start,
                Size = checked((int)stream.Position) - start
            });
        }
    }

    private static void WriteAvObject(BinaryWriter writer, bool tes4, Vector3 translation, float[] rotation)
    {
        writer.Write(tes4 ? 0 : -1); // name: inline SizedString of length 0, or no string-table entry
        writer.Write(0u); // extra data list count
        writer.Write(-1); // controller
        if (tes4)
        {
            writer.Write((ushort)0x000E);
        }
        else
        {
            writer.Write(0x0000000Eu);
        }

        writer.Write(translation.X);
        writer.Write(translation.Y);
        writer.Write(translation.Z);
        foreach (var value in rotation)
        {
            writer.Write(value);
        }

        writer.Write(1f); // scale
    }
}
