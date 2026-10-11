using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>
///     Independent fixtures for the lit scene tests (plan slice B10), written from the lighting doc's layouts and sharing
///     no code with the production rules: BSI textures whose HTBL follows the retail ramp (row r channel c =
///     floor(H_c x (r + 1) / 32), H = HICL &gt;&gt; 1), the expected PLTE of a row, a PNG chunk walker, and a mesh whose
///     planes carry chosen light bytes.
/// </summary>
/// <remarks>
///     <para>
///         <c>lamp.3D</c> (the Battlespire 10-byte plane header), six points in the y = 0 plane and five triangles, all
///         with the authored normal (0, -256, 0): plane 0 <c>wall</c> byte 0, plane 1 <c>wall</c> byte 63, plane 2
///         <c>wall</c> byte 0, plane 3 <c>metl</c> byte 0, plane 4 the solid key 0xFFFF7FFE byte 6. Under A = 1,024 the
///         bytes give rows 2, 31, 2, 2 and 5, so the <c>wall</c> primitive splits into a row-2 part (planes 0 and 2) and a
///         row-31 part (plane 1).
///     </para>
///     <para>
///         <c>WALL.BSI</c> and <c>TORCH.BSI</c> carry an HTBL; <c>METL.BSI</c> carries none, so it draws through the ramp of
///         the texture loaded before it, <c>wall</c>. Each is a 2 x 2 image of the even texels 0, 2, 4 and 6.
///     </para>
/// </remarks>
internal static class Bs6SceneLightingFixtures
{
    /// <summary>The fixture level's ambient: L1's 1,024, row 2 at plane byte 0.</summary>
    public const int Ambient = 1024;

    /// <summary>The solid colour key of plane 4.</summary>
    public const uint SolidKey = 0xFFFF7FFE;

    /// <summary>The fixture's texels: four even indices.</summary>
    private static readonly byte[] Texels = [0, 2, 4, 6];

    /// <summary>WALL.BSI's colours: every channel above 15, so row 2 is not black.</summary>
    public static ushort WallColour(int k)
    {
        return Colour(k, 16);
    }

    /// <summary>METL.BSI's colours, another set, so an inherited ramp is told apart from its own.</summary>
    public static ushort MetalColour(int k)
    {
        return Colour(k, 3);
    }

    /// <summary>TORCH.BSI's colours.</summary>
    public static ushort TorchColour(int k)
    {
        return Colour(k, 9);
    }

    /// <summary>A BSI of the fixture texels with its own HICL and, when asked, the HTBL the retail rule builds from it.</summary>
    public static byte[] Bsi(Func<int, ushort> colour, bool withRamp)
    {
        var highColor = new byte[256];
        for (var k = 0; k < 128; k++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(highColor.AsSpan(k * 2), (ushort)(colour(k) << 1));
        }

        byte[]? ramp = null;
        if (withRamp)
        {
            ramp = new byte[8192];
            for (var row = 0; row < 32; row++)
            {
                for (var k = 0; k < 128; k++)
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(ramp.AsSpan((row * 128 + k) * 2), RampWord(colour(k), row));
                }
            }
        }

