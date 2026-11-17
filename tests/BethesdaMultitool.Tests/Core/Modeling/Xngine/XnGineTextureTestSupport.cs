using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Redguard;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Media.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Xngine;

/// <summary>
///     Plumbing for the cut-1c slice-7 texture tests: read a record with companions beside it in one in-memory source (so
///     Shared's own sibling resolver serves them), with a spy codec, and read the results back independently of BMT's
///     encoder and palette code: the PNG's PLTE and indices straight from its chunks, the 6-bit and 5-bit bit replication,
///     the Battlespire HICL display palette, the sRGB transfer function.
/// </summary>
internal static class XnGineTextureTestSupport
{
    /// <summary>A four-point square in the XZ plane with one 4-corner plane per key, stored UVs (0,0) (1024,0) (1024,1024) (0,1024).</summary>
    public static byte[] Mesh(int planeHeaderLength, int headerPlus20, params uint[] keys)
    {
        var builder = new XnGineTestMeshBuilder("v2.7", planeHeaderLength) { HeaderPlus20 = headerPlus20, Radius = 362 };
        builder.AddPoint(0, 0, 0);
        builder.AddPoint(256, 0, 0);
        builder.AddPoint(256, 0, 256);
        builder.AddPoint(0, 0, 256);
        foreach (var key in keys)
        {
            builder.AddPlane(key, [(0, 0, 0), (1, 1024, 0), (2, 1024, 1024), (3, 0, 1024)]);
        }

        return builder.Build();
    }

    /// <summary>
    ///     <see cref="Mesh" />'s plane on a Daggerfall-sized square (8-byte headers, header +20 = 0): one 64-unit tile,
    ///     16384 native units a side, the scale ARCH3D stores a 64-texel tile at. On <see cref="Mesh" />'s 256-unit
    ///     square a corner step of 1024 stored units is 64 texels across one world unit, a gradient FALL.EXE's 32-bit
    ///     arithmetic wraps to 0 (<c>DaggerfallPlaneTextureRule</c>, DF-PLANE-UV), so a test that reads a TEXTURED key
    ///     as Daggerfall and needs non-zero UVs uses this square, whose gradients do not wrap and whose UVs are
    ///     <see cref="Mesh" />'s.
    /// </summary>
    public static byte[] DaggerfallTileMesh(params uint[] keys)
    {
        var builder = new XnGineTestMeshBuilder("v2.7", 8) { Radius = 23170 };
        builder.AddPoint(0, 0, 0);
        builder.AddPoint(16384, 0, 0);
        builder.AddPoint(16384, 0, 16384);
        builder.AddPoint(0, 0, 16384);
        foreach (var key in keys)
        {
            builder.AddPlane(key, [(0, 0, 0), (1, 1024, 0), (2, 1024, 1024), (3, 0, 1024)]);
        }

        return builder.Build();
    }

