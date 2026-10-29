using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Parser;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Geometry;

/// <summary>
///     Independent little-endian 20.0.0.4 flame-card fixture in the shape of Oblivion's FireTorchLarge.nif: a root
///     NiBillboardNode holding one four-vertex card in the XY plane (front +Z) with NiVertexColorProperty,
///     NiMaterialProperty, NiAlphaProperty 0x100D (SRC_ALPHA / ONE) and an optional NiStencilProperty, all laid out
///     per nif.xml for 20.0.0.4 / BS 11 (inline names, u16 flags, the legacy property fields).
///     <para>
///         Optional (design OB-FIRE2): a root transform (translation, uniform scale, a 90 degree turn about X), and an
///         NiTexturingProperty whose base map is source 0 of an NiFlipController (Texture Slot, flags, Num Sources)
///         driven by an NiFloatInterpolator over NiFloatData keys spaced Stop / Num Sources, the last key repeating the
///         last frame, as the ten retail flame flips store them. With <see cref="Tes4FlameCardFlip.ManagerControlled" />
///         the flip stores NiInterpController's Manager Controlled bool between its target and its interpolator, the
///         10.1.0.104 to 10.1.0.108 layout; a test then sets the stream version (no other block differs between that
///         layout and 20.0.0.4 for the fields the flipbook read touches).
///     </para>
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
        ushort billboardMode = 1,
        Tes4FlameCardFlip? flip = null,
        Vector3 rootTranslation = default,
        float rootScale = 1f,
        bool rootTurnedAboutX = false)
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
        var materialBlocks = stencilDrawMode.HasValue ? new[] { 3, 4, 5, 6 } : new[] { 3, 4, 5 };
        TexturingPropertyBlock = flip is null ? -1 : 3 + materialBlocks.Length;
        FlipControllerBlock = flip is null ? -1 : TexturingPropertyBlock + 1;
        var interpolatorBlock = FlipControllerBlock + 1;
        var floatDataBlock = FlipControllerBlock + 2;
        var firstSourceBlock = FlipControllerBlock + 3;
        FramePaths = flip is null
            ? []
            : Enumerable.Range(0, flip.Sources).Select(static i => $@"Textures\Fire\TestFlame{i:D2}.dds").ToArray();
        var propertyBlocks = flip is null ? materialBlocks : [.. materialBlocks, TexturingPropertyBlock];

        AddBlock("NiBillboardNode", () =>
        {
            WriteObjectHeader();
            WriteAvObject(rootTranslation, rootScale, rootTurnedAboutX);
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
            WriteAvObject(Vector3.Zero, 1f, false);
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

        if (flip is not null)
        {
            AddBlock("NiTexturingProperty", () =>
            {
                WriteObjectHeader(FlipControllerBlock);
                writer.Write(2u); // apply mode: APPLY_MODULATE (u32 until 20.1.0.1)
                writer.Write(7u); // texture count
                writer.Write((byte)1); // has base texture
                writer.Write(firstSourceBlock); // base map source: the flip's source 0, as in retail
                writer.Write(3u); // clamp mode WRAP_S_WRAP_T (until 20.0.0.5)
                writer.Write(2u); // filter mode trilinear (until 20.0.0.5)
                writer.Write(0u); // UV set (until 20.0.0.5)
                writer.Write((byte)0); // has texture transform
                for (var i = 0; i < 6; i++)
                {
                    writer.Write((byte)0); // dark, detail, gloss, glow, bump (count > 5), decal 0 (count > 6)
                }

                writer.Write(0u); // num shader textures
            });
            AddBlock("NiFlipController", () =>
            {
                writer.Write(-1); // next controller
                writer.Write(flip.Flags);
                writer.Write(1f); // frequency
                writer.Write(0f); // phase
                writer.Write(0f); // start time
                writer.Write(flip.Stop); // stop time
                writer.Write(TexturingPropertyBlock); // target
                if (flip.ManagerControlled is { } managerControlled)
                {
                    writer.Write(managerControlled); // Manager Controlled bool (10.1.0.104 through 10.1.0.108)
                }

                writer.Write(interpolatorBlock); // interpolator (since 10.1.0.104)
                writer.Write(flip.TextureSlot);
                writer.Write((uint)flip.Sources);
                for (var i = 0; i < flip.Sources; i++)
                {
                    writer.Write(firstSourceBlock + i);
                }
            });
            AddBlock("NiFloatInterpolator", () =>
            {
                writer.Write(0f); // stored value
                writer.Write(floatDataBlock);
            });
            AddBlock("NiFloatData", () =>
            {
                writer.Write((uint)(flip.Sources + 1)); // num keys: n + 1, the last repeating frame n - 1
                writer.Write(flip.KeyType);
                for (var i = 0; i <= flip.Sources; i++)
                {
                    writer.Write(flip.Stop * i / flip.Sources);
                    writer.Write((float)Math.Min(i, flip.Sources - 1));
                    if (flip.KeyType == 2)
                    {
                        writer.Write(0f); // quadratic forward tangent
                        writer.Write(0f); // quadratic backward tangent
                    }
                }
            });
            for (var i = 0; i < flip.Sources; i++)
            {
                var path = FramePaths[i];
                AddBlock("NiSourceTexture", () =>
                {
                    WriteObjectHeader();
                    writer.Write((byte)1); // use external
                    writer.Write((uint)path.Length);
                    writer.Write(Encoding.ASCII.GetBytes(path));
                    writer.Write(-1); // unknown link (since 10.1.0.0)
                    writer.Write(6u); // pixel layout: default
                    writer.Write(1u); // use mipmaps: default
                    writer.Write(3u); // alpha format: default
                    writer.Write((byte)1); // is static
                    writer.Write((byte)1); // direct render (since 10.1.0.103)
                });
            }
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

        void WriteObjectHeader(int controller = -1)
        {
            writer.Write(0u); // name: inline SizedString of length 0
            writer.Write(0u); // extra data list count
            writer.Write(controller);
        }

        void WriteAvObject(Vector3 translation, float scale, bool turnedAboutX)
        {
            writer.Write((ushort)0x000E); // flags: visible
            WriteVector(translation);
            // Rotation rows; turned: rows [1,0,0] [0,0,-1] [0,1,0], forgeopen01 FlameNode07's rotation.
            WriteVector(Vector3.UnitX);
            WriteVector(turnedAboutX ? -Vector3.UnitZ : Vector3.UnitY);
            WriteVector(turnedAboutX ? Vector3.UnitY : Vector3.UnitZ);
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

    /// <summary>The NiTexturingProperty block, or -1 without a flip.</summary>
    internal int TexturingPropertyBlock { get; }

    /// <summary>The NiFlipController block, or -1 without a flip.</summary>
    internal int FlipControllerBlock { get; }

    /// <summary>The flip's source file names in source order (empty without a flip).</summary>
    internal string[] FramePaths { get; }
}

/// <summary>The optional NiFlipController of <see cref="Tes4FlameCardTestData" />.</summary>
/// <param name="TextureSlot">The stored Texture Slot (0 = base map).</param>
/// <param name="Flags">The stored NiTimeController flags (0x8 = active, loop, as every retail flame flip).</param>
/// <param name="Sources">Num Sources.</param>
/// <param name="Stop">The stop time; keys are spaced Stop / Sources.</param>
/// <param name="KeyType">The NiFloatData key type (5 = STEP / CONST_KEY, 1 = LINEAR, 2 = QUADRATIC).</param>
/// <param name="ManagerControlled">
///     The Manager Controlled byte to store before the interpolator (the 10.1.0.104 to 10.1.0.108 layout), or null for
///     the 20.0.0.4 layout (the default, which writes the same bytes as before).
/// </param>
internal sealed record Tes4FlameCardFlip(
    uint TextureSlot = 0,
    ushort Flags = 0x8,
    int Sources = 3,
    float Stop = 0.3f,
    uint KeyType = 5,
    byte? ManagerControlled = null);
