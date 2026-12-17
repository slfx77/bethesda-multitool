using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Nif.Materials;

/// <summary>
///     Reader for Starfield's compiled material database (<c>materials\materialsbeta.cdb</c>), a
///     <c>BETH</c>/<c>BSComponentDB2</c> reflection stream.
///     <para>
///         Starfield has no per-file materials: both halves of rendering funnel through here. A mesh's
///         shader names a <c>.mat</c> path (the same "Name is a material path" route Fallout 76 uses
///         for <c>.bgsm</c>), and a landscape texture's <c>LTEX.BNAM</c> names one too. Neither can
///         resolve a single texture without this database.
///     </para>
///     <para>
///         The stream is self-describing: <c>TYPE</c> introduces <c>CLAS</c> chunks whose field lists
///         are what make the object payloads walkable at all. Chunks are length-prefixed, so this
///         reader decodes only the classes it needs and skips the rest wholesale — but it still
///         COUNTS every object chunk, because component payloads are paired with the component table
///         positionally rather than by any embedded key.
///     </para>
///     <para>
///         SF-LAYERS: <see cref="ResolveLayerStack" /> resolves a material's whole CE2 layer stack (every layer's
///         texture set, tint and UV stream, and every blender's authored components with presence); the shader's merge
///         of that stack is read in docs/formats/starfield-ce2-layered-shading-20261029.md and stated in
///         <see cref="StarfieldLayerMergeRules" />. The blender values it keeps as authored are interpreted by
///         StarfieldBlenderParameterMap (SF-E2a).
///     </para>
///     Derived from the MIT-licensed <c>libfo76utils</c> (<c>bsrefl</c>/<c>bsmatcdb</c>) vendored under
///     <c>Sample/Reference_Code/nifskope/lib/</c>.
/// </summary>
internal sealed partial class StarfieldMaterialDatabase
{
    private const uint ChunkBeth = 0x48544542; // 'BETH'
    private const uint ChunkStrt = 0x54525453;
    private const uint ChunkType = 0x45505954;
    private const uint ChunkClas = 0x53414C43;
    private const uint ChunkList = 0x5453494C;
    private const uint ChunkMapc = 0x4350414D;
    private const uint ChunkObjt = 0x544A424F;
    private const uint ChunkDiff = 0x46464944;

    private const uint SupportedVersion = 4;
    private const int HeaderSize = 24;

    /// <summary>Diffuse/albedo is texture slot 0; normal is slot 1 (confirmed against authored .mat JSON).</summary>
    private const int DiffuseSlot = 0;

    private const int NormalSlot = 1;

    /// <summary>CE2 texture-set slot 2 is the red-channel opacity map.</summary>
    private const int OpacitySlot = 2;

    /// <summary>CE2 scalar PBR maps occupy slots 3..5 and are sampled from their red channels.</summary>
    private const int RoughnessSlot = 3;

    private const int MetalnessSlot = 4;
    private const int AmbientOcclusionSlot = 5;

    /// <summary>A blender's own texture slot 0 is its mask (the slot a texture set uses for albedo).</summary>
    private const int BlenderMaskSlot = 0;

    /// <summary>
    ///     The default word of an unset component of a blender mask's enabled TextureReplacement: the Blenders root's
    ///     slot 0, (1, 1, 1, 1) (Starfield.exe 0x142539F80; SF-E3 (c)). This is the INHERIT reading of owner choice 5
    ///     (provisional): an unset mask component is white. Only the blender mask takes it; every texture-set slot keeps
    ///     the TextureSets root table (<see cref="DefaultTextureReplacementRgba" />), so slot 0 of a texture set stays
    ///     0xFF000000.
    /// </summary>
    internal const uint BlenderMaskReplacementDefaultRgba = 0xFFFFFFFFu;

    /// <summary>The LayerID slots the game's layer count tests, 0..4 (SF-E4).</summary>
    private const int CountedLayerSlots = 5;

    /// <summary>The BlenderID slots the game's blender count tests, 0..3 (SF-E4; B2).</summary>
    private const int CountedBlenderSlots = 4;

    /// <summary>The MaterialPropertyNode bindings that move a layer's or a mask's UV stream (B22).</summary>
    private static readonly string[] UvPropertyBindings = ["BlenderUVOffset", "BlenderUVScale", "UVOffset", "UVScale"];

    // CE2 derives every material object's runtime type from the file-backed root of its base chain.
    // The exact roots and type numbers are the switch in libfo76utils/material.cpp. Type 2 (blenders)
    // is read by ResolveLayerStack; its root object (dbID 3 in retail, materials\layered\root\blenders.mat)
    // owns none of the blender components (SF-LAYERS DM2), so an unauthored blender value has no
    // file-held default.
    private const uint LayeredRootDirectoryCrc = 0x1D95562F; // materials\layered\root
    private const uint MaterialExtension = 0x0074616D; // mat\0
    private const uint LayeredMaterialsRootFileCrc = 0x7EA3660C; // layeredmaterials (type 1)
    private const uint LayersRootFileCrc = 0x574A4CF3; // layers (type 3)
    private const uint MaterialsRootFileCrc = 0x7D1E021B; // materials (type 4)
    private const uint TextureSetsRootFileCrc = 0x06F52154; // texturesets (type 5)
    private const uint UvStreamsRootFileCrc = 0x4298BB09; // uvstreams
    private const uint BlendersRootFileCrc = 0x8EBE84FF; // blenders (type 2)

    private static readonly uint[] Crc32Table = BuildCrc32Table();

    /// <summary>Starfield.exe's BlendMode names (0x140225260..0x1402253B7) with their ordinals.</summary>
    private static readonly (string Name, StarfieldLayerBlendMode Mode)[] LayerBlendModeNames =
    [
        ("Height", StarfieldLayerBlendMode.Height),
        ("Linear", StarfieldLayerBlendMode.Linear),
        ("Additive", StarfieldLayerBlendMode.Additive),
        ("PositionContrast", StarfieldLayerBlendMode.PositionContrast),
        ("CharacterCombine", StarfieldLayerBlendMode.CharacterCombine),
        ("Skin", StarfieldLayerBlendMode.Skin)
    ];

    private readonly StarfieldTerrainSettings _terrainSettings = new();
    private readonly StarfieldDecalSettings _decalSettings = new();

    private readonly Dictionary<uint, StarfieldMaterialAlphaBlenderMode> _alphaBlenderModeByObject = [];
    private readonly Dictionary<uint, float> _alphaContrastByObject = [];
    private readonly Dictionary<uint, bool> _alphaHasOpacityByObject = [];
    private readonly Dictionary<uint, float> _alphaHeightBlendFactorByObject = [];
    private readonly Dictionary<uint, float> _alphaHeightBlendThresholdByObject = [];
    private readonly Dictionary<uint, float> _alphaPositionByObject = [];

    // AlphaSettings lives on the root CE2Material (object type 1), not on the layer material.
    // Keep every field separate: a DIFF component may override just one nested member and inherits
    // every other member independently from the base object.
    private readonly HashSet<uint> _alphaSettingsObjects = [];
    private readonly Dictionary<uint, int> _alphaSourceLayerByObject = [];
    private readonly Dictionary<uint, float> _alphaThresholdByObject = [];
    private readonly Dictionary<uint, bool> _alphaUsesDetailBlendMaskByObject = [];
    private readonly Dictionary<uint, bool> _alphaUsesDitheredTransparencyByObject = [];
    private readonly Dictionary<uint, bool> _alphaUsesVertexColorByObject = [];
    private readonly Dictionary<uint, uint> _alphaUvStreamByObject = [];
    private readonly Dictionary<uint, StarfieldMaterialColorChannel> _alphaVertexColorChannelByObject = [];

    /// <summary>dbID → the object it inherits from (shader-model templates like LayeredMaterials.mat).</summary>
    private readonly Dictionary<uint, uint> _baseByObject = [];

    /// <summary>
    ///     Objects reached through a <c>BSMaterial::BlenderID</c>. A blender's own texture is the MASK
    ///     that mixes two layers, and it sits at index 0 exactly like a texture set's albedo — so
    ///     without this set a generic descent happily returns a <c>_mask</c> as the albedo. That is a
    ///     single-channel image, which renders PURE RED when sampled as RGB.
    /// </summary>
    private readonly HashSet<uint> _blenderObjects = [];

    /// <summary>Material dbID → its blender objects by blender index.</summary>
    private readonly Dictionary<uint, Dictionary<int, uint>> _blendersByObject = [];

    /// <summary>
    ///     Blender dbID → its <c>BSMaterial::BlendModeComponent</c>, mapped by name to Starfield.exe's
    ///     <c>BSMaterial::BlendMode</c> ordinal (SF-LAYERS C7). Exclusive with
    ///     <see cref="_unknownBlendModeObjects" /> per object, so a nearer unknown name hides a base's mode.
    /// </summary>
    private readonly Dictionary<uint, StarfieldLayerBlendMode> _blendModeByObject = [];

    /// <summary>Objects whose BlendModeComponent names no BlendMode, or could not be read.</summary>
    private readonly HashSet<uint> _unknownBlendModeObjects = [];

    /// <summary>
    ///     (owner, slot) → <c>BSMaterial::MaterialParamFloat</c>, as authored. Not interpreted here: a blender's slots
    ///     are interpreted by StarfieldBlenderParameterMap (SF-E2a); a texture set's slot 0 is the layer's normal
    ///     intensity (<see cref="StarfieldStackLayer.NormalIntensity" />, SF-E2a row 15).
    /// </summary>
    private readonly Dictionary<(uint Owner, int Slot), float> _paramFloatByObjectSlot = [];

    /// <summary>
    ///     (owner, slot) → <c>BSMaterial::ParamBool</c> for EVERY slot, as authored (SF-LAYERS C8). Slot 0 keeps its
    ///     owner-typed meanings below (vertex tint on a layer material, two-sided on a root) unchanged.
    /// </summary>
    private readonly Dictionary<(uint Owner, int Slot), bool> _paramBoolByObjectSlot = [];

    /// <summary>
    ///     (owner, slot) of a <c>BSMaterial::MaterialParamFloat</c> that cannot be read. Exclusive with
    ///     <see cref="_paramFloatByObjectSlot" /> per (owner, slot), as <see cref="_unknownBlendModeObjects" /> is with
    ///     the modes: the later component of the same owner and slot wins. A malformed NEAREST component makes the slot
    ///     unresolved for every object that inherits it (never the base's value, never absent).
    /// </summary>
    private readonly HashSet<(uint Owner, int Slot)> _malformedParamFloatObjectSlots = [];

    /// <summary>
    ///     (owner, slot) of a <c>BSMaterial::ParamBool</c> that cannot be read, exclusive with
    ///     <see cref="_paramBoolByObjectSlot" /> per (owner, slot) like <see cref="_malformedParamFloatObjectSlots" />.
    ///     Slot 0's owner-typed side effects (<see cref="_malformedTwoSidedObjects" />) are kept apart from it.
    /// </summary>
    private readonly HashSet<(uint Owner, int Slot)> _malformedParamBoolObjectSlots = [];

    /// <summary>
    ///     Owner → the number of <c>BSMaterial::BlendParamFloat</c> / <c>BlendParamBool</c> components it holds:
    ///     counted, never interpreted (SF-LAYERS O-5; retail holds 18 BlendParamFloat and no BlendParamBool class).
    /// </summary>
    private readonly Dictionary<uint, int> _blendParamComponentsByObject = [];

    /// <summary>parent dbID → its child dbIDs, from the edge table.</summary>
    private readonly Dictionary<uint, List<uint>> _childrenByObject = [];

    /// <summary>Reflection class name → field count, needed for versioned component tails.</summary>
    private readonly Dictionary<string, ushort> _classFieldCounts = new(StringComparer.Ordinal);

    /// <summary>
    ///     Blender dbID → the vertex-colour channel its layer mask consumes. This does NOT mean
    ///     the base material uses vertex colour as an RGB tint; that is a separate ParamBool on the
    ///     layer-material object.
    /// </summary>
    private readonly Dictionary<uint, StarfieldMaterialColorChannel> _colorChannelByBlender = [];

    private readonly Dictionary<uint, StarfieldMaterialEffectBlendMode> _effectBlendModeByObject = [];
    private readonly Dictionary<uint, bool> _effectHasFrostingByObject = [];
    private readonly Dictionary<uint, bool> _effectIsGlassByObject = [];
    private readonly Dictionary<uint, float> _effectMaterialAlphaByObject = [];

    // Effect OpacityComponent defaults select layer 0 with no secondary layers.
    private readonly HashSet<uint> _effectOpacityObjects = [];
    private readonly Dictionary<uint, bool> _effectOpacitySecondLayerActiveByObject = [];
    private readonly Dictionary<uint, int> _effectOpacitySourceLayerByObject = [];
    private readonly Dictionary<uint, bool> _effectOpacityThirdLayerActiveByObject = [];

    // EffectSettings lives on the root CE2Material. Keep the fields used by the bounded glTF alpha
    // projection separate so a DIFF may replace one member while inheriting every other member.
    private readonly HashSet<uint> _effectSettingsObjects = [];
    private readonly Dictionary<uint, bool> _effectUsesVertexColorByObject = [];
    private readonly HashSet<uint> _layeredEdgeFalloffObjects = [];

    /// <summary>
    ///     Material dbID → its layer objects by layer index. A CE2 material is a STACK of layers, and
    ///     layer 0 is the base surface whose albedo the shape actually shows.
    /// </summary>
    private readonly Dictionary<uint, Dictionary<int, uint>> _layersByObject = [];

    private readonly HashSet<uint> _malformedAlphaSettingsObjects = [];
    private readonly HashSet<uint> _malformedEffectOpacityObjects = [];
    private readonly HashSet<uint> _malformedEffectSettingsObjects = [];

    private readonly HashSet<uint> _malformedMaterialGraphObjects = [];
    private readonly HashSet<uint> _malformedShaderModelObjects = [];
    private readonly HashSet<uint> _malformedShaderRouteObjects = [];
    private readonly HashSet<uint> _malformedTextureObjects = [];
    private readonly HashSet<uint> _malformedTwoSidedObjects = [];
    private readonly HashSet<uint> _malformedUvObjects = [];

    /// <summary>Layer dbID → the material object it uses.</summary>
    private readonly Dictionary<uint, uint> _materialByLayer = [];

    /// <summary>Layer-material dbID → authored material colour at its original XMFLOAT4 precision.</summary>
    private readonly Dictionary<uint, Vector4> _materialColorByObject = [];

    /// <summary>Layer-material dbID → Multiply/Lerp colour override mode.</summary>
    private readonly Dictionary<uint, StarfieldMaterialColorOverrideMode> _materialColorModeByObject = [];

    /// <summary>
    ///     Layer-material dbID → whether its texture sheet uses animated flipbook UVs. Static
    ///     opacity sampling must reject this path until the renderer carries the authored frame grid
    ///     and clock; otherwise the opacity and base-colour samples can address different frames.
    /// </summary>
    private readonly Dictionary<uint, bool> _materialIsFlipbookByObject = [];

    /// <summary>Objects reached through a layer's <c>BSMaterial::MaterialID</c> (object type 4).</summary>
    private readonly HashSet<uint> _materialObjects = [];

    /// <summary>
    ///     Layer-material dbID → whether mesh vertex colour is a surface tint. The identical
    ///     ParamBool slot on a root CE2Material means two-sided instead, so callers must resolve this
    ///     through layer[0]'s MaterialID rather than reading it from the file-backed root.
    /// </summary>
    private readonly Dictionary<uint, bool> _materialUsesVertexColorByObject = [];

    /// <summary>Resource ID (dir, file, ext CRCs) → dbID, for resolving a <c>.mat</c> path.</summary>
    private readonly Dictionary<(uint Dir, uint File, uint Ext), uint> _objectByResourceId = [];

    /// <summary>Every non-zero dbID declared by ObjectInfo, including synthetic material sub-objects.</summary>
    private readonly HashSet<uint> _objectIds = [];

    /// <summary>
    ///     dbID → wide-ObjectInfo parent resource. Retail writes this alongside the numeric base ID;
    ///     the reference reader consults it only when the numeric lookup fails and <c>hasData</c> is set.
    /// </summary>
    private readonly Dictionary<uint, (uint Dir, uint File, uint Ext)> _parentResourceIdByObject = [];

    /// <summary>
    ///     Texture-set dbID → per-slot flat colour standing in for an absent texture
    ///     (<c>BSMaterial::TextureReplacement</c>). Enabled replacements are how a material declares
    ///     "this slot is a solid colour, not an image" — plain plastic, painted metal, and so on.
    /// </summary>
    private readonly Dictionary<uint, Dictionary<int, TextureReplacementOverride>> _replacementsByObject = [];

    /// <summary>dbID → file-backed resource ID, when ObjectInfo gives the object one.</summary>
    private readonly Dictionary<uint, (uint Dir, uint File, uint Ext)> _resourceIdByObject = [];

    /// <summary>Root material shader model; constructor default is BaseMaterial.</summary>
    private readonly Dictionary<uint, string> _shaderModelByObject = [];

    /// <summary>Root material dbID → authored shader route; Deferred is the constructor default.</summary>
    private readonly Dictionary<uint, StarfieldMaterialShaderRoute> _shaderRouteByObject = [];

    /// <summary>
    ///     dbID → texture declarations by slot. Empty paths are retained because they explicitly clear
    ///     an inherited image; MRTextureFile is also retained because only that class may replace an
    ///     already-populated inherited path in the reference implementation.
    /// </summary>
    private readonly Dictionary<uint, Dictionary<int, TexturePathOverride>> _texturesByObject = [];

    /// <summary>Material dbID → the texture-set object it uses.</summary>
    private readonly Dictionary<uint, uint> _textureSetByMaterial = [];

    /// <summary>
    ///     Root CE2Material dbID → locally authored Flag_TwoSided setters in component-list order.
    ///     Derived components replace an inherited component key without moving its base-list
    ///     position, so resolving only the nearest setter would not reproduce copyBaseObject.
    /// </summary>
    private readonly Dictionary<uint, List<TwoSidedSetter>> _twoSidedSettersByObject = [];

    private readonly Dictionary<uint, StarfieldMaterialTextureAddressMode> _uvAddressModeByObject = [];
    private readonly Dictionary<uint, StarfieldMaterialUvChannel> _uvChannelByObject = [];
    private readonly Dictionary<uint, float> _uvOffsetXByObject = [];
    private readonly Dictionary<uint, float> _uvOffsetYByObject = [];

    // UVStream fields inherit independently. DIFF may override only X or Y inside the nested
    // XMFLOAT2, so storing a Vector2 per object would incorrectly erase the untouched base member.
    private readonly Dictionary<uint, float> _uvScaleXByObject = [];
    private readonly Dictionary<uint, float> _uvScaleYByObject = [];

    /// <summary>Layer/blender dbID → the UV-stream object selected by <c>UVStreamID</c>.</summary>
    private readonly Dictionary<uint, uint> _uvStreamByObject = [];

    /// <summary>
    ///     Owner → the UV binding nodes of its <c>BSBind::DirectoryComponent</c>s in read order (B22). Diagnostic only:
    ///     read by <see cref="ResolveLayerStack" /> into <see cref="StarfieldLayerStack.UvBindings" />, never a texture or a
    ///     refusal.
    /// </summary>
    private readonly Dictionary<uint, List<UvBindingNode>> _uvBindingNodesByObject = [];

    /// <summary>
    ///     Owners with a <c>BSBind::DirectoryComponent</c> this reader could not read. Never a malformed object: the
    ///     stack only says <see cref="StarfieldLayerStack.UvBindingsUnread" />.
    /// </summary>
    private readonly HashSet<uint> _unreadBindingDirectoryObjects = [];

    /// <summary>
    ///     Owner → the first address element of every mapping of its <c>BSBind::ControllerComponent</c>s, the directory
    ///     key a controller names (B22's AddressedByController; that it drives the binding is Inferred).
    /// </summary>
    private readonly Dictionary<uint, HashSet<string>> _controllerAddressKeysByObject = [];

    /// <summary>Objects whose components were successfully decoded (diagnostics).</summary>
    public int TextureObjectCount => _texturesByObject.Count;

    /// <summary>Objects the file index declared (diagnostics).</summary>
    public int ObjectCount { get; private set; }

    /// <summary>ComponentInfo entries seen (diagnostics).</summary>
    public int ComponentTableCount { get; private set; }

    /// <summary>OBJT/DIFF chunks seen (diagnostics). Must equal ComponentTableCount.</summary>
    public int ComponentChunkCount { get; private set; }

    /// <summary>Per-object texture slots. Exposed for format diagnostics.</summary>
    internal IReadOnlyDictionary<uint, Dictionary<int, TexturePathOverride>> TexturesByObject => _texturesByObject;

    /// <summary>File-backed objects keyed by resource ID. Exposed for format diagnostics.</summary>
    internal IReadOnlyDictionary<(uint Dir, uint File, uint Ext), uint> ResourceIds => _objectByResourceId;

    /// <summary>Layer-material objects with an explicit vertex-colour policy (diagnostics).</summary>
    internal int MaterialVertexColorPolicyObjectCount =>
        _materialUsesVertexColorByObject.Keys.Count(_materialObjects.Contains);