    /// <summary>
    ///     Reads <paramref name="record" /> at <paramref name="path" /> with every companion as a sibling in the same
    ///     in-memory source, through the reader's test constructor, and validates the document's structure.
    /// </summary>
    public static ModelReadResult Read(byte[] record, IReadOnlyDictionary<string, byte[]> companions,
        IReadOnlyDictionary<string, string>? options = null, ModelReadPurpose purpose = ModelReadPurpose.Conversion,
        IXnGineTextureCodec? codec = null, long allowance = ClassicModelCompanions.CompanionAllowanceBytes,
        string path = XnGineModelTestSupport.DefaultPath, ModelCompanionResolver? resolver = null)
    {
        var (item, _) = Item(record, companions, path);
        using var input = new MemoryStream(record, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata,
                options, resolver, purpose);
            var result = new XnGineModelReader(codec ?? XnGineTextureCodec.Instance, allowance).Read(item, context,
                CancellationToken.None);
            SceneValidation.ValidateStructure(result.Document);
            return result;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>Reads a <c>.3DC</c> stack the same way, through the <c>.3DC</c> reader's test constructor.</summary>
    public static ModelReadResult Read3Dc(byte[] stack, IReadOnlyDictionary<string, byte[]> companions,
        IXnGineTextureCodec codec, ModelReadPurpose purpose = ModelReadPurpose.Conversion)
    {
        var (item, _) = Item(stack, companions, "3dart/ACTOR.3DC");
        using var input = new MemoryStream(stack, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata,
                purpose: purpose);
            var result = new Redguard3DcModelReader(codec, ClassicModelCompanions.CompanionAllowanceBytes).Read(item, context,
                CancellationToken.None);
            SceneValidation.ValidateStructure(result.Document);
            return result;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>The PNG's PLTE bytes, read from its chunks.</summary>
    public static byte[] Plte(byte[] png)
    {
        return Chunk(png, "PLTE") ?? throw new InvalidDataException("The PNG has no PLTE.");
    }

    /// <summary>Whether the PNG carries a tRNS chunk.</summary>
    public static bool HasTransparency(byte[] png)
    {
        return Chunk(png, "tRNS") is not null;
    }

    /// <summary>The PNG's indices: IDAT inflated, each row's filter byte checked to be 0 and dropped.</summary>
    public static byte[] Indices(byte[] png)
    {
        var width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
        var height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
        Assert.Equal(8, png[24]);
        Assert.Equal(3, png[25]);
        using var inflated = new MemoryStream();
        using (var zlib = new ZLibStream(new MemoryStream(Chunk(png, "IDAT")!), CompressionMode.Decompress))
        {
            zlib.CopyTo(inflated);
        }

        var rows = inflated.ToArray();
        Assert.Equal((width + 1) * height, rows.Length);
        var indices = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            Assert.Equal(0, rows[y * (width + 1)]);
            rows.AsSpan(y * (width + 1) + 1, width).CopyTo(indices.AsSpan(y * width));
        }

        return indices;
    }

    /// <summary>A palette's entries as RGB triples, the bytes a PLTE of it must hold.</summary>
    public static byte[] Rgb(ScenePalette palette)
    {
        return palette.Entries.SelectMany(static e => new[] { e.R, e.G, e.B }).ToArray();
    }

    /// <summary>A 6-bit VGA component widened by bit replication, restated: (v &lt;&lt; 2) | (v &gt;&gt; 4).</summary>
    public static byte Expand6(byte value)
    {
        return (byte)((value << 2) | (value >> 4));
    }

    /// <summary>A 5-bit x555 channel widened by bit replication, restated: (v &lt;&lt; 3) | (v &gt;&gt; 2).</summary>
    public static byte Expand5(int value)
    {
        return (byte)((value << 3) | (value >> 2));
    }

    /// <summary>
    ///     The 768 RGB bytes a Battlespire HICL's display palette must hold, restated from the rule (not from BMT's code):
    ///     entry t is little-endian word t &gt;&gt; 1 shifted right one bit, red in bits 10-14, green 5-9, blue 0-4, each
    ///     channel <see cref="Expand5" />.
    /// </summary>
    public static byte[] HiclRgb(byte[] hicl)
    {
        Assert.Equal(256, hicl.Length);
        var rgb = new byte[768];
        for (var t = 0; t < 256; t++)
        {
            var word = (hicl[2 * (t >> 1)] | (hicl[2 * (t >> 1) + 1] << 8)) >> 1;
            rgb[t * 3] = Expand5((word >> 10) & 31);
            rgb[t * 3 + 1] = Expand5((word >> 5) & 31);
            rgb[t * 3 + 2] = Expand5(word & 31);
        }

        return rgb;
    }

    /// <summary>The sRGB transfer function removed from an 8-bit component, restated from IEC 61966-2-1.</summary>
    public static float Linear(byte value)
    {
        var c = value / 255.0;
        return (float)(c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4));
    }

    /// <summary>The document with every image's source replaced by <paramref name="replace" />.</summary>
    public static ModelDocument WithImageSources(ModelDocument document, Func<int, SceneImageSource, SceneImageSource> replace)
    {
        var images = document.Images.Select((image, index) =>
            new SceneImage(image.Name, replace(index, image.Source!), image.ExtrasJson)).ToList();
        return Rebuild(document, images, document.NativeStates);
    }

