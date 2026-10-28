using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The materials, images, sampler and palettes of one Arena scene: one material per distinct voxel texture slot the
///     levels draw with, each binding the slot's image through PAL.COL, resolved the way the 3D pane resolves them
///     (<see cref="ArenaLevelLibrary.ResolveDecoded" />: the slot's file, loose first and then in GLOBAL.BSA, image
///     <c>SetIndex ?? 0</c> of what <see cref="ArenaImgDecoder" /> returns, the file's own palette when it embeds one, else
///     PAL.COL, opaque).
/// </summary>
/// <remarks>
///     <para>
///         Identity: a material per distinct slot label (<c>FILE.IMG</c>, or <c>FILE.SET#t</c> for a .SET tile), shared by
///         every level and .INF that names it; a slot of an .INF that resolved to nothing gets a material per (.INF, slot);
///         the assembly's <see cref="ArenaSceneAssembler.MissingTextureRecord" /> (a chasm or raised platform whose .INF
///         declares no texture) one shared white material, <see cref="MissingMaterialName" />. A face ACD.EXE draws with
///         palette index 0 transparent (a transparent wall, an edge plate, a door or a platform side, the assembly's keyed
///         records, <see cref="ArenaSceneAssembler.KeyedRecordBase" />) takes the slot's second material, its label plus
///         <see cref="KeyedSuffix" />, masked and bound to PAL.COL with index 0 transparent (<see cref="KeyedRuleId" />);
///         solid walls, storeys, diagonals, floors, ceilings and authored caps keep the opaque one. Roof stand-ins are
///         opaque unlit black. Textured voxel materials are double-sided and lit with the metallic-roughness model at
///         metallic 0 and roughness 1, the legacy export's material (the faces themselves front the open side; the cull
///         mode is an open question, as for the XnGine readers).
///     </para>
///     <para>
///         Images: one per distinct (file, image). Original is the whole .IMG, or the tile's 4,096 bytes of a .SET (the last
///         tile of TBS2.SET is one byte short, as shipped). On a conversion read the image is decoded through the codec and
///         written as an indexed PNG (PLTE from its palette, tRNS only for an embedded palette's index 0); on an inspection
///         read it is described from <see cref="ArenaImgDecoder.ReadLayout" /> alone and nothing reaches the codec. Every
///         retail voxel texture is 64 x 64 (459 of 459 named by the 98 retail .INF files: 296 raw walls, 162 .SET files and
///         DZTTAV.IMG on its 64 x 64 canvas), so the face UVs, the assembly's texels over 64, span each image once.
///     </para>
///     <para>
///         Chasm surfaces (<see cref="ArenaChasmSurfaces" />): a wet or lava surface binds rows 36 to 72 of frame 0 of
///         WATERANI.RCI or LAVAANI.RCI through PAL.COL (the original is those 11,840 raw bytes of the file), unlit, with a
///         second sampler that mirrors in both axes; a dry chasm's bottom is an unlit material of PAL.COL entry 0x70 as
///         its base color. <see cref="WaterLines" /> reads a level's water lines from its chasm wall textures' stored
///         indices (a raw wall or a .SET tile), so an inspection read resolves them without the codec.
///     </para>
///     <para>
///         Lit reads (palette light adoption 7.2, <see cref="LitMaterialFor" />): the world view asks a material per
///         (slot, light group). A slot whose image resolves through PAL.COL (opaque, or with index 0 transparent for a keyed
///         face) and carries its indexed PNG gets a programmed material, named after the slot and the group
///         (<c>WALL.IMG wall light</c>; a chasm surface keeps <see cref="WaterMaterialName" /> or
///         <see cref="LavaMaterialName" />), bound to a second, legacy-PNG copy of the slot's image (the copy the programs'
///         digest and Shared's validation read), double-sided; its program is set by <see cref="FinishPaletteLight" /> once
///         the document's environment exists. Every other record (an undefined roof, a missing texture, a dry fill, an
///         embedded palette, an image that does not resolve) keeps the material <see cref="MaterialFor" /> gives it. Each
///         copy is charged to the scene's pixel budget (<see cref="ArenaSceneMemory.TextureWorkingAllowance" />) with its
///         index image (<see cref="ArenaScenePaletteLight.LegacyCharge" />); a copy that does not fit leaves its record
///         unprogrammed and names why in <see cref="PaletteLightRefusal" />, which reads the document again unlit.
///     </para>
/// </remarks>
internal sealed class ArenaSceneTextures
{
    /// <summary>The per-image native row kind.</summary>
    public const string TextureKind = "bmt.arena.texture";

    /// <summary>The per-material native row kind.</summary>
    public const string MaterialKind = "bmt.arena.material";

    /// <summary>The payload version of both rows.</summary>
    public const int PayloadVersion = 1;

    /// <summary>The pixel-format namespace of an Arena image's original.</summary>
    public const string PixelFormatNamespace = "bmt.arena";

    /// <summary>The material of a face whose .INF declares no texture for it.</summary>
    public const string MissingMaterialName = "arena.missing-texture";

    /// <summary>The material of a wet chasm's surface (<see cref="ArenaChasmSurfaces.WaterRecord" />).</summary>
    public const string WaterMaterialName = "arena.chasm.water";

    /// <summary>The material of an interior lava chasm's surface (<see cref="ArenaChasmSurfaces.LavaRecord" />).</summary>
    public const string LavaMaterialName = "arena.chasm.lava";

    /// <summary>
    ///     The material of a dry chasm's bottom (<see cref="ArenaChasmSurfaces.DryBottomRecord" />): a color, PAL.COL entry
    ///     0x70, never a texture.
    /// </summary>
    public const string DryFillMaterialName = "arena.chasm.dry-fill";

    /// <summary>The opaque black substitute for Arena's undefined wall and MAP2 roof texture.</summary>
    public const string UndefinedRoofMaterialName = "arena.roof.undefined-black";

