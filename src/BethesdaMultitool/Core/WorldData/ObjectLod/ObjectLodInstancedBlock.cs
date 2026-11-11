using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Modeling.Nif;

namespace BethesdaMultitool.Core.WorldData.ObjectLod;

/// <summary>
///     One decoded object LOD block (rule R3). A block above the grid's minimum level holds exactly one
///     BSDistantObjectInstancedNode, "InstancedShapes", whose translation is the block center (claims B1 and B2: 590 L8,
///     164 L16 and 48 L32 blocks, 802 of 802); a minimum-level (L4) block holds merged BSSubIndexTriShape geometry only
///     and reads as <see cref="IsMergedOnly" />. The node decodes strictly from nif.xml 18753-18783 on its
///     BSMultiBoundNode base and must consume its Block Size (claim B3, 802 of 802). Every value is kept as stored: each
///     instance's resource ID, its Unknown Data rows and its transforms as 16 raw floats in FILE order (never by nif.xml's
///     Matrix44 element names, which are column-major: design review F13), and the three texture arrays.
/// </summary>
internal sealed class ObjectLodInstancedBlock
{
    /// <summary>The instanced node's block type.</summary>
    public const string InstancedNodeType = "BSDistantObjectInstancedNode";

    /// <summary>The instanced node's name in every retail block.</summary>
    public const string InstancedNodeName = "InstancedShapes";

    /// <summary>Floats in one stored transform (a Matrix44).</summary>
    public const int FloatsPerTransform = 16;

    private ObjectLodInstancedBlock(ObjectLodBlockKey key, bool isMergedOnly, Vector3 nodeTranslation,
        IReadOnlyList<ObjectLodInstance> instances, IReadOnlyList<ObjectLodTextureArray> textureArrays,
        IReadOnlyList<string> warnings)
    {
        Key = key;
        IsMergedOnly = isMergedOnly;
        NodeTranslation = nodeTranslation;
        Instances = instances;
        TextureArrays = textureArrays;
        Warnings = warnings;
        var bytes = 256L;
        foreach (var instance in instances)
        {
            bytes += 96 + instance.RawTransforms.Length * sizeof(float) + instance.UnknownData.Count * 32L;
        }

        foreach (var array in textureArrays)
        {
            foreach (var layer in array.SubArrays)
            {
                foreach (var path in layer)
                {
                    bytes += 40 + path.Length * 2L;
                }
            }
        }

        EstimatedBytes = bytes;
    }

    /// <summary>The block's key.</summary>
    public ObjectLodBlockKey Key { get; }

    /// <summary>True for a block with no instanced node at the grid's minimum level (merged geometry only).</summary>
    public bool IsMergedOnly { get; }

    /// <summary>The instanced node's NiAVObject translation, used as stored (the zero vector for a merged block).</summary>
    public Vector3 NodeTranslation { get; }

    /// <summary>The instances in stored order (empty for a merged block).</summary>
    public IReadOnlyList<ObjectLodInstance> Instances { get; }

    /// <summary>The node's three texture arrays as stored (NotAlphaTested, AlphaTested, Translucent in retail).</summary>
    public IReadOnlyList<ObjectLodTextureArray> TextureArrays { get; }

    /// <summary>
    ///     Differences from claim B2's node facts, each naming the stored value: the node name, its rotation (identity),
    ///     scale (1), cull mode (1), child count (0), extra data count (1) and translation (the block center), the root
    ///     (the only footer root, identity, named <c>DistantLOD_&lt;x&gt;_&lt;y&gt;_DIM_&lt;L&gt;</c>, a parent of the
    ///     node), and nonzero m3, m7 or m11. None refuses the block. Retail: none on 802 of 802.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>The total stored transforms.</summary>
    public int TransformCount
    {
        get
        {
            var count = 0;
            foreach (var instance in Instances)
            {
                count += instance.TransformCount;
            }

            return count;
        }
    }

    /// <summary>An estimate of the managed bytes the decoded block holds.</summary>
    public long EstimatedBytes { get; }

