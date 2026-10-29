using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Parser;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Effects;

/// <summary>
///     Independent little-endian 20.0.0.4 / BS 11 flame host fixture (design OB-FIRE2 section 4.1), written per nif.xml
///     with inline names, in the shape of the retail FlameNode hosts:
///     <code>
///     0  NiNode "TorchHost" (extra data [1]) children [2, 4, 5, 6, 8, 10]
///     1  BSXFlags (or another extra data) named "BSX" (selectable), value selectable
///     2  NiTriShape "Body"                       3  NiTriShapeData (one quad, shared)
///     4  NiNode "FlameNode1"     T (0, 23.6874, 0), S 1.0392303 (TorchTall01's FlameNode1)
///     5  NiNode "FlameNode1@#3"  rows [1,0,0] [0,0,-1] [0,1,0], S 2.4358692, T (0.105926514, 0.033935547, 48.71762)
///                                (forgeopen01 FlameNode07's rotation and scale; a 9-character prefix match)
///     6  NiBillboardNode "Spin"  children [7]    7  NiNode "FlameNode1" (below a non-NiNode parent: not reached)
///     8  NiNode "FlameCap"       children [9]    9  NiTriShape "Cap"
///     10 NiNode "FlameNode0"     children [11, 12]
///     11 NiTriShape "BASE01" (detached on attach)  12 NiTriShape "Base01" (kept: BASE is case-sensitive)
///     </code>
///     Every node and shape is visible (flags 0x000E) and the root's transform is the identity, so a FlameNode's model
///     space is its own local transform.
/// </summary>
internal sealed class Tes4FlameHostTestData
{
    internal const int RootBlock = 0;
    internal const int BsxBlock = 1;
    internal const int BodyBlock = 2;
    internal const int TorchFlameNodeBlock = 4;
    internal const int RotatedFlameNodeBlock = 5;
    internal const int BillboardBlock = 6;
    internal const int HiddenFlameNodeBlock = 7;
    internal const int FlameCapBlock = 8;
    internal const int CapShapeBlock = 9;
    internal const int CandleFlameNodeBlock = 10;
    internal const int UpperBaseShapeBlock = 11;
    internal const int MixedBaseShapeBlock = 12;

    internal static readonly Vector3 TorchTranslation = new(0f, 23.6874f, 0f);
    internal const float TorchScale = 1.0392303f;
    internal static readonly Vector3 RotatedTranslation = new(0.105926514f, 0.033935547f, 48.71762f);
    internal const float RotatedScale = 2.4358692f;

    internal Tes4FlameHostTestData(
        uint bsxValue = 0x13,
        string bsxName = "BSX",
        string bsxType = "BSXFlags")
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

        AddNode("NiNode", "TorchHost", [BsxBlock], Vector3.Zero, 1f, false, [2, 4, 5, 6, 8, 10]);
        AddBlock(bsxType, bsxName, () =>
        {
            WriteName(bsxName);
            writer.Write(bsxValue);
        });
        AddShape("Body");
        AddBlock("NiTriShapeData", null, WriteQuadData);
        AddNode("NiNode", "FlameNode1", [], TorchTranslation, TorchScale, false, []);
        AddNode("NiNode", "FlameNode1@#3", [], RotatedTranslation, RotatedScale, true, []);
        AddNode("NiBillboardNode", "Spin", [], Vector3.Zero, 1f, false, [HiddenFlameNodeBlock], billboardMode: 1);
        AddNode("NiNode", "FlameNode1", [], new Vector3(0f, 0f, 5f), 1f, false, []);
        AddNode("NiNode", "FlameCap", [], Vector3.Zero, 1f, false, [CapShapeBlock]);
        AddShape("Cap");
        AddNode("NiNode", "FlameNode0", [], new Vector3(0f, 0f, 10f), 1f, false,
            [UpperBaseShapeBlock, MixedBaseShapeBlock]);
        AddShape("BASE01");
        AddShape("Base01");

        writer.Flush();
        Data = stream.ToArray();
        Info.BlockCount = Info.Blocks.Count;