    /// <summary>The expansion rule of PAL.COL.</summary>
    public const string PaletteRuleId = "bmt.arena.palette.col-rgb8/1";

    /// <summary>The evidence of <see cref="PaletteRuleId" />.</summary>
    public const string PaletteEvidence =
        "776-byte COL: u32 length 776, u16 magic 0xB123, u16 version, then 768 full-range 8-bit RGB bytes copied as they " +
        "are (Palette.LoadArenaCol; all four retail Arena palettes carry that header and reach component 255, so they are " +
        "not 6-bit VGA values); alpha 255 for every entry";

    /// <summary>The transparency rule of PAL.COL as the voxel textures use it.</summary>
    public const string OpaqueRuleId = "bmt.arena.palette.voxel-opaque/1";

    /// <summary>The evidence of <see cref="OpaqueRuleId" />.</summary>
    public const string OpaqueEvidence =
        "no index is transparent on a solid wall, a MAP2 storey, a diagonal, a floor, a ceiling or a cap: ACD.EXE draws " +
        "texel 0 there, leaving DGROUP:BA7F at 0 (0000:ADBE..ADCD), and a door drew it 0 times where a solid wall drew it " +
        "68 in the verifier's emulation (docs/formats/arena-texture-directions-20261009.md)";

    /// <summary>The transparency rule of PAL.COL on a transparent wall, an edge plate, a door and a platform side.</summary>
    public const string KeyedRuleId = "bmt.arena.palette.voxel-index0-transparent/1";

    /// <summary>The evidence of <see cref="KeyedRuleId" />.</summary>
    public const string KeyedEvidence =
        "ACD.EXE skips texel 0 whenever DGROUP:BA7F is non-zero (test byte [BA7F], 0xFF at 0000:B8BA, B909, B9ED and " +
        "BA5E), which it sets for a transparent wall (0000:CD0B), a door (CD6B), a raised platform's sides (CF09) and an " +
        "edge plate (CD58, then CF53 and D28A); read by the investigator and the verifier, a door emulated " +
        "(docs/formats/arena-texture-directions-20261009.md)";

    /// <summary>The expansion rule of an IMG's embedded palette.</summary>
    public const string EmbeddedRuleId = "bmt.arena.palette.embedded-vga6/1";

    /// <summary>The evidence of <see cref="EmbeddedRuleId" />.</summary>
    public const string EmbeddedEvidence =
        "an IMG's own 768-byte palette after its pixel data (header flag 0x0100): 6-bit VGA components clamped to 0x3F " +
        "and expanded by bit replication (v << 2) | (v >> 4), as ArenaImgDecoder reads it; no retail voxel texture " +
        "carries one";

    /// <summary>The transparency rule of an embedded palette.</summary>
    public const string EmbeddedTransparencyRuleId = "bmt.arena.palette.embedded-index0-transparent/1";

    /// <summary>The evidence of <see cref="EmbeddedTransparencyRuleId" />.</summary>
    public const string EmbeddedTransparencyEvidence =
        "index 0 is transparent in an IMG's embedded palette, as ArenaImgDecoder makes it (the reference's readPalette)";

    /// <summary>The pixel-preparation charge of one decoded image: 16 bytes a pixel and 4 KiB (the XnGine scene rule).</summary>
    public const int BytesPerPixelCharge = 16;

    private readonly CancellationToken _cancellationToken;
    private readonly IArenaSceneTextureCodec _codec;
    private readonly ModelReadContext _context;
    private readonly Dictionary<string, int> _imagesByKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<SceneImage> _images = [];
    private readonly List<(int Image, JsonObject Payload)> _imageRows = [];
    private readonly Dictionary<string, int> _materialsByKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<SceneMaterial> _materials = [];
    private readonly List<JsonObject> _materialRows = [];
    private readonly Dictionary<string, int> _palettesByKey = new(StringComparer.Ordinal);
    private readonly List<ScenePalette> _palettes = [];
    private readonly XnGineCompanionFiles _store;
    private readonly List<(string Label, string Reason)> _unresolved = [];
    private readonly Dictionary<string, float> _waterLinesByLabel = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _litByKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, int> _legacyBySource = [];
    private readonly Dictionary<int, string> _legacyDigests = [];
    private readonly List<LitMaterial> _pending = [];
    private long _chargedBytes;
    private long _legacyCharged;
    private int? _keyedPaletteIndex;
    private bool _mirroredSampler;
    private int? _paletteIndex;
    private bool _paletteLoaded;

    /// <summary>Creates the texture set of one scene read.</summary>
    /// <param name="context">The scene's read context (its purpose).</param>
    /// <param name="store">The scene's companion store.</param>
    /// <param name="codec">The pixel codec (a spy in tests; a conversion read only).</param>
    /// <param name="cancellationToken">Cancels resolution and decoding.</param>
    public ArenaSceneTextures(ModelReadContext context, XnGineCompanionFiles store, IArenaSceneTextureCodec codec,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(codec);
        _context = context;
        _store = store;
        _codec = codec;
        _cancellationToken = cancellationToken;
    }

    /// <summary>The materials, in first-use order.</summary>
    public IReadOnlyList<SceneMaterial> Materials => _materials;

    /// <summary>The images, in first-use order.</summary>
    public IReadOnlyList<SceneImage> Images => _images;

    /// <summary>The palettes the images bind.</summary>
    public IReadOnlyList<ScenePalette> Palettes => _palettes;