    /// <summary>Reads one block file.</summary>
    /// <param name="bto">The whole <c>.bto</c>.</param>
    /// <param name="key">The block's key.</param>
    /// <param name="settings">The world's grid (its minimum level decides whether a block may be merged only).</param>
    /// <param name="cellSize">The world's cell size, for the center check (4096 in Fallout 76).</param>
    /// <param name="block">The block when it reads.</param>
    /// <param name="refusal">Why it does not.</param>
    /// <returns>True when the block reads.</returns>
    public static bool TryRead(byte[] bto, ObjectLodBlockKey key, ObjectLodSettings settings, float cellSize,
        [NotNullWhen(true)] out ObjectLodInstancedBlock? block, [NotNullWhen(false)] out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(bto);
        block = null;
        var info = NifParser.Parse(bto);
        if (info is null)
        {
            refusal = "the NIF header does not read";
            return false;
        }

        if (!NifModelProbe.IsFallout76Key(info.BinaryVersion, info.UserVersion, info.BsVersion, info.IsBigEndian))
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"the NIF key 0x{info.BinaryVersion:X8} / {info.UserVersion} / {info.BsVersion} is not Fallout 76's 20.2.0.7 / 12 / 155");
            return false;
        }

        try
        {
            var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), info, bto);
            var footer = decoder.ValidateLayout();
            return TryReadDecoded(info, footer, index => decoder.Decode(index, NifDecodeMode.Strict), key,
                settings.MinLevel, cellSize, out block, out refusal);
        }
        catch (Exception exception) when (exception is NifDecodeException or InvalidDataException or
                                              NotSupportedException or KeyNotFoundException or InvalidCastException)
        {
            refusal = exception.Message;
            return false;
        }
    }

    /// <summary>
    ///     Reads the same instance payload from the model reader's already decoded blocks. This does not decode a
    ///     second copy or infer a world grid; the minimum level and cell size are used only for consistency warnings.
    /// </summary>
    /// <param name="state">The complete, strictly decoded NIF model state.</param>
    /// <param name="key">The block key parsed from its source name.</param>
    /// <param name="minimumLevel">The minimum level used for the merged-only distinction.</param>
    /// <param name="cellSize">The source game's cell size, used for the center warning.</param>
    /// <param name="block">The decoded payload on success.</param>
    /// <param name="refusal">The reason the payload cannot be used.</param>
    /// <returns>True when the complete payload reads.</returns>
    internal static bool TryReadDecoded(NifModelReadState state, ObjectLodBlockKey key, int minimumLevel,
        float cellSize, [NotNullWhen(true)] out ObjectLodInstancedBlock? block,
        [NotNullWhen(false)] out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(state);
        return TryReadDecoded(state.Info, state.Footer, index => state.Blocks[index], key, minimumLevel,
            cellSize, out block, out refusal);
    }

    private static bool TryReadDecoded(NifInfo info, NifFooter footer, Func<int, NifDecodedBlock> readBlock,
        ObjectLodBlockKey key, int minimumLevel, float cellSize,
        [NotNullWhen(true)] out ObjectLodInstancedBlock? block, [NotNullWhen(false)] out string? refusal)
    {
        block = null;
        var instanced = new List<int>();
        for (var i = 0; i < info.Blocks.Count; i++)
        {
            if (string.Equals(info.Blocks[i].TypeName, InstancedNodeType, StringComparison.Ordinal))
            {
                instanced.Add(i);
            }
        }

        try
        {
            if (instanced.Count == 0)
            {
                if (key.Level != minimumLevel)
                {
                    refusal = string.Create(CultureInfo.InvariantCulture,
                        $"a level {key.Level} block above the minimum level {minimumLevel} holds no {InstancedNodeType}");
                    return false;
                }

                block = new ObjectLodInstancedBlock(key, true, Vector3.Zero, [], [], []);
                refusal = null;
                return true;
            }

            if (instanced.Count > 1)
            {
                refusal = string.Create(CultureInfo.InvariantCulture,
                    $"the block holds {instanced.Count} {InstancedNodeType} blocks, not one");
                return false;
            }

            var warnings = new List<string>();
            if (key.Level == minimumLevel)
            {
                warnings.Add(string.Create(CultureInfo.InvariantCulture,
                    $"a minimum-level block holds an {InstancedNodeType}"));
            }

            var node = readBlock(instanced[0]);
            if (!node.IsComplete)
            {
                refusal = string.Create(CultureInfo.InvariantCulture,
                    $"the {InstancedNodeType} consumed {node.ConsumedBytes} of its {node.Size} bytes");
                return false;
            }

            var translation = ReadVector3(node.Root, "Translation");
            CheckNode(node.Root, key, cellSize, translation, warnings);
            CheckRoot(readBlock, footer, instanced[0], key, warnings);
            var instances = ReadInstances(node.Root, warnings);
            var arrays = ReadTextureArrays(node.Root);
            block = new ObjectLodInstancedBlock(key, false, translation, instances, arrays, warnings);
            refusal = null;
            return true;
        }
        catch (Exception exception) when (exception is NifDecodeException or InvalidDataException or
                                              NotSupportedException or KeyNotFoundException or InvalidCastException)
        {
            refusal = exception.Message;
            return false;
        }
    }

    private static List<ObjectLodInstance> ReadInstances(NifStructValue node, List<string> warnings)
    {
        var items = node.Get<NifArrayValue>("Instances").Items;
        var instances = new List<ObjectLodInstance>(items.Count);
        foreach (var item in items)
        {
            var instance = (NifStructValue)item;
            var resource = instance.Get<NifStructValue>("Resource ID");
            var id = new ObjectLodResourceId(ReadUInt32(resource, "File Hash"), ReadExtension(resource),
                ReadUInt32(resource, "Directory Hash"));
            var unknown = new List<ObjectLodUnknownData>();
            foreach (var row in ItemsOrEmpty(instance, "Unknown Data"))
            {
                var data = (NifStructValue)row;
                unknown.Add(new ObjectLodUnknownData(data.Get<NifIntegerValue>("Unknown 1").RawBits,
                    (uint)data.Get<NifIntegerValue>("Unknown 2").RawBits));
            }

            var transforms = ItemsOrEmpty(instance, "Transforms");
            var raw = new float[transforms.Count * FloatsPerTransform];
            for (var t = 0; t < transforms.Count; t++)
            {
                var fields = ((NifStructValue)transforms[t]).Fields;
                if (fields.Count != FloatsPerTransform)
                {
                    throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                        $"transform {t} of instance {instances.Count} decoded {fields.Count} floats, not 16"));
                }

                for (var f = 0; f < FloatsPerTransform; f++)
                {
                    raw[t * FloatsPerTransform + f] = ((NifFloatValue)fields[f].Value).Value;
                }

                if (raw[t * FloatsPerTransform + 3] != 0f || raw[t * FloatsPerTransform + 7] != 0f ||
                    raw[t * FloatsPerTransform + 11] != 0f)
                {
                    warnings.Add(string.Create(CultureInfo.InvariantCulture,
                        $"instance {instances.Count} transform {t}: m3, m7, m11 = ({raw[t * 16 + 3]:R}, {raw[t * 16 + 7]:R}, {raw[t * 16 + 11]:R}), not 0"));
                }
            }

            instances.Add(new ObjectLodInstance(id, unknown, raw));
        }

        return instances;
    }

    private static List<ObjectLodTextureArray> ReadTextureArrays(NifStructValue node)
    {
        var arrays = new List<ObjectLodTextureArray>();
        foreach (var item in ItemsOrEmpty(node, "Texture Arrays"))
        {
            var set = (NifStructValue)item;
            var layers = new List<IReadOnlyList<string>>();
            foreach (var sub in ItemsOrEmpty(set, "Texture Arrays"))
            {
                var paths = new List<string>();
                foreach (var text in ItemsOrEmpty((NifStructValue)sub, "Texture Array"))
                {
                    paths.Add(((NifSizedStringValue)text).Text);
                }

                layers.Add(paths);
            }

            arrays.Add(new ObjectLodTextureArray((byte)set.Get<NifIntegerValue>("Unknown Byte").RawBits, layers));
        }

        return arrays;
    }

    private static void CheckNode(NifStructValue node, ObjectLodBlockKey key, float cellSize, Vector3 translation,
        List<string> warnings)
    {
        var name = NameOf(node);
        if (!string.Equals(name, InstancedNodeName, StringComparison.Ordinal))
        {
            warnings.Add("the instanced node is named \"" + name + "\", not \"" + InstancedNodeName + "\"");
        }

        var center = key.Center(cellSize);
        if (translation != new Vector3(center.X, center.Y, 0f))
        {
            warnings.Add(string.Create(CultureInfo.InvariantCulture,
                $"the instanced node's translation ({translation.X:R}, {translation.Y:R}, {translation.Z:R}) is not the block center ({center.X:R}, {center.Y:R}, 0)"));
        }

        CheckTransform(node, "the instanced node", warnings);
        if (node.Get<NifIntegerValue>("Culling Mode").Value != 1)
        {
            warnings.Add(string.Create(CultureInfo.InvariantCulture,
                $"the instanced node's cull mode is {node.Get<NifIntegerValue>("Culling Mode").Value}, not 1"));
        }

        var children = ItemsOrEmpty(node, "Children").Count;
        if (children != 0)
        {
            warnings.Add(string.Create(CultureInfo.InvariantCulture, $"the instanced node has {children} children, not 0"));
        }

        var extra = ItemsOrEmpty(node, "Extra Data List").Count;
        if (extra != 1)
        {
            warnings.Add(string.Create(CultureInfo.InvariantCulture, $"the instanced node has {extra} extra data, not 1"));
        }
    }

    private static void CheckRoot(Func<int, NifDecodedBlock> readBlock, NifFooter footer, int nodeIndex, ObjectLodBlockKey key,
        List<string> warnings)
    {
        if (footer.Roots.Count != 1)
        {
            warnings.Add(string.Create(CultureInfo.InvariantCulture, $"the footer names {footer.Roots.Count} roots, not 1"));
            return;
        }

        var root = readBlock(footer.Roots[0]).Root;
        var expected = string.Create(CultureInfo.InvariantCulture, $"DistantLOD_{key.X}_{key.Y}_DIM_{key.Level}");
        var name = NameOf(root);
        if (!string.Equals(name, expected, StringComparison.Ordinal))
        {
            warnings.Add("the root is named \"" + name + "\", not \"" + expected + "\"");
        }

        if (!root.TryGet("Translation", out _))
        {
            warnings.Add("the root is not a scene node");
            return;
        }

        if (ReadVector3(root, "Translation") != Vector3.Zero)
        {
            warnings.Add("the root's translation is not zero");
        }

        CheckTransform(root, "the root", warnings);
        var isParent = false;
        foreach (var child in ItemsOrEmpty(root, "Children"))
        {
            isParent |= child is NifRefValue reference && reference.Index == nodeIndex;
        }

        if (!isParent)
        {
            warnings.Add("the instanced node is not a child of the root");
        }
    }

    private static void CheckTransform(NifStructValue node, string what, List<string> warnings)
    {
        var rotation = node.Get<NifStructValue>("Rotation").Fields;
        float[] identity = [1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f];
        for (var i = 0; i < identity.Length; i++)
        {
            if (i >= rotation.Count || ((NifFloatValue)rotation[i].Value).Value != identity[i])
            {
                warnings.Add(what + "'s rotation is not the identity");
                break;
            }
        }

        var scale = node.Get<NifFloatValue>("Scale").Value;
        if (scale != 1f)
        {
            warnings.Add(string.Create(CultureInfo.InvariantCulture, $"{what}'s scale is {scale:R}, not 1"));
        }
    }

    private static string NameOf(NifStructValue node)
    {
        return node.TryGet("Name", out var value)
            ? value switch
            {
                NifStringValue text => text.Text ?? string.Empty,
                NifSizedStringValue inline => inline.Text,
                _ => string.Empty
            }
            : string.Empty;
    }

    private static Vector3 ReadVector3(NifStructValue node, string field)
    {
        var vector = node.Get<NifStructValue>(field);
        return new Vector3(vector.Get<NifFloatValue>("x").Value, vector.Get<NifFloatValue>("y").Value,
            vector.Get<NifFloatValue>("z").Value);
    }

    private static uint ReadUInt32(NifStructValue value, string field)
    {
        return (uint)value.Get<NifIntegerValue>(field).RawBits;
    }

    private static uint ReadExtension(NifStructValue resource)
    {
        Span<byte> bytes = stackalloc byte[4];
        switch (resource.Get("Extension"))
        {
            case NifByteArrayValue array when array.Count == 4:
                array.Bytes.Span.CopyTo(bytes);
                break;
            case NifArrayValue list when list.Count == 4:
                for (var i = 0; i < 4; i++)
                {
                    bytes[i] = (byte)((NifIntegerValue)list.Items[i]).RawBits;
                }

                break;
            default:
                throw new InvalidDataException("the resource ID's Extension did not decode as four bytes");
        }

        return BinaryPrimitives.ReadUInt32LittleEndian(bytes);
    }

    private static IReadOnlyList<NifValue> ItemsOrEmpty(NifStructValue value, string field)
    {
        return value.TryGet(field, out var found) && found is NifArrayValue array ? array.Items : [];
    }
}

