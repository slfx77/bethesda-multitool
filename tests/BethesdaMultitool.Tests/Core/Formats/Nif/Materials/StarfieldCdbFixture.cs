using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Materials;

/// <summary>
///     A compiled-database builder: 21-byte ObjectInfo records, a ComponentInfo table and one payload chunk per
///     component in table order (the database pairs them positionally). Canonical type roots under
///     <c>materials\layered\root</c>, then roots, layers, layer materials, texture sets, UV streams and blenders, with
///     every component in packed OBJT or indexed DIFF form.
/// </summary>
/// <remarks>
///     Moved unchanged in behavior from StarfieldLayerStackDatabaseTests' private <c>CdbFixture</c> (SF-LAYERS Part B
///     test 47) so other test classes can write a <c>materials\materialsbeta.cdb</c> with <see cref="Build" />. Part B
///     adds only what its tests need and nothing that changes the bytes of a database built without it: the
///     <see cref="TextureSets" /> map, the optional color and normal paths of <see cref="AddLayer" />, reflection
///     classes (<see cref="AddClass" />), class names the static list does not hold (appended to the string table after
///     it), and components that emit their own payload and the nested chunks that follow them
///     (<see cref="Component.Emit" />).
/// </remarks>
internal sealed class StarfieldCdbFixture
{
    internal const uint LayeredMaterialsRoot = 1;
    internal const uint LayersRoot = 2;
    internal const uint MaterialsRoot = 3;
    internal const uint TextureSetsRoot = 4;
    internal const uint BlendersRoot = 5;
    internal const uint UvStreamsRoot = 6;

    private static readonly string[] ClassNames =
    [
        "BSComponentDB2::DBFileIndex::ObjectInfo",
        "BSComponentDB2::DBFileIndex::ComponentInfo",
        "BSMaterial::LayerID",
        "BSMaterial::BlenderID",
        "BSMaterial::MaterialID",
        "BSMaterial::TextureSetID",
        "BSMaterial::UVStreamID",
        "BSMaterial::Channel",
        "BSMaterial::MRTextureFile",
        "BSMaterial::BlendModeComponent",
        "BSMaterial::MaterialParamFloat",
        "BSMaterial::ParamBool",
        "BSMaterial::BlendParamFloat",
        "BSMaterial::ColorChannelTypeComponent",
        "BSMaterial::MaterialOverrideColorTypeComponent"
    ];

    /// <summary>The reflection stream's built-in type references (0xFFFFFF01 + index), by name.</summary>
    private static readonly Dictionary<string, uint> BuiltInTypes = new(StringComparer.Ordinal)
    {
        ["None"] = BuiltIn(0),
        ["String"] = BuiltIn(1),
        ["List"] = BuiltIn(2),
        ["Map"] = BuiltIn(3),
        ["Ref"] = BuiltIn(4),
        ["Int8"] = BuiltIn(7),
        ["UInt8"] = BuiltIn(8),
        ["Int16"] = BuiltIn(9),
        ["UInt16"] = BuiltIn(10),
        ["Int32"] = BuiltIn(11),
        ["UInt32"] = BuiltIn(12),
        ["Int64"] = BuiltIn(13),
        ["UInt64"] = BuiltIn(14),
        ["Bool"] = BuiltIn(15),
        ["Float"] = BuiltIn(16),
        ["Double"] = BuiltIn(17)
    };

    private readonly List<(uint Id, uint Base, string? Path)> _objects = [];
    private readonly List<Component> _components = [];
    private readonly List<(string Name, ushort Flags, (string Name, string Type)[] Fields)> _classes = [];
    private uint _next = 100;

    internal StarfieldCdbFixture()
    {
        _objects.Add((LayeredMaterialsRoot, 0, @"materials\layered\root\layeredmaterials.mat"));
        _objects.Add((LayersRoot, 0, @"materials\layered\root\layers.mat"));
        _objects.Add((MaterialsRoot, 0, @"materials\layered\root\materials.mat"));
        _objects.Add((TextureSetsRoot, 0, @"materials\layered\root\texturesets.mat"));
        _objects.Add((BlendersRoot, 0, @"materials\layered\root\blenders.mat"));
        _objects.Add((UvStreamsRoot, 0, @"materials\layered\root\uvstreams.mat"));
    }

    /// <summary>(root, layer slot) to the layer object.</summary>
    internal Dictionary<(uint Root, int Slot), uint> Layers { get; } = [];

    /// <summary>(root, layer slot) to the layer's material object.</summary>
    internal Dictionary<(uint Root, int Slot), uint> Materials { get; } = [];

    /// <summary>(root, layer slot) to the layer material's texture set object.</summary>
    internal Dictionary<(uint Root, int Slot), uint> TextureSets { get; } = [];

