using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Parser;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Geometry;

/// <summary>
///     Independent little-endian 20.0.0.4 flame-card fixture in the shape of Oblivion's FireTorchLarge.nif: a root
///     NiBillboardNode holding one four-vertex card in the XY plane (front +Z) with NiVertexColorProperty,
///     NiMaterialProperty, NiAlphaProperty 0x100D (SRC_ALPHA / ONE) and an optional NiStencilProperty, all laid out
///     per nif.xml for 20.0.0.4 / BS 11 (inline names, u16 flags, the legacy property fields).
/// </summary>
internal sealed class Tes4FlameCardTestData
{
    internal const int BillboardBlock = 0;
    internal const int ShapeBlock = 1;

    // FireOpenSmall's authored card color: RGB (0.5, 0.25, 0), alpha 0.25.
    internal static readonly Vector4 CardVertexColor = new(0.5f, 0.25f, 0f, 0.25f);

    internal Tes4FlameCardTestData(
        uint vertexMode,
        uint lightingMode,
        Vector3 emissive,
        uint? stencilDrawMode = 3,
        ushort billboardMode = 1)
    {
        Info = new NifInfo
        {
            HeaderString = "Gamebryo File Format, Version 20.0.0.4",
            BinaryVersion = 0x14000004,
            UserVersion = 11,
            BsVersion = 11,
            HasInlineStrings = true
        };
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, true);
        var propertyBlocks = stencilDrawMode.HasValue ? new[] { 3, 4, 5, 6 } : new[] { 3, 4, 5 };

        AddBlock("NiBillboardNode", () =>
        {
            WriteObjectHeader();
            WriteAvObject();
            writer.Write(0u); // properties
            writer.Write(-1); // collision object
            writer.Write(1u); // children
            writer.Write(ShapeBlock);
            writer.Write(0u); // effects
            writer.Write(billboardMode);
        });
        AddBlock("NiTriShape", () =>
        {
            WriteObjectHeader();
            WriteAvObject();
            writer.Write((uint)propertyBlocks.Length);
            foreach (var property in propertyBlocks)
            {
                writer.Write(property);
            }

            writer.Write(-1); // collision object
            writer.Write(2); // data
            writer.Write(-1); // skin instance
            writer.Write((byte)0); // has shader
        });
        AddBlock("NiTriShapeData", () =>
        {
            writer.Write(0u); // group id
            writer.Write((ushort)4); // vertices
            writer.Write((ushort)0); // keep + compress flags
            writer.Write((byte)1); // has vertices
            WriteVector(new Vector3(-1f, 0f, 0f));
            WriteVector(new Vector3(1f, 0f, 0f));
            WriteVector(new Vector3(1f, 2f, 0f));
            WriteVector(new Vector3(-1f, 2f, 0f));
            writer.Write((ushort)1); // data flags: one UV set
            writer.Write((byte)1); // has normals
            for (var i = 0; i < 4; i++)
            {
                WriteVector(Vector3.UnitZ);
            }

            WriteVector(new Vector3(0f, 1f, 0f)); // bounding sphere center
            writer.Write(1.5f); // bounding sphere radius
            writer.Write((byte)1); // has vertex colors
            for (var i = 0; i < 4; i++)
            {
                writer.Write(CardVertexColor.X);
                writer.Write(CardVertexColor.Y);
                writer.Write(CardVertexColor.Z);
                writer.Write(CardVertexColor.W);
            }

            foreach (var (u, v) in new[] { (0f, 1f), (1f, 1f), (1f, 0f), (0f, 0f) })
            {
                writer.Write(u);
                writer.Write(v);
            }

            writer.Write((ushort)0x4000); // consistency flags
            writer.Write(-1); // additional data
            writer.Write((ushort)2); // triangles
            writer.Write(6u); // triangle points
            writer.Write((byte)1); // has triangles
            foreach (var index in new ushort[] { 0, 1, 2, 0, 2, 3 })
            {
                writer.Write(index);
            }

            writer.Write((ushort)0); // match groups
        });
        AddBlock("NiVertexColorProperty", () =>
        {
            WriteObjectHeader();
            writer.Write((ushort)0); // flags
            writer.Write(vertexMode);
            writer.Write(lightingMode);
        });
        AddBlock("NiMaterialProperty", () =>
        {
            WriteObjectHeader();
            WriteVector(Vector3.One); // ambient
            WriteVector(Vector3.One); // diffuse
            WriteVector(Vector3.Zero); // specular
            WriteVector(emissive);
            writer.Write(10f); // glossiness
            writer.Write(1f); // alpha
        });
        AddBlock("NiAlphaProperty", () =>
        {
            WriteObjectHeader();
            writer.Write((ushort)0x100D); // blend SRC_ALPHA / ONE, no test
            writer.Write((byte)0); // threshold
        });
        if (stencilDrawMode is { } drawMode)
        {
            AddBlock("NiStencilProperty", () =>
            {
                WriteObjectHeader();
                writer.Write((byte)0); // stencil enabled
                writer.Write(4u); // function: the first u16 reads 0x0400 as in retail
                writer.Write(0u); // ref
                writer.Write(uint.MaxValue); // mask
                writer.Write(0u); // fail
                writer.Write(0u); // z fail
                writer.Write(0u); // pass
                writer.Write(drawMode);
            });
        }

        writer.Flush();
        Data = stream.ToArray();
        Info.BlockCount = Info.Blocks.Count;

        void AddBlock(string type, Action write)
        {
            var start = checked((int)stream.Position);
            write();
            writer.Flush();
            Info.Blocks.Add(new BlockInfo
            {
                Index = Info.Blocks.Count,
                TypeName = type,
                DataOffset = start,
                Size = checked((int)stream.Position) - start
            });
        }

        void WriteObjectHeader()
        {
            writer.Write(0u); // name: inline SizedString of length 0
            writer.Write(0u); // extra data list count
            writer.Write(-1); // controller
        }

        void WriteAvObject()
        {
            writer.Write((ushort)0x000E); // flags: visible
            WriteVector(Vector3.Zero); // translation
            WriteVector(Vector3.UnitX); // rotation rows (identity)
            WriteVector(Vector3.UnitY);
            WriteVector(Vector3.UnitZ);
            writer.Write(1f); // scale
        }

        void WriteVector(Vector3 value)
        {
            writer.Write(value.X);
            writer.Write(value.Y);
            writer.Write(value.Z);
        }
    }

    internal byte[] Data { get; }
    internal NifInfo Info { get; }
}