    /// <summary>The document with extra native rows.</summary>
    public static ModelDocument WithNativeStates(ModelDocument document, IEnumerable<SceneNativeState> extra)
    {
        return Rebuild(document, document.Images, document.NativeStates.Concat(extra).ToList());
    }

    /// <summary>A copy of an image source with another palette ordinal.</summary>
    public static SceneImageSource WithPalette(SceneImageSource source, int? paletteIndex)
    {
        return new SceneImageSource(source.Container, source.Descriptor, source.Original, source.Location,
            source.StandardPayload, source.DisplayTransforms, source.Derivation, source.Origin, source.MissingReason,
            paletteIndex);
    }

    /// <summary>The Shared GLB writer's planned fidelity rows (plan only, nothing written).</summary>
    public static async Task<IReadOnlyList<ModelFidelityRow>> GlbRowsAsync(ModelDocument document)
    {
        var writer = new ModelGlbWriter();
        var environment = await writer.PreflightAsync(new Dictionary<string, string>(),
            TestContext.Current.CancellationToken);
        return writer.Plan(document, environment, new ModelConvertOptions("glb"), TestContext.Current.CancellationToken)
            .Fidelity.Rows;
    }

    /// <summary>A codec that forwards to the production one and counts every call, for the D9 inspection spy.</summary>
    internal sealed class SpyCodec : IXnGineTextureCodec
    {
        public int TextureDecodes { get; private set; }

        public int BsiDecodes { get; private set; }

        public int Encodes { get; private set; }

        public int Calls => TextureDecodes + BsiDecodes + Encodes;

        public byte[] DecodeTextureRecordFrame0(ReadOnlySpan<byte> file, string name, int record, BethesdaGame game)
        {
            TextureDecodes++;
            return XnGineTextureCodec.Instance.DecodeTextureRecordFrame0(file, name, record, game);
        }

        public byte[] DecodeBsiImageFrame0(byte[] entry, string name, int image)
        {
            BsiDecodes++;
            return XnGineTextureCodec.Instance.DecodeBsiImageFrame0(entry, name, image);
        }

        public byte[] EncodeIndexedPng(int width, int height, ReadOnlySpan<byte> indices, ReadOnlySpan<byte> paletteRgb,
            ReadOnlySpan<byte> transparency)
        {
            Encodes++;
            return XnGineTextureCodec.Instance.EncodeIndexedPng(width, height, indices, paletteRgb, transparency);
        }
    }

    private static (ModelSourceItem Item, InMemoryAssetSource Source) Item(byte[] record,
        IReadOnlyDictionary<string, byte[]> companions, string path)
    {
        var source = new InMemoryAssetSource(XnGineModelTestSupport.SourceId);
        var folder = path.Contains('/', StringComparison.Ordinal) ? path[..(path.LastIndexOf('/') + 1)] : "";
        foreach (var (name, bytes) in companions)
        {
            source.Add(folder + name, bytes);
        }

        return (new ModelSourceItem(source, source.Add(path, record)), source);
    }

    private static ModelDocument Rebuild(ModelDocument document, IReadOnlyList<SceneImage> images,
        IReadOnlyList<SceneNativeState> nativeStates)
    {
        return new ModelDocument(document.SourceFormat, document.Name, document.Scenes, document.Nodes, document.Meshes,
            document.Materials, images, document.Samplers, document.Animations, document.DefaultSceneIndex,
            document.SourceIdentity, document.ExtrasJson, document.Skins, document.Diagnostics, document.Units,
            document.SourceBasis, nativeStates, document.LayerSets, document.Palettes)
        {
            SourceProvenance = document.SourceProvenance
        };
    }

    private static byte[]? Chunk(byte[] png, string type)
    {
        var offset = 8;
        while (offset + 8 <= png.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));
            if (Encoding.ASCII.GetString(png, offset + 4, 4) == type)
            {
                return png.AsSpan(offset + 8, length).ToArray();
            }

            offset += 12 + length;
        }

        return null;
    }
}