    internal uint Object(uint baseId, string? path = null)
    {
        var id = _next++;
        _objects.Add((id, baseId, path));
        return id;
    }

    internal void Add(Component component)
    {
        _components.Add(component);
    }

    /// <summary>
    ///     A reflection class (a CLAS chunk) the database's controller and binding readers walk. Each field's type is a
    ///     class name or a built-in name (String, List, Map, Ref, Int8 .. UInt64, Bool, Float, Double); flags bit 2 (4)
    ///     marks a user class, read from the next USER or USRD chunk.
    /// </summary>
    internal void AddClass(string name, ushort flags, params (string Name, string Type)[] fields)
    {
        _classes.Add((name, flags, fields));
    }

    /// <summary>A file-backed root with layers 0 .. count - 1, each with a material and a texture set.</summary>
    internal uint AddRoot(string path, int layerCount)
    {
        var root = Object(LayeredMaterialsRoot, path);
        for (var slot = 0; slot < layerCount; slot++)
        {
            AddLayer(root, slot);
        }

        return root;
    }

    /// <summary>
    ///     One layer at <paramref name="slot" />: layer, material and texture set with color and normal paths (either
    ///     left out on request, so a test can give that slot a replacement or nothing).
    /// </summary>
    internal uint AddLayer(
        uint root,
        int slot,
        uint layerBase = LayersRoot,
        bool colorPath = true,
        bool normalPath = true)
    {
        var layer = Object(layerBase);
        var material = Object(MaterialsRoot);
        var textureSet = Object(TextureSetsRoot);
        Add(Id(root, (uint)slot, "BSMaterial::LayerID", layer));
        Add(Id(layer, 0, "BSMaterial::MaterialID", material));
        Add(Id(material, 0, "BSMaterial::TextureSetID", textureSet));
        if (colorPath)
        {
            Add(StringValue(textureSet, "BSMaterial::MRTextureFile", $@"Data\Textures\Test\l{slot}_color.dds"));
        }

        if (normalPath)
        {
            Add(StringValue(textureSet, "BSMaterial::MRTextureFile", $@"Data\Textures\Test\l{slot}_normal.dds", 1));
        }

        Layers[(root, slot)] = layer;
        Materials[(root, slot)] = material;
        TextureSets[(root, slot)] = textureSet;
        return layer;
    }

    /// <summary>A blender object under <paramref name="baseId" /> linked at BlenderID <paramref name="slot" />.</summary>
    internal uint AddBlender(uint root, int slot, uint baseId = BlendersRoot)
    {
        var blender = Object(baseId);
        Add(Id(root, (uint)slot, "BSMaterial::BlenderID", blender));
        return blender;
    }

    internal StarfieldMaterialDatabase Parse(bool diff)
    {
        return Assert.IsType<StarfieldMaterialDatabase>(StarfieldMaterialDatabase.Parse(Build(diff)));
    }