        void AddNode(string type, string name, int[] extraData, Vector3 translation, float scale, bool turned,
            int[] children, ushort? billboardMode = null)
        {
            AddBlock(type, name, () =>
            {
                WriteName(name);
                writer.Write((uint)extraData.Length);
                foreach (var extra in extraData)
                {
                    writer.Write(extra);
                }

                writer.Write(-1); // controller
                WriteAvObject(translation, scale, turned);
                writer.Write(0u); // properties
                writer.Write(-1); // collision object
                writer.Write((uint)children.Length);
                foreach (var child in children)
                {
                    writer.Write(child);
                }

                writer.Write(0u); // effects
                if (billboardMode is { } mode)
                {
                    writer.Write(mode);
                }
            });
        }

        void AddShape(string name)
        {
            AddBlock("NiTriShape", name, () =>
            {
                WriteName(name);
                writer.Write(0u); // extra data list count
                writer.Write(-1); // controller
                WriteAvObject(Vector3.Zero, 1f, false);
                writer.Write(0u); // properties
                writer.Write(-1); // collision object
                writer.Write(3); // data: the shared quad
                writer.Write(-1); // skin instance
                writer.Write((byte)0); // has shader
            });
        }

        void WriteQuadData()
        {
            writer.Write(0u); // group id
            writer.Write((ushort)4); // vertices
            writer.Write((ushort)0); // keep + compress flags
            writer.Write((byte)1); // has vertices
            WriteVector(new Vector3(-2f, -2f, 0f));
            WriteVector(new Vector3(2f, -2f, 0f));
            WriteVector(new Vector3(2f, 2f, 0f));
            WriteVector(new Vector3(-2f, 2f, 0f));
            writer.Write((ushort)1); // data flags: one UV set
            writer.Write((byte)1); // has normals
            for (var i = 0; i < 4; i++)
            {
                WriteVector(Vector3.UnitZ);
            }

            WriteVector(Vector3.Zero); // bounding sphere center
            writer.Write(2.9f); // bounding sphere radius
            writer.Write((byte)0); // has vertex colors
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
        }

        void AddBlock(string type, string? name, Action write)
        {
            var start = checked((int)stream.Position);
            write();
            writer.Flush();
            var index = Info.Blocks.Count;
            Info.Blocks.Add(new BlockInfo
            {
                Index = index,
                TypeName = type,
                DataOffset = start,
                Size = checked((int)stream.Position) - start
            });
            if (name is not null)
            {
                // NifParser's measure pass records inline object names here; the fixture does the same.
                Info.BlockNames[index] = name;
            }
        }

        void WriteName(string name)
        {
            writer.Write((uint)name.Length);
            writer.Write(Encoding.ASCII.GetBytes(name));
        }

        void WriteAvObject(Vector3 translation, float scale, bool turned)
        {
            writer.Write((ushort)0x000E); // flags: visible
            WriteVector(translation);
            WriteVector(Vector3.UnitX);
            WriteVector(turned ? -Vector3.UnitZ : Vector3.UnitY);
            WriteVector(turned ? Vector3.UnitY : Vector3.UnitZ);
            writer.Write(scale);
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

    /// <summary>
    ///     A FlameNode's model space as the engine composes it, written out by hand from the stored rows (column-vector
    ///     NiMatrix3 x NiPoint3, scale, then translation), independent of BMT's transform parser.
    /// </summary>
    internal static Vector3 TorchNodePoint(Vector3 local) => local * TorchScale + TorchTranslation;

    /// <summary>The rotated FlameNode applied to a point: R v with rows [1,0,0] [0,0,-1] [0,1,0], then S and T.</summary>
    internal static Vector3 RotatedNodePoint(Vector3 local) =>
        new Vector3(local.X, -local.Z, local.Y) * RotatedScale + RotatedTranslation;

    /// <summary>The near miss of a transposed rotation: R^T v = (x, z, -y).</summary>
    internal static Vector3 RotatedNodePointTransposed(Vector3 local) =>
        new Vector3(local.X, local.Z, -local.Y) * RotatedScale + RotatedTranslation;
}