        var colorMap = Enumerable.Range(0, 768).Select(static n => (byte)(n % 64)).ToArray();
        return XnGineTestTextureBuilder.Bsi(false,
            new XnGineTestTextureBuilder.BsiImage(2, 2, [Texels], colorMap, highColor, ramp));
    }

    /// <summary>The PLTE GAME.EXE's row <paramref name="row" /> draws: slot t = row word t / 2, each channel widened.</summary>
    public static byte[] ExpectedPlte(Func<int, ushort> colour, int row)
    {
        var plte = new byte[768];
        for (var t = 0; t < 256; t++)
        {
            var word = RampWord(colour(t >> 1), row);
            plte[t * 3] = Widen((word >> 10) & 31);
            plte[t * 3 + 1] = Widen((word >> 5) & 31);
            plte[t * 3 + 2] = Widen(word & 31);
        }

        return plte;
    }

    /// <summary>The lamp mesh (see the type remarks).</summary>
    public static byte[] LampMesh()
    {
        var mesh = new XnGineTestMeshBuilder("v2.7", 10);
        mesh.AddPoint(0, 0, 0);
        mesh.AddPoint(256, 0, 0);
        mesh.AddPoint(0, 0, 256);
        mesh.AddPoint(256, 0, 256);
        mesh.AddPoint(512, 0, 0);
        mesh.AddPoint(512, 0, 256);
        var wall = XnGineTestTextureBuilder.BattlespireKey("wall");
        var metl = XnGineTestTextureBuilder.BattlespireKey("metl");
        (int, int, int) down = (0, -256, 0);
        mesh.AddPlane(wall, [(0, 0, 0), (1, 1024, 0), (2, 0, 1024)], down, 0);
        mesh.AddPlane(wall, [(1, 0, 0), (3, 1024, 0), (2, 0, 1024)], down, 63);
        mesh.AddPlane(wall, [(1, 0, 0), (4, 1024, 0), (3, 0, 1024)], down, 0);
        mesh.AddPlane(metl, [(4, 0, 0), (5, 1024, 0), (3, 0, 1024)], down, 0);
        mesh.AddPlane(SolidKey, [(0, 0, 0), (2, 1024, 0), (3, 0, 1024)], down, 6);
        return mesh.Build();
    }

    /// <summary>The fixture level: the lamp placed twice and one drawn torch flat.</summary>
    public static byte[] Level()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("lamp");
        builder.AddObject(1, 0, (0, 0, 0), (0, 0, 0))
            .AddObject(2, 0, (10, 0, 0), (0, 0, 0))
            .AddFlat(3, "torch", (5, -5, 5));
        return builder.Build();
    }

    /// <summary>
    ///     The fixture level with a point light: the lamp at (0, 0, 0) and at (100, 0, 0), one LITD at (0, -1, 0) with BRIT
    ///     4 and RADI 16 (I' 2,048, r 16, slope 8), which reaches the first lamp only (the second lies 100 units off, the
    ///     lamp's header radius is 0), and two torch flats, at (5, -5, 5) inside its radius (d^2 66) and at (100, -5, 5)
    ///     outside it.
    /// </summary>
    public static byte[] LevelWithLight()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("lamp");
        builder.AddObject(1, 0, (0, 0, 0), (0, 0, 0))
            .AddObject(2, 0, (100, 0, 0), (0, 0, 0))
            .AddLight(3, (0, -1, 0), 4, 16)
            .AddFlat(4, "torch", (5, -5, 5))
            .AddFlat(5, "torch", (100, -5, 5));
        return builder.Build();
    }

    /// <summary>The fixture's companions.</summary>
    public static Dictionary<string, byte[]> Companions()
    {
        return new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["lamp.3D"] = LampMesh(),
            ["WALL.BSI"] = Bsi(WallColour, true),
            ["METL.BSI"] = Bsi(MetalColour, false),
            ["TORCH.BSI"] = Bsi(TorchColour, true)
        };
    }

    /// <summary>Reads a level with in-memory companions, lit when a light is given, and validates the document.</summary>
    public static ModelDocument Read(byte[] level, IReadOnlyDictionary<string, byte[]> companions,
        BattlespireLevelLight? light, ModelReadPurpose purpose = ModelReadPurpose.Preview)
    {
        var source = new InMemoryAssetSource("lit-level");
        foreach (var pair in companions)
        {
            source.Add(pair.Key, pair.Value);
        }

        var item = new ModelSourceItem(source, source.Add("LEVEL.BS6", level));
        using var stream = new MemoryStream(level, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata, purpose: purpose);
            var reader = light is null
                ? new Bs6SceneModelReader(XnGineTextureCodec.Instance)
                : new Bs6SceneModelReader(XnGineTextureCodec.Instance, light);
            var document = reader.Read(item, context, TestContext.Current.CancellationToken).Document;
            SceneValidation.ValidateStructure(document, TestContext.Current.CancellationToken);
            return document;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>The PNG an image carries: a derived image's produced payload, else its standard payload, else its frame-0 payload.</summary>
    public static byte[] Png(SceneImage image)
    {
        var source = Assert.IsType<SceneImageSource>(image.Source);
        var payload = source.Origin == SceneImageOrigin.Derived
            ? source.Derivation?.Payload
            : source.StandardPayload?.Payload ?? source.Derivation?.Payload;
        return Assert.IsType<SceneImagePayload>(payload).CopyContent();
    }

    /// <summary>A PNG's chunks as (type, data), read from the specification's layout.</summary>
    public static List<(string Type, byte[] Data)> Chunks(byte[] png)
    {
        var chunks = new List<(string, byte[])>();
        var position = 8;
        while (position < png.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(position));
            chunks.Add((Encoding.ASCII.GetString(png, position + 4, 4), png.AsSpan(position + 8, length).ToArray()));
            position += 12 + length;
        }

        return chunks;
    }

    /// <summary>One chunk's data by type.</summary>
    public static byte[] Chunk(byte[] png, string type)
    {
        return Assert.Single(Chunks(png), chunk => chunk.Type == type).Data;
    }

    private static ushort Colour(int k, int floor)
    {
        return (ushort)((((k & 15) + floor) << 10) | ((((k * 5) & 15) + floor) << 5) | (((k / 3) & 15) + floor));
    }

    private static ushort RampWord(ushort colour, int row)
    {
        return (ushort)((Ramp((colour >> 10) & 31, row) << 10) | (Ramp((colour >> 5) & 31, row) << 5) |
                        Ramp(colour & 31, row));
    }

    private static int Ramp(int channel, int row)
    {
        return channel * (row + 1) / 32;
    }

    private static byte Widen(int value)
    {
        return (byte)((value << 3) | (value >> 2));
    }
}