    /// <summary>
    ///     The repeating sampler when any image is bound, else none; a chasm surface adds a second sampler that mirrors in
    ///     both axes (index 1).
    /// </summary>
    public IReadOnlyList<SceneSampler> Samplers
    {
        get
        {
            if (_images.Count == 0)
            {
                return [];
            }

            var repeat = new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat);
            return _mirroredSampler
                ? [repeat, new SceneSampler(SceneTextureWrap.MirroredRepeat, SceneTextureWrap.MirroredRepeat)]
                : [repeat];
        }
    }

    /// <summary>Every slot label that resolved to no image, with its reason, in first-use order.</summary>
    public IReadOnlyList<(string Label, string Reason)> Unresolved => _unresolved;

    /// <summary>Why PAL.COL is unavailable, or null.</summary>
    public string? PaletteReason { get; private set; }

    /// <summary>Why a legacy-PNG copy did not fit the pixel budget, or null (see the type remarks).</summary>
    public string? PaletteLightRefusal { get; private set; }

    /// <summary>The bytes charged for the legacy-PNG copies and their index images.</summary>
    public long LitLegacyBytes => _legacyCharged;

    /// <summary>The SHA-256 of every legacy PNG a programmed material binds (<see cref="LitMaterialFor" />).</summary>
    public IReadOnlyCollection<string> LitImageDigests => _legacyDigests.Values;

    /// <summary>The programmed materials per light group.</summary>
    public IReadOnlyDictionary<ArenaSceneLightGroup, int> LitCounts =>
        _pending.GroupBy(static material => material.Group).ToDictionary(static group => group.Key,
            static group => group.Count());

    /// <summary>PAL.COL as the scene's textures expand it (loaded on first use), or null with <see cref="PaletteReason" />.</summary>
    /// <returns>The palette.</returns>
    public ScenePalette? ColPalette()
    {
        if (!_paletteLoaded)
        {
            _paletteLoaded = true;
            _paletteIndex = LoadColPalette();
        }

        return _paletteIndex is { } index ? _palettes[index] : null;
    }

    /// <summary>
    ///     The material a lit level's faces of a record and light group draw with (see the type remarks), created on first
    ///     use: a programmed material when the record's image is programmable, else <see cref="MaterialFor" />'s.
    /// </summary>
    /// <param name="inf">The .INF the level resolved its slots through.</param>
    /// <param name="record">The assembly's texture record.</param>
    /// <param name="group">The light group of the faces.</param>
    /// <returns>The material index.</returns>
    public int LitMaterialFor(ArenaSceneInf inf, int record, ArenaSceneLightGroup group)
    {
        ArgumentNullException.ThrowIfNull(inf);
        _cancellationToken.ThrowIfCancellationRequested();
        if (_context.Purpose == ModelReadPurpose.Inspection || record == ArenaSceneAssembler.UndefinedRoofRecord ||
            record == ArenaSceneAssembler.MissingTextureRecord || record == ArenaChasmSurfaces.DryBottomRecord)
        {
            return MaterialFor(inf, record);
        }

        string name;
        int? image;
        int sampler;
        int? transparent;
        if (ArenaChasmSurfaces.IsSurfaceRecord(record))
        {
            name = record == ArenaChasmSurfaces.WaterRecord ? WaterMaterialName : LavaMaterialName;
            if (_litByKey.TryGetValue(name, out var knownSurface))
            {
                Note(knownSurface, inf.RequestedName, record);
                return knownSurface;
            }

            var fileName = ArenaChasmSurfaces.SurfaceFile(record)!;
            const int lastRow = ArenaChasmSurfaces.CropFirstRow + ArenaChasmSurfaces.CropRowCount - 1;
            (image, _) = SurfaceImage(fileName, string.Create(CultureInfo.InvariantCulture,
                $"{fileName}#frame0-rows{ArenaChasmSurfaces.CropFirstRow}-{lastRow}"));
            sampler = 1;
            transparent = null;
        }
        else
        {
            var keyed = ArenaSceneAssembler.IsKeyedRecord(record);
            var slotIndex = keyed ? ArenaSceneAssembler.KeyedSlot(record) : record;
            if (slotIndex < 0 || slotIndex >= inf.Textures.Slots.Count)
            {
                return MaterialFor(inf, record);
            }

            var slot = inf.Textures.Slots[slotIndex];
            var label = keyed ? slot.Label + KeyedSuffix : slot.Label;
            name = label + " " + ArenaScenePaletteLight.GroupName(group) + " light";
            if (_litByKey.TryGetValue(name, out var known))
            {
                Note(known, inf.RequestedName, record);
                return known;
            }

            (image, _) = Image(slot.FileName, slot.SetIndex, label, keyed);
            sampler = 0;
            transparent = keyed ? 0 : null;
        }

        if (image is not { } bound || !Programmable(bound) || LegacyImage(bound) is not { } legacy)
        {
            return MaterialFor(inf, record);
        }

        if (sampler == 1)
        {
            _mirroredSampler = true;
        }

        _materials.Add(new SceneMaterial(name, Vector4.One, new SceneTextureBinding(legacy, sampler),
            alphaMode: transparent is null ? SceneAlphaMode.Opaque : SceneAlphaMode.Mask, alphaCutoff: 0.5f,
            doubleSided: true, unlit: true));
        var index = _materials.Count - 1;
        _litByKey.Add(name, index);
        _materialRows.Add(new JsonObject
        {
            ["name"] = name,
            ["file"] = null,
            ["setIndex"] = null,
            ["image"] = legacy,
            ["sourceImage"] = bound,
            ["textured"] = true,
            ["alphaMode"] = transparent is null ? "opaque" : "mask",
            ["lighting"] = "palette-light",
            ["group"] = ArenaScenePaletteLight.GroupName(group),
            ["rule"] = ArenaScenePaletteLight.RuleId,
            ["reason"] = null,
            ["uses"] = new JsonArray()
        });
        _pending.Add(new LitMaterial(index, name, legacy, sampler, group, transparent));
        Note(index, inf.RequestedName, record);
        return index;
    }

    /// <summary>The decoded index image of every legacy PNG a programmed material binds.</summary>
    /// <returns>The images.</returns>
    public IReadOnlyList<ScenePaletteIndexImage> LitIndexImages()
    {
        var images = new List<ScenePaletteIndexImage>(_legacyDigests.Count);
        foreach (var index in _legacyDigests.Keys)
        {
            images.Add(ScenePaletteIndexImage.Decode(_images[index].LegacyContent));
        }

        return images;
    }

    /// <summary>Gives every programmed material its program (<see cref="LitMaterialFor" />), once the environment exists.</summary>
    /// <param name="program">The program of a group, a base image digest and a transparent index.</param>
    public void FinishPaletteLight(Func<ArenaSceneLightGroup, string, int?, ScenePaletteLightProgram> program)
    {
        ArgumentNullException.ThrowIfNull(program);
        foreach (var material in _pending)
        {
            _materials[material.Index] = ScenePaletteLightMaterials.Create(material.Name,
                new SceneTextureBinding(material.Image, material.Sampler),
                program(material.Group, _legacyDigests[material.Image], material.Transparent), doubleSided: true);
        }
    }

    /// <summary>
    ///     Whether an image can carry a program: decoded through PAL.COL (opaque or keyed, never an embedded palette) with
    ///     its indexed PNG.
    /// </summary>
    private bool Programmable(int image)
    {
        return _images[image].Source is { StandardPayload: not null, PaletteIndex: { } palette } &&
               (palette == _paletteIndex || palette == _keyedPaletteIndex);
    }

    /// <summary>
    ///     The legacy-PNG copy of a source image a programmed material binds, created once and charged to the pixel budget;
    ///     null, with <see cref="PaletteLightRefusal" />, when it does not fit.
    /// </summary>
    private int? LegacyImage(int source)
    {
        if (_legacyBySource.TryGetValue(source, out var known))
        {
            return known;
        }

        var standard = _images[source].Source!.StandardPayload!;
        var charge = ArenaScenePaletteLight.LegacyCharge(standard);
        if (charge > ArenaSceneMemory.TextureWorkingAllowance - _chargedBytes)
        {
            PaletteLightRefusal ??= string.Create(CultureInfo.InvariantCulture,
                $"the palette light copy of {_images[source].Name} ({charge} bytes with its index image) exceeds what is " +
                $"left of the {ArenaSceneMemory.TextureWorkingAllowance}-byte scene texture budget");
            return null;
        }

        _chargedBytes += charge;
        _legacyCharged += charge;
        var png = standard.Payload.CopyContent();
        _images.Add(new SceneImage(_images[source].Name + " palette light", png));
        var index = _images.Count - 1;
        _legacyBySource.Add(source, index);
        _legacyDigests.Add(index, Convert.ToHexStringLower(SHA256.HashData(png)));
        return index;
    }

    /// <summary>The material a face of an assembly record draws with, created on first use.</summary>
    /// <param name="inf">The .INF the level resolved its slots through.</param>
    /// <param name="record">The assembly's texture record: a slot index or a reserved surface record.</param>
    /// <returns>The material index.</returns>
    public int MaterialFor(ArenaSceneInf inf, int record)
    {
        ArgumentNullException.ThrowIfNull(inf);
        _cancellationToken.ThrowIfCancellationRequested();
        if (record == ArenaSceneAssembler.UndefinedRoofRecord)
        {
            if (_materialsByKey.TryGetValue(UndefinedRoofMaterialName, out var knownRoof))
            {
                Note(knownRoof, inf.RequestedName, record);
                return knownRoof;
            }

            return UnlitMaterialRow(UndefinedRoofMaterialName, new Vector4(0f, 0f, 0f, 1f), null, null,
                inf.RequestedName, record, "undefined-roof", null, "bmt.arena.roof.solid-black/1");
        }

        if (ArenaChasmSurfaces.IsSurfaceRecord(record))
        {
            return SurfaceMaterial(inf, record);
        }

        if (record == ArenaSceneAssembler.MissingTextureRecord)
        {
            return Material(MissingMaterialName, null, null, null, inf.RequestedName, record,
                "the level's .INF declares no texture for this chasm or raised platform (the assembly's missing record)");
        }

        var keyed = ArenaSceneAssembler.IsKeyedRecord(record);
        var slotIndex = keyed ? ArenaSceneAssembler.KeyedSlot(record) : record;
        if (slotIndex < 0 || slotIndex >= inf.Textures.Slots.Count)
        {
            var label = string.Create(CultureInfo.InvariantCulture,
                $"{inf.RequestedName}#slot{slotIndex}{(keyed ? KeyedSuffix : string.Empty)}");
            return Material(label, null, null, null, inf.RequestedName, record, inf.Reason ?? string.Create(
                CultureInfo.InvariantCulture, $"{inf.RequestedName} declares {inf.Textures.Slots.Count} slot(s)"));
        }

        var slot = inf.Textures.Slots[slotIndex];
        var name = keyed ? slot.Label + KeyedSuffix : slot.Label;
        if (_materialsByKey.TryGetValue(name, out var known))
        {
            Note(known, inf.RequestedName, record);
            return known;
        }

        var (image, reason) = Image(slot.FileName, slot.SetIndex, name, keyed);
        return Material(name, image, slot.FileName, slot.SetIndex, inf.RequestedName, record, reason);
    }

    /// <summary>The suffix of a material and image drawn with palette index 0 transparent.</summary>
    public const string KeyedSuffix = "#index0";

    /// <summary>
    ///     A level's water lines (<see cref="ArenaChasmWaterLines" />): each from its <c>*WETCHASM</c> or <c>*LAVACHASM</c>
    ///     wall texture's stored indices; full depth for a chasm type the .INF names no texture for or whose texture is not a
    ///     raw wall or a .SET tile.
    /// </summary>
    /// <param name="inf">The level's resolved .INF.</param>
    /// <returns>The water lines.</returns>
    public ArenaChasmWaterLines WaterLines(ArenaSceneInf inf)
    {
        ArgumentNullException.ThrowIfNull(inf);
        return new ArenaChasmWaterLines(WaterLine(inf.Textures, inf.Textures.WetChasmIndex),
            WaterLine(inf.Textures, inf.Textures.LavaChasmIndex));
    }

    /// <summary>The image and material rows, each targeting its element.</summary>
    /// <returns>The rows.</returns>
    public IReadOnlyList<SceneNativeState> Rows()
    {
        var rows = new List<SceneNativeState>(_imageRows.Count + _materialRows.Count);
        foreach (var (image, payload) in _imageRows)
        {
            rows.Add(new SceneNativeState(new SceneElementRef(SceneElementKind.Image, image), TextureKind,
                PayloadVersion, payload.ToJsonString()));
        }

        for (var k = 0; k < _materialRows.Count; k++)
        {
            rows.Add(new SceneNativeState(new SceneElementRef(SceneElementKind.Material, k), MaterialKind,
                PayloadVersion, _materialRows[k].ToJsonString()));
        }

        return rows;
    }

    private int Material(string name, int? image, string? fileName, int? setIndex, string inf, int record,
        string? reason)
    {
        if (_materialsByKey.TryGetValue(name, out var known))
        {
            Note(known, inf, record);
            return known;
        }

        var transparent = image is { } bound && _images[bound].Source?.PaletteIndex is { } palette &&
                          _palettes[palette].TransparentIndices.Count > 0;
        var material = new SceneMaterial(name, Vector4.One,
            image is { } imageIndex ? new SceneTextureBinding(imageIndex, 0) : (SceneTextureBinding?)null,
            alphaMode: transparent ? SceneAlphaMode.Mask : SceneAlphaMode.Opaque, alphaCutoff: 0.5f, doubleSided: true,
            unlit: false)
        {
            LightingModel = SceneLightingModel.MetallicRoughness,
            MetallicFactor = 0f,
            RoughnessFactor = 1f
        };
        _materials.Add(material);
        var index = _materials.Count - 1;
        _materialsByKey.Add(name, index);
        _materialRows.Add(new JsonObject
        {
            ["name"] = name,
            ["file"] = fileName,
            ["setIndex"] = setIndex,
            ["image"] = image,
            ["textured"] = image is not null,
            ["alphaMode"] = transparent ? "mask" : "opaque",
            ["reason"] = image is null ? reason : null,
            ["uses"] = new JsonArray()
        });
        if (image is null && name != MissingMaterialName && reason is not null)
        {
            _unresolved.Add((name, reason));
        }

        Note(index, inf, record);
        return index;
    }

    /// <summary>One chasm wall slot's water line, cached by its label.</summary>
    private float WaterLine(ArenaInfVoxelTextures textures, int? slotIndex)
    {
        if (slotIndex is not { } index || index < 0 || index >= textures.Slots.Count)
        {
            return ArenaChasmSurfaces.PitWallDepth;
        }

        var slot = textures.Slots[index];
        if (_waterLinesByLabel.TryGetValue(slot.Label, out var known))
        {
            return known;
        }

        var depth = ArenaChasmSurfaces.PitWallDepth;
        if (_store.TryRead(slot.FileName, out _) is { } file)
        {
            try
            {
                var layout = ArenaImgDecoder.ReadLayout(file.Bytes, file.FileName);
                depth = ArenaChasmSurfaces.WaterLineDepth(file.Bytes, layout, slot.SetIndex ?? 0) ?? depth;
            }
            catch (InvalidDataException)
            {
                // Not an Arena image: the walls keep their full depth, as for a texture without index 0.
            }
        }

        _cancellationToken.ThrowIfCancellationRequested();
        _waterLinesByLabel.Add(slot.Label, depth);
        return depth;
    }

    /// <summary>The material of a chasm surface record (see the type remarks), created on first use.</summary>
    private int SurfaceMaterial(ArenaSceneInf inf, int record)
    {
        var culture = CultureInfo.InvariantCulture;
        if (record == ArenaChasmSurfaces.DryBottomRecord)
        {
            const string dryName = DryFillMaterialName;
            if (_materialsByKey.TryGetValue(dryName, out var knownDry))
            {
                Note(knownDry, inf.RequestedName, record);
                return knownDry;
            }

            if (!_paletteLoaded)
            {
                _paletteLoaded = true;
                _paletteIndex = LoadColPalette();
            }

            var color = Vector4.One;
            string? dryReason = PaletteReason;
            if (_paletteIndex is { } palette)
            {
                var entry = _palettes[palette].Entries[ArenaChasmSurfaces.DryFillIndex];
                color = new Vector4(XnGineModelTextures.SrgbToLinear(entry.R), XnGineModelTextures.SrgbToLinear(entry.G),
                    XnGineModelTextures.SrgbToLinear(entry.B), 1f);
                dryReason = null;
            }

            return UnlitMaterialRow(dryName, color, null, null, inf.RequestedName, record, "dry", dryReason);
        }

        var fileName = ArenaChasmSurfaces.SurfaceFile(record)!;
        var name = record == ArenaChasmSurfaces.WaterRecord ? WaterMaterialName : LavaMaterialName;
        if (_materialsByKey.TryGetValue(name, out var known))
        {
            Note(known, inf.RequestedName, record);
            return known;
        }

        const int lastRow = ArenaChasmSurfaces.CropFirstRow + ArenaChasmSurfaces.CropRowCount - 1;
        var (image, reason) = SurfaceImage(fileName,
            string.Create(culture, $"{fileName}#frame0-rows{ArenaChasmSurfaces.CropFirstRow}-{lastRow}"));
        if (image is not null)
        {
            _mirroredSampler = true;
        }

        return UnlitMaterialRow(name, Vector4.One, image, fileName, inf.RequestedName, record,
            record == ArenaChasmSurfaces.WaterRecord ? "water" : "lava", reason);
    }

    /// <summary>Adds an unlit surface material and the rule identifying its presentation.</summary>
    private int UnlitMaterialRow(string name, Vector4 color, int? image, string? fileName, string inf, int record,
        string surface, string? reason, string rule = ArenaChasmSurfaces.RuleId)
    {
        var material = new SceneMaterial(name, color,
            image is { } imageIndex ? new SceneTextureBinding(imageIndex, 1) : (SceneTextureBinding?)null,
            alphaMode: SceneAlphaMode.Opaque, doubleSided: true, unlit: true);
        _materials.Add(material);
        var index = _materials.Count - 1;
        _materialsByKey.Add(name, index);
        _materialRows.Add(new JsonObject
        {
            ["name"] = name,
            ["file"] = fileName,
            ["setIndex"] = null,
            ["image"] = image,
            ["textured"] = image is not null,
            ["alphaMode"] = "opaque",
            ["surface"] = surface,
            ["rule"] = rule,
            ["reason"] = reason,
            ["uses"] = new JsonArray()
        });
        if (reason is not null)
        {
            _unresolved.Add((name, reason));
        }

        Note(index, inf, record);
        return index;
    }

    /// <summary>The image of a chasm surface: rows 36 to 72 of the .RCI's frame 0 through PAL.COL, or why it has none.</summary>
    private (int? Image, string? Reason) SurfaceImage(string fileName, string label)
    {
        var culture = CultureInfo.InvariantCulture;
        if (_imagesByKey.TryGetValue(label, out var known))
        {
            return (known, null);
        }

        var file = _store.TryRead(fileName, out var reason);
        _cancellationToken.ThrowIfCancellationRequested();
        if (file is null)
        {
            return (null, reason);
        }

        const int frameBytes = ArenaChasmSurfaces.FrameWidth * ArenaChasmSurfaces.FrameHeight;
        if (file.Bytes.Length < frameBytes)
        {
            return (null, string.Create(culture,
                $"{file.FileName} holds {file.Bytes.Length} bytes, less than one {ArenaChasmSurfaces.FrameWidth} x " +
                $"{ArenaChasmSurfaces.FrameHeight} frame"));
        }

        if (!_paletteLoaded)
        {
            _paletteLoaded = true;
            _paletteIndex = LoadColPalette();
        }

        if (_paletteIndex is not { } paletteIndex)
        {
            return (null, PaletteReason);
        }

        const int width = ArenaChasmSurfaces.FrameWidth;
        const int height = ArenaChasmSurfaces.CropRowCount;
        var start = ArenaChasmSurfaces.CropOffset;
        var length = ArenaChasmSurfaces.CropLength;
        var descriptor = Descriptor(width, height, "rci/raw-320x100-frame0-rows36-72", null, false);
        var original = new SceneImagePayload("RCI", file.Bytes.AsSpan(start, length));
        var location = new SceneSourceLocation(file.Identity, "frame:0/rows:36-72", start, length, file.Item.Reference);
        SceneStandardImagePayload? standard = null;
        if (_context.Purpose != ModelReadPurpose.Inspection)
        {
            var charge = (long)width * height * BytesPerPixelCharge + 4096;
            if (charge > ArenaSceneMemory.TextureWorkingAllowance - _chargedBytes)
            {
                throw new NotSupportedException("Arena pixel preparation exceeds the scene texture allocation budget.");
            }

            _chargedBytes += charge;
            var png = _codec.EncodeIndexedPng(width, height, file.Bytes.AsSpan(start, length),
                XnGineModelPalettes.PlteBytes(_palettes[paletteIndex]),
                XnGineModelPalettes.TransparencyBytes(_palettes[paletteIndex]));
            _cancellationToken.ThrowIfCancellationRequested();
            standard = new SceneStandardImagePayload(new SceneImagePayload(XnGineModelTextures.PngContainer, png),
                Descriptor(width, height, null, null, false, png: true),
                "indices unchanged; palette expanded by " + _palettes[paletteIndex].ExpansionRule.Id,
                string.Create(culture,
                    $"rows {ArenaChasmSurfaces.CropFirstRow} to {ArenaChasmSurfaces.CropFirstRow + height - 1} of frame 0 " +
                    $"of {file.FileName} (raw 8-bit {ArenaChasmSurfaces.FrameWidth} x {ArenaChasmSurfaces.FrameHeight} " +
                    $"frames) written unchanged as 8-bit PNG palette samples through '{_palettes[paletteIndex].Name}'"));
        }

        var source = new SceneImageSource("RCI", descriptor, original, location, standard,
            origin: SceneImageOrigin.SourceReference, paletteIndex: paletteIndex);
        _images.Add(new SceneImage(label, source));
        var index = _images.Count - 1;
        _imagesByKey.Add(label, index);
        _imageRows.Add((index, new JsonObject
        {
            ["label"] = label,
            ["file"] = file.FileName,
            ["requested"] = file.RequestedName,
            ["companion"] = file.Identity,
            ["companionSha256"] = file.Sha256,
            ["length"] = file.Bytes.Length,
            ["form"] = "RawFrames",
            ["width"] = width,
            ["height"] = height,
            ["frames"] = file.Bytes.Length / frameBytes,
            ["image"] = 0,
            ["original"] = new JsonObject { ["offset"] = start, ["length"] = length, ["sha256"] = original.Sha256 },
            ["palette"] = paletteIndex,
            ["payload"] = standard is not null ? "standard" : "none (inspection read: layout only)"
        }));
        return (index, null);
    }

    /// <summary>Records one (.INF, slot) that draws with a material.</summary>
    private void Note(int material, string inf, int record)
    {
        var uses = (JsonArray)_materialRows[material]["uses"]!;
        foreach (var use in uses)
        {
            if (use is JsonObject existing && existing["inf"]?.GetValue<string>() == inf &&
                existing["record"]?.GetValue<int>() == record)
            {
                return;
            }
        }

        uses.Add((JsonNode)new JsonObject { ["inf"] = inf, ["record"] = record });
    }

    /// <summary>
    ///     The image of one slot (see the type remarks), or the reason it has none; <paramref name="keyed" /> binds the
    ///     PAL.COL variant whose index 0 is transparent (<see cref="KeyedRuleId" />).
    /// </summary>
    private (int? Image, string? Reason) Image(string fileName, int? setIndex, string label, bool keyed)
    {
        var culture = CultureInfo.InvariantCulture;
        var tile = setIndex ?? 0;
        var key = string.Create(culture, $"{fileName}#{tile}") + (keyed ? KeyedSuffix : string.Empty);
        if (_imagesByKey.TryGetValue(key, out var known))
        {
            return (known, null);
        }

        var file = _store.TryRead(fileName, out var reason);
        _cancellationToken.ThrowIfCancellationRequested();
        if (file is null)
        {
            return (null, reason);
        }

        ArenaImgLayout layout;
        try
        {
            layout = ArenaImgDecoder.ReadLayout(file.Bytes, file.FileName);
        }
        catch (InvalidDataException error)
        {
            return (null, file.FileName + " does not read as an Arena image: " + error.Message);
        }

        if (tile < 0 || tile >= layout.ImageCount)
        {
            return (null, string.Create(culture,
                $"{file.FileName} holds {layout.ImageCount} image(s); the slot names image {tile}"));
        }

        if (layout.Width <= 0 || layout.Height <= 0)
        {
            return (null, string.Create(culture,
                $"{file.FileName} declares an empty image ({layout.Width} x {layout.Height})"));
        }

        var palette = PaletteFor(file, layout, keyed, out var paletteReason);
        if (palette is not { } paletteIndex)
        {
            return (null, paletteReason);
        }

        var (container, code, compression, start, length) = Original(file, layout, tile);
        var transparent = _palettes[paletteIndex].TransparentIndices.Count > 0;
        var descriptor = Descriptor(layout.Width, layout.Height, code, compression, transparent);
        var original = new SceneImagePayload(container, file.Bytes.AsSpan(start, length));
        var location = new SceneSourceLocation(file.Identity,
            layout.Form == ArenaImgForm.SetTiles ? string.Create(culture, $"tile:{tile}") : "image", start, length,
            file.Item.Reference);
        SceneStandardImagePayload? standard = null;
        if (_context.Purpose != ModelReadPurpose.Inspection)
        {
            byte[] png;
            try
            {
                png = Encode(file, layout, tile, _palettes[paletteIndex]);
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException)
            {
                return (null, string.Create(culture, $"{file.FileName} image {tile} does not decode: {error.Message}"));
            }

            standard = new SceneStandardImagePayload(new SceneImagePayload(XnGineModelTextures.PngContainer, png),
                Descriptor(layout.Width, layout.Height, null, null, transparent, png: true),
                "indices unchanged; palette expanded by " + _palettes[paletteIndex].ExpansionRule.Id,
                string.Create(culture,
                    $"image {tile} decoded by ArenaImgDecoder from {file.FileName} ({code}) and written unchanged as " +
                    $"8-bit PNG palette samples; PLTE holds the {_palettes[paletteIndex].Entries.Count} entries of palette " +
                    $"'{_palettes[paletteIndex].Name}' exactly as expanded; " +
                    $"{(transparent ? "tRNS makes index 0 transparent" : "no tRNS (the palette declares no transparent index)")}"));
        }

        var source = new SceneImageSource(container, descriptor, original, location, standard,
            origin: SceneImageOrigin.SourceReference, paletteIndex: paletteIndex);
        _images.Add(new SceneImage(label, source));
        var index = _images.Count - 1;
        _imagesByKey.Add(key, index);
        _imageRows.Add((index, new JsonObject
        {
            ["label"] = label,
            ["file"] = file.FileName,
            ["requested"] = file.RequestedName,
            ["companion"] = file.Identity,
            ["companionSha256"] = file.Sha256,
            ["length"] = file.Bytes.Length,
            ["form"] = layout.Form.ToString(),
            ["compression"] = layout.Compression,
            ["width"] = layout.Width,
            ["height"] = layout.Height,
            ["images"] = layout.ImageCount,
            ["image"] = tile,
            ["original"] = new JsonObject { ["offset"] = start, ["length"] = length, ["sha256"] = original.Sha256 },
            ["palette"] = paletteIndex,
            ["payload"] = standard is not null ? "standard" : "none (inspection read: layout only)"
        }));
        return (index, null);
    }

    /// <summary>The image's original: its container, form code, compression and byte range.</summary>
    private static (string Container, string Code, string? Compression, int Start, int Length) Original(
        XnGineCompanionFile file, ArenaImgLayout layout, int tile)
    {
        return layout.Form switch
        {
            ArenaImgForm.SetTiles => ("SET", "set/tile-64x64", null, tile * 4096,
                Math.Min(4096, file.Bytes.Length - tile * 4096)),
            ArenaImgForm.HeaderlessTable => ("IMG", "img/headerless-table", null, 0, file.Bytes.Length),
            ArenaImgForm.RawWall => ("IMG", "img/raw-64x64", null, 0, file.Bytes.Length),
            _ => ("IMG", "img/headered", layout.Compression switch
            {
                0x00 => null,
                0x02 => "rle-02",
                0x04 => "lzss-04",
                _ => "lzhuf-08"
            }, 0, file.Bytes.Length)
        };
    }

    /// <summary>Decodes one image through the codec within the pixel budget and writes its indexed PNG.</summary>
    private byte[] Encode(XnGineCompanionFile file, ArenaImgLayout layout, int tile, ScenePalette palette)
    {
        var charge = (long)layout.Width * layout.Height * BytesPerPixelCharge + 4096;
        if (charge > ArenaSceneMemory.TextureWorkingAllowance - _chargedBytes)
        {
            throw new NotSupportedException("Arena pixel preparation exceeds the scene texture allocation budget.");
        }

        _chargedBytes += charge;
        var decoded = _codec.DecodeImage(file.Bytes, file.FileName, tile);
        _cancellationToken.ThrowIfCancellationRequested();
        if (decoded.Width != layout.Width || decoded.Height != layout.Height)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"the decoder returned {decoded.Width} x {decoded.Height} where the layout reads {layout.Width} x {layout.Height}"));
        }

        var png = _codec.EncodeIndexedPng(decoded.Width, decoded.Height, decoded.Indices,
            XnGineModelPalettes.PlteBytes(palette), XnGineModelPalettes.TransparencyBytes(palette));
        _cancellationToken.ThrowIfCancellationRequested();
        return png;
    }

    /// <summary>
    ///     The palette an image binds: its embedded palette (index 0 already transparent), else PAL.COL, opaque or with
    ///     index 0 transparent for a keyed face (see the type remarks).
    /// </summary>
    private int? PaletteFor(XnGineCompanionFile file, ArenaImgLayout layout, bool keyed, out string? reason)
    {
        reason = null;
        if (layout.PaletteOffset is { } offset)
        {
            var key = "embedded:" + file.Sha256;
            if (_palettesByKey.TryGetValue(key, out var known))
            {
                return known;
            }

            var raw = file.Bytes.AsSpan(offset, Palette.RgbByteCount);
            var clamped = new byte[Palette.RgbByteCount];
            for (var i = 0; i < clamped.Length; i++)
            {
                clamped[i] = Math.Min(raw[i], (byte)0x3F);
            }

            return AddPalette(key, new ScenePalette(file.FileName, ScenePaletteEncoding.Vga6, "IMG",
                new ReadOnlyMemory<byte>(raw.ToArray()), XnGineModelPalettes.ExpandVga6(clamped),
                new ScenePaletteRule(EmbeddedRuleId, SceneValueProvenance.ReverseEngineered, EmbeddedEvidence),
                new SceneSourceLocation(file.Identity, "palette", offset, Palette.RgbByteCount, file.Item.Reference),
                transparentIndices: [0],
                transparencyRule: new ScenePaletteRule(EmbeddedTransparencyRuleId,
                    SceneValueProvenance.ReverseEngineered, EmbeddedTransparencyEvidence)));
        }

        if (!_paletteLoaded)
        {
            _paletteLoaded = true;
            _paletteIndex = LoadColPalette();
        }

        reason = PaletteReason;
        if (!keyed || _paletteIndex is not { } opaque)
        {
            return _paletteIndex;
        }

        _keyedPaletteIndex ??= AddPalette("col-index0:" + _palettes[opaque].Name, KeyedPalette(_palettes[opaque]));
        return _keyedPaletteIndex;
    }

    /// <summary>PAL.COL with index 0 transparent, the palette a keyed face binds.</summary>
    private static ScenePalette KeyedPalette(ScenePalette opaque)
    {
        var original = opaque.HasOriginalContent
            ? new ReadOnlyMemory<byte>(opaque.CopyOriginalContent())
            : (ReadOnlyMemory<byte>?)null;
        return new ScenePalette(opaque.Name, opaque.Encoding, opaque.Container, original, opaque.Entries,
            opaque.ExpansionRule, opaque.Location, transparentIndices: [0],
            transparencyRule: new ScenePaletteRule(KeyedRuleId, SceneValueProvenance.ReverseEngineered, KeyedEvidence));
    }

    /// <summary>PAL.COL as a document palette, or null with <see cref="PaletteReason" />.</summary>
    private int? LoadColPalette()
    {
        var file = _store.TryRead(ArenaLevelLibrary.PaletteName, out var reason);
        if (file is null)
        {
            PaletteReason = "PAL.COL is unavailable: " + reason;
            return null;
        }

        var bytes = file.Bytes;
        if (bytes.Length != Palette.ColFileLength ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes) != Palette.ColFileLength ||
            BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4)) != Palette.DaggerfallColMagic)
        {
            PaletteReason = string.Create(CultureInfo.InvariantCulture,
                $"{file.FileName} is not a 776-byte COL palette (length {bytes.Length})");
            return null;
        }

        return AddPalette("col:" + file.Sha256, new ScenePalette(file.FileName, ScenePaletteEncoding.Rgb8,
            XnGineModelPalettes.ColContainer, new ReadOnlyMemory<byte>(bytes),
            XnGineModelPalettes.ExpandRgb8(bytes.AsSpan(8, Palette.RgbByteCount)),
            new ScenePaletteRule(PaletteRuleId, SceneValueProvenance.ReverseEngineered, PaletteEvidence),
            new SceneSourceLocation(file.Identity, "palette", 0, bytes.Length, file.Item.Reference),
            transparentIndices: [],
            transparencyRule: new ScenePaletteRule(OpaqueRuleId, SceneValueProvenance.Assumed, OpaqueEvidence)));
    }

    private int AddPalette(string key, ScenePalette palette)
    {
        _palettes.Add(palette);
        _palettesByKey.Add(key, _palettes.Count - 1);
        return _palettes.Count - 1;
    }

    private static SceneTextureDescriptor Descriptor(int width, int height, string? code, string? compression,
        bool transparent, bool png = false)
    {
        return new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)],
            pixelFormatNamespace: png ? null : PixelFormatNamespace, pixelFormatCode: png ? null : code,
            bitsPerPixel: 8, channels: SceneTextureChannels.Indexed, compression: compression,
            colorSpace: SceneColorSpace.Srgb, colorSpaceProvenance: SceneValueProvenance.Assumed,
            colorSpaceEvidence: XnGineModelTextures.ColorSpaceEvidence,
            alphaMeaning: transparent ? SceneAlphaMeaning.Straight : SceneAlphaMeaning.Opaque, layout: "row-major");
    }

    /// <summary>A programmed material waiting for its program.</summary>
    /// <param name="Index">Its material index.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="Image">The legacy PNG image it binds.</param>
    /// <param name="Sampler">Its sampler (1 mirrors a chasm surface).</param>
    /// <param name="Group">Its light group.</param>
    /// <param name="Transparent">0 for a keyed face, else null.</param>
    private sealed record LitMaterial(int Index, string Name, int Image, int Sampler, ArenaSceneLightGroup Group,
        int? Transparent);
}