/// <summary>One stored instance: one mesh, named by its resource ID, drawn at each of its transforms.</summary>
/// <param name="ResourceId">The BSResourceID as stored.</param>
/// <param name="UnknownData">
///     The Unknown Data rows as stored. Claim D2 (Measured, packing only): the uint is (layer &lt;&lt; 16) | slot into the
///     node's texture arrays; which picture it binds is Open (O-3).
/// </param>
/// <param name="RawTransforms">The transforms, 16 floats each in file order (m15 is the REFR scale, claim C4).</param>
internal sealed record ObjectLodInstance(
    ObjectLodResourceId ResourceId,
    IReadOnlyList<ObjectLodUnknownData> UnknownData,
    float[] RawTransforms)
{
    /// <summary>The number of transforms.</summary>
    public int TransformCount => RawTransforms.Length / ObjectLodInstancedBlock.FloatsPerTransform;

    /// <summary>One transform's 16 raw floats.</summary>
    /// <param name="index">The transform index.</param>
    /// <returns>The floats in file order.</returns>
    public ReadOnlySpan<float> Transform(int index)
    {
        return RawTransforms.AsSpan(index * ObjectLodInstancedBlock.FloatsPerTransform,
            ObjectLodInstancedBlock.FloatsPerTransform);
    }
}

/// <summary>One BSDistantObjectUnknown row (nif.xml 18759-18762), as stored.</summary>
/// <param name="Unknown1">The uint64 (its low 32 bits are 0 on all 21,887 retail rows; meaning Open).</param>
/// <param name="Unknown2">The uint ((layer &lt;&lt; 16) | slot by claim D2's packing).</param>
internal readonly record struct ObjectLodUnknownData(ulong Unknown1, uint Unknown2);

/// <summary>One BSShaderTextureArray (nif.xml 18771-18775), as stored.</summary>
/// <param name="UnknownByte">The Unknown Byte (1 on all retail arrays).</param>
/// <param name="SubArrays">The BSTextureArray paths in stored order (15 in retail, of which 0, 1, 9 and 10 are filled).</param>
internal sealed record ObjectLodTextureArray(byte UnknownByte, IReadOnlyList<IReadOnlyList<string>> SubArrays);