    /// <summary>Blender objects with an explicit mask-channel selector (diagnostics).</summary>
    internal int BlenderColorChannelObjectCount =>
        _colorChannelByBlender.Keys.Count(_blenderObjects.Contains);

    /// <summary>Reflected CRC-32 of an ASCII string, lowercased. Exposed for format diagnostics.</summary>
    internal static uint DiagnosticCrc(string value)
    {
        return Crc32Lower(value);
    }

    /// <summary>
    ///     Parses one <c>.cdb</c>. Returns null rather than throwing when the buffer is not a version-4
    ///     reflection stream or is truncated — a missing/む unreadable material database must degrade to
    ///     untextured rendering, never take the viewer down.
    /// </summary>
    public static StarfieldMaterialDatabase? Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < HeaderSize ||
            BinaryPrimitives.ReadUInt32LittleEndian(data) != ChunkBeth ||
            BinaryPrimitives.ReadUInt32LittleEndian(data[4..]) != 8 ||
            BinaryPrimitives.ReadUInt32LittleEndian(data[8..]) != SupportedVersion)
        {
            return null;
        }

        var chunksRemaining = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        if (chunksRemaining < 2 || BinaryPrimitives.ReadUInt32LittleEndian(data[16..]) != ChunkStrt)
        {
            return null;
        }

        var strtSize = BinaryPrimitives.ReadUInt32LittleEndian(data[20..]);
        if (HeaderSize + (long)strtSize > data.Length)
        {
            return null;
        }

        var db = new StarfieldMaterialDatabase();
        var strings = BuildStringTable(data.Slice(HeaderSize, (int)strtSize));
        chunksRemaining -= 2;

        var pos = HeaderSize + (int)strtSize;
        return db.ReadChunks(data, ref pos, chunksRemaining, strings) ? db : null;
    }

    /// <summary>
    ///     Resolves a <c>materials\...\*.mat</c> path to its diffuse texture path, or null when the
    ///     material is absent or declares none.
    /// </summary>
    public string? ResolveDiffuse(string materialPath)
    {
        return ResolveSlot(materialPath, DiffuseSlot).TexturePath;
    }

    /// <summary>Resolves a material path to its normal-map texture path, or null.</summary>
    public string? ResolveNormal(string materialPath)
    {
        return ResolveSlot(materialPath, NormalSlot).TexturePath;
    }

    internal StarfieldTerrainUv? ResolveTerrainUv(string materialPath)
    {
        return TryResolveRoot(materialPath, out var root)
            ? _terrainSettings.Resolve(root, GetEffectiveBaseObject)
            : null;
    }

    /// <summary>What a placed decal with this material shows, or null when nothing of it can be seen.</summary>
    /// <param name="materialPath">The material's path below the data folder.</param>
    internal StarfieldDecalMaterial? ResolveDecal(string materialPath)
    {
        if (!TryResolveRoot(materialPath, out var root) || !IsObjectTypeRootedAt(root, LayeredMaterialsRootFileCrc))
        {
            return null;
        }

        var alpha = ResolveAlphaPolicy(root);
        return StarfieldDecalMaterial.Create(ResolveLayerStackOfRoot(root), alpha,
            ResolveUvStream(alpha.OpacityUvStreamId), _decalSettings.Resolve(root, GetEffectiveBaseObject));
    }

    /// <summary>Resolves the albedo slot, which may be a texture path OR a flat replacement colour.</summary>
    internal StarfieldMaterialSlot ResolveDiffuseSlot(string materialPath)
    {
        return ResolveSlot(materialPath, DiffuseSlot);
    }

    /// <summary>
    ///     True when the database has an object for <paramref name="materialPath" /> at all —
    ///     distinguishes "material exists but resolves no albedo" (occluders, normal-only decals:
    ///     legitimately drawn without a diffuse, or not at all) from "material missing" (broken
    ///     content, worth surfacing loudly).
    /// </summary>
    internal bool Contains(string materialPath)
    {
        return !string.IsNullOrWhiteSpace(materialPath) &&
               _objectByResourceId.ContainsKey(ComputeResourceId(materialPath));
    }

    /// <summary>Resolves the normal slot, which may be a texture path OR a flat replacement colour.</summary>
    internal StarfieldMaterialSlot ResolveNormalSlot(string materialPath)
    {
        return ResolveSlot(materialPath, NormalSlot);
    }

    /// <summary>Resolves the root material's effective AlphaSettings and its selected opacity slot.</summary>
    internal StarfieldMaterialAlphaPolicy ResolveAlphaPolicy(string materialPath)
    {
        return TryResolveRoot(materialPath, out var root) &&
               IsObjectTypeRootedAt(root, LayeredMaterialsRootFileCrc)
            ? ResolveAlphaPolicy(root)
            : default;
    }

    /// <summary>
    ///     Resolves typed CE2 EffectSettings and the static layer facts needed for a bounded Mesh
    ///     Viewer alpha projection. This does not infer glass from shader names or asset paths.
    /// </summary>
    internal StarfieldMaterialEffectPolicy ResolveEffectPolicy(string materialPath)
    {
        if (!TryResolveRoot(materialPath, out var root) ||
            !IsObjectTypeRootedAt(root, LayeredMaterialsRootFileCrc))
        {
            return default;
        }

        var layerPolicy = ResolveOrmPolicy(materialPath);
        if (!layerPolicy.IsResolved)
        {
            return default;
        }

        var hasOpacityComponent = InheritedContains(_effectOpacityObjects, root);
        var opacitySourceLayer = hasOpacityComponent
            ? InheritedOrDefault(_effectOpacitySourceLayerByObject, root, 0)
            : 0;
        var hasSecondaryOpacityLayers = hasOpacityComponent &&
                                        (InheritedOrDefault(
                                             _effectOpacitySecondLayerActiveByObject, root, false) ||
                                         InheritedOrDefault(
                                             _effectOpacityThirdLayerActiveByObject, root, false));

        var opacitySlot = default(StarfieldMaterialSlot);
        if (InheritedSlot(_layersByObject, root, opacitySourceLayer) is { } layer && layer != 0)
        {
            var material = Inherited(_materialByLayer, layer);
            var textureSet = material != 0 ? Inherited(_textureSetByMaterial, material) : 0;
            if (textureSet != 0)
            {
                opacitySlot = SlotFromTextureSet(textureSet, OpacitySlot);
            }
        }

        return new StarfieldMaterialEffectPolicy(
            true,
            InheritedContains(_effectSettingsObjects, root),
            layerPolicy.HasMalformedStaticComponents ||
            InheritedContains(_malformedEffectSettingsObjects, root) ||
            InheritedContains(_malformedEffectOpacityObjects, root),
            layerPolicy.ShaderRoute,
            InheritedOrDefault(_effectIsGlassByObject, root, false),
            InheritedOrDefault(_effectHasFrostingByObject, root, false),
            InheritedOrDefault(_effectUsesVertexColorByObject, root, false),
            InheritedContains(_layeredEdgeFalloffObjects, root),
            InheritedOrDefault(_effectMaterialAlphaByObject, root, 1f),
            InheritedOrDefault(
                _effectBlendModeByObject,
                root,
                StarfieldMaterialEffectBlendMode.AlphaBlend),
            layerPolicy.HasOnlyLayer0,
            layerPolicy.HasBlenders,
            layerPolicy.LayerUsesFlipbook,
            layerPolicy.UvScale,
            layerPolicy.UvOffset,
            layerPolicy.TextureAddressMode,
            layerPolicy.UvChannel,
            opacitySourceLayer,
            hasSecondaryOpacityLayers,
            opacitySlot);
    }

    /// <summary>
    ///     Resolves the root material's effective CE2 shader route. Null means the material path,
    ///     runtime type, inheritance chain, or authored route component was not trustworthy. The
    ///     constructor/default route is <see cref="StarfieldMaterialShaderRoute.Deferred" />.
    ///     Shader-model names are deliberately not interpreted here: <c>Water1Layer</c> also writes
    ///     two-sided state, but only ShaderRouteComponent selects the dedicated water pipeline.
    /// </summary>
    internal StarfieldMaterialShaderRoute? ResolveShaderRoute(string materialPath)
    {
        if (!TryResolveRoot(materialPath, out var root) ||
            !IsObjectTypeRootedAt(root, LayeredMaterialsRootFileCrc) ||
            InheritedContains(_malformedShaderRouteObjects, root))
        {
            return null;
        }

        return InheritedOrDefault(
            _shaderRouteByObject,
            root,
            StarfieldMaterialShaderRoute.Deferred);
    }

    /// <summary>
    ///     Resolves the effective CE2 root-material two-sided flag. Null means the path, runtime
    ///     object type, inheritance chain, or one of the flag-setting components was not trustworthy;
    ///     false is the resolved constructor/default state. This is distinct from the identically
    ///     named ParamBool on a type-4 layer material, where it enables vertex tint.
    /// </summary>
    internal bool? ResolveRootTwoSided(string materialPath)
    {
        if (!TryResolveRoot(materialPath, out var root) ||
            !IsObjectTypeRootedAt(root, LayeredMaterialsRootFileCrc))
        {
            return null;
        }

        // Build the already-validated chain without allocating. copyBaseObject flattens it from
        // base→derived, replacing matching component keys in place and appending new keys.
        Span<uint> chain = stackalloc uint[64];
        var chainCount = 0;
        for (var current = root; current != 0; current = GetEffectiveBaseObject(current))
        {
            var repeated = false;
            for (var i = 0; i < chainCount; i++)
            {
                repeated |= chain[i] == current;
            }

            if (chainCount == chain.Length || repeated || _malformedTwoSidedObjects.Contains(current))
            {
                return null;
            }

            chain[chainCount++] = current;
        }

        var hasShaderModel = false;
        var hasParamBool = false;
        var shaderModelPosition = -1;
        var paramBoolPosition = -1;
        var shaderModelValue = false;
        var paramBoolValue = false;
        var nextPosition = 0;
        for (var chainIndex = chainCount - 1; chainIndex >= 0; chainIndex--)
        {
            if (!_twoSidedSettersByObject.TryGetValue(chain[chainIndex], out var setters))
            {
                continue;
            }

            foreach (var setter in setters)
            {
                if (setter.Kind == TwoSidedSetterKind.ShaderModel)
                {
                    if (!hasShaderModel)
                    {
                        hasShaderModel = true;
                        shaderModelPosition = nextPosition++;
                    }

                    shaderModelValue = setter.Value;
                }
                else
                {
                    if (!hasParamBool)
                    {
                        hasParamBool = true;
                        paramBoolPosition = nextPosition++;
                    }

                    paramBoolValue = setter.Value;
                }
            }
        }

        // Both component readers assign the same flag, so replaying the flattened list is equivalent
        // to taking the value at the later preserved key position. No setter means constructor false.
        return (hasShaderModel, hasParamBool) switch
        {
            (true, true) => shaderModelPosition > paramBoolPosition ? shaderModelValue : paramBoolValue,
            (true, false) => shaderModelValue,
            (false, true) => paramBoolValue,
            _ => false
        };
    }

    /// <summary>
    ///     Resolves the bounded static-layer policy used by GLB export for CE2 roughness,
    ///     metalness, and ambient occlusion. The policy retains unsupported graph/UV facts for
    ///     diagnostics; <see cref="StarfieldMaterialOrmPolicy.TryResolveStaticLayer0Orm" /> is the
    ///     only method that authorizes packing.
    /// </summary>
    internal StarfieldMaterialOrmPolicy ResolveOrmPolicy(string materialPath)
    {
        if (!TryResolveRoot(materialPath, out var root) ||
            !IsObjectTypeRootedAt(root, LayeredMaterialsRootFileCrc))
        {
            return default;
        }

        var layers = EffectiveSlots(_layersByObject, root);
        if (!layers.TryGetValue(0, out var layer) || layer == 0)
        {
            return default;
        }

        var material = Inherited(_materialByLayer, layer);
        var textureSet = material != 0 ? Inherited(_textureSetByMaterial, material) : 0;
        if (material == 0 || textureSet == 0 ||
            !_objectIds.Contains(layer) || !_objectIds.Contains(material) ||
            !_objectIds.Contains(textureSet))
        {
            return default;
        }

        var uvStream = InheritedOrDefault(_uvStreamByObject, layer, 0u);
        var malformed = !IsObjectTypeRootedAt(layer, LayersRootFileCrc) ||
                        !IsObjectTypeRootedAt(material, MaterialsRootFileCrc) ||
                        !IsObjectTypeRootedAt(textureSet, TextureSetsRootFileCrc) ||
                        InheritedContains(_malformedMaterialGraphObjects, root) ||
                        InheritedContains(_malformedMaterialGraphObjects, layer) ||
                        InheritedContains(_malformedMaterialGraphObjects, material) ||
                        InheritedContains(_malformedShaderRouteObjects, root) ||
                        InheritedContains(_malformedShaderModelObjects, root) ||
                        InheritedContains(_malformedUvObjects, layer) ||
                        InheritedContains(_malformedTextureObjects, textureSet) ||
                        (uvStream != 0 &&
                         (!IsObjectTypeRootedAt(uvStream, UvStreamsRootFileCrc) ||
                          InheritedContains(_malformedUvObjects, uvStream)));
        var scale = uvStream == 0
            ? Vector2.One
            : new Vector2(
                InheritedOrDefault(_uvScaleXByObject, uvStream, 1f),
                InheritedOrDefault(_uvScaleYByObject, uvStream, 1f));
        var offset = uvStream == 0
            ? Vector2.Zero
            : new Vector2(
                InheritedOrDefault(_uvOffsetXByObject, uvStream, 0f),
                InheritedOrDefault(_uvOffsetYByObject, uvStream, 0f));
        var addressMode = uvStream == 0
            ? StarfieldMaterialTextureAddressMode.Wrap
            : InheritedOrDefault(
                _uvAddressModeByObject,
                uvStream,
                StarfieldMaterialTextureAddressMode.Wrap);
        var uvChannel = uvStream == 0
            ? StarfieldMaterialUvChannel.One
            : InheritedOrDefault(
                _uvChannelByObject,
                uvStream,
                StarfieldMaterialUvChannel.One);

        return new StarfieldMaterialOrmPolicy(
            true,
            layers.Count == 1,
            EffectiveSlots(_blendersByObject, root).Count != 0,
            InheritedOrDefault(_materialIsFlipbookByObject, material, false),
            malformed,
            InheritedOrDefault(
                _shaderRouteByObject,
                root,
                StarfieldMaterialShaderRoute.Deferred),
            string.Equals(
                InheritedOrDefault(_shaderModelByObject, root, "BaseMaterial"),
                "Hair1Layer",
                StringComparison.Ordinal),
            scale,
            offset,
            addressMode,
            uvChannel,
            SlotFromTextureSet(textureSet, RoughnessSlot),
            SlotFromTextureSet(textureSet, MetalnessSlot),
            SlotFromTextureSet(textureSet, AmbientOcclusionSlot));
    }

    /// <summary>
    ///     Counts retail AlphaSettings shapes without requiring unhashed material paths. Resource IDs
    ///     already identify every file-backed material root, so walking their distinct dbIDs exercises
    ///     the same inheritance and typed layer/texture links as a normal lookup.
    /// </summary>
    internal StarfieldMaterialAlphaCensus BuildAlphaCensus()
    {
        var resourceRoots = _objectByResourceId.Values
            .Distinct()
            .Where(root => IsObjectTypeRootedAt(root, LayeredMaterialsRootFileCrc))
            .ToArray();
        var withOpacity = 0;
        var supported = 0;
        var missingSlot = 0;
        var nonLayer0 = 0;
        var unsupportedUv = 0;
        var malformedSettings = 0;
        var vertexOrDetail = 0;
        var dithered = 0;
        var flipbook = 0;
        var nonLinear = 0;
        var nonCuttingThreshold = 0;

        foreach (var root in resourceRoots)
        {
            var policy = ResolveAlphaPolicy(root);
            if (!policy.IsResolved || !policy.HasOpacity)
            {
                continue;
            }

            withOpacity++;
            if (!policy.OpacitySlot.IsResolved) missingSlot++;
            if (policy.OpacitySourceLayer != 0) nonLayer0++;
            if (!policy.OpacityUvUsesIdentityUv0) unsupportedUv++;
            if (policy.HasMalformedSettings) malformedSettings++;
            if (policy.UsesVertexColor || policy.UsesDetailBlendMask) vertexOrDetail++;
            if (policy.UsesDitheredTransparency) dithered++;
            if (policy.OpacityLayerUsesFlipbook) flipbook++;
            if (policy.BlenderMode != StarfieldMaterialAlphaBlenderMode.Linear) nonLinear++;
            if (!float.IsFinite(policy.AlphaTestThreshold) ||
                policy.AlphaTestThreshold <= 0f || policy.AlphaTestThreshold >= 1f)
            {
                nonCuttingThreshold++;
            }

            if (policy.TryResolveStaticCutout(out _))
            {
                supported++;
            }
        }

        return new StarfieldMaterialAlphaCensus(
            _alphaSettingsObjects.Count,
            resourceRoots.Length,
            withOpacity,
            supported,
            missingSlot,
            nonLayer0,
            unsupportedUv,
            malformedSettings,
            vertexOrDetail,
            dithered,
            flipbook,
            nonLinear,
            nonCuttingThreshold);
    }

    /// <summary>
    ///     Resolves the effective colour policy of a material's lowest (base-surface) layer.
    ///     <para>
    ///         CE2 overloads <c>BSMaterial::ParamBool</c> slot 0 by owner type: on the file-backed
    ///         root it means two-sided, while on the layer's material object it means "use vertex
    ///         colour as tint". Following the typed <c>LayerID → MaterialID</c> links here prevents
    ///         the root flag from being mistaken for a tint enable.
    ///     </para>
    /// </summary>
    internal StarfieldMaterialColorPolicy ResolveBaseColorPolicy(string materialPath)
    {
        if (!TryResolveRoot(materialPath, out var root) || LowestLayer(root) is not { } layer)
        {
            return default;
        }

        return ResolveLayerColorPolicy(layer);
    }

    /// <summary>
    ///     One layer object's color policy through its <c>MaterialID</c> (the owner-typed ParamBool slot 0 reading:
    ///     vertex tint on the layer material). Factored out of <see cref="ResolveBaseColorPolicy" />, which calls it
    ///     with the lowest layer; <see cref="ResolveLayerStack" /> calls it for every layer.
    /// </summary>
    private StarfieldMaterialColorPolicy ResolveLayerColorPolicy(uint layer)
    {
        var material = Inherited(_materialByLayer, layer);
        if (material == 0)
        {
            return default;
        }

        var usesVertexColor = InheritedOrDefault(_materialUsesVertexColorByObject, material, false);
        var overrideMode = InheritedOrDefault(
            _materialColorModeByObject,
            material,
            StarfieldMaterialColorOverrideMode.Lerp);
        var color = InheritedOrDefault(_materialColorByObject, material, new Vector4(1f, 1f, 1f, 0f));
        return new StarfieldMaterialColorPolicy(true, usesVertexColor, overrideMode, color);
    }

    /// <summary>
    ///     Resolves a material's whole CE2 layer stack (SF-LAYERS R1 to R3): every layer's texture set, tint, flipbook
    ///     flag and UV stream through the chain <see cref="ResolveSlot" /> follows for layer 0, and every blender
    ///     slot's AUTHORED components with presence.
    ///     <para>
    ///         Each MaterialParamFloat and ParamBool slot is taken from the NEAREST object of the blender's base chain
    ///         that authored it: a readable component gives its value (a valid child over a malformed base is valid),
    ///         an unreadable one leaves the slot UNRESOLVED (null, a <c>malformed:</c> issue naming the blender slot,
    ///         class, index and holding object, and <c>IsResolved</c> false), never the base's value; a slot nobody
    ///         authored is null with no issue. An indexed DIFF component that changes no field (its first field word
    ///         is the 0xFFFF terminator) authors nothing and leaves the base's value in force (CV-1: the format's DIFF
    ///         rule, a DIFF names only the fields it changes; how Starfield.exe applies a fieldless MaterialParamFloat or ParamBool DIFF is not read (Inferred)); a DIFF that
    ///         names field 0 and cannot be read, or names another field, is unreadable.
    ///     </para>
    ///     <para>
    ///         Nothing here interprets a blender parameter: StarfieldBlenderParameterMap does (the CPU packing is read,
    ///         SF-E2a). That BlenderID slot j is the engine's slot-array entry j (the shader's "slot i - 1 mixes layer
    ///         i", C3) is Inferred.
    ///     </para>
    ///     <para>
    ///         SF-LAYERS Part B adds the facts the draw decides on: the slot masks the game counts with
    ///         (<c>MaterialLayerSlotMask</c> over LayerID slots 0..4, <c>BlenderSlotMask</c> over BlenderID slots 0..3,
    ///         both over the effective slots and independent of the gap stop; SF-E4), the root's shader model and route,
    ///         each layer's normal intensity, texture-set presence and SNORM normal replacement, the replacement slots
    ///         whose components fall back to a root default, the layers with a UV-offset loop, and the run-time UV
    ///         binding nodes on the root's chain (B22: a directory this reader cannot parse sets
    ///         <c>UvBindingsUnread</c> and never adds a <c>malformed:</c> issue).
    ///     </para>
    /// </summary>
    internal StarfieldLayerStack ResolveLayerStack(string materialPath)
    {
        if (!TryResolveRoot(materialPath, out var root))
        {
            return StarfieldLayerStack.Unresolved;
        }

        return ResolveLayerStackOfRoot(root);
    }

    /// <summary>
    ///     <see cref="ResolveLayerStack" /> for a root object already known by its dbID. The compiled database keys its
    ///     file-backed roots by resource CRCs, not by path, so a census over every root (the Bucket-B test of
    ///     StarfieldBlenderParameterMap) reaches them through <see cref="ResourceIds" /> and this entry. The stack is the
    ///     one the path entry returns for a path that resolves to <paramref name="root" />.
    /// </summary>
    internal StarfieldLayerStack ResolveLayerStackOfRoot(uint root)
    {
        var issues = new List<string>();
        var malformed = false;
        if (!IsObjectTypeRootedAt(root, LayeredMaterialsRootFileCrc) ||
            InheritedContains(_malformedMaterialGraphObjects, root))
        {
            issues.Add(FormattableString.Invariant(
                $"malformed: the root object {root} is not a well-formed layered material"));
            malformed = true;
        }

        var layerSlots = EffectiveSlots(_layersByObject, root);

        // SF-E4: the game's count tests each LayerID slot 0..4 for a layer whose MaterialID is nonzero, nothing else,
        // so this mask is taken over the slots themselves, not over the gap-stopped list below.
        byte materialLayerSlotMask = 0;
        for (var slot = 0; slot < CountedLayerSlots; slot++)
        {
            if (layerSlots.TryGetValue(slot, out var counted) && Inherited(_materialByLayer, counted) != 0)
            {
                materialLayerSlotMask |= (byte)(1 << slot);
            }
        }

        var layers = new List<StarfieldStackLayer>(layerSlots.Count);
        while (layerSlots.TryGetValue(layers.Count, out var layerObject))
        {
            layers.Add(ResolveStackLayer(layers.Count, layerObject, issues, ref malformed));
        }

        if (layers.Count != layerSlots.Count)
        {
            var declared = string.Join(", ", layerSlots.Keys.Order().Select(
                key => key.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            issues.Add(FormattableString.Invariant(
                $"layer-gap: the LayerID slots are {declared}; the stack stops at slot {layers.Count}"));
        }

        var blenderSlots = EffectiveSlots(_blendersByObject, root);
        byte blenderSlotMask = 0;
        for (var slot = 0; slot < CountedBlenderSlots; slot++)
        {
            if (blenderSlots.ContainsKey(slot))
            {
                blenderSlotMask |= (byte)(1 << slot);
            }
        }

        var blenders = new List<StarfieldStackBlender?>(Math.Max(layers.Count - 1, 0));
        for (var slot = 0; slot + 1 < layers.Count; slot++)
        {
            if (blenderSlots.TryGetValue(slot, out var blenderObject))
            {
                blenders.Add(ResolveStackBlender(slot, blenderObject, issues, ref malformed));
                continue;
            }

            issues.Add(FormattableString.Invariant(
                $"blender-missing: BlenderID slot {slot} is absent or zero, so layer {slot + 1} is not mixed"));
            blenders.Add(null);
        }

        if (layers.Count > StarfieldLayerStack.OpaqueLayerCap)
        {
            issues.Add(FormattableString.Invariant(
                $"over-five-layers: {layers.Count} layers; the opaque merge draws {StarfieldLayerStack.OpaqueLayerCap}"));
        }

        // The game counts the layers with a Material and cuts them by the blender count (SF-E4):
        // MaterialLayerSlotMask and BlenderSlotMask. DrawnCount stays Part A's census figure, min(L & 15, 5) over the
        // authored slots.
        var count = layers.Count & 15;
        var uvBindings = ResolveUvBindings(root, layers, blenders);
        return new StarfieldLayerStack(
            !malformed,
            layers,
            blenders,
            Math.Min(count, StarfieldLayerStack.OpaqueLayerCap),
            Math.Min(count, StarfieldLayerStack.TranslucencyLayerCap),
            issues,
            BlenderSlotMask: blenderSlotMask,
            ShaderModel: InheritedOrDefault(_shaderModelByObject, root, "BaseMaterial"),
            ShaderRoute: InheritedOrDefault(_shaderRouteByObject, root, StarfieldMaterialShaderRoute.Deferred),
            DefaultedReplacementSlots: CollectDefaultedReplacementSlots(layers, blenders),
            UvAnimatedLayerMask: ResolveUvAnimatedLayerMask(root, layers.Count),
            UvBindings: uvBindings,
            UvBindingsUnread: InheritedContains(_unreadBindingDirectoryObjects, root),
            MaterialLayerSlotMask: materialLayerSlotMask);
    }

    /// <summary>
    ///     The slots of a stack that resolve to their enabled TextureReplacement (no texture path on the chain, so
    ///     <see cref="SlotFromTextureSet(uint, int)" /> returned the replacement) and whose checked components are not
    ///     all authored on the chain: <c>layer {k} color</c> and <c>layer {k} normal</c> (R, G, B and A checked), then
    ///     <c>blender {j} mask</c> (R and B checked). B1 j's predicate (StarfieldBlenderParameterMap.HasUnsetReplacement)
    ///     and the <c>replacement-default:</c> note read it; a slot with a path is never named.
    /// </summary>
    private List<string> CollectDefaultedReplacementSlots(
        List<StarfieldStackLayer> layers,
        List<StarfieldStackBlender?> blenders)
    {
        var names = new List<string>();
        foreach (var layer in layers)
        {
            var textureSet = LayerTextureSet(layer.LayerObject);
            if (layer.Color.ReplacementRgba.HasValue && !ReplacementColorAuthored(textureSet, DiffuseSlot, false))
            {
                names.Add(FormattableString.Invariant($"layer {layer.Slot} color"));
            }

            if (layer.Normal.ReplacementRgba.HasValue && !ReplacementColorAuthored(textureSet, NormalSlot, false))
            {
                names.Add(FormattableString.Invariant($"layer {layer.Slot} normal"));
            }
        }

        foreach (var blender in blenders)
        {
            if (blender is { Mask.ReplacementRgba: not null } &&
                !ReplacementColorAuthored(blender.BlenderObject, BlenderMaskSlot, true))
            {
                names.Add(FormattableString.Invariant($"blender {blender.Slot} mask"));
            }
        }

        return names;
    }

    /// <summary>
    ///     Whether the replacement color of <paramref name="slot" /> is authored somewhere on <paramref name="textureSet" />'s
    ///     chain, walked as <see cref="ResolveTextureReplacement" /> walks it: R and B for a blender mask
    ///     (<paramref name="mask" />), all of R, G, B and A for a layer's slot.
    /// </summary>
    private bool ReplacementColorAuthored(uint textureSet, int slot, bool mask)
    {
        var r = false;
        var g = false;
        var b = false;
        var a = false;
        var visited = new HashSet<uint>();
        for (var current = textureSet; current != 0 && visited.Add(current);)
        {
            if (_replacementsByObject.TryGetValue(current, out var replacements) &&
                replacements.TryGetValue(slot, out var replacement))
            {
                r |= replacement.R.HasValue;
                g |= replacement.G.HasValue;
                b |= replacement.B.HasValue;
                a |= replacement.A.HasValue;
            }

            current = GetEffectiveBaseObject(current);
        }

        return mask ? r && b : r && g && b && a;
    }

    /// <summary>
    ///     Bit i for each layer i in 0 .. min(<paramref name="layerCount" />, 8) - 1 whose UV-offset loop
    ///     <see cref="ResolveLayerUvAnimation" /> resolves with a nonzero velocity (B1 d reads it for the upper layers).
    ///     The walk is <see cref="ResolveLayerUvAnimation" />'s, from the root object instead of its path.
    /// </summary>
    private byte ResolveUvAnimatedLayerMask(uint root, int layerCount)
    {
        byte mask = 0;
        for (var index = 0; index < Math.Min(layerCount, 8); index++)
        {
            var animation = default(StarfieldMaterialUvAnimationPolicy);
            var visited = new HashSet<uint>();
            for (var current = root; current != 0 && visited.Add(current);)
            {
                if (_uvAnimationsByObject.TryGetValue(current, out var animations) &&
                    animations.TryGetValue(index, out animation))
                {
                    break;
                }

                current = GetEffectiveBaseObject(current);
            }

            if (animation.IsResolved && animation.Velocity != Vector2.Zero)
            {
                mask |= (byte)(1 << index);
            }
        }

        return mask;
    }

    /// <summary>
    ///     B22: the UV binding nodes of every <c>BSBind::DirectoryComponent</c> on the root's chain, mapped to the stream
    ///     they move. A MaterialPropertyNode names its target by Binding and LayerIndex (BlenderUVOffset and
    ///     BlenderUVScale a blender slot's mask, UVOffset and UVScale a layer); a MaterialUVStreamPropertyNode targets
    ///     every layer and every blender of the stack whose UV stream chain holds its StreamID. AddressedByController is
    ///     set when a controller mapping on the root's chain names the node's directory key (Inferred). Equal targets
    ///     are listed once.
    /// </summary>
    private List<StarfieldUvBindingTarget> ResolveUvBindings(
        uint root,
        List<StarfieldStackLayer> layers,
        List<StarfieldStackBlender?> blenders)
    {
        var chain = new List<uint>();
        var visited = new HashSet<uint>();
        for (var current = root; current != 0 && visited.Add(current);)
        {
            chain.Add(current);
            current = GetEffectiveBaseObject(current);
        }

        var addressKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var obj in chain)
        {
            if (_controllerAddressKeysByObject.TryGetValue(obj, out var keys))
            {
                addressKeys.UnionWith(keys);
            }
        }

        var targets = new List<StarfieldUvBindingTarget>();
        foreach (var obj in chain)
        {
            if (!_uvBindingNodesByObject.TryGetValue(obj, out var nodes))
            {
                continue;
            }

            foreach (var node in nodes)
            {
                var addressed = addressKeys.Contains(node.Key);
                if (!node.IsStream)
                {
                    var isMask = node.Binding.StartsWith("Blender", StringComparison.Ordinal);
                    AddTarget(targets, new StarfieldUvBindingTarget(isMask, node.LayerIndex, node.Binding, addressed));
                    continue;
                }

                foreach (var layer in layers)
                {
                    if (ChainContains(InheritedOrDefault(_uvStreamByObject, layer.LayerObject, 0u), node.StreamId))
                    {
                        AddTarget(targets, new StarfieldUvBindingTarget(false, layer.Slot, node.Binding, addressed));
                    }
                }

                foreach (var blender in blenders)
                {
                    if (blender is not null &&
                        ChainContains(InheritedOrDefault(_uvStreamByObject, blender.BlenderObject, 0u), node.StreamId))
                    {
                        AddTarget(targets, new StarfieldUvBindingTarget(true, blender.Slot, node.Binding, addressed));
                    }
                }
            }
        }

        return targets;

        static void AddTarget(List<StarfieldUvBindingTarget> list, StarfieldUvBindingTarget target)
        {
            if (!list.Contains(target))
            {
                list.Add(target);
            }
        }
    }

    /// <summary>True when <paramref name="target" /> is <paramref name="start" /> or one of its base objects.</summary>
    private bool ChainContains(uint start, uint target)
    {
        if (target == 0)
        {
            return false;
        }

        var visited = new HashSet<uint>();
        for (var current = start; current != 0 && visited.Add(current);)
        {
            if (current == target)
            {
                return true;
            }

            current = GetEffectiveBaseObject(current);
        }

        return false;
    }

    /// <summary>The texture set a layer object's material resolves, 0 when none.</summary>
    private uint LayerTextureSet(uint layer)
    {
        var material = Inherited(_materialByLayer, layer);
        return material != 0 ? Inherited(_textureSetByMaterial, material) : 0;
    }

    /// <summary>
    ///     Counts the layer stacks of every file-backed <c>.mat</c> root for the retail pin
    ///     (<see cref="StarfieldLayerStackCensus" /> states the rules; SF-LAYERS/stage/rederive_census.py derives the
    ///     same counts in Python with these rules).
    /// </summary>
    internal StarfieldLayerStackCensus BuildLayerStackCensus()
    {
        var effectiveModes = new int[StarfieldLayerStackCensus.ModeBuckets];
        var rootedBlenders = 0;
        foreach (var blender in _blenderObjects)
        {
            var mode = ResolveLayerBlendMode(blender, out var unknown);
            effectiveModes[StarfieldLayerStackCensus.ModeBucket(mode, unknown)]++;
            if (IsObjectTypeRootedAt(blender, BlendersRootFileCrc))
            {
                rootedBlenders++;
            }
        }

        var rootBlenderComponents = _objectByResourceId.TryGetValue(
            (LayeredRootDirectoryCrc, BlendersRootFileCrc, MaterialExtension),
            out var rootBlender)
            ? CountOwnBlenderComponents(rootBlender)
            : 0;

        var roots = _objectByResourceId
            .Where(entry => entry.Key.Ext == MaterialExtension && entry.Key.Dir != LayeredRootDirectoryCrc)
            .Select(entry => entry.Value)
            .Distinct()
            .ToArray();
        var multiLayerRoots = 0;
        var overFive = 0;
        var gaps = 0;
        var readSlots = 0;
        var emptyReadSlots = 0;
        var readModes = new int[StarfieldLayerStackCensus.ModeBuckets];
        var unauthoredRoots = 0;
        var layerOffUvOne = 0;
        var blenderOffUvOne = 0;
        var blendersOnMultiLayerRoots = 0;
        var withoutMask = 0;
        var presence = new int[4];
        var unresolvedPositionContrast = 0;
        foreach (var root in roots)
        {
            var layerSlots = EffectiveSlots(_layersByObject, root);
            if (layerSlots.Count < 2)
            {
                continue;
            }

            multiLayerRoots++;
            if (layerSlots.Count > StarfieldLayerStack.OpaqueLayerCap)
            {
                overFive++;
            }

            if (!HasContiguousSlots(layerSlots))
            {
                gaps++;
            }

            if (layerSlots.Values.Any(layer => UvChannelOf(layer) != StarfieldMaterialUvChannel.One))
            {
                layerOffUvOne++;
            }

            var blenderSlots = EffectiveSlots(_blendersByObject, root);
            var anyBlenderOffUvOne = false;
            foreach (var blender in blenderSlots.Values)
            {
                blendersOnMultiLayerRoots++;
                anyBlenderOffUvOne |= UvChannelOf(blender) != StarfieldMaterialUvChannel.One;
                if (string.IsNullOrEmpty(ResolveTexturePath(blender, BlenderMaskSlot)))
                {
                    withoutMask++;
                }
            }

            if (anyBlenderOffUvOne)
            {
                blenderOffUvOne++;
            }

            var readCount = Math.Min(layerSlots.Count, StarfieldLayerStack.OpaqueLayerCap) - 1;
            var anyUnauthored = false;
            for (var slot = 0; slot < readCount; slot++)
            {
                if (!blenderSlots.TryGetValue(slot, out var readBlender))
                {
                    emptyReadSlots++;
                    continue;
                }

                readSlots++;
                var readMode = ResolveLayerBlendMode(readBlender, out var readUnknown);
                readModes[StarfieldLayerStackCensus.ModeBucket(readMode, readUnknown)]++;
                anyUnauthored |= readMode is null && !readUnknown;
                if (readMode == StarfieldLayerBlendMode.PositionContrast)
                {
                    // An unresolved float 2 or 3 is neither present nor absent: such a blender is counted apart.
                    var float2 = InheritedSlotValue(
                        _paramFloatByObjectSlot, _malformedParamFloatObjectSlots, readBlender, 2, out var holder2);
                    var float3 = InheritedSlotValue(
                        _paramFloatByObjectSlot, _malformedParamFloatObjectSlots, readBlender, 3, out var holder3);
                    if (holder2 != 0 || holder3 != 0)
                    {
                        unresolvedPositionContrast++;
                    }
                    else
                    {
                        presence[(float2.HasValue ? 2 : 0) + (float3.HasValue ? 1 : 0)]++;
                    }
                }
            }

            if (anyUnauthored)
            {
                unauthoredRoots++;
            }
        }

        return new StarfieldLayerStackCensus(
            _blenderObjects.Count,
            rootedBlenders,
            rootBlenderComponents,
            effectiveModes,
            roots.Length,
            multiLayerRoots,
            overFive,
            gaps,
            readSlots,
            emptyReadSlots,
            readModes,
            unauthoredRoots,
            layerOffUvOne,
            blenderOffUvOne,
            blendersOnMultiLayerRoots,
            withoutMask,
            presence,
            unresolvedPositionContrast,
            _blendParamComponentsByObject.Values.Sum());
    }

    /// <summary>One stack layer (R2), recording a malformed graph object as an issue.</summary>
    private StarfieldStackLayer ResolveStackLayer(int slot, uint layer, List<string> issues, ref bool malformed)
    {
        var material = Inherited(_materialByLayer, layer);
        var textureSet = material != 0 ? Inherited(_textureSetByMaterial, material) : 0;
        var uvStream = InheritedOrDefault(_uvStreamByObject, layer, 0u);
        if (!IsObjectTypeRootedAt(layer, LayersRootFileCrc) ||
            InheritedContains(_malformedMaterialGraphObjects, layer) ||
            InheritedContains(_malformedUvObjects, layer) ||
            (material != 0 &&
             (!IsObjectTypeRootedAt(material, MaterialsRootFileCrc) ||
              InheritedContains(_malformedMaterialGraphObjects, material))) ||
            (textureSet != 0 &&
             (!IsObjectTypeRootedAt(textureSet, TextureSetsRootFileCrc) ||
              InheritedContains(_malformedTextureObjects, textureSet))) ||
            !IsUvStreamWellFormed(uvStream))
        {
            issues.Add(FormattableString.Invariant($"malformed: layer {slot} (object {layer})"));
            malformed = true;
        }

        var uv = ResolveUvStream(uvStream);
        if (uv.Channel != StarfieldMaterialUvChannel.One)
        {
            issues.Add(FormattableString.Invariant(
                $"uv-channel: layer {slot} samples UV channel index {(int)uv.Channel} (CE2's One is index 1)"));
        }

        // B11: the TextureSet's MaterialParamFloat 0 is the layer's normal intensity (SF-E2a row 15), read with the
        // blender slots' nearest-authoring rule; an unreadable nearest component is unresolved, never absent.
        float? normalIntensity = null;
        if (textureSet != 0)
        {
            normalIntensity = InheritedSlotValue(
                _paramFloatByObjectSlot, _malformedParamFloatObjectSlots, textureSet, 0, out var intensityHolder);
            if (intensityHolder != 0)
            {
                issues.Add(FormattableString.Invariant(
                    $"malformed: layer {slot} (object {layer}) texture set {textureSet} BSMaterial::MaterialParamFloat 0 is unresolved: the nearest component, on object {intensityHolder}, cannot be read"));
                malformed = true;
            }
        }

        var normal = TextureSetSlot(textureSet, NormalSlot);
        ushort? normalReplacementSnorm = null;
        if (normal.ReplacementRgba.HasValue)
        {
            // From the resolved floats, never from the RGBA8 word (whose rounding differs: 0.3 packs to 76, and
            // 76 / 255 truncates to -51 where 0.3 truncates to -50).
            var replacement = ResolveTextureReplacement(textureSet, NormalSlot, DefaultTextureReplacementRgba(NormalSlot));
            normalReplacementSnorm = EncodeReplacementNormal(replacement.R, replacement.G);
        }

        return new StarfieldStackLayer(
            slot,
            layer,
            TextureSetSlot(textureSet, DiffuseSlot),
            normal,
            TextureSetSlot(textureSet, OpacitySlot),
            TextureSetSlot(textureSet, RoughnessSlot),
            TextureSetSlot(textureSet, MetalnessSlot),
            TextureSetSlot(textureSet, AmbientOcclusionSlot),
            ResolveLayerColorPolicy(layer),
            material != 0 && InheritedOrDefault(_materialIsFlipbookByObject, material, false),
            uv,
            normalIntensity,
            textureSet != 0,
            normalReplacementSnorm);
    }

    /// <summary>
    ///     The game's R8G8_SNORM packing of a normal TextureReplacement (SF-E3 (c), AC-E7): each of x (from
    ///     <paramref name="r" />) and y (from <paramref name="g" />) is (sbyte)trunc(127 x clamp(2c - 1, -1, 1)); x is
    ///     byte 0 and y byte 1. Float32 arithmetic in that order.
    /// </summary>
    private static ushort EncodeReplacementNormal(float r, float g)
    {
        static byte Snorm(float component)
        {
            var signed = Math.Clamp((float)((float)(2f * component) - 1f), -1f, 1f);
            return unchecked((byte)(sbyte)(int)MathF.Truncate((float)(127f * signed)));
        }

        return (ushort)(Snorm(r) | (Snorm(g) << 8));
    }

    /// <summary>One blender's authored components (R3), each inherited per (class, slot) down the base chain.</summary>
    private StarfieldStackBlender ResolveStackBlender(int slot, uint blender, List<string> issues, ref bool malformed)
    {
        var mode = ResolveLayerBlendMode(blender, out var unknownMode);
        if (unknownMode)
        {
            issues.Add(FormattableString.Invariant(
                $"blend-mode-unknown: blender slot {slot} (object {blender}) names no BSMaterial::BlendMode or cannot be read"));
        }

        var uvStream = InheritedOrDefault(_uvStreamByObject, blender, 0u);
        if (!IsObjectTypeRootedAt(blender, BlendersRootFileCrc) ||
            InheritedContains(_malformedTextureObjects, blender) ||
            InheritedContains(_malformedUvObjects, blender) ||
            !IsUvStreamWellFormed(uvStream))
        {
            issues.Add(FormattableString.Invariant($"malformed: blender slot {slot} (object {blender})"));
            malformed = true;
        }

        var uv = ResolveUvStream(uvStream);
        if (uv.Channel != StarfieldMaterialUvChannel.One)
        {
            issues.Add(FormattableString.Invariant(
                $"uv-channel: blender slot {slot} samples UV channel index {(int)uv.Channel} (CE2's One is index 1)"));
        }

        // An unresolved slot (its nearest authored component cannot be read) stays null, as an absent one does, but
        // is a malformed: issue and leaves the stack unresolved, so no consumer can take it for absent or a default.
        var floats = new float?[StarfieldLayerStack.BlenderFloatCount];
        for (var index = 0; index < floats.Length; index++)
        {
            floats[index] = InheritedSlotValue(
                _paramFloatByObjectSlot, _malformedParamFloatObjectSlots, blender, index, out var floatHolder);
            if (floatHolder != 0)
            {
                issues.Add(UnresolvedParamIssue(slot, blender, "BSMaterial::MaterialParamFloat", index, floatHolder));
                malformed = true;
            }
        }

        var bools = new bool?[StarfieldLayerStack.BlenderBoolCount];
        for (var index = 0; index < bools.Length; index++)
        {
            bools[index] = InheritedSlotValue(
                _paramBoolByObjectSlot, _malformedParamBoolObjectSlots, blender, index, out var boolHolder);
            if (boolHolder != 0)
            {
                issues.Add(UnresolvedParamIssue(slot, blender, "BSMaterial::ParamBool", index, boolHolder));
                malformed = true;
            }
        }

        return new StarfieldStackBlender(
            slot,
            blender,
            mode,
            floats,
            bools,
            SlotFromTextureSet(blender, BlenderMaskSlot, BlenderMaskReplacementDefaultRgba),
            InheritedValueOrNull(_colorChannelByBlender, blender),
            uv);
    }

    private StarfieldMaterialSlot TextureSetSlot(uint textureSet, int slot)
    {
        return textureSet != 0 ? SlotFromTextureSet(textureSet, slot) : default;
    }

    /// <summary>
    ///     The nearest BlendModeComponent in the base chain: its mode, or null with <paramref name="unknown" /> set when
    ///     that component names no BlendMode; null alone when no object of the chain has one (unauthored).
    /// </summary>
    private StarfieldLayerBlendMode? ResolveLayerBlendMode(uint blender, out bool unknown)
    {
        unknown = false;
        var visited = new HashSet<uint>();
        for (var current = blender; current != 0 && visited.Add(current);)
        {
            if (_unknownBlendModeObjects.Contains(current))
            {
                unknown = true;
                return null;
            }

            if (_blendModeByObject.TryGetValue(current, out var mode))
            {
                return mode;
            }

            current = GetEffectiveBaseObject(current);
        }

        return null;
    }

    /// <summary>A UVStreamID target's values; a zero link is CE2's constructor-default stream.</summary>
    private StarfieldMaterialUvStream ResolveUvStream(uint uvStream)
    {
        if (uvStream == 0)
        {
            return StarfieldMaterialUvStream.Identity;
        }

        return new StarfieldMaterialUvStream(
            new Vector2(
                InheritedOrDefault(_uvScaleXByObject, uvStream, 1f),
                InheritedOrDefault(_uvScaleYByObject, uvStream, 1f)),
            new Vector2(
                InheritedOrDefault(_uvOffsetXByObject, uvStream, 0f),
                InheritedOrDefault(_uvOffsetYByObject, uvStream, 0f)),
            InheritedOrDefault(_uvChannelByObject, uvStream, StarfieldMaterialUvChannel.One),
            InheritedOrDefault(_uvAddressModeByObject, uvStream, StarfieldMaterialTextureAddressMode.Wrap));
    }

    /// <summary>A zero link, or a UV stream object of the right runtime type with no malformed component.</summary>
    private bool IsUvStreamWellFormed(uint uvStream)
    {
        return uvStream == 0 ||
               (IsObjectTypeRootedAt(uvStream, UvStreamsRootFileCrc) &&
                !InheritedContains(_malformedUvObjects, uvStream));
    }

    /// <summary>The UV channel an object's UVStreamID selects (One for no stream).</summary>
    private StarfieldMaterialUvChannel UvChannelOf(uint obj)
    {
        var uvStream = InheritedOrDefault(_uvStreamByObject, obj, 0u);
        return uvStream == 0
            ? StarfieldMaterialUvChannel.One
            : InheritedOrDefault(_uvChannelByObject, uvStream, StarfieldMaterialUvChannel.One);
    }

    /// <summary>
    ///     Reads one (owner, slot) value on <paramref name="obj" />, then up its base chain, stopping at the NEAREST
    ///     object that authored the slot. Three answers: a value (that object's component was read); null with
    ///     <paramref name="malformedHolder" /> set to that object (its component cannot be read: the slot is
    ///     UNRESOLVED, never a base's value); null with <paramref name="malformedHolder" /> 0 (no object of the chain
    ///     authored the slot: absent). dbID 0 is no object (the walk stops there), so 0 cannot name a holder.
    /// </summary>
    private T? InheritedSlotValue<T>(
        Dictionary<(uint Owner, int Slot), T> map,
        HashSet<(uint Owner, int Slot)> malformedSlots,
        uint obj,
        int slot,
        out uint malformedHolder)
        where T : struct
    {
        malformedHolder = 0;
        var visited = new HashSet<uint>();
        for (var current = obj; current != 0 && visited.Add(current);)
        {
            if (map.TryGetValue((current, slot), out var value))
            {
                return value;
            }

            if (malformedSlots.Contains((current, slot)))
            {
                malformedHolder = current;
                return null;
            }

            current = GetEffectiveBaseObject(current);
        }

        return null;
    }

    /// <summary>The <c>malformed:</c> issue of a blender parameter slot whose nearest authored component cannot be read.</summary>
    private static string UnresolvedParamIssue(int slot, uint blender, string className, int index, uint holder)
    {
        return FormattableString.Invariant(
            $"malformed: blender slot {slot} (object {blender}) {className} {index} is unresolved: the nearest component, on object {holder}, cannot be read");
    }

    /// <summary>Reads a value on <paramref name="obj" />, then up its base chain; null when absent.</summary>
    private T? InheritedValueOrNull<T>(Dictionary<uint, T> map, uint obj)
        where T : struct
    {
        var visited = new HashSet<uint>();
        for (var current = obj; current != 0 && visited.Add(current);)
        {
            if (map.TryGetValue(current, out var value))
            {
                return value;
            }

            current = GetEffectiveBaseObject(current);
        }

        return null;
    }

    private static bool HasContiguousSlots(Dictionary<int, uint> slots)
    {
        for (var index = 0; index < slots.Count; index++)
        {
            if (!slots.ContainsKey(index))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     The blender components an object owns itself (mode, floats, bools, textures, channel, UV stream); an unreadable
    ///     mode, float or bool is owned too.
    /// </summary>
    private int CountOwnBlenderComponents(uint obj)
    {
        var count = (_blendModeByObject.ContainsKey(obj) || _unknownBlendModeObjects.Contains(obj)) ? 1 : 0;
        count += _paramFloatByObjectSlot.Keys.Count(key => key.Owner == obj);
        count += _malformedParamFloatObjectSlots.Count(key => key.Owner == obj);
        count += _paramBoolByObjectSlot.Keys.Count(key => key.Owner == obj);
        count += _malformedParamBoolObjectSlots.Count(key => key.Owner == obj);
        count += _texturesByObject.TryGetValue(obj, out var textures) ? textures.Count : 0;
        count += _colorChannelByBlender.ContainsKey(obj) ? 1 : 0;
        count += _uvStreamByObject.ContainsKey(obj) ? 1 : 0;
        return count;
    }

    private StarfieldMaterialAlphaPolicy ResolveAlphaPolicy(uint root)
    {
        // Absence is a resolved opaque material, not a parse failure. CE2's constructor defaults are
        // mirrored exactly from libfo76utils/material.cpp; per-field inheritance matches copyBaseObject.
        var hasOpacity = InheritedOrDefault(_alphaHasOpacityByObject, root, false);
        var threshold = InheritedOrDefault(_alphaThresholdByObject, root, 1f / 3f);
        var sourceLayer = InheritedOrDefault(_alphaSourceLayerByObject, root, 0);
        var mode = InheritedOrDefault(
            _alphaBlenderModeByObject, root, StarfieldMaterialAlphaBlenderMode.Linear);
        var usesDetail = InheritedOrDefault(_alphaUsesDetailBlendMaskByObject, root, false);
        var usesVertex = InheritedOrDefault(_alphaUsesVertexColorByObject, root, false);
        var vertexChannel = InheritedOrDefault(
            _alphaVertexColorChannelByObject, root, StarfieldMaterialColorChannel.Red);
        var uvStream = InheritedOrDefault(_alphaUvStreamByObject, root, 0u);
        var uvIsWellFormed = IsUvStreamWellFormed(uvStream);
        var uv = ResolveUvStream(uvStream);
        var uvScale = uv.Scale;
        var uvOffset = uv.Offset;
        var uvAddressMode = uv.AddressMode;
        var uvChannel = uv.Channel;
        var malformedSettings = InheritedContains(_malformedAlphaSettingsObjects, root) ||
                                InheritedContains(_malformedMaterialGraphObjects, root);
        var uvUsesIdentityUv0 = uvIsWellFormed &&
                                uvScale == Vector2.One &&
                                uvOffset == Vector2.Zero &&
                                uvAddressMode == StarfieldMaterialTextureAddressMode.Wrap &&
                                uvChannel == StarfieldMaterialUvChannel.One;
        var heightThreshold = InheritedOrDefault(_alphaHeightBlendThresholdByObject, root, 0f);
        var heightFactor = InheritedOrDefault(_alphaHeightBlendFactorByObject, root, 0.05f);
        var position = InheritedOrDefault(_alphaPositionByObject, root, 0.5f);
        var contrast = InheritedOrDefault(_alphaContrastByObject, root, 0f);
        var dithered = InheritedOrDefault(_alphaUsesDitheredTransparencyByObject, root, false);

        var opacitySlot = default(StarfieldMaterialSlot);
        var opacityLayerUsesFlipbook = false;
        if (InheritedSlot(_layersByObject, root, sourceLayer) is { } layer && layer != 0)
        {
            malformedSettings |= !IsObjectTypeRootedAt(layer, LayersRootFileCrc) ||
                                 InheritedContains(_malformedMaterialGraphObjects, layer);
            var material = Inherited(_materialByLayer, layer);
            malformedSettings |= material != 0 &&
                                 (!IsObjectTypeRootedAt(material, MaterialsRootFileCrc) ||
                                  InheritedContains(_malformedMaterialGraphObjects, material));
            opacityLayerUsesFlipbook = material != 0 &&
                                       InheritedOrDefault(_materialIsFlipbookByObject, material, false);
            var textureSet = material != 0 ? Inherited(_textureSetByMaterial, material) : 0;
            if (textureSet != 0)
            {
                malformedSettings |= !IsObjectTypeRootedAt(textureSet, TextureSetsRootFileCrc) ||
                                     InheritedContains(_malformedTextureObjects, textureSet);
                opacitySlot = SlotFromTextureSet(textureSet, OpacitySlot);
            }
        }

        return new StarfieldMaterialAlphaPolicy(
            true,
            hasOpacity,
            threshold,
            sourceLayer,
            mode,
            usesDetail,
            usesVertex,
            vertexChannel,
            uvStream,
            uvUsesIdentityUv0 && !malformedSettings,
            malformedSettings,
            heightThreshold,
            heightFactor,
            position,
            contrast,
            dithered,
            opacityLayerUsesFlipbook,
            opacitySlot);
    }

    /// <summary>
    ///     Resolves one layer blender's vertex-colour mask channel. Red is CE2's default when the
    ///     blender exists but carries no explicit <c>ColorChannelTypeComponent</c>; null means the
    ///     material has no blender at that index.
    /// </summary>
    internal StarfieldMaterialColorChannel? ResolveBlenderColorChannel(string materialPath, int blenderIndex = 0)
    {
        if (!TryResolveRoot(materialPath, out var root) ||
            InheritedSlot(_blendersByObject, root, blenderIndex) is not { } blender ||
            blender == 0)
        {
            return null;
        }

        return InheritedOrDefault(_colorChannelByBlender, blender, StarfieldMaterialColorChannel.Red);
    }

    /// <summary>
    ///     Resolves one texture slot of a material, following the CE2 object model:
    ///     <c>material → layer[0] → material → texture set → slot</c>.
    ///     <para>
    ///         ⚠ Descending the edge graph generically and taking the first slot-N texture found is
    ///         WRONG, even though it returns a real path belonging to the right material. A material
    ///         owns both LAYERS and BLENDERS; a blender's texture is the mask that mixes two layers and
    ///         is stored at index 0, the same index a texture set uses for albedo. Measured on retail:
    ///         22% of drawn shapes resolved a <c>_mask</c> that way, and a single-channel mask sampled
    ///         as RGB renders pure red. Going through layer 0 is what distinguishes them.
    ///     </para>
    ///     <para>
    ///         A slot with no texture is not necessarily empty: an enabled
    ///         <c>BSMaterial::TextureReplacement</c> declares a flat colour instead of an image (plain
    ///         plastics, painted trim). Those are 26% of drawn shapes, and treating them as "no diffuse"
    ///         is what leaves them untextured.
    ///     </para>
    /// </summary>
    internal StarfieldMaterialSlot ResolveSlot(string materialPath, int slot)
    {
        if (!TryResolveRoot(materialPath, out var root))
        {
            return default;
        }

        // Layer 0 is the base surface. Later layers are decals/wear composited over it, so they are
        // deliberately not consulted for the base albedo (layers 1..4: ResolveLayerStack).
        if (LowestLayer(root) is { } layer)
        {
            var material = Inherited(_materialByLayer, layer);
            var textureSet = material != 0 ? Inherited(_textureSetByMaterial, material) : 0;
            if (textureSet != 0 && SlotFromTextureSet(textureSet, slot) is { IsResolved: true } fromLayer)
            {
                return fromLayer;
            }
        }

        // Fallback for materials that declare a texture set without the full layer stack. Still a
        // descent, but blender objects are excluded so it cannot return a mask as albedo.
        return FindInSubtree(root, slot);
    }

    private bool TryResolveRoot(string materialPath, out uint root)
    {
        root = 0;
        return !string.IsNullOrWhiteSpace(materialPath) &&
               _objectByResourceId.TryGetValue(ComputeResourceId(materialPath), out root);
    }

    /// <summary>
    ///     The layer object at the lowest declared index across the WHOLE inheritance chain. 0 when
    ///     none. Reference semantics (<c>bsmatcdb.cpp copyBaseObject</c>): the effective layer map is
    ///     the union of every base level with the nearest declaration winning per index — a derived
    ///     material that locally overrides only a decal layer (index ≥ 1) still inherits the base's
    ///     layer 0 as its base surface. Returning at the FIRST level that declares any layers (the
    ///     old behavior) resolved that decal's texture as the base albedo.
    /// </summary>
    private uint? LowestLayer(uint root)
    {
        var visited = new HashSet<uint>();
        var seenIndices = new HashSet<int>();
        var lowest = int.MaxValue;
        uint pick = 0;
        for (var current = root; current != 0 && visited.Add(current);)
        {
            if (_layersByObject.TryGetValue(current, out var layers))
            {
                foreach (var (index, dbId) in layers)
                {
                    // Nearest level wins per index: a base's declaration only counts for indices the
                    // derived chain has not already declared.
                    if (!seenIndices.Add(index) || dbId == 0)
                    {
                        continue;
                    }

                    if (index < lowest)
                    {
                        lowest = index;
                        pick = dbId;
                    }
                }
            }

            current = GetEffectiveBaseObject(current);
        }

        return pick != 0 ? pick : null;
    }

    /// <summary>Reads <paramref name="map" /> at <paramref name="obj" />, then up its base chain.</summary>
    private uint Inherited(Dictionary<uint, uint> map, uint obj)
    {
        var visited = new HashSet<uint>();
        for (var current = obj; current != 0 && visited.Add(current);)
        {
            if (map.TryGetValue(current, out var value))
            {
                return value;
            }

            current = GetEffectiveBaseObject(current);
        }

        return 0;
    }

    /// <summary>Reads a value on <paramref name="obj" />, then up its base chain, or a format default.</summary>
    private T InheritedOrDefault<T>(Dictionary<uint, T> map, uint obj, T defaultValue)
    {
        var visited = new HashSet<uint>();
        for (var current = obj; current != 0 && visited.Add(current);)
        {
            if (map.TryGetValue(current, out var value))
            {
                return value;
            }

            current = GetEffectiveBaseObject(current);
        }

        return defaultValue;
    }

    /// <summary>Reads one indexed object link on <paramref name="obj" />, then up its base chain.</summary>
    private uint? InheritedSlot(Dictionary<uint, Dictionary<int, uint>> map, uint obj, int slot)
    {
        var visited = new HashSet<uint>();
        for (var current = obj; current != 0 && visited.Add(current);)
        {
            if (map.TryGetValue(current, out var slots) &&
                slots.TryGetValue(slot, out var value))
            {
                return value;
            }

            current = GetEffectiveBaseObject(current);
        }

        return null;
    }

    /// <summary>
    ///     Builds the effective indexed link map, with the nearest declaration winning per index.
    ///     Static ORM export uses the complete map so a derived material that adds layer 1 cannot be
    ///     mistaken for a single-layer material merely because layer 0 lives on its base object.
    /// </summary>
    private Dictionary<int, uint> EffectiveSlots(
        Dictionary<uint, Dictionary<int, uint>> map,
        uint obj)
    {
        var result = new Dictionary<int, uint>();
        var visited = new HashSet<uint>();
        var seenIndices = new HashSet<int>();
        for (var current = obj; current != 0 && visited.Add(current);)
        {
            if (map.TryGetValue(current, out var slots))
            {
                foreach (var (index, value) in slots)
                {
                    if (seenIndices.Add(index) && value != 0)
                    {
                        result[index] = value;
                    }
                }
            }

            current = GetEffectiveBaseObject(current);
        }

        return result;
    }

    /// <summary>True when an object or any inherited base object is marked malformed.</summary>
    private bool InheritedContains(HashSet<uint> set, uint obj)
    {
        var visited = new HashSet<uint>();
        for (var current = obj; current != 0 && visited.Add(current);)
        {
            if (set.Contains(current))
            {
                return true;
            }

            current = GetEffectiveBaseObject(current);
        }

        return false;
    }

    /// <summary>
    ///     CE2 assigns object types from the terminal file-backed object in the base chain. Match
    ///     the same rule instead of accepting any existing dbID that happens to carry no conflicting
    ///     components and therefore looks like a constructor-default UV stream.
    /// </summary>
    private bool IsObjectTypeRootedAt(uint obj, uint expectedRootFileCrc)
    {
        var current = obj;
        for (var depth = 0; current != 0 && depth < 64; depth++)
        {
            if (!_objectIds.Contains(current))
            {
                return false;
            }

            var baseObject = GetEffectiveBaseObject(current);
            if (baseObject != 0)
            {
                current = baseObject;
                continue;
            }

            return _resourceIdByObject.TryGetValue(current, out var resource) &&
                   IsCanonicalTypeResource(resource, expectedRootFileCrc);
        }

        // Missing root, an implausibly deep chain, or a cycle all fail closed.
        return false;
    }

    /// <summary>
    ///     ObjectInfo's effective inheritance edge. A valid database-local numeric ID wins; only a
    ///     missing/dangling numeric ID may fall back to the HasData-qualified persistent resource.
    ///     Keeping this in one helper makes value inheritance and runtime-type admission agree.
    /// </summary>
    private uint GetEffectiveBaseObject(uint obj)
    {
        if (_baseByObject.TryGetValue(obj, out var numericBase) &&
            numericBase != 0 && _objectIds.Contains(numericBase))
        {
            return numericBase;
        }

        return _parentResourceIdByObject.TryGetValue(obj, out var parentResource) &&
               _objectByResourceId.TryGetValue(parentResource, out var persistentBase) &&
               persistentBase != obj
            ? persistentBase
            : 0;
    }

    private static bool IsCanonicalTypeResource(
        (uint Dir, uint File, uint Ext) resource,
        uint expectedRootFileCrc)
    {
        return resource.Dir == LayeredRootDirectoryCrc &&
               resource.File == expectedRootFileCrc &&
               resource.Ext == MaterialExtension;
    }

    private void SetTwoSidedSetter(uint owner, TwoSidedSetterKind kind, bool value)
    {
        if (!_twoSidedSettersByObject.TryGetValue(owner, out var setters))
        {
            _twoSidedSettersByObject[owner] = setters = [];
        }

        // A component key overridden more than once keeps its original list position, matching the
        // reference reader's findComponent replacement behavior.
        for (var i = 0; i < setters.Count; i++)
        {
            if (setters[i].Kind != kind)
            {
                continue;
            }

            setters[i] = new TwoSidedSetter(kind, value);
            return;
        }

        setters.Add(new TwoSidedSetter(kind, value));
    }

    /// <summary>
    ///     Exact shader-model set selected by the reference reader's
    ///     <c>0xF060000000000000</c> Flag_TwoSided mask (indices 53, 54, and 60..63).
    /// </summary>
    private static bool ShaderModelForcesTwoSided(string shaderModel)
    {
        return shaderModel is
            "TranslucentTwoSided1Layer" or
            "TwoSided1Layer" or
            "VegetationTranslucent1Layer" or
            "VegetationTranslucent2Layer" or
            "Water" or
            "Water1Layer";
    }

    /// <summary>
    ///     A texture set's effective image and replacement inherit independently. The renderer uses
    ///     the replacement only when the effective image is empty/unavailable, matching getSFTexture.
    /// </summary>
    private StarfieldMaterialSlot SlotFromTextureSet(uint textureSet, int slot)
    {
        return SlotFromTextureSet(textureSet, slot, DefaultTextureReplacementRgba(slot));
    }

    /// <summary>
    ///     <see cref="SlotFromTextureSet(uint, int)" /> with the default word of an unset replacement component given:
    ///     the TextureSets root table for a texture set, <see cref="BlenderMaskReplacementDefaultRgba" /> for a blender
    ///     mask (the only caller that passes another word).
    /// </summary>
    private StarfieldMaterialSlot SlotFromTextureSet(uint textureSet, int slot, uint defaultRgba)
    {
        var path = ResolveTexturePath(textureSet, slot);
        if (path is { Length: > 0 })
        {
            return new StarfieldMaterialSlot(path, null);
        }

        var replacement = ResolveTextureReplacement(textureSet, slot, defaultRgba);
        return replacement.Enabled
            ? new StarfieldMaterialSlot(null, replacement.Rgba)
            : default;
    }

    /// <summary>
    ///     Replays texture-path inheritance oldest-to-newest. A normal TextureFile may initialize an
    ///     empty slot, but only MRTextureFile may replace a path that a base object already populated.
    ///     Empty MR paths are retained and clear the inherited image.
    /// </summary>
    private string? ResolveTexturePath(uint textureSet, int slot)
    {
        var chain = new List<uint>();
        var visited = new HashSet<uint>();
        for (var current = textureSet; current != 0 && visited.Add(current);)
        {
            chain.Add(current);
            current = GetEffectiveBaseObject(current);
        }

        string? path = null;
        for (var i = chain.Count - 1; i >= 0; i--)
        {
            if (!_texturesByObject.TryGetValue(chain[i], out var textures) ||
                !textures.TryGetValue(slot, out var declaration))
            {
                continue;
            }

            if (declaration.IsMultiResolution || string.IsNullOrEmpty(path))
            {
                path = declaration.Path;
            }
        }

        return path;
    }

    /// <summary>
    ///     One slot's TextureReplacement down the chain: Enabled, the RGBA8 word (<see cref="PackColor" />, rounded half
    ///     to even) and the resolved floats it packs, each the nearest authored component or
    ///     <paramref name="defaultRgba" />'s byte / 255.
    ///     <para>
    ///         BMT merges the replacement field by field down the chain: that is the INHERIT reading of a DIFF that sets
    ///         only some fields (SF-E3 (c), Inferred); under default construction the nearest owner's component would be
    ///         taken whole with unset fields (0, 0, 0, 1). Owner choice 5 (provisional) keeps the inherit reading.
    ///     </para>
    /// </summary>
    private (bool Enabled, uint Rgba, float R, float G, float B, float A) ResolveTextureReplacement(
        uint textureSet,
        int slot,
        uint defaultRgba)
    {
        bool? enabled = null;
        float? r = null;
        float? g = null;
        float? b = null;
        float? a = null;
        var visited = new HashSet<uint>();
        for (var current = textureSet; current != 0 && visited.Add(current);)
        {
            if (_replacementsByObject.TryGetValue(current, out var replacements) &&
                replacements.TryGetValue(slot, out var replacement))
            {
                enabled ??= replacement.Enabled;
                r ??= replacement.R;
                g ??= replacement.G;
                b ??= replacement.B;
                a ??= replacement.A;
            }

            current = GetEffectiveBaseObject(current);
        }

        var red = r ?? ((defaultRgba >> 0) & 0xFF) / 255f;
        var green = g ?? ((defaultRgba >> 8) & 0xFF) / 255f;
        var blue = b ?? ((defaultRgba >> 16) & 0xFF) / 255f;
        var alpha = a ?? ((defaultRgba >> 24) & 0xFF) / 255f;
        return (enabled ?? false, PackColor(red, green, blue, alpha), red, green, blue, alpha);
    }

    private static uint DefaultTextureReplacementRgba(int slot)
    {
        ReadOnlySpan<uint> defaults =
        [
            0xFF000000u, 0xFFFF8080u, 0xFFFFFFFFu, 0xFF000000u,
            0xFF000000u, 0xFFFFFFFFu, 0xFF000000u, 0xFF000000u,
            0xFF000000u, 0xFF808080u, 0xFF000000u, 0xFF808080u,
            0xFF000000u, 0xFF000000u, 0xFF808080u, 0xFF808080u,
            0xFF808080u, 0xFF000000u, 0xFF000000u, 0xFFFFFFFFu,
            0xFF808080u
        ];
        return (uint)slot < (uint)defaults.Length ? defaults[slot] : 0xFF000000u;
    }

    /// <summary>
    ///     Finds slot <paramref name="slot" /> on <paramref name="root" /> or the nearest object
    ///     beneath it, by breadth-first descent through the edge table (material → layer → material →
    ///     texture set). Breadth-first matters: it takes the shallowest match, so a material's own
    ///     texture set wins over one belonging to a deeper LOD or blender sub-object.
    ///     <para>
    ///         An earlier version instead scanned every textured object and asked "is root an
    ///         ancestor?". That looked equivalent and was not — it returned whichever textured object
    ///         the dictionary happened to enumerate first, which produced confidently wrong answers
    ///         (a Leaning-Tower-of-Pisa texture for a New Atlantis lodge). Descending is the only form
    ///         that is actually anchored to the material being asked about.
    ///     </para>
    /// </summary>
    private StarfieldMaterialSlot FindInSubtree(uint root, int slot)
    {
        var queue = new Queue<uint>();
        var seen = new HashSet<uint>();
        queue.Enqueue(root);
        seen.Add(root);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();

            // Never let a blender's mask stand in for an albedo — see ResolveSlot.
            if (!_blenderObjects.Contains(current) &&
                SlotFromTextureSet(current, slot) is { IsResolved: true } resolved)
            {
                return resolved;
            }

            if (!_childrenByObject.TryGetValue(current, out var children))
            {
                continue;
            }

            foreach (var child in children)
            {
                if (seen.Add(child))
                {
                    queue.Enqueue(child);
                }
            }
        }

        return default;
    }

    private static Dictionary<uint, string> BuildStringTable(ReadOnlySpan<byte> payload)
    {
        // String references are BYTE OFFSETS into this payload, not indices.
        var table = new Dictionary<uint, string>();
        var start = 0;
        for (var i = 0; i < payload.Length; i++)
        {
            if (payload[i] != 0)
            {
                continue;
            }

            table[(uint)start] = Encoding.ASCII.GetString(payload[start..i]);
            start = i + 1;
        }

        return table;
    }

    private bool ReadChunks(
        ReadOnlySpan<byte> data, ref int pos, uint chunksRemaining, Dictionary<uint, string> strings)
    {
        var componentOwners = new List<(uint Owner, int Slot)>();
        var componentIndex = 0;
        // 21 = file 4 + ext 4 + dir 4 + dbID 4 + baseObject 4 + hasData 1, matching the reference
        // (bsmatcdb.cpp: objectInfoSize starts at 21, 33 only when the CLAS reports > 4 fields). There
        // is NO 28-byte layout: a 28 default walks any launch-era (pre-1.11.33) cdb at the wrong
        // stride and silently decodes the whole object table as garbage. Current retail always
        // announces 5 fields, so this default only matters for old files.
        var objectInfoSize = 21;


        while (chunksRemaining > 0)
        {
            if (!TryReadChunk(data, ref pos, out var type, out var body))
            {
                return false;
            }

            chunksRemaining--;
            if (type == ChunkType)
            {
                // A TYPE chunk only announces how many CLAS chunks follow; they are siblings, not nested.
                continue;
            }

            if (body.Length < 4)
            {
                continue;
            }

            var className = strings.GetValueOrDefault(BinaryPrimitives.ReadUInt32LittleEndian(body), string.Empty);

            if (type == ChunkClas)
            {
                ReadClassDefinition(body, className, ref objectInfoSize);
                CaptureControllerClassDefinition(body, className, strings);
            }
            else if (type == ChunkList || type == ChunkMapc)
            {
                ReadList(body, type, className, componentOwners, objectInfoSize);
            }
            else if (type == ChunkObjt || type == ChunkDiff)
            {
                // Object chunks that appear BEFORE the component table has been read describe the
                // file index itself, not components, and must not consume a table slot. Counting them
                // shifts every later pairing by the same amount — which does not fail loudly, it just
                // returns a neighbouring material's texture (measured: a 2-chunk lead-in shifted the
                // whole database and produced same-folder-wrong-file results).
                if (componentOwners.Count == 0)
                {
                    continue;
                }

                // Positional pairing: component chunk N belongs to component N, whatever its class.
                // The two file-index lead-in objects above are OBJT chunks too, but are not entries
                // in ComponentInfo and therefore are deliberately absent from this diagnostic count.
                ComponentChunkCount++;

                var entry = componentIndex < componentOwners.Count
                    ? componentOwners[componentIndex]
                    : default;
                componentIndex++;
                if (entry.Owner != 0)
                {
                    if (className == "BSBind::ControllerComponent")
                    {
                        // B22's controller addresses: a read of its own that rewinds the stream, so the reader below
                        // walks exactly the chunks it walked before.
                        CaptureControllerAddressKeys(
                            body,
                            entry.Owner,
                            type == ChunkDiff,
                            data,
                            pos,
                            chunksRemaining,
                            strings);
                        ReadControllerComponent(
                            body,
                            entry.Owner,
                            type == ChunkDiff,
                            data,
                            ref pos,
                            ref chunksRemaining,
                            strings);
                    }
                    else if (className == "BSBind::DirectoryComponent")
                    {
                        ReadBindingDirectoryComponent(
                            body,
                            entry.Owner,
                            type == ChunkDiff,
                            data,
                            ref pos,
                            ref chunksRemaining,
                            strings);
                    }
                    else
                    {
                        ReadComponent(body, className, entry.Owner, entry.Slot, type == ChunkDiff);
                    }
                }
            }
        }

        ComponentTableCount = componentOwners.Count;
        // A missing payload or an extra payload shifts the positional component pairing. Returning a
        // partial database would make the absent fields indistinguishable from CE2 defaults.
        return componentIndex == componentOwners.Count &&
               ComponentChunkCount == ComponentTableCount;
    }

    /// <summary>
    ///     B22: reads one <c>BSBind::DirectoryComponent</c> through the database's own class definitions (upDir is a
    ///     <c>BSBind::Directory</c>, a user class in the next USER or USRD chunk, whose Children map is the MAPC chunk
    ///     after it; the layout both census r4 readers read, 0 failures over 3,157 OBJT and 899 DIFF directories) and
    ///     keeps its UV binding nodes. Diagnostic only. A null upDir is an empty directory. A directory it cannot read
    ///     marks the owner unread and REWINDS the stream, so the main walk sees the chunks it took exactly as before this
    ///     reader existed: no component pairing moves and no object becomes malformed.
    /// </summary>
    private void ReadBindingDirectoryComponent(
        ReadOnlySpan<byte> body,
        uint owner,
        bool isDiff,
        ReadOnlySpan<byte> data,
        ref int streamPosition,
        ref uint chunksRemaining,
        IReadOnlyDictionary<uint, string> strings)
    {
        var startPosition = streamPosition;
        var startRemaining = chunksRemaining;
        var bodyPosition = 4; // component class reference
        if (!TryReadBindingClass(
                "BSBind::DirectoryComponent",
                body,
                ref bodyPosition,
                isDiff,
                data,
                ref streamPosition,
                ref chunksRemaining,
                strings,
                out var directory))
        {
            streamPosition = startPosition;
            chunksRemaining = startRemaining;
            _unreadBindingDirectoryObjects.Add(owner);
            return;
        }

        var nodes = new List<UvBindingNode>();
        CollectUvBindingNodes(directory, string.Empty, nodes);
        if (nodes.Count == 0)
        {
            return;
        }

        if (!_uvBindingNodesByObject.TryGetValue(owner, out var owned))
        {
            _uvBindingNodesByObject[owner] = owned = [];
        }

        owned.AddRange(nodes);
    }

    /// <summary>
    ///     B22's controller addresses: the first address element of every mapping of one
    ///     <c>BSBind::ControllerComponent</c>, read with the binding reader on COPIES of the stream position and chunk
    ///     count, so the stream is left exactly where it was for <see cref="ReadControllerComponent" />. A component it
    ///     cannot read adds nothing.
    /// </summary>
    private void CaptureControllerAddressKeys(
        ReadOnlySpan<byte> body,
        uint owner,
        bool isDiff,
        ReadOnlySpan<byte> data,
        int streamPosition,
        uint chunksRemaining,
        IReadOnlyDictionary<uint, string> strings)
    {
        var bodyPosition = 4; // component class reference
        if (!TryReadBindingClass(
                "BSBind::ControllerComponent",
                body,
                ref bodyPosition,
                isDiff,
                data,
                ref streamPosition,
                ref chunksRemaining,
                strings,
                out var component) ||
            BindingField(BindingField(component, "upControllers"), "MappingsA")?.Items is not { } mappings)
        {
            return;
        }

        foreach (var mapping in mappings)
        {
            if (BindingField(BindingField(mapping, "Address"), "Path")?.Items is not { Count: > 0 } path ||
                path[0]?.Scalar is not string key)
            {
                continue;
            }

            if (!_controllerAddressKeysByObject.TryGetValue(owner, out var keys))
            {
                _controllerAddressKeysByObject[owner] = keys = new HashSet<string>(StringComparer.Ordinal);
            }

            keys.Add(key);
        }
    }

    /// <summary>
    ///     Walks a read directory as census r4 walks it: a map's values under their keys, a Directory, DirectoryComponent
    ///     or Multiplex through its map and class fields, and every other class instance as one node under the nearest
    ///     map key. Keeps the MaterialPropertyNodes whose Binding moves a UV stream and every
    ///     MaterialUVStreamPropertyNode. Lists are not walked.
    /// </summary>
    private static void CollectUvBindingNodes(BindingValue? value, string key, List<UvBindingNode> nodes)
    {
        if (value is null)
        {
            return;
        }

        if (value.Pairs is { } pairs)
        {
            foreach (var (pairKey, pairValue) in pairs)
            {
                CollectUvBindingNodes(
                    pairValue,
                    Convert.ToString(pairKey?.Scalar, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
                    nodes);
            }

            return;
        }

        if (value.ClassName is not { } className || value.Fields is not { } fields)
        {
            return;
        }

        if (className is "BSBind::Directory" or "BSBind::DirectoryComponent" or "BSBind::Multiplex")
        {
            foreach (var field in fields.Values)
            {
                if (field is { Pairs: not null } or { Fields: not null })
                {
                    CollectUvBindingNodes(field, key, nodes);
                }
            }

            return;
        }

        if (className == "BSMaterialBinding::MaterialPropertyNode")
        {
            if (BindingField(value, "Binding")?.Scalar is string binding &&
                Array.IndexOf(UvPropertyBindings, binding) >= 0)
            {
                // An unset LayerIndex (a DIFF node that does not name it) is the field's zero default (Assumed).
                var layerIndex = BindingField(value, "LayerIndex")?.Scalar is ushort index ? index : 0;
                nodes.Add(new UvBindingNode(key, false, binding, layerIndex, 0));
            }

            return;
        }

        if (className == "BSMaterialBinding::MaterialUVStreamPropertyNode")
        {
            var streamId = FirstBindingScalar(BindingField(value, "StreamID")) is uint id ? id : 0u;
            var bindingType = BindingField(value, "BindingType")?.Scalar as string ?? string.Empty;
            nodes.Add(new UvBindingNode(key, true, "UVStream" + bindingType, 0, streamId));
        }
    }

    private static BindingValue? BindingField(BindingValue? value, string name)
    {
        return value?.Fields is { } fields && fields.TryGetValue(name, out var field) ? field : null;
    }

    /// <summary>A scalar, or the first field's scalar of a one-field wrapper class (UVStreamID → ID → Value).</summary>
    private static object? FirstBindingScalar(BindingValue? value)
    {
        for (var depth = 0; value is not null && depth < 8; depth++)
        {
            if (value.Scalar is not null)
            {
                return value.Scalar;
            }

            if (value.Fields is not { Count: > 0 } fields)
            {
                return null;
            }

            value = fields.Values.First();
        }

        return null;
    }

    /// <summary>
    ///     The binding reader's class read (Controllers' rule, plus census r4's two additions: a Map field and
    ///     <c>ClassReference</c>). Every nested chunk is taken only when its type is the one expected, so a failed read
    ///     never consumes an OBJT or DIFF; the caller rewinds on failure.
    /// </summary>
    private bool TryReadBindingClass(
        string className,
        ReadOnlySpan<byte> body,
        ref int bodyPosition,
        bool isDiff,
        ReadOnlySpan<byte> data,
        ref int streamPosition,
        ref uint chunksRemaining,
        IReadOnlyDictionary<uint, string> strings,
        out BindingValue? value)
    {
        value = null;
        if (className == "ClassReference")
        {
            // census r4 (measured on BSBind::ComponentProperty): a USER or USRD chunk holding u32 ClassReference,
            // u32 String, then the class name as a u16-length string.
            var referencePosition = 8;
            if (!TryTakeNestedChunk(data, ref streamPosition, ref chunksRemaining, ChunkUser, ChunkUserDiff, out _,
                    out var referenceBody) ||
                referenceBody.Length < 10 ||
                !TryReadControllerString(referenceBody, ref referencePosition, out var referenced))
            {
                return false;
            }

            value = new BindingValue { Scalar = referenced };
            return true;
        }

        if (!_controllerClassDefinitions.TryGetValue(className, out var definition))
        {
            return false;
        }

        if (!definition.IsUser)
        {
            return TryReadBindingFields(
                className, definition, body, ref bodyPosition, isDiff, data, ref streamPosition, ref chunksRemaining,
                strings, out value);
        }

        if (!TryTakeNestedChunk(data, ref streamPosition, ref chunksRemaining, ChunkUser, ChunkUserDiff,
                out var chunkType, out var userBody) ||
            userBody.Length < 8 ||
            !TryResolveControllerType(BinaryPrimitives.ReadUInt32LittleEndian(userBody), strings, out var declared) ||
            declared.ClassName != className ||
            !TryResolveControllerType(BinaryPrimitives.ReadUInt32LittleEndian(userBody[4..]), strings,
                out var converted) ||
            converted.ClassName != className)
        {
            return false;
        }

        var userPosition = 8;
        return TryReadBindingFields(
            className, definition, userBody, ref userPosition, chunkType == ChunkUserDiff, data, ref streamPosition,
            ref chunksRemaining, strings, out value);
    }

    private bool TryReadBindingFields(
        string className,
        ControllerClassDefinition definition,
        ReadOnlySpan<byte> body,
        ref int bodyPosition,
        bool isDiff,
        ReadOnlySpan<byte> data,
        ref int streamPosition,
        ref uint chunksRemaining,
        IReadOnlyDictionary<uint, string> strings,
        out BindingValue? value)
    {
        var fields = new Dictionary<string, BindingValue?>(StringComparer.Ordinal);
        value = new BindingValue { ClassName = className, Fields = fields };
        if (!isDiff)
        {
            foreach (var field in definition.Fields)
            {
                if (!TryReadBindingValue(
                        field.Type, body, ref bodyPosition, false, data, ref streamPosition, ref chunksRemaining,
                        strings, out var fieldValue))
                {
                    return false;
                }

                fields[field.Name] = fieldValue;
            }

            return true;
        }

        while (bodyPosition + 2 <= body.Length)
        {
            var fieldIndex = BinaryPrimitives.ReadUInt16LittleEndian(body[bodyPosition..]);
            bodyPosition += 2;
            if (fieldIndex == ushort.MaxValue)
            {
                return true;
            }

            if (fieldIndex >= definition.Fields.Length)
            {
                return false;
            }

            var field = definition.Fields[fieldIndex];
            if (!TryReadBindingValue(
                    field.Type, body, ref bodyPosition, true, data, ref streamPosition, ref chunksRemaining, strings,
                    out var fieldValue))
            {
                return false;
            }

            fields[field.Name] = fieldValue;
        }

        return false;
    }

    private bool TryReadBindingValue(
        ControllerValueType type,
        ReadOnlySpan<byte> body,
        ref int bodyPosition,
        bool isDiff,
        ReadOnlySpan<byte> data,
        ref int streamPosition,
        ref uint chunksRemaining,
        IReadOnlyDictionary<uint, string> strings,
        out BindingValue? value)
    {
        value = null;
        switch (type.Kind)
        {
            case ControllerValueKind.String:
            case ControllerValueKind.Bool:
            case ControllerValueKind.Float:
            case ControllerValueKind.Int8:
            case ControllerValueKind.UInt8:
            case ControllerValueKind.Int16:
            case ControllerValueKind.UInt16:
            case ControllerValueKind.Int32:
            case ControllerValueKind.UInt32:
            case ControllerValueKind.Int64:
            case ControllerValueKind.UInt64:
            case ControllerValueKind.Double:
                // Inline scalars consume no chunk: Controllers' own reader decodes them.
                if (!TryReadControllerValue(
                        type, body, ref bodyPosition, isDiff, data, ref streamPosition, ref chunksRemaining, strings,
                        out var scalar))
                {
                    return false;
                }

                value = new BindingValue { Scalar = scalar.Scalar };
                return true;
            case ControllerValueKind.Ref:
                if (bodyPosition + 4 > body.Length ||
                    !TryResolveControllerType(
                        BinaryPrimitives.ReadUInt32LittleEndian(body[bodyPosition..]), strings, out var referencedType))
                {
                    return false;
                }

                bodyPosition += 4;

                // A reference to no type is a null value (a null upDir: an empty directory).
                return referencedType.Kind == ControllerValueKind.None ||
                       TryReadBindingValue(
                           referencedType, body, ref bodyPosition, isDiff, data, ref streamPosition,
                           ref chunksRemaining, strings, out value);
            case ControllerValueKind.List:
                if (!TryTakeNestedChunk(data, ref streamPosition, ref chunksRemaining, ChunkList, ChunkList, out _,
                        out var listBody) ||
                    listBody.Length < 8 ||
                    !TryResolveControllerType(
                        BinaryPrimitives.ReadUInt32LittleEndian(listBody), strings, out var elementType))
                {
                    return false;
                }

                var count = BinaryPrimitives.ReadUInt32LittleEndian(listBody[4..]);
                if (count > 65_536)
                {
                    return false;
                }

                var listPosition = 8;
                var items = new List<BindingValue?>((int)count);
                for (var index = 0u; index < count; index++)
                {
                    if (!TryReadBindingValue(
                            elementType, listBody, ref listPosition, isDiff, data, ref streamPosition,
                            ref chunksRemaining, strings, out var item))
                    {
                        return false;
                    }

                    items.Add(item);
                }

                value = new BindingValue { Items = items };
                return true;
            case ControllerValueKind.Map:
                // census r4: the next MAPC chunk holds u32 key type, u32 value type, u32 count, then the pairs in the
                // parent's OBJT or DIFF form.
                if (!TryTakeNestedChunk(data, ref streamPosition, ref chunksRemaining, ChunkMapc, ChunkMapc, out _,
                        out var mapBody) ||
                    mapBody.Length < 12 ||
                    !TryResolveControllerType(
                        BinaryPrimitives.ReadUInt32LittleEndian(mapBody), strings, out var keyType) ||
                    !TryResolveControllerType(
                        BinaryPrimitives.ReadUInt32LittleEndian(mapBody[4..]), strings, out var valueType))
                {
                    return false;
                }

                var pairCount = BinaryPrimitives.ReadUInt32LittleEndian(mapBody[8..]);
                if (pairCount > 65_536)
                {
                    return false;
                }

                var mapPosition = 12;
                var pairs = new List<(BindingValue? Key, BindingValue? Value)>((int)pairCount);
                for (var index = 0u; index < pairCount; index++)
                {
                    if (!TryReadBindingValue(
                            keyType, mapBody, ref mapPosition, isDiff, data, ref streamPosition, ref chunksRemaining,
                            strings, out var pairKey) ||
                        !TryReadBindingValue(
                            valueType, mapBody, ref mapPosition, isDiff, data, ref streamPosition, ref chunksRemaining,
                            strings, out var pairValue))
                    {
                        return false;
                    }

                    pairs.Add((pairKey, pairValue));
                }

                value = new BindingValue { Pairs = pairs };
                return true;
            case ControllerValueKind.Class when type.ClassName is { } nestedClass:
                return TryReadBindingClass(
                    nestedClass, body, ref bodyPosition, isDiff, data, ref streamPosition, ref chunksRemaining,
                    strings, out value);
            default:
                return false;
        }
    }

    /// <summary>
    ///     Takes the next chunk of the stream only when its type is <paramref name="expected" /> or
    ///     <paramref name="alternative" />; otherwise nothing is consumed.
    /// </summary>
    private static bool TryTakeNestedChunk(
        ReadOnlySpan<byte> data,
        ref int streamPosition,
        ref uint chunksRemaining,
        uint expected,
        uint alternative,
        out uint type,
        out ReadOnlySpan<byte> body)
    {
        type = 0;
        body = default;
        if (chunksRemaining == 0 || streamPosition + 8 > data.Length)
        {
            return false;
        }

        var next = BinaryPrimitives.ReadUInt32LittleEndian(data[streamPosition..]);
        return (next == expected || next == alternative) &&
               TryReadNestedChunk(data, ref streamPosition, ref chunksRemaining, out type, out body);
    }

    private static StarfieldTerrainSettings.Fields? ReadTerrainSettings(ReadOnlySpan<byte> body, bool isDiff)
    {
        var position = 4;
        float? rotation = null;
        float? distance = null;
        ushort field = 0;
        while (true)
        {
            if (isDiff)
            {
                if (!TryReadFieldOrTerminator(body, ref position, out field, out var done)) return null;
                if (done) break;
            }
            else if (field == 7)
            {
                break;
            }

            switch (field)
            {
                case 0:
                    if (!TryReadByte(body, ref position, out _)) return null;
                    break;
                case 1:
                    if (!TryReadUInt16(body, ref position, out var size) || size > body.Length - position) return null;
                    position += size;
                    break;
                case >= 2 and <= 6:
                    if (!TryReadSingle(body, ref position, out var value) || !float.IsFinite(value)) return null;
                    if (field == 2) rotation = value;
                    if (field == 4) distance = value;
                    break;
                default:
                    return null;
            }
            field++;
        }

        return position == body.Length ? new StarfieldTerrainSettings.Fields(distance, rotation) : null;
    }

    /// <summary>
    ///     Dispatches one component payload by class. Only the classes that contribute to resolving a
    ///     surface are decoded; every other component is skipped wholesale (the chunk is
    ///     length-prefixed, so skipping costs nothing and unknown classes cannot desynchronise the
    ///     positional pairing).
    /// </summary>
    private void ReadComponent(ReadOnlySpan<byte> body, string className, uint owner, int slot, bool isDiff)
    {
        switch (className)
        {
            case "BSMaterial::TerrainSettingsComponent" when slot == 0:
                _terrainSettings.Set(owner, ReadTerrainSettings(body, isDiff));
                break;
            case "BSMaterial::DecalSettingsComponent" when slot == 0:
                _decalSettings.Set(owner, body, isDiff);
                break;
            case "BSMaterial::MRTextureFile":
                ReadTextureFile(body, owner, slot, isDiff, true);
                break;
            case "BSMaterial::TextureFile":
                ReadTextureFile(body, owner, slot, isDiff, false);
                break;

            // Each of these wraps a single BSComponentDB2::ID (a 4-byte dbID reference).
            case "BSMaterial::LayerID":
                if (TryReadIdComponent(body, isDiff, out var layerId))
                {
                    if (!_layersByObject.TryGetValue(owner, out var layers))
                    {
                        _layersByObject[owner] = layers = [];
                    }

                    layers[slot] = layerId;
                }
                else
                {
                    _malformedMaterialGraphObjects.Add(owner);
                }

                break;

            case "BSMaterial::BlenderID":
                if (TryReadIdComponent(body, isDiff, out var blenderId))
                {
                    if (blenderId != 0)
                    {
                        _blenderObjects.Add(blenderId);
                    }

                    if (!_blendersByObject.TryGetValue(owner, out var blenders))
                    {
                        _blendersByObject[owner] = blenders = [];
                    }

                    blenders[slot] = blenderId;
                }
                else
                {
                    _malformedMaterialGraphObjects.Add(owner);
                }

                break;

            case "BSMaterial::MaterialID":
                if (TryReadIdComponent(body, isDiff, out var materialId))
                {
                    _materialByLayer[owner] = materialId;
                    if (materialId != 0)
                    {
                        _materialObjects.Add(materialId);
                    }
                }
                else
                {
                    _malformedMaterialGraphObjects.Add(owner);
                }

                break;

            case "BSMaterial::TextureSetID":
                if (TryReadIdComponent(body, isDiff, out var textureSetId))
                {
                    _textureSetByMaterial[owner] = textureSetId;
                }
                else
                {
                    _malformedMaterialGraphObjects.Add(owner);
                }

                break;

            case "BSMaterial::UVStreamID":
                if (TryReadIdComponent(body, isDiff, out var uvStreamId))
                {
                    // Zero is an explicit reset to the constructor-default UV stream and must beat
                    // an inherited non-zero link, hence InheritedOrDefault rather than Inherited.
                    _uvStreamByObject[owner] = uvStreamId;
                }
                else
                {
                    _malformedUvObjects.Add(owner);
                }

                break;

            case "BSMaterial::Scale":
                ReadUvFloat2(
                    body,
                    owner,
                    isDiff,
                    _uvScaleXByObject,
                    _uvScaleYByObject);
                break;

            case "BSMaterial::Offset":
                ReadUvFloat2(
                    body,
                    owner,
                    isDiff,
                    _uvOffsetXByObject,
                    _uvOffsetYByObject);
                break;

            case "BSMaterial::TextureAddressModeComponent":
                if (slot == 0 &&
                    TryReadStringValue(body, isDiff, out var addressMode) &&
                    TryParseDefinedEnum(addressMode, out StarfieldMaterialTextureAddressMode parsedAddressMode))
                {
                    _uvAddressModeByObject[owner] = parsedAddressMode;
                }
                else if (slot == 0)
                {
                    _malformedUvObjects.Add(owner);
                }

                break;

            case "BSMaterial::Channel":
                if (slot == 0 &&
                    TryReadStringValue(body, isDiff, out var uvChannel) &&
                    TryParseDefinedEnum(uvChannel, out StarfieldMaterialUvChannel parsedUvChannel))
                {
                    _uvChannelByObject[owner] = parsedUvChannel;
                }
                else if (slot == 0)
                {
                    _malformedUvObjects.Add(owner);
                }

                break;

            case "BSMaterial::ShaderRouteComponent":
                if (slot == 0 &&
                    TryReadStringValue(body, isDiff, out var shaderRoute) &&
                    TryParseDefinedEnum(shaderRoute, out StarfieldMaterialShaderRoute parsedShaderRoute))
                {
                    _shaderRouteByObject[owner] = parsedShaderRoute;
                }
                else if (slot == 0)
                {
                    _malformedShaderRouteObjects.Add(owner);
                }

                break;

            case "BSMaterial::ShaderModelComponent":
                if (slot == 0 && TryReadStringValue(body, isDiff, out var shaderModel))
                {
                    _shaderModelByObject[owner] = shaderModel;
                    if (IsObjectTypeRootedAt(owner, LayeredMaterialsRootFileCrc))
                    {
                        // libfo76utils readShaderModelComponent writes the same flag as ParamBool.
                        // Retain this object's component-list order; effective base-to-derived
                        // replacement is replayed by ResolveRootTwoSided.
                        SetTwoSidedSetter(
                            owner,
                            TwoSidedSetterKind.ShaderModel,
                            ShaderModelForcesTwoSided(shaderModel));
                    }
                }
                else if (slot == 0)
                {
                    _malformedShaderModelObjects.Add(owner);
                    if (IsObjectTypeRootedAt(owner, LayeredMaterialsRootFileCrc))
                    {
                        _malformedTwoSidedObjects.Add(owner);
                    }
                }

                break;

            case "BSMaterial::TextureReplacement":
                ReadTextureReplacement(body, owner, slot, isDiff);
                break;

            // A standalone Color component belongs to the layer-material object (object type 4 in
            // the reference implementation). TextureReplacement embeds the same class but reaches
            // its colour through ReadTextureReplacement above, so the two cannot alias here.
            case "BSMaterial::Color":
                if (slot == 0 && TryReadColorComponent(body, isDiff, out var color))
                {
                    _materialColorByObject[owner] = color;
                }

                break;

            case "BSMaterial::MaterialOverrideColorTypeComponent":
                if (slot == 0 && TryReadStringValue(body, isDiff, out var mode))
                {
                    if (mode.Equals("Multiply", StringComparison.OrdinalIgnoreCase))
                    {
                        _materialColorModeByObject[owner] = StarfieldMaterialColorOverrideMode.Multiply;
                    }
                    else if (mode.Equals("Lerp", StringComparison.OrdinalIgnoreCase))
                    {
                        _materialColorModeByObject[owner] = StarfieldMaterialColorOverrideMode.Lerp;
                    }
                }

                break;

            // ParamBool slot 0 is type-dependent. ResolveBaseColorPolicy reaches only a LayerID's
            // MaterialID target (type 4), while a root CE2Material (type 1) writes Flag_TwoSided.
            // Keep both interpretations owner-typed so neither can leak into the other.
            // SF-LAYERS also keeps EVERY slot's value per (owner, slot) for the blender stack, raw, and an unreadable
            // component as malformed for that (owner, slot), replacing an earlier value (the later component wins). A
            // DIFF that changes no field (its first field word is the terminator) changes nothing (CV-1).
            case "BSMaterial::ParamBool":
                if (TryReadBoolValue(body, isDiff, out var paramValue))
                {
                    _paramBoolByObjectSlot[(owner, slot)] = paramValue;
                    _malformedParamBoolObjectSlots.Remove((owner, slot));
                    if (slot == 0)
                    {
                        _materialUsesVertexColorByObject[owner] = paramValue;
                        if (IsObjectTypeRootedAt(owner, LayeredMaterialsRootFileCrc))
                        {
                            SetTwoSidedSetter(owner, TwoSidedSetterKind.ParamBool, paramValue);
                        }
                    }
                }
                else
                {
                    if (!IsFieldlessDiff(body, isDiff))
                    {
                        _malformedParamBoolObjectSlots.Add((owner, slot));
                        _paramBoolByObjectSlot.Remove((owner, slot));
                    }

                    if (slot == 0 && IsObjectTypeRootedAt(owner, LayeredMaterialsRootFileCrc))
                    {
                        _malformedTwoSidedObjects.Add(owner);
                    }
                }

                break;

            // FlipbookComponent is a five-field component on the layer-material object (type 4).
            // Field 0 is IsAFlipbook. DIFF fields are indexed but not guaranteed to be ordered, so
            // its dedicated reader walks every known field rather than assuming field 0 comes first.
            case "BSMaterial::FlipbookComponent":
                if (TryReadFlipbookEnabled(body, isDiff, out var isFlipbook))
                {
                    _materialIsFlipbookByObject[owner] = isFlipbook;
                }

                break;

            case "BSMaterial::ColorChannelTypeComponent":
                if (slot == 0 && TryReadStringValue(body, isDiff, out var channel) &&
                    TryParseColorChannel(channel, out var parsedChannel))
                {
                    _colorChannelByBlender[owner] = parsedChannel;
                }

                break;

            // SF-LAYERS R3: a blender's mode, by NAME (Starfield.exe's BSMaterial::BlendMode, C7). A numeric
            // string is not a name. Unknown or unreadable values are kept as "unknown" so they hide a base's mode.
            case "BSMaterial::BlendModeComponent":
                if (slot == 0)
                {
                    if (TryReadStringValue(body, isDiff, out var layerBlendMode) &&
                        TryParseLayerBlendMode(layerBlendMode, out var parsedLayerBlendMode))
                    {
                        _blendModeByObject[owner] = parsedLayerBlendMode;
                        _unknownBlendModeObjects.Remove(owner);
                    }
                    else
                    {
                        _unknownBlendModeObjects.Add(owner);
                        _blendModeByObject.Remove(owner);
                    }
                }

                break;

            // SF-LAYERS R3: one-field float components, every slot, as authored (C8: never interpreted here). An
            // unreadable one is malformed for its (owner, slot) and replaces an earlier value (the later one wins). A DIFF
            // that changes no field (its first field word is the terminator) changes nothing (CV-1).
            case "BSMaterial::MaterialParamFloat":
                if (TryReadFloatValue(body, isDiff, out var paramFloatValue))
                {
                    _paramFloatByObjectSlot[(owner, slot)] = paramFloatValue;
                    _malformedParamFloatObjectSlots.Remove((owner, slot));
                }
                else if (!IsFieldlessDiff(body, isDiff))
                {
                    _malformedParamFloatObjectSlots.Add((owner, slot));
                    _paramFloatByObjectSlot.Remove((owner, slot));
                }

                break;

            // Counted only (SF-LAYERS O-5). BlendParamBool is not a class in the retail database.
            case "BSMaterial::BlendParamFloat":
            case "BSMaterial::BlendParamBool":
                _blendParamComponentsByObject[owner] = _blendParamComponentsByObject.GetValueOrDefault(owner) + 1;
                break;

            case "BSMaterial::AlphaSettingsComponent":
                if (slot == 0)
                {
                    ReadAlphaSettingsComponent(body, owner, isDiff);
                }

                break;

            case "BSMaterial::EffectSettingsComponent":
                if (slot == 0)
                {
                    ReadEffectSettingsComponent(body, owner, isDiff);
                }

                break;

            case "BSMaterial::OpacityComponent":
                if (slot == 0)
                {
                    ReadEffectOpacityComponent(body, owner, isDiff);
                }

                break;

            case "BSMaterial::LayeredEdgeFalloffComponent":
                if (slot == 0)
                {
                    // The active mask is view-dependent alpha/RGB composition. Mere presence is
                    // retained so the bounded core-glTF effect lane can fail closed.
                    _layeredEdgeFalloffObjects.Add(owner);
                }

                break;
        }
    }

    /// <summary>
    ///     Reads the exact EffectSettings members used by alpha blending. Packed objects contain all
    ///     fields; DIFF objects may replace an arbitrary subset, so ignored fields are still walked
    ///     according to their reflected wire types before the selected values are stored.
    /// </summary>
    private void ReadEffectSettingsComponent(
        ReadOnlySpan<byte> body,
        uint owner,
        bool isDiff)
    {
        _effectSettingsObjects.Add(owner);
        var pos = 4;
        if (!isDiff)
        {
            // Ignored fields are walked in runs by wire type (TrySkipBytes/TrySkipSingles); the
            // named reads below are the only values this decoder keeps.
            if (!TrySkipBytes(body, ref pos, 2) || // UseFallOff, UseRGBFallOff
                !TrySkipSingles(body, ref pos, 4) ||
                !TryReadByte(body, ref pos, out var vertexColor) ||
                !TrySkipBytes(body, ref pos, 1) ||
                !TrySkipSingles(body, ref pos, 1) ||
                !TrySkipBytes(body, ref pos, 2) ||
                !TrySkipSingles(body, ref pos, 1) ||
                !TrySkipBytes(body, ref pos, 4) ||
                !TryReadByte(body, ref pos, out var isGlass) ||
                !TryReadByte(body, ref pos, out var frosting) ||
                !TrySkipSingles(body, ref pos, 2) ||
                !TryReadSingle(body, ref pos, out var materialAlpha) ||
                !TrySkipBytes(body, ref pos, 2) ||
                !TryReadLengthPrefixedString(body, ref pos, out var blendMode) ||
                !TrySkipBytes(body, ref pos, 1) ||
                !TrySkipSingles(body, ref pos, 7) ||
                !TrySkipBytes(body, ref pos, 3))
            {
                _malformedEffectSettingsObjects.Add(owner);
                return;
            }

            // Launch-era objects end in UInt16 DepthBiasInUlp (field 32). Newer objects insert
            // ForceRenderBeforeClouds (field 32) before the same UInt16 (field 33).
            var tailLength = body.Length - pos;
            if ((tailLength == 3 && !TryReadByte(body, ref pos, out _)) ||
                tailLength is not (2 or 3) ||
                !TryReadUInt16(body, ref pos, out _) ||
                pos != body.Length ||
                !TryParseDefinedEnum(blendMode, out StarfieldMaterialEffectBlendMode parsedBlendMode))
            {
                _malformedEffectSettingsObjects.Add(owner);
                return;
            }

            _effectUsesVertexColorByObject[owner] = vertexColor != 0;
            _effectIsGlassByObject[owner] = isGlass != 0;
            _effectHasFrostingByObject[owner] = frosting != 0;
            _effectMaterialAlphaByObject[owner] = materialAlpha;
            _effectBlendModeByObject[owner] = parsedBlendMode;
            return;
        }

        while (TryReadFieldOrTerminator(body, ref pos, out var field, out var terminated))
        {
            if (terminated)
            {
                if (pos == body.Length)
                {
                    return;
                }

                break;
            }

            switch (field)
            {
                case 6 when TryReadByte(body, ref pos, out var vertexColor):
                    _effectUsesVertexColorByObject[owner] = vertexColor != 0;
                    break;
                case 16 when TryReadByte(body, ref pos, out var isGlass):
                    _effectIsGlassByObject[owner] = isGlass != 0;
                    break;
                case 17 when TryReadByte(body, ref pos, out var frosting):
                    _effectHasFrostingByObject[owner] = frosting != 0;
                    break;
                case 20 when TryReadSingle(body, ref pos, out var materialAlpha):
                    _effectMaterialAlphaByObject[owner] = materialAlpha;
                    break;
                case 23 when TryReadLengthPrefixedString(body, ref pos, out var blendMode):
                    if (!TryParseDefinedEnum(
                            blendMode,
                            out StarfieldMaterialEffectBlendMode parsedBlendMode))
                    {
                        _malformedEffectSettingsObjects.Add(owner);
                        return;
                    }

                    _effectBlendModeByObject[owner] = parsedBlendMode;
                    break;
                case 28:
                    // BackLightingTintColor → Color.Value → indexed XMFLOAT4.
                    if (!TryReadFieldOrTerminator(
                            body, ref pos, out var colorField, out var colorTerminated) ||
                        colorTerminated || colorField != 0 ||
                        !TryReadIndexedFloat4(body, ref pos, out _) ||
                        !TryConsumeTerminator(body, ref pos))
                    {
                        _malformedEffectSettingsObjects.Add(owner);
                        return;
                    }

                    break;
                case 0 or 1 or 7 or 9 or 10 or 12 or 13 or 14 or 15 or 21 or 22 or 24 or 29 or 30 or 31
                    when TryReadByte(body, ref pos, out _):
                    break;
                case 2 or 3 or 4 or 5 or 8 or 11 or 18 or 19 or 25 or 26 or 27
                    when TryReadSingle(body, ref pos, out _):
                    break;
                case 32 when _classFieldCounts.GetValueOrDefault(
                                 "BSMaterial::EffectSettingsComponent") >= 34 &&
                             TryReadByte(body, ref pos, out _):
                    break;
                case 32 when TryReadUInt16(body, ref pos, out _):
                case 33 when TryReadUInt16(body, ref pos, out _):
                    break;
                default:
                    _malformedEffectSettingsObjects.Add(owner);
                    return;
            }
        }

        _malformedEffectSettingsObjects.Add(owner);
    }

    /// <summary>Reads the Effect-route opacity layer selectors needed by single-layer glass.</summary>
    private void ReadEffectOpacityComponent(
        ReadOnlySpan<byte> body,
        uint owner,
        bool isDiff)
    {
        _effectOpacityObjects.Add(owner);
        var pos = 4;
        if (!isDiff)
        {
            if (!TryReadLengthPrefixedString(body, ref pos, out var sourceLayer) ||
                !TryReadByte(body, ref pos, out var secondActive) ||
                !TryReadLengthPrefixedString(body, ref pos, out _) ||
                !TryReadLengthPrefixedString(body, ref pos, out _) ||
                !TryReadLengthPrefixedString(body, ref pos, out _) ||
                !TryReadByte(body, ref pos, out var thirdActive) ||
                !TryReadLengthPrefixedString(body, ref pos, out _) ||
                !TryReadLengthPrefixedString(body, ref pos, out _) ||
                !TryReadLengthPrefixedString(body, ref pos, out _) ||
                !TryReadSingle(body, ref pos, out _) ||
                pos != body.Length ||
                !TryParseMaterialLayer(sourceLayer, out var parsedLayer))
            {
                _malformedEffectOpacityObjects.Add(owner);
                return;
            }

            _effectOpacitySourceLayerByObject[owner] = parsedLayer;
            _effectOpacitySecondLayerActiveByObject[owner] = secondActive != 0;
            _effectOpacityThirdLayerActiveByObject[owner] = thirdActive != 0;
            return;
        }

        while (TryReadFieldOrTerminator(body, ref pos, out var field, out var terminated))
        {
            if (terminated)
            {
                if (pos == body.Length)
                {
                    return;
                }

                break;
            }

            switch (field)
            {
                case 0 when TryReadLengthPrefixedString(body, ref pos, out var sourceLayer):
                    if (!TryParseMaterialLayer(sourceLayer, out var parsedLayer))
                    {
                        _malformedEffectOpacityObjects.Add(owner);
                        return;
                    }

                    _effectOpacitySourceLayerByObject[owner] = parsedLayer;
                    break;
                case 1 when TryReadByte(body, ref pos, out var secondActive):
                    _effectOpacitySecondLayerActiveByObject[owner] = secondActive != 0;
                    break;
                case 5 when TryReadByte(body, ref pos, out var thirdActive):
                    _effectOpacityThirdLayerActiveByObject[owner] = thirdActive != 0;
                    break;
                case 2 or 3 or 4 or 6 or 7 or 8
                    when TryReadLengthPrefixedString(body, ref pos, out _):
                    break;
                case 9 when TryReadSingle(body, ref pos, out _):
                    break;
                default:
                    _malformedEffectOpacityObjects.Add(owner);
                    return;
            }
        }

        _malformedEffectOpacityObjects.Add(owner);
    }

    /// <summary>
    ///     Reads CE2's root-material AlphaSettings component. OBJT stores every field sequentially;
    ///     DIFF prefixes only the changed fields with u16 indices, including the nested
    ///     AlphaBlenderSettings/UVStreamID structures. Values land in per-field maps so a partial
    ///     derived component inherits all untouched fields from its base object.
    /// </summary>
    private void ReadAlphaSettingsComponent(
        ReadOnlySpan<byte> body,
        uint owner,
        bool isDiff)
    {
        _alphaSettingsObjects.Add(owner);
        var pos = 4;
        if (!isDiff)
        {
            if (!TryReadByte(body, ref pos, out var hasOpacity) ||
                !TryReadSingle(body, ref pos, out var threshold) ||
                !TryReadLengthPrefixedString(body, ref pos, out var sourceLayer) ||
                !TryReadLengthPrefixedString(body, ref pos, out var mode) ||
                !TryReadByte(body, ref pos, out var detailMask) ||
                !TryReadByte(body, ref pos, out var vertexColor) ||
                !TryReadLengthPrefixedString(body, ref pos, out var vertexChannel) ||
                !TryReadUInt32(body, ref pos, out var uvStream) ||
                !TryReadSingle(body, ref pos, out var heightThreshold) ||
                !TryReadSingle(body, ref pos, out var heightFactor) ||
                !TryReadSingle(body, ref pos, out var position) ||
                !TryReadSingle(body, ref pos, out var contrast) ||
                !TryReadByte(body, ref pos, out var dithered))
            {
                _malformedAlphaSettingsObjects.Add(owner);
                return;
            }

            if (pos != body.Length)
            {
                _malformedAlphaSettingsObjects.Add(owner);
                return;
            }

            if (!TryParseMaterialLayer(sourceLayer, out var layer) ||
                !TryParseAlphaBlenderMode(mode, out var parsedMode) ||
                !TryParseColorChannel(vertexChannel, out var parsedChannel))
            {
                _malformedAlphaSettingsObjects.Add(owner);
                return;
            }

            _alphaHasOpacityByObject[owner] = hasOpacity != 0;
            _alphaThresholdByObject[owner] = threshold;
            _alphaSourceLayerByObject[owner] = layer;
            _alphaBlenderModeByObject[owner] = parsedMode;
            _alphaUsesDetailBlendMaskByObject[owner] = detailMask != 0;
            _alphaUsesVertexColorByObject[owner] = vertexColor != 0;
            _alphaVertexColorChannelByObject[owner] = parsedChannel;
            _alphaUvStreamByObject[owner] = uvStream;
            _alphaHeightBlendThresholdByObject[owner] = heightThreshold;
            _alphaHeightBlendFactorByObject[owner] = heightFactor;
            _alphaPositionByObject[owner] = position;
            _alphaContrastByObject[owner] = contrast;
            _alphaUsesDitheredTransparencyByObject[owner] = dithered != 0;
            return;
        }

        while (TryReadFieldOrTerminator(body, ref pos, out var field, out var terminated))
        {
            if (terminated)
            {
                if (pos == body.Length)
                {
                    return;
                }

                _malformedAlphaSettingsObjects.Add(owner);
                return;
            }

            switch (field)
            {
                case 0 when TryReadByte(body, ref pos, out var hasOpacity):
                    _alphaHasOpacityByObject[owner] = hasOpacity != 0;
                    break;
                case 1 when TryReadSingle(body, ref pos, out var threshold):
                    _alphaThresholdByObject[owner] = threshold;
                    break;
                case 2 when TryReadLengthPrefixedString(body, ref pos, out var sourceLayer):
                    if (!TryParseMaterialLayer(sourceLayer, out var layer))
                    {
                        _malformedAlphaSettingsObjects.Add(owner);
                        return;
                    }

                    _alphaSourceLayerByObject[owner] = layer;
                    break;
                case 3:
                    if (!ReadAlphaBlenderSettingsDiff(body, ref pos, owner))
                    {
                        _malformedAlphaSettingsObjects.Add(owner);
                        return;
                    }

                    break;
                case 4 when TryReadByte(body, ref pos, out var dithered):
                    _alphaUsesDitheredTransparencyByObject[owner] = dithered != 0;
                    break;
                default:
                    _malformedAlphaSettingsObjects.Add(owner);
                    return;
            }
        }

        _malformedAlphaSettingsObjects.Add(owner);
    }

    private bool ReadAlphaBlenderSettingsDiff(
        ReadOnlySpan<byte> body,
        ref int pos,
        uint owner)
    {
        while (TryReadFieldOrTerminator(body, ref pos, out var field, out var terminated))
        {
            if (terminated)
            {
                return true;
            }

            switch (field)
            {
                case 0 when TryReadLengthPrefixedString(body, ref pos, out var mode):
                    if (!TryParseAlphaBlenderMode(mode, out var parsedMode))
                    {
                        return false;
                    }

                    _alphaBlenderModeByObject[owner] = parsedMode;
                    break;
                case 1 when TryReadByte(body, ref pos, out var detailMask):
                    _alphaUsesDetailBlendMaskByObject[owner] = detailMask != 0;
                    break;
                case 2 when TryReadByte(body, ref pos, out var vertexColor):
                    _alphaUsesVertexColorByObject[owner] = vertexColor != 0;
                    break;
                case 3 when TryReadLengthPrefixedString(body, ref pos, out var vertexChannel):
                    if (!TryParseColorChannel(vertexChannel, out var parsedChannel))
                    {
                        return false;
                    }

                    _alphaVertexColorChannelByObject[owner] = parsedChannel;
                    break;
                case 4:
                    // AlphaBlenderSettings field 4 is UVStreamID, whose field 0 is itself a
                    // BSComponentDB2::ID. DIFF therefore contributes TWO nested field-0 indices
                    // and TWO nested terminators around the dbID before the blender fields resume.
                    if (!TryReadFieldOrTerminator(
                            body, ref pos, out var uvStreamField, out var uvStreamTerminated) ||
                        uvStreamTerminated || uvStreamField != 0 ||
                        !TryReadFieldOrTerminator(
                            body, ref pos, out var idField, out var idTerminated) ||
                        idTerminated || idField != 0 ||
                        !TryReadUInt32(body, ref pos, out var uvStream) ||
                        !TryConsumeTerminator(body, ref pos) ||
                        !TryConsumeTerminator(body, ref pos))
                    {
                        return false;
                    }

                    _alphaUvStreamByObject[owner] = uvStream;
                    break;
                case 5 when TryReadSingle(body, ref pos, out var heightThreshold):
                    _alphaHeightBlendThresholdByObject[owner] = heightThreshold;
                    break;
                case 6 when TryReadSingle(body, ref pos, out var heightFactor):
                    _alphaHeightBlendFactorByObject[owner] = heightFactor;
                    break;
                case 7 when TryReadSingle(body, ref pos, out var position):
                    _alphaPositionByObject[owner] = position;
                    break;
                case 8 when TryReadSingle(body, ref pos, out var contrast):
                    _alphaContrastByObject[owner] = contrast;
                    break;
                default:
                    return false;
            }
        }

        return false;
    }

    /// <summary>
    ///     Reads the dbID out of a component whose sole field is a <c>BSComponentDB2::ID</c>.
    ///     <para>
    ///         <c>OBJT</c> packs fields sequentially, so the ID is simply the dword after the class
    ///         reference. <c>DIFF</c> prefixes every field with a u16 index and closes with 0xFFFF, and
    ///         because <c>BSComponentDB2::ID</c> is itself a class its single field is nested the same
    ///         way — hence TWO index words before the value.
    ///     </para>
    /// </summary>
    private static bool TryReadIdComponent(ReadOnlySpan<byte> body, bool isDiff, out uint dbId)
    {
        dbId = 0;
        var pos = 4; // past the class-name dword

        if (isDiff)
        {
            // Outer field 0 (ID), then the nested BSComponentDB2::ID's own field 0 (Value).
            if (pos + 4 > body.Length ||
                BinaryPrimitives.ReadUInt16LittleEndian(body[pos..]) != 0 ||
                BinaryPrimitives.ReadUInt16LittleEndian(body[(pos + 2)..]) != 0)
            {
                return false;
            }

            pos += 4;
        }

        if (pos + 4 > body.Length)
        {
            return false;
        }

        dbId = BinaryPrimitives.ReadUInt32LittleEndian(body[pos..]);
        return true;
    }

    /// <summary>Reads a one-field Bool component in packed OBJT or indexed DIFF form.</summary>
    private static bool TryReadBoolValue(ReadOnlySpan<byte> body, bool isDiff, out bool value)
    {
        value = false;
        var pos = 4;
        if (isDiff)
        {
            if (pos + 2 > body.Length || BinaryPrimitives.ReadUInt16LittleEndian(body[pos..]) != 0)
            {
                return false;
            }

            pos += 2;
        }

        if (pos >= body.Length)
        {
            return false;
        }

        value = body[pos] != 0;
        return true;
    }

    /// <summary>Reads a one-field Float component in packed OBJT or indexed DIFF form.</summary>
    private static bool TryReadFloatValue(ReadOnlySpan<byte> body, bool isDiff, out float value)
    {
        value = 0f;
        var pos = 4;
        if (isDiff)
        {
            if (pos + 2 > body.Length || BinaryPrimitives.ReadUInt16LittleEndian(body[pos..]) != 0)
            {
                return false;
            }

            pos += 2;
        }

        return TryReadSingle(body, ref pos, out value);
    }

    /// <summary>
    ///     True for an indexed DIFF body whose first field word is the 0xFFFF terminator: a one-field component that
    ///     changes no field, so the base's value stays in force (SF-LAYERS CV-1: the format's DIFF rule, a DIFF names
    ///     only the fields it changes; how Starfield.exe applies a fieldless MaterialParamFloat or ParamBool DIFF is not read (Inferred)). A DIFF that
    ///     names field 0 and cannot be read, or names another field, is not fieldless; a packed OBJT body never is.
    /// </summary>
    private static bool IsFieldlessDiff(ReadOnlySpan<byte> body, bool isDiff)
    {
        return isDiff && body.Length >= 6 && BinaryPrimitives.ReadUInt16LittleEndian(body[4..]) == ushort.MaxValue;
    }

    /// <summary>
    ///     Maps a BlendModeComponent string to Starfield.exe's <c>BSMaterial::BlendMode</c> ordinal by exact name,
    ///     case ignored (SF-LAYERS C7). Unlike <see cref="TryParseDefinedEnum{T}" /> it accepts no numeric string.
    /// </summary>
    private static bool TryParseLayerBlendMode(string value, out StarfieldLayerBlendMode mode)
    {
        foreach (var (name, candidate) in LayerBlendModeNames)
        {
            if (string.Equals(value, name, StringComparison.OrdinalIgnoreCase))
            {
                mode = candidate;
                return true;
            }
        }

        mode = default;
        return false;
    }

    /// <summary>
    ///     Reads FlipbookComponent field 0 (<c>IsAFlipbook</c>). Unlike a one-field component, its
    ///     DIFF may contain any of the other four fields before field 0, and reflected field order is
    ///     not a wire-format guarantee. If field 0 is absent, return false so inheritance remains in
    ///     force for the material object.
    /// </summary>
    private static bool TryReadFlipbookEnabled(
        ReadOnlySpan<byte> body,
        bool isDiff,
        out bool value)
    {
        value = false;
        var pos = 4;
        if (!isDiff)
        {
            if (!TryReadByte(body, ref pos, out var packed))
            {
                return false;
            }

            value = packed != 0;
            return true;
        }

        while (TryReadFieldIndex(body, ref pos, out var field))
        {
            switch (field)
            {
                case 0 when TryReadByte(body, ref pos, out var enabled):
                    value = enabled != 0;
                    return true;
                case 1 when TryReadUInt32(body, ref pos, out _):
                case 2 when TryReadUInt32(body, ref pos, out _):
                case 3 when TryReadSingle(body, ref pos, out _):
                case 4 when TryReadByte(body, ref pos, out _):
                    break;
                default:
                    return false;
            }
        }

        return false;
    }

    /// <summary>Reads a one-field String component in packed OBJT or indexed DIFF form.</summary>
    private static bool TryReadStringValue(ReadOnlySpan<byte> body, bool isDiff, out string value)
    {
        value = string.Empty;
        var pos = 4;
        if (isDiff)
        {
            if (pos + 2 > body.Length || BinaryPrimitives.ReadUInt16LittleEndian(body[pos..]) != 0)
            {
                return false;
            }

            pos += 2;
        }

        if (pos + 2 > body.Length)
        {
            return false;
        }

        var length = BinaryPrimitives.ReadUInt16LittleEndian(body[pos..]);
        pos += 2;
        if (length == 0 || pos + length > body.Length)
        {
            return false;
        }

        value = Encoding.ASCII.GetString(body.Slice(pos, length)).TrimEnd('\0', ' ');
        return value.Length > 0;
    }

    /// <summary>Reads a standalone <c>BSMaterial::Color</c> component.</summary>
    private static bool TryReadColorComponent(ReadOnlySpan<byte> body, bool isDiff, out Vector4 color)
    {
        color = default;
        if (isDiff)
        {
            // Outer field 0 is Color.Value (an XMFLOAT4); its x/y/z/w fields are indexed in turn.
            var pos = 4;
            if (pos + 2 > body.Length || BinaryPrimitives.ReadUInt16LittleEndian(body[pos..]) != 0)
            {
                return false;
            }

            pos += 2;
            return TryReadIndexedFloat4(body, ref pos, out color);
        }

        // Packed OBJT: class reference followed directly by XMFLOAT4 x/y/z/w.
        if (body.Length < 4 + 16)
        {
            return false;
        }

        color = new Vector4(
            BitConverter.ToSingle(body.Slice(4, 4)),
            BitConverter.ToSingle(body.Slice(8, 4)),
            BitConverter.ToSingle(body.Slice(12, 4)),
            BitConverter.ToSingle(body.Slice(16, 4)));
        return true;
    }

    /// <summary>
    ///     Reads Scale/Offset's nested XMFLOAT2. Each coordinate is stored independently because a
    ///     DIFF can change only one nested member while inheriting the other coordinate.
    /// </summary>
    private void ReadUvFloat2(
        ReadOnlySpan<byte> body,
        uint owner,
        bool isDiff,
        Dictionary<uint, float> xByObject,
        Dictionary<uint, float> yByObject)
    {
        var pos = 4;
        float? x = null;
        float? y = null;
        if (!isDiff)
        {
            if (!TryReadSingle(body, ref pos, out var packedX) ||
                !TryReadSingle(body, ref pos, out var packedY))
            {
                _malformedUvObjects.Add(owner);
                return;
            }

            x = packedX;
            y = packedY;
        }
        else
        {
            // Component field 0 is Value (XMFLOAT2); its x/y members are indexed again.
            if (!TryReadFieldIndex(body, ref pos, out var outerField) || outerField != 0)
            {
                _malformedUvObjects.Add(owner);
                return;
            }

            while (TryReadFieldIndex(body, ref pos, out var field))
            {
                switch (field)
                {
                    case 0 when TryReadSingle(body, ref pos, out var changedX):
                        x = changedX;
                        break;
                    case 1 when TryReadSingle(body, ref pos, out var changedY):
                        y = changedY;
                        break;
                    default:
                        _malformedUvObjects.Add(owner);
                        return;
                }
            }

            if (!x.HasValue && !y.HasValue)
            {
                _malformedUvObjects.Add(owner);
                return;
            }
        }

        if (x.HasValue)
        {
            xByObject[owner] = x.Value;
        }

        if (y.HasValue)
        {
            yByObject[owner] = y.Value;
        }
    }

    private static bool TryParseDefinedEnum<T>(string value, out T parsed)
        where T : struct, Enum
    {
        return Enum.TryParse(value, true, out parsed) && Enum.IsDefined(parsed);
    }

    private static bool TryParseColorChannel(string value, out StarfieldMaterialColorChannel channel)
    {
        if (Enum.TryParse(value, true, out channel) &&
            Enum.IsDefined(channel))
        {
            return true;
        }

        channel = default;
        return false;
    }

    private static bool TryParseAlphaBlenderMode(
        string value,
        out StarfieldMaterialAlphaBlenderMode mode)
    {
        if (Enum.TryParse(value, true, out mode) && Enum.IsDefined(mode))
        {
            return true;
        }

        mode = default;
        return false;
    }

    private static bool TryParseMaterialLayer(string value, out int layer)
    {
        const string prefix = "MATERIAL_LAYER_";
        layer = 0;
        if (value.Length != prefix.Length + 1 ||
            !value.StartsWith(prefix, StringComparison.Ordinal) ||
            value[^1] is < '0' or > '7')
        {
            return false;
        }

        layer = value[^1] - '0';
        return true;
    }

    private static bool TryReadFieldIndex(
        ReadOnlySpan<byte> body,
        ref int pos,
        out ushort field)
    {
        field = ushort.MaxValue;
        if (pos + 2 > body.Length)
        {
            return false;
        }

        field = BinaryPrimitives.ReadUInt16LittleEndian(body[pos..]);
        pos += 2;
        return field != ushort.MaxValue;
    }

    private static bool TryReadFieldOrTerminator(
        ReadOnlySpan<byte> body,
        ref int pos,
        out ushort field,
        out bool terminated)
    {
        field = ushort.MaxValue;
        terminated = false;
        if (pos + 2 > body.Length)
        {
            return false;
        }

        field = BinaryPrimitives.ReadUInt16LittleEndian(body[pos..]);
        pos += 2;
        terminated = field == ushort.MaxValue;
        return true;
    }

    private static bool TryConsumeTerminator(ReadOnlySpan<byte> body, ref int pos)
    {
        if (pos + 2 > body.Length ||
            BinaryPrimitives.ReadUInt16LittleEndian(body[pos..]) != ushort.MaxValue)
        {
            return false;
        }

        pos += 2;
        return true;
    }

    private static bool TryReadByte(ReadOnlySpan<byte> body, ref int pos, out byte value)
    {
        value = 0;
        if ((uint)pos >= (uint)body.Length)
        {
            return false;
        }

        value = body[pos++];
        return true;
    }

    /// <summary>
    ///     Walks <paramref name="count" /> ignored Bool/UInt8 fields. An OBJT body is a flat
    ///     serialization with no field tags, so ignored fields must still be consumed by wire type
    ///     to keep <paramref name="pos" /> aligned with the ones that are kept.
    /// </summary>
    private static bool TrySkipBytes(ReadOnlySpan<byte> body, ref int pos, int count)
    {
        for (var i = 0; i < count; i++)
        {
            if (!TryReadByte(body, ref pos, out _))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Walks <paramref name="count" /> ignored Float fields — see <see cref="TrySkipBytes" />.</summary>
    private static bool TrySkipSingles(ReadOnlySpan<byte> body, ref int pos, int count)
    {
        for (var i = 0; i < count; i++)
        {
            if (!TryReadSingle(body, ref pos, out _))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryReadUInt16(ReadOnlySpan<byte> body, ref int pos, out ushort value)
    {
        value = 0;
        if (pos + 2 > body.Length)
        {
            return false;
        }

        value = BinaryPrimitives.ReadUInt16LittleEndian(body[pos..]);
        pos += 2;
        return true;
    }

    private static bool TryReadSingle(ReadOnlySpan<byte> body, ref int pos, out float value)
    {
        value = 0f;
        if (pos < 0 || pos + 4 > body.Length)
        {
            return false;
        }

        value = BitConverter.ToSingle(body.Slice(pos, 4));
        pos += 4;
        return true;
    }

    private static bool TryReadUInt32(ReadOnlySpan<byte> body, ref int pos, out uint value)
    {
        value = 0;
        if (pos < 0 || pos + 4 > body.Length)
        {
            return false;
        }

        value = BinaryPrimitives.ReadUInt32LittleEndian(body[pos..]);
        pos += 4;
        return true;
    }

    private static bool TryReadLengthPrefixedString(
        ReadOnlySpan<byte> body,
        ref int pos,
        out string value)
    {
        value = string.Empty;
        if (pos < 0 || pos + 2 > body.Length)
        {
            return false;
        }

        var length = BinaryPrimitives.ReadUInt16LittleEndian(body[pos..]);
        pos += 2;
        if (length == 0 || pos + length > body.Length)
        {
            return false;
        }

        value = Encoding.ASCII.GetString(body.Slice(pos, length)).TrimEnd('\0', ' ');
        pos += length;
        return value.Length > 0;
    }

    /// <summary>
    ///     Reads a <c>BSMaterial::TextureReplacement</c>: an <c>Enabled</c> bool plus a
    ///     <c>BSMaterial::Color</c> (an XMFLOAT4). When enabled, this slot is a flat colour rather than
    ///     an image — the material genuinely has no texture there and rendering must use the colour,
    ///     not fall back to white.
    /// </summary>
    private void ReadTextureReplacement(ReadOnlySpan<byte> body, uint owner, int slot, bool isDiff)
    {
        var update = default(TextureReplacementOverride);

        if (isDiff)
        {
            var pos = 4;
            var any = false;
            while (TryReadFieldOrTerminator(body, ref pos, out var field, out var terminated))
            {
                if (terminated)
                {
                    if (!any || pos != body.Length)
                    {
                        _malformedTextureObjects.Add(owner);
                        return;
                    }

                    StoreTextureReplacement(owner, slot, update);
                    return;
                }

                if (field == 0)
                {
                    if (!TryReadByte(body, ref pos, out var enabled))
                    {
                        break;
                    }

                    update = update with { Enabled = enabled != 0 };
                    any = true;
                }
                else if (field == 1)
                {
                    // TextureReplacement.Color → Color.Value → indexed XMFLOAT4. The float-vector
                    // and Color wrappers each close before the outer replacement fields resume.
                    if (!TryReadFieldOrTerminator(
                            body, ref pos, out var colorField, out var colorTerminated) ||
                        colorTerminated || colorField != 0 ||
                        !TryReadIndexedFloat4Override(body, ref pos, out var colorUpdate) ||
                        !TryConsumeTerminator(body, ref pos))
                    {
                        break;
                    }

                    update = MergeTextureReplacement(update, colorUpdate);
                    any = true;
                }
                else
                {
                    break;
                }
            }

            _malformedTextureObjects.Add(owner);
            return;
        }

        // Sequential: class ref, Enabled byte, then four floats. Reject trailing or partial data;
        // constructor defaults are preferable to a plausible value shifted out of malformed bytes.
        if (body.Length != 5 + 16)
        {
            _malformedTextureObjects.Add(owner);
            return;
        }

        update = new TextureReplacementOverride(
            body[4] != 0,
            BitConverter.ToSingle(body.Slice(5, 4)),
            BitConverter.ToSingle(body.Slice(9, 4)),
            BitConverter.ToSingle(body.Slice(13, 4)),
            BitConverter.ToSingle(body.Slice(17, 4)));
        StoreTextureReplacement(owner, slot, update);
    }

    private void StoreTextureReplacement(
        uint owner,
        int slot,
        TextureReplacementOverride update)
    {
        if (!_replacementsByObject.TryGetValue(owner, out var slots))
        {
            _replacementsByObject[owner] = slots = [];
        }

        slots[slot] = slots.TryGetValue(slot, out var existing)
            ? MergeTextureReplacement(existing, update)
            : update;
    }

    private static TextureReplacementOverride MergeTextureReplacement(
        TextureReplacementOverride existing,
        TextureReplacementOverride update)
    {
        return new TextureReplacementOverride(
            update.Enabled ?? existing.Enabled,
            update.R ?? existing.R,
            update.G ?? existing.G,
            update.B ?? existing.B,
            update.A ?? existing.A);
    }

    private static bool TryReadIndexedFloat4Override(
        ReadOnlySpan<byte> body,
        ref int pos,
        out TextureReplacementOverride update)
    {
        update = default;
        var any = false;
        while (TryReadFieldOrTerminator(body, ref pos, out var field, out var terminated))
        {
            if (terminated)
            {
                return any;
            }

            if (field > 3 || !TryReadSingle(body, ref pos, out var value))
            {
                return false;
            }

            update = field switch
            {
                0 => update with { R = value },
                1 => update with { G = value },
                2 => update with { B = value },
                3 => update with { A = value },
                _ => update
            };
            any = true;
        }

        return false;
    }

    /// <summary>Reads an indexed XMFLOAT4 (fields 0..3) without discarding authored precision.</summary>
    private static bool TryReadIndexedFloat4(ReadOnlySpan<byte> body, ref int pos, out Vector4 color)
    {
        Span<float> channels = [0f, 0f, 0f, 1f];
        var any = false;
        while (pos + 2 <= body.Length)
        {
            var field = BinaryPrimitives.ReadUInt16LittleEndian(body[pos..]);
            pos += 2;
            if (field == 0xFFFF)
            {
                break;
            }

            if (field > 3 || pos + 4 > body.Length)
            {
                break;
            }

            channels[field] = BitConverter.ToSingle(body.Slice(pos, 4));
            pos += 4;
            any = true;
        }

        color = new Vector4(channels[0], channels[1], channels[2], channels[3]);
        return any;
    }

    private static uint PackColor(float r, float g, float b, float a)
    {
        static uint Channel(float v)
        {
            return (uint)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
        }

        return Channel(r) | (Channel(g) << 8) | (Channel(b) << 16) | (Channel(a) << 24);
    }

    private static bool TryReadChunk(
        ReadOnlySpan<byte> data, ref int pos, out uint type, out ReadOnlySpan<byte> body)
    {
        type = 0;
        body = default;
        if (pos + 8 > data.Length)
        {
            return false;
        }

        type = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        var size = BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 4)..]);
        if (size > (uint)(data.Length - pos - 8))
        {
            return false;
        }

        body = data.Slice(pos + 8, (int)size);
        pos += 8 + (int)size;
        return true;
    }

    private void ReadClassDefinition(ReadOnlySpan<byte> body, string className, ref int objectInfoSize)
    {
        if (body.Length < 12)
        {
            return;
        }

        var fieldCount = BinaryPrimitives.ReadUInt16LittleEndian(body[10..]);
        if (className.Length != 0)
        {
            _classFieldCounts[className] = fieldCount;
        }

        // The object table's stride is version-dependent and announced ONLY here: builds >= 1.11.33.0
        // append a parent BSResourceID, which shows up as this class gaining a fifth field. Guessing
        // 28 against a 33-byte table shears every subsequent record.
        if (className == "BSComponentDB2::DBFileIndex::ObjectInfo" && fieldCount > 4)
        {
            objectInfoSize = 33;
        }
    }

    private void ReadList(
        ReadOnlySpan<byte> body,
        uint chunkType,
        string className,
        List<(uint Owner, int Slot)> componentOwners,
        int objectInfoSize)
    {
        // MAPC names two classes (key + value); its count follows the second.
        var pos = chunkType == ChunkMapc ? 8 : 4;
        if (pos + 4 > body.Length)
        {
            return;
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(body[pos..]);
        pos += 4;

        switch (className)
        {
            case "BSComponentDB2::DBFileIndex::ObjectInfo":
                ReadObjectInfo(body, pos, count, objectInfoSize);
                break;

            case "BSComponentDB2::DBFileIndex::ComponentInfo":
                for (var i = 0u; i < count && pos + 8 <= body.Length; i++, pos += 8)
                {
                    // key = (classNameStringId << 16) | index; the low half is the component's SLOT,
                    // which is what orders a texture set's colour/normal/opacity entries.
                    var key = BinaryPrimitives.ReadUInt32LittleEndian(body[(pos + 4)..]);
                    componentOwners.Add((BinaryPrimitives.ReadUInt32LittleEndian(body[pos..]), (int)(key & 0xFFFF)));
                }

                break;

            case "BSComponentDB2::DBFileIndex::EdgeInfo":
                for (var i = 0u; i < count && pos + 12 <= body.Length; i++, pos += 12)
                {
                    var source = BinaryPrimitives.ReadUInt32LittleEndian(body[pos..]);
                    var target = BinaryPrimitives.ReadUInt32LittleEndian(body[(pos + 4)..]);
                    if (source != 0 && target != 0)
                    {
                        // source is the CHILD, target its parent — so index the reverse direction,
                        // which is what a material-to-textures walk actually needs.
                        if (!_childrenByObject.TryGetValue(target, out var kids))
                        {
                            _childrenByObject[target] = kids = [];
                        }

                        kids.Add(source);
                    }
                }

                break;
        }
    }

    private void ReadObjectInfo(ReadOnlySpan<byte> body, int pos, uint count, int objectInfoSize)
    {
        for (var i = 0u; i < count && pos + objectInfoSize <= body.Length; i++, pos += objectInfoSize)
        {
            var record = body.Slice(pos, objectInfoSize);
            var file = BinaryPrimitives.ReadUInt32LittleEndian(record);
            var ext = BinaryPrimitives.ReadUInt32LittleEndian(record[4..]);
            var dir = BinaryPrimitives.ReadUInt32LittleEndian(record[8..]);
            var dbId = BinaryPrimitives.ReadUInt32LittleEndian(record[12..]);
            var baseId = BinaryPrimitives.ReadUInt32LittleEndian(record[16..]);
            var hasData = record[objectInfoSize - 1] != 0;
            if (dbId == 0)
            {
                continue;
            }

            ObjectCount++;
            _objectIds.Add(dbId);
            if (baseId != 0)
            {
                _baseByObject[dbId] = baseId;
            }

            // Only file-backed objects carry a real path hash; synthetic sub-objects have none, and
            // first-wins matches the reference's duplicate handling.
            if ((dir | file | ext) != 0)
            {
                _resourceIdByObject.TryAdd(dbId, (dir, file, ext));
                _objectByResourceId.TryAdd((dir, file, ext), dbId);
            }

            if (objectInfoSize >= 33 && hasData)
            {
                var parent = (
                    Dir: BinaryPrimitives.ReadUInt32LittleEndian(record[28..]),
                    File: BinaryPrimitives.ReadUInt32LittleEndian(record[20..]),
                    Ext: BinaryPrimitives.ReadUInt32LittleEndian(record[24..]));
                if ((parent.Dir | parent.File | parent.Ext) != 0)
                {
                    _parentResourceIdByObject.TryAdd(dbId, parent);
                }
            }
        }
    }

    /// <summary>
    ///     Reads a texture-file component's <c>FileName</c> and files it under
    ///     <paramref name="slot" />.
    ///     <para>
    ///         Both <c>BSMaterial::MRTextureFile</c> and <c>BSMaterial::TextureFile</c> declare exactly
    ///         one field, <c>FileName</c>, holding a length-prefixed string — verified against the
    ///         file's own CLAS definitions. Their field TYPE cannot be checked here: primitive types
    ///         live in the format's built-in string table, not the file's STRT, so they do not resolve
    ///         and an earlier version of this method bailed on every single component because of it.
    ///     </para>
    ///     A <c>DIFF</c> chunk prefixes the field with its u16 index; an <c>OBJT</c> chunk does not.
    /// </summary>
    private void ReadTextureFile(
        ReadOnlySpan<byte> body,
        uint owner,
        int slot,
        bool isDiff,
        bool isMultiResolution)
    {
        var pos = 4; // past the class-name dword
        if (isDiff)
        {
            if (pos + 2 > body.Length || BinaryPrimitives.ReadUInt16LittleEndian(body[pos..]) != 0)
            {
                _malformedTextureObjects.Add(owner);
                return; // only field 0 (FileName) is meaningful on these classes
            }

            pos += 2;
        }

        if (pos + 2 > body.Length)
        {
            _malformedTextureObjects.Add(owner);
            return;
        }

        var length = BinaryPrimitives.ReadUInt16LittleEndian(body[pos..]);
        pos += 2;
        if (pos + length > body.Length)
        {
            _malformedTextureObjects.Add(owner);
            return;
        }

        // The stored length INCLUDES the null terminator, so the raw decode carries a trailing NUL.
        // Left in, it survives every later normalise/compare and the archive lookup misses a texture
        // that is right there — a failure that reads as "material has no diffuse".
        var value = Encoding.ASCII.GetString(body.Slice(pos, length)).TrimEnd('\0', ' ');
        pos += length;
        if (isDiff)
        {
            if (!TryConsumeTerminator(body, ref pos) || pos != body.Length)
            {
                _malformedTextureObjects.Add(owner);
                return;
            }
        }
        else if (pos != body.Length)
        {
            _malformedTextureObjects.Add(owner);
            return;
        }

        if (!_texturesByObject.TryGetValue(owner, out var slots))
        {
            slots = [];
            _texturesByObject[owner] = slots;
        }

        if (!slots.TryAdd(slot, new TexturePathOverride(value, isMultiResolution)))
        {
            // Multiple declarations for one object/slot require component-order replay. The current
            // bounded reader cannot prove that ordering, so keep the last declaration but reject the
            // object from strict ORM admission.
            slots[slot] = new TexturePathOverride(value, isMultiResolution);
            _malformedTextureObjects.Add(owner);
        }
    }

    /// <summary>
    ///     Computes a path's <c>BSResourceID</c>: CRC-32 of the lowercased directory and base name
    ///     (<c>/</c> normalised to <c>\</c>), plus the extension packed as raw ASCII — see
    ///     <see cref="PackExtension" /> for why that last one is not a hash.
    /// </summary>
    internal static (uint Dir, uint File, uint Ext) ComputeResourceId(string path)
    {
        var normalized = path.Trim().Replace('/', '\\').TrimStart('\\');

        // Material references appear both Data-relative ("materials\...", from an LTEX BNAM or a
        // shader Name) and Data-rooted ("Data\Materials\...", how .mat Import/Parent links are
        // written). The database keys on the former, so peel the root.
        if (normalized.StartsWith("data\\", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[5..];
        }

        var lastSeparator = normalized.LastIndexOf('\\');
        var lastDot = normalized.LastIndexOf('.');
        if (lastDot < lastSeparator)
        {
            lastDot = -1;
        }

        var dir = lastSeparator > 0 ? normalized[..lastSeparator] : string.Empty;
        var nameStart = lastSeparator + 1;
        var nameEnd = lastDot >= 0 ? lastDot : normalized.Length;
        var name = normalized[nameStart..nameEnd];
        var ext = lastDot >= 0 && lastDot + 1 < normalized.Length ? normalized[(lastDot + 1)..] : string.Empty;

        return (Crc32Lower(dir), Crc32Lower(name), PackExtension(ext));
    }

    /// <summary>
    ///     Packs a file extension the way the database stores it: up to four lowercase ASCII bytes in
    ///     LITTLE-ENDIAN order, zero-padded — NOT a CRC.
    ///     <para>
    ///         This is the one field that breaks the pattern, and it is invisible until you compare
    ///         against real data: <c>.mat</c> stores as <c>0x0074616D</c> ("mat\0"). Hashing it like the
    ///         directory and base name yields a value that is stable and plausible and matches nothing,
    ///         so every lookup silently returns "material not found".
    ///     </para>
    /// </summary>
    private static uint PackExtension(string extension)
    {
        var packed = 0u;
        var count = Math.Min(extension.Length, 4);
        for (var i = 0; i < count; i++)
        {
            var c = extension[i];
            packed |= (uint)(byte)(c is >= 'A' and <= 'Z' ? c | 0x20 : c) << (i * 8);
        }

        return packed;
    }

    /// <summary>
    ///     Reflected CRC-32 (polynomial 0xEDB88320) over the ASCII lowercase of the input, with
    ///     <c>init = 0</c> and NO final inversion — the variant the engine's resource IDs use, which is
    ///     not the same as a standard CRC-32 checksum.
    /// </summary>
    private static uint Crc32Lower(string value)
    {
        var crc = 0u;
        foreach (var ch in value)
        {
            var c = (byte)(ch is >= 'A' and <= 'Z' ? ch | 0x20 : ch);
            crc = (crc >> 8) ^ Crc32Table[(crc ^ c) & 0xFF];
        }

        return crc;
    }

    private static uint[] BuildCrc32Table()
    {
        var table = new uint[256];
        for (var i = 0u; i < 256; i++)
        {
            var c = i;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[i] = c;
        }

        return table;
    }

    private enum TwoSidedSetterKind : byte
    {
        ShaderModel,
        ParamBool
    }

    private readonly record struct TwoSidedSetter(TwoSidedSetterKind Kind, bool Value);

    internal readonly record struct TexturePathOverride(string Path, bool IsMultiResolution);

    private readonly record struct TextureReplacementOverride(
        bool? Enabled,
        float? R,
        float? G,
        float? B,
        float? A);

    /// <summary>
    ///     One UV binding node of a directory (B22): its directory key, a stream node (StreamID) or a property node
    ///     (Binding and LayerIndex), and the binding name the notes print.
    /// </summary>
    private readonly record struct UvBindingNode(string Key, bool IsStream, string Binding, int LayerIndex, uint StreamId);

    /// <summary>A value read by the binding reader: a scalar, a class's fields, a list's items or a map's pairs.</summary>
    private sealed class BindingValue
    {
        internal string? ClassName { get; init; }
        internal object? Scalar { get; init; }
        internal Dictionary<string, BindingValue?>? Fields { get; init; }
        internal List<BindingValue?>? Items { get; init; }
        internal List<(BindingValue? Key, BindingValue? Value)>? Pairs { get; init; }
    }
}