    /// <summary>The database's bytes, every component in packed OBJT form or, with <paramref name="diff" />, indexed DIFF form.</summary>
    internal byte[] Build(bool diff)
    {
        // The static class names come first, in their fixed order, so a database that needs no other name is byte
        // for byte the one the original fixture wrote; any other name is appended in first-use order.
        var names = new List<string>(ClassNames);
        var known = new HashSet<string>(ClassNames, StringComparer.Ordinal);

        void Need(string name)
        {
            if (!BuiltInTypes.ContainsKey(name) && known.Add(name))
            {
                names.Add(name);
            }
        }

        foreach (var (className, _, fields) in _classes)
        {
            Need(className);
            foreach (var (fieldName, fieldType) in fields)
            {
                Need(fieldName);
                Need(fieldType);
            }
        }

        foreach (var component in _components)
        {
            Need(component.ClassName);
            component.Emit?.Invoke(
                name =>
                {
                    Need(name);
                    return 0;
                },
                diff);
        }

        var offsets = new Dictionary<string, uint>(StringComparer.Ordinal);
        var strings = new List<byte>();
        foreach (var name in names)
        {
            offsets[name] = (uint)strings.Count;
            strings.AddRange(Encoding.ASCII.GetBytes(name));
            strings.Add(0);
        }

        uint TypeRef(string name)
        {
            return BuiltInTypes.TryGetValue(name, out var builtIn) ? builtIn : offsets[name];
        }

        var chunks = new List<byte[]>
        {
            Chunk("CLAS", Concat(U32(offsets["BSComponentDB2::DBFileIndex::ObjectInfo"]), U32(1), U16(0), U16(4)))
        };

        foreach (var (className, flags, fields) in _classes)
        {
            var body = new List<byte>();
            body.AddRange(U32(offsets[className]));
            body.AddRange(U32(1));
            body.AddRange(U16(flags));
            body.AddRange(U16((ushort)fields.Length));
            foreach (var (fieldName, fieldType) in fields)
            {
                body.AddRange(U32(offsets[fieldName]));
                body.AddRange(U32(TypeRef(fieldType)));
                body.AddRange(U16(0));
                body.AddRange(U16(0));
            }

            chunks.Add(Chunk("CLAS", [.. body]));
        }

        var objects = new List<byte>();
        objects.AddRange(U32(offsets["BSComponentDB2::DBFileIndex::ObjectInfo"]));
        objects.AddRange(U32((uint)_objects.Count));
        foreach (var (id, baseId, path) in _objects)
        {
            var resource = path is null ? default : StarfieldMaterialDatabase.ComputeResourceId(path);
            objects.AddRange(Concat(
                U32(resource.File), U32(resource.Ext), U32(resource.Dir), U32(id), U32(baseId), [1]));
        }

        chunks.Add(Chunk("LIST", [.. objects]));

        var table = new List<byte>();
        table.AddRange(U32(offsets["BSComponentDB2::DBFileIndex::ComponentInfo"]));
        table.AddRange(U32((uint)_components.Count));
        foreach (var component in _components)
        {
            table.AddRange(U32(component.Owner));
            table.AddRange(U32(component.Slot));
        }

        chunks.Add(Chunk("LIST", [.. table]));
        foreach (var component in _components)
        {
            if (component.Emit is { } emit)
            {
                var emitted = emit(TypeRef, diff);
                chunks.Add(Chunk(diff ? "DIFF" : "OBJT", Concat(U32(offsets[component.ClassName]), emitted.Payload)));
                chunks.AddRange(emitted.Trailing);
                continue;
            }

            chunks.Add(Chunk(diff ? "DIFF" : "OBJT", Concat(
                U32(offsets[component.ClassName]),
                diff ? component.Diff : component.Packed)));
        }

        var file = new List<byte>();
        file.AddRange(Encoding.ASCII.GetBytes("BETH"));
        file.AddRange(U32(8));
        file.AddRange(U32(4));
        file.AddRange(U32((uint)chunks.Count + 2));
        file.AddRange(Encoding.ASCII.GetBytes("STRT"));
        file.AddRange(U32((uint)strings.Count));
        file.AddRange(strings);
        foreach (var chunk in chunks)
        {
            file.AddRange(chunk);
        }

        return [.. file];
    }

    internal static Component Id(uint owner, uint slot, string className, uint value)
    {
        return new Component(owner, slot, className, U32(value), Concat(U16(0), U16(0), U32(value)));
    }

    internal static Component StringValue(uint owner, string className, string value, uint slot = 0)
    {
        return new Component(owner, slot, className, Str(value), Concat(U16(0), Str(value), U16(0xFFFF)));
    }

    /// <summary>A built-in type reference of the reflection stream: 0xFFFFFF01 + <paramref name="index" />.</summary>
    internal static uint BuiltIn(uint index)
    {
        return 0xFFFFFF01u + index;
    }

    internal static byte[] Chunk(string tag, byte[] body)
    {
        return Concat(Encoding.ASCII.GetBytes(tag), U32((uint)body.Length), body);
    }

    internal static byte[] Str(string value)
    {
        return Concat(U16((ushort)value.Length), Encoding.ASCII.GetBytes(value));
    }

    internal static byte[] F32(float value)
    {
        return BitConverter.GetBytes(value);
    }

    internal static byte[] U32(uint value)
    {
        return BitConverter.GetBytes(value);
    }

    internal static byte[] U16(ushort value)
    {
        return BitConverter.GetBytes(value);
    }

    internal static byte[] Concat(params byte[][] parts)
    {
        var result = new List<byte>();
        foreach (var part in parts)
        {
            result.AddRange(part);
        }

        return [.. result];
    }

    /// <summary>
    ///     One component: its owner, ComponentInfo slot, class, and its payload after the class reference in packed
    ///     (<c>Packed</c>) and indexed DIFF (<c>Diff</c>) form. A component with <c>Emit</c> writes its payload and the
    ///     whole chunks that follow it (USER, LIST, MAPC) itself, from the type resolver (a class name to its string
    ///     offset, a built-in name to its reference) and the form; <c>Packed</c> and <c>Diff</c> are then unused.
    /// </summary>
    internal readonly record struct Component(
        uint Owner,
        uint Slot,
        string ClassName,
        byte[] Packed,
        byte[] Diff,
        Func<Func<string, uint>, bool, EmittedComponent>? Emit = null);

    /// <summary>What a <see cref="Component.Emit" /> writes: the payload after the class reference and the chunks after it.</summary>
    internal readonly record struct EmittedComponent(byte[] Payload, IReadOnlyList<byte[]> Trailing);
}
