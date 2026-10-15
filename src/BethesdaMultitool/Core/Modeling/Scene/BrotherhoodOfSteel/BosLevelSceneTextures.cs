using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The images and palettes of a level's world document (BoS level plan, slices S4, S10 and S11: "one image per element
///     (palettized, lossless)", the vertex color and the alpha baked by the element's rules): one image per textured
///     element, decoded from its texture-pack descriptor (slice S3), a second for a flag-0x10 element whose packet draws
///     batches without the environment pass, one palette per distinct palette block, and the slot-7 water texture.
/// </summary>
/// <remarks>
///     <para>
///         World textures: the encoded texture is spread over its chunk (its data area, its 16 x 16 blocks and a palette
///         block other textures of the chunk share, spec 9.3 to 9.5), so no per-texture original exists; each image is a
///         DERIVED image (<see cref="DecodeRecipe" />) whose details name the chunk, the descriptor, the alpha class and
///         the level's Af, with the pack kept as raw bytes in <c>bmt.bos.level.textures</c> under full native detail. A
///         conversion read decodes it (<see cref="BosWorldTextureCodec" />) into an indexed PNG of the indices exactly as
///         decoded (omitted blocks index 0, never sampled, spec 9.4) and the LOGICAL palette (PS2 un-swizzled through the
///         GS CSM1 order, Xbox as stored, spec 9.7) lowered by the element's alpha rule (V-ALPHA, <see cref="BosWorldAlpha" />,
///         <see cref="BosLevelAmbient" />): a cutout keeps its RGB and carries a tRNS of 255 (kept) or 0 (discarded) per
///         entry, SceneAlphaMeaning.Coverage; a plain element's PLTE is every entry darkened by its alpha, no tRNS; a
///         flag-0x10 element's base is its RGB as stored, no tRNS (the additive environment pass is not reproduced), and
///         its darkening image (<see cref="BosLevelSceneTextureBinding.DarkeningImageIndex" />) is the plain lowering;
///         an unclassified element's colors stay as stored. The palette rows keep the stored RGBA, alpha raw (PS2
///         0..0x80, Xbox 0..255), so the bake is a derivation, never a substitution of the source. An inspection read
///         decodes no pixel: its images carry the provenance and no payload.
///     </para>
///     <para>
///         Xbox saturation (<see cref="BosLevelSceneFormat.XboxSaturationRule" />, applied since 2026-10-14): the level
///         streamer boosts every world texture palette when it creates it (default.xbe 0x0008486B..0x0008494E, no opt-out
///         test), before any draw, and the combiner then multiplies the boosted texel by the vertex color. So on the Xbox
///         every logical entry goes through <see cref="BosXboxTexture.BoostPaletteEntry" /> first
///         (<see cref="DrawnPalette" />), and only then is it modulated by the vertex color and lowered by the alpha rule,
///         in the palette bake, the truecolor bake, the darkening image and an unclassified element's image alike; an
///         already lit or darkened palette is never boosted (the verifier measured 63 to 98% of retail entries differing
///         when lit first under a non-neutral light). The PS2 has no boost.
///     </para>
///     <para>
///         Vertex color (slice S11, <see cref="BosLevelSceneLightBake" />): each entry is first modulated by the element's
///         vertex color Cf (min(255, (Ct x Cf) &gt;&gt; 7), TFX MODULATE), then lowered by the alpha rule with the vertex
///         alpha. An element whose pool vertices share one color keeps the indexed PNG, exact. An element whose colors vary
///         (a light reaches it) is baked as a TRUECOLOR PNG (RGB, or RGBA with a 0 / 255 coverage for a cutout) at texel
///         centers from its kept triangles' interpolated colors (<see cref="BosLevelSceneLightBake.Texels" />, an
///         approximation its counts state); the darkening image of a split flag-0x10 element is baked from the darkening
///         batches' triangles and the base image from the others. Each image's details name the bake and the colors.
///     </para>
///     <para>
///         ⚠ The source descriptor of a plain or flag-0x10 texture declares SceneAlphaMeaning.Opaque (the engine draws
///         those surfaces opaque, its alpha only darkening or weighting the environment pass), not Auxiliary: Shared's
///         world lowering and glTF image preparation refuse an Auxiliary image, and the reader lowers that alpha itself.
///     </para>
///     <para>
///         Water: the slot-7 section is a PS2 <c>.tex</c> (<see cref="BosTexture" />) or an Xbox P8 texture
///         (<see cref="BosXboxTexture" />); its image keeps the section as its original and, on a conversion read, adds an
///         indexed PNG whose tRNS is the alpha the water's blend material uses
///         (<see cref="BosLevelSceneFormat.WaterAlphaRule" />): the PS2 CLUT alpha read with BosTexture's GS convention,
///         or the Xbox palette's stored alpha byte. The Xbox PNG's PLTE is the palette's RGB through the clump upload's
///         saturation boost unless the texture header sets bit 0x08 (<see cref="BosXboxTexture.IsSaturationBoosted" />;
///         clear on every retail texture); the boost never changes the alpha the tRNS holds.
///     </para>
/// </remarks>
internal sealed class BosLevelSceneTextures
{
    /// <summary>The container of a world texture image (a descriptor of a texture-pack chunk).</summary>
    public const string WorldTextureContainer = "bmt.bos.world-texture";

    /// <summary>The container of a world texture palette (a palette block's 256 stored colors).</summary>
    public const string PaletteContainer = "bmt.bos.world-texture-palette";

    /// <summary>The container of the slot-7 water texture (a PS2 <c>.tex</c> section).</summary>
    public const string WaterContainer = "bmt.bos.tex";

    /// <summary>The container of the slot-7 water texture on the Xbox (a P8 texture section).</summary>
    public const string XboxWaterContainer = "bmt.bos.xbox-tex";

    /// <summary>The standard PNG container.</summary>
    public const string PngContainer = "png";

    /// <summary>The source pixel-format namespace.</summary>
    public const string PixelFormatNamespace = "bmt.bos";

    /// <summary>
    ///     The recipe of a world texture image: decode, then on the Xbox the loader's saturation boost (4), then the
    ///     element's vertex color (S11) and alpha rule (S10). A PS2 image's bytes are those of version 3.
    /// </summary>
    public const string DecodeRecipe = "bmt.bos.world-texture-decode/4";

    /// <summary>The suffix of a flag-0x10 element's darkening image's name.</summary>
    public const string DarkeningSuffix = "/darkened";

    /// <summary>The recipe of the water texture's PNG.</summary>
    public const string WaterRecipe = "bmt.bos.tex-gs-alpha/1";

    /// <summary>The recipe of the Xbox water texture's PNG (2: its PLTE through the loader's saturation boost).</summary>
    public const string XboxWaterRecipe = "bmt.bos.xbox-tex-alpha/2";

    /// <summary>The palette expansion rule of a PS2 world texture palette.</summary>
    public const string PaletteRuleId = "bmt.bos.world-palette.csm1/1";

    /// <summary>The palette expansion rule of an Xbox world texture palette.</summary>
    public const string XboxPaletteRuleId = "bmt.bos.world-palette.linear/1";

    /// <summary>The palette expansion rule of the water texture's CLUT.</summary>
    public const string WaterPaletteRuleId = "bmt.bos.tex-clut.csm1/1";

    /// <summary>The palette expansion rule of the Xbox water texture's palette.</summary>
    public const string XboxWaterPaletteRuleId = "bmt.bos.xbox-tex-palette.linear/1";

    /// <summary>The color space evidence every image states.</summary>
    public const string ColorSpaceEvidence =
        "8-bit display colors of a console palette, read as sRGB (Assumed; the PS2 GS applies no color space, and the " +
        "Xbox draws its A8R8G8B8 palettes after its loader's saturation boost, which the derived images apply; the Xbox " +
        "display's gamma ramp is not applied)";

    /// <summary>Why an inspection read's world texture image carries no payload.</summary>
    public const string InspectionReason =
        "an inspection read decodes no pixel; a conversion read decodes the descriptor into an indexed PNG";

    /// <summary>The derivation reason every world texture image states, before its alpha rule.</summary>
    public const string DecodeReason =
        "decoded from its texture-pack descriptor (spec 9.3 to 9.7, BosWorldTextureCodec): the encoded texture shares its " +
        "chunk's palette block and data with the chunk's other textures, so no per-texture original exists; the pack is " +
        "kept as raw bytes in bmt.bos.level.textures under full native detail; indices as decoded (omitted blocks index " +
        "0), palette in logical order, its stored alpha raw in the palette row; the PLTE and tRNS lowered for";

    /// <summary>The first lowering step of an Xbox world texture image, before its vertex color and alpha rule.</summary>
    public const string XboxBoostLowering =
        "the Xbox loader's saturation boost on every entry, alpha unchanged (" + BosLevelSceneFormat.XboxSaturationRuleId +
        ")";

    /// <summary>The evidence of a world texture palette's expansion.</summary>
    public const string PaletteEvidence =
        "a palette block's 256 stored RGBA colors (spec 9.5) in logical order: on the PS2 logical index i is at stored " +
        "position i with bits 3 and 4 swapped (GS CSM1, spec 9.7 [C 0x001A0CC0]); bytes as stored; alpha raw (PS2 " +
        "0..0x80); what it means is the element's alpha class (V-ALPHA, " + BosLevelSceneFormat.AlphaRowsNote + ")";

    /// <summary>The evidence of an Xbox world texture palette's expansion.</summary>
    public const string XboxPaletteEvidence =
        "a palette block's 256 stored RGBA colors (spec 9.5), stored and read linearly on the Xbox (spec 9.7 [C Xbox " +
        "0x00084710]); bytes as stored; alpha raw (0..255: 0 where the PS2 alpha is 0, else 2a - 1), what it means is the " +
        "element's alpha class, read back as (a' + 1) >> 1 (V-ALPHA, " + BosLevelSceneFormat.AlphaRowsNote + "); the " +
        "colors as stored: each image applies the loader's saturation boost before its vertex color and alpha rule (" +
        BosLevelSceneFormat.XboxSaturationRuleId + ")";

    /// <summary>The evidence of the Xbox water texture's palette expansion.</summary>
    public const string XboxWaterPaletteEvidence =
        "the P8 texture's 1,024-byte RGBA palette at its data offset, read linearly as BosXboxTexture reads it; alpha raw " +
        "(the byte the loader writes into A8R8G8B8); the colors as stored: the image's PLTE applies the loader's " +
        "saturation boost unless the header sets bit 0x08 (" + BosLevelSceneFormat.XboxSaturationRuleId + ")";

    /// <summary>The evidence of the water texture's CLUT expansion.</summary>
    public const string WaterPaletteEvidence =
        "the .tex CLUT transfer (a 16 x 16 PSMCT32 image in CSM1 order) as BosTexture reads it, in logical order; alpha " +
        "raw (0..0x80)";

    private readonly IBosLevelSceneTextureCodec _codec;
    private readonly CancellationToken _cancellationToken;
    private readonly List<SceneImage> _images = [];
    private readonly BosLevelSceneInputs _inputs;
    private readonly Dictionary<(int Cell, long Offset), int> _paletteByBlock = new();
    private readonly List<uint[]> _paletteColors = [];
    private readonly Dictionary<(int Cell, long Offset), string> _paletteProblems = new();
    private readonly List<ScenePalette> _palettes = [];
    private readonly ModelReadPurpose _purpose;
    private (int? Image, string? Reason)? _water;

    /// <summary>Creates the builder for one level read.</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="purpose">The read's purpose: an inspection read decodes no pixel.</param>
    /// <param name="codec">Every pixel operation (a spy in tests).</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    public BosLevelSceneTextures(BosLevelSceneInputs inputs, ModelReadPurpose purpose, IBosLevelSceneTextureCodec codec,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(codec);
        _inputs = inputs;
        _purpose = purpose;
        _codec = codec;
        _cancellationToken = cancellationToken;
        Ambient = BosLevelAmbient.Of(inputs.Level.Record);
    }

    /// <summary>The one sampler every image binds: repeat (retail UVs never leave [0, 1], so it is not exercised).</summary>
    public static IReadOnlyList<SceneSampler> Samplers { get; } = [new(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat)];

    /// <summary>The level's static ambient, whose alpha Af every world texture is lowered with.</summary>
    public BosLevelAmbient Ambient { get; }

    /// <summary>The images, in the order bound.</summary>
    public IReadOnlyList<SceneImage> Images => _images;

    /// <summary>The palettes, in the order first bound.</summary>
    public IReadOnlyList<ScenePalette> Palettes => _palettes;

    /// <summary>World texture images a conversion read decoded (a darkening image counted on its own).</summary>
    public int Decoded { get; private set; }

    /// <summary>True when images carry decoded payloads (a conversion read).</summary>
    public bool DecodesPixels => _purpose != ModelReadPurpose.Inspection;

    /// <summary>Texels bound so far (width x height summed over the world texture images), within <see cref="BosLevelSceneFormat.MaximumTexels" />.</summary>
    public long Texels { get; private set; }

    /// <summary>
    ///     Xbox images whose palette the loader's saturation boost reaches
    ///     (<see cref="BosLevelSceneFormat.XboxSaturationRule" />): every world texture image and the water unless its header
    ///     sets bit 0x08; counted in both read purposes.
    /// </summary>
    public int SaturationBoosted { get; private set; }

    /// <summary>
    ///     Xbox images whose texture header sets bit 0x08, so the loader keeps their stored colors (none on retail).
    /// </summary>
    public int SaturationKept { get; private set; }

    private string PackIdentity => _inputs.PackCompanion?.Identity ?? _inputs.Reference.ToString();

    private AssetReference? PackReference => _inputs.PackCompanion?.Item.Reference;

    private long PackBase => _inputs.Level.TexturePack?.Offset ?? 0;

    /// <summary>
    ///     Binds one drawable element's texture: its image (modulated by the element's vertex colors and lowered by its
    ///     alpha class), or why it is untextured; with darkening batches a flag-0x10 element also gets its darkening image
    ///     (see the type remarks), unless the texel budget would not hold both.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="light">The element's vertex lighting.</param>
    /// <param name="darkening">The batches its packet draws under the plain darkening (empty for none).</param>
    /// <param name="arrays">
    ///     The element's mesh arrays for a texture size, built on demand: a conversion read of a lit element bakes its
    ///     image from their triangles.
    /// </param>
    /// <returns>The binding.</returns>
    public BosLevelSceneTextureBinding Bind(BosWorldElement element, BosLevelSceneElementLight light,
        IReadOnlyList<int> darkening, Func<int, int, BosLevelScenePacketMesh> arrays)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(light);
        ArgumentNullException.ThrowIfNull(darkening);
        ArgumentNullException.ThrowIfNull(arrays);
        _cancellationToken.ThrowIfCancellationRequested();
        var culture = CultureInfo.InvariantCulture;
        var alphaClass = BosWorldAlpha.Classify(element.Flags);
        if (element.TextureCell == 0)
        {
            return new BosLevelSceneTextureBinding
            {
                CellZero = true,
                AlphaClass = alphaClass,
                UntexturedReason = "texture cell 0: the element names no texture"
            };
        }

        if (_inputs.Pack is not { } pack)
        {
            return new BosLevelSceneTextureBinding
            {
                AlphaClass = alphaClass,
                UntexturedReason = "the texture pack does not read: " + (_inputs.PackProblem ?? "not located")
            };
        }

        if (!pack.TryFind(element, out var chunk, out var descriptor))
        {
            return new BosLevelSceneTextureBinding
            {
                AlphaClass = alphaClass,
                UntexturedReason = string.Create(culture,
                    $"cell {element.TextureCell} offset 0x{element.DescriptorOffset:X} names no descriptor of the pack")
            };
        }

        var located = new BosLevelSceneTextureBinding
        {
            Width = descriptor.Width,
            Height = descriptor.Height,
            Chunk = chunk,
            Descriptor = descriptor,
            AlphaClass = alphaClass
        };
        if (descriptor.Problem is { } problem)
        {
            return Untextured(located, problem);
        }

        var texels = (long)descriptor.Width * descriptor.Height;
        if (Texels + texels > BosLevelSceneFormat.MaximumTexels)
        {
            return Untextured(located, string.Create(culture,
                $"its {texels} texels would pass the level's {BosLevelSceneFormat.MaximumTexels}-texel budget ({Texels} bound)"));
        }

        var wantsDarkening = darkening.Count > 0 && alphaClass == BosWorldAlphaClass.Environment;
        var makesDarkening = wantsDarkening && Texels + 2 * texels <= BosLevelSceneFormat.MaximumTexels;
        var darkeningProblem = wantsDarkening && !makesDarkening
            ? string.Create(culture,
                $"its darkening image's {texels} texels would pass the level's {BosLevelSceneFormat.MaximumTexels}-texel budget")
            : null;
        if (PaletteOf(chunk, descriptor, out var paletteProblem) is not { } palette)
        {
            return Untextured(located, paletteProblem);
        }

        var bake = new ImageBake(light, makesDarkening ? darkening : [], arrays);
        if (!TryWorldImages(chunk, descriptor, palette, alphaClass, bake, out var images, out var imageProblem))
        {
            return Untextured(located, imageProblem);
        }

        Texels += makesDarkening ? 2 * texels : texels;
        return new BosLevelSceneTextureBinding
        {
            ImageIndex = images.Image,
            DarkeningImageIndex = images.Darkening,
            DarkeningProblem = darkeningProblem,
            PaletteIndex = palette,
            Width = descriptor.Width,
            Height = descriptor.Height,
            Chunk = chunk,
            Descriptor = descriptor,
            AlphaClass = alphaClass,
            RuleEntries = CountRuleEntries(_paletteColors[palette], alphaClass),
            Statistics = images.Statistics,
            Bake = light.IsConstant ? BosLevelSceneLightBakeKind.Palette : BosLevelSceneLightBakeKind.Texels,
            BakeStatistics = bake.Statistics
        };
    }

    /// <summary>The water image (built once): its index, or why there is none.</summary>
    /// <returns>The image index and the reason it is null.</returns>
    public (int? Image, string? Reason) Water()
    {
        _water ??= BuildWater();
        return _water.Value;
    }

    /// <summary>A descriptor's own bytes (one stride), as stored.</summary>
    /// <param name="descriptor">The descriptor.</param>
    /// <returns>The hex text.</returns>
    public static string RawHex(BosWorldTextureDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return Convert.ToHexString(descriptor.Raw.Span);
    }

    /// <summary>
    ///     The palette a decoded world texture is drawn with (see the type remarks): on the Xbox every logical entry through
    ///     the level streamer's saturation boost (<see cref="BosXboxTexture.BoostPaletteEntry" />, which runs per
    ///     descriptor with no opt-out test), alpha unchanged; on the PS2 the logical palette itself.
    /// </summary>
    /// <param name="palette">The logical palette as stored, packed R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24.</param>
    /// <param name="platform">The console it was stored for.</param>
    /// <returns>The drawn palette: a new array on the Xbox, <paramref name="palette" /> itself on the PS2.</returns>
    internal static uint[] DrawnPalette(uint[] palette, BosPlatform platform)
    {
        ArgumentNullException.ThrowIfNull(palette);
        return platform == BosPlatform.Xbox ? BosXboxTexture.BoostPalette(palette) : palette;
    }

    /// <summary>
    ///     The texel counts of a decoded texture under the alpha rules with <paramref name="vertexAlpha" />, over its
    ///     covered texels (see <see cref="BosLevelSceneAlphaStatistics" />). Counted on the stored palette, which gives the
    ///     drawn palette's counts too: the Xbox boost keeps every alpha, and an entry keeps a non-zero channel exactly when
    ///     it had one (16,777,216 of 16,777,216 colors), which is all the plain rule's change test reads.
    /// </summary>
    /// <param name="image">The decoded texture.</param>
    /// <param name="vertexAlpha">Af.</param>
    /// <returns>The counts.</returns>
    internal static BosLevelSceneAlphaStatistics TexelStatistics(BosWorldTextureImage image, int vertexAlpha)
    {
        ArgumentNullException.ThrowIfNull(image);
        var count = image.Palette.Length;
        var keeps = new bool[count];
        var weights = new int[count];
        var changes = new bool[count];
        for (var i = 0; i < count; i++)
        {
            var color = image.Palette[i];
            var alpha = BosWorldAlpha.Ps2Alpha(image.Platform, (int)(color >> 24));
            keeps[i] = BosWorldAlpha.CutoutKeeps(alpha, vertexAlpha);
            weights[i] = BosWorldAlpha.DarkeningWeight(alpha, vertexAlpha);
            changes[i] = ChangesColor(color, alpha, vertexAlpha);
        }

        long covered = 0;
        long kept = 0;
        long darkening = 0;
        long changed = 0;
        const int side = BosWorldTextureCodec.BlockSide;
        for (var block = 0; block < image.BlockPresent.Count; block++)
        {
            if (!image.BlockPresent[block])
            {
                continue;
            }

            var x0 = block % image.BlockColumns * side;
            var y0 = block / image.BlockColumns * side;
            for (var y = y0; y < Math.Min(y0 + side, image.Height); y++)
            {
                for (var x = x0; x < Math.Min(x0 + side, image.Width); x++)
                {
                    var index = image.Indices[y * image.Width + x];
                    covered++;
                    kept += keeps[index] ? 1 : 0;
                    darkening += weights[index];
                    changed += changes[index] ? 1 : 0;
                }
            }
        }

        return new BosLevelSceneAlphaStatistics(covered, kept, darkening, changed);
    }

    /// <summary>
    ///     Palette entries a rule acts on: a cutout's kept entries, a plain element's changed ones; else null. Counted on the
    ///     stored palette, which the Xbox boost would not change (see <see cref="TexelStatistics" />).
    /// </summary>
    private int? CountRuleEntries(uint[] colors, BosWorldAlphaClass alphaClass)
    {
        var af = Ambient.Alpha;
        var platform = _inputs.Level.Platform;
        return alphaClass switch
        {
            BosWorldAlphaClass.Cutout => colors.Count(color =>
                BosWorldAlpha.CutoutKeeps(BosWorldAlpha.Ps2Alpha(platform, (int)(color >> 24)), af)),
            BosWorldAlphaClass.Plain => colors.Count(color =>
                ChangesColor(color, BosWorldAlpha.Ps2Alpha(platform, (int)(color >> 24)), af)),
            _ => null
        };
    }

    /// <summary>True when the plain darkening changes any of a packed color's R, G and B.</summary>
    private static bool ChangesColor(uint color, int textureAlpha, int vertexAlpha)
    {
        for (var shift = 0; shift < 24; shift += 8)
        {
            var channel = (int)((color >> shift) & 0xFF);
            if (BosWorldAlpha.Darken(channel, textureAlpha, vertexAlpha) != channel)
            {
                return true;
            }
        }

        return false;
    }

    private static BosLevelSceneTextureBinding Untextured(BosLevelSceneTextureBinding located, string reason)
    {
        return new BosLevelSceneTextureBinding
        {
            Width = located.Width,
            Height = located.Height,
            Chunk = located.Chunk,
            Descriptor = located.Descriptor,
            AlphaClass = located.AlphaClass,
            UntexturedReason = string.Create(CultureInfo.InvariantCulture,
                $"cell {located.Chunk!.CellNumber} descriptor 0x{located.Descriptor!.Offset:X}: {reason}")
        };
    }

    /// <summary>The palette of a descriptor's palette block, added once per distinct block.</summary>
    private int? PaletteOf(BosWorldTextureChunk chunk, BosWorldTextureDescriptor descriptor, out string problem)
    {
        var key = (chunk.CellNumber, descriptor.PaletteBlockOffset);
        problem = string.Empty;
        if (_paletteByBlock.TryGetValue(key, out var known))
        {
            return known;
        }

        if (_paletteProblems.TryGetValue(key, out var failed))
        {
            problem = failed;
            return null;
        }

        if (!BosWorldTexturePalette.TryRead(chunk.Bytes.Span, descriptor.PaletteBlockOffset, chunk.Platform,
                out var palette, out var error))
        {
            _paletteProblems[key] = error;
            problem = error;
            return null;
        }

        var culture = CultureInfo.InvariantCulture;
        var offset = (int)descriptor.PaletteBlockOffset;
        var stored = chunk.Bytes.Slice(offset, BosWorldTexturePalette.ColourCount * 4);
        var location = new SceneSourceLocation(PackIdentity,
            string.Create(culture, $"cell:{chunk.CellNumber}/palette@0x{offset:X}"),
            PackBase + chunk.PackOffset + offset, stored.Length, PackReference);
        var rule = chunk.Platform == BosPlatform.Ps2
            ? new ScenePaletteRule(PaletteRuleId, SceneValueProvenance.ReverseEngineered, PaletteEvidence)
            : new ScenePaletteRule(XboxPaletteRuleId, SceneValueProvenance.ReverseEngineered, XboxPaletteEvidence);
        _palettes.Add(new ScenePalette(string.Create(culture, $"cell {chunk.CellNumber} palette 0x{offset:X}"),
            ScenePaletteEncoding.Rgba8, PaletteContainer, stored, Entries(palette.Colours), rule, location));
        _paletteColors.Add(palette.Colours);
        var index = _palettes.Count - 1;
        _paletteByBlock[key] = index;
        return index;
    }

    /// <summary>
    ///     The image of one world texture descriptor baked by the element's vertex colors and lowered by
    ///     <paramref name="alphaClass" /> and, when the bake names darkening batches, its darkening image (see the type
    ///     remarks), decoding the texture once; false with the reason when it does not decode.
    /// </summary>
    private bool TryWorldImages(BosWorldTextureChunk chunk, BosWorldTextureDescriptor descriptor, int palette,
        BosWorldAlphaClass alphaClass, ImageBake bake,
        out (int Image, int? Darkening, BosLevelSceneAlphaStatistics? Statistics) images, out string problem)
    {
        problem = string.Empty;
        images = default;
        BosWorldTextureImage? decoded = null;
        if (DecodesPixels)
        {
            if (!_codec.TryDecodeWorldTexture(chunk, descriptor, out var image, out var error))
            {
                problem = "does not decode: " + error;
                return false;
            }

            decoded = image;
        }

        var main = AddWorldImage(chunk, descriptor, palette, alphaClass, new ImagePart(bake, false), decoded);
        int? second = bake.Darkening.Count > 0
            ? AddWorldImage(chunk, descriptor, palette, BosWorldAlphaClass.Plain, new ImagePart(bake, true), decoded)
            : null;
        images = (main, second, decoded is null ? null : TexelStatistics(decoded, Ambient.Alpha));
        return true;
    }

    /// <summary>Adds one world texture image: the descriptor's provenance and, when decoded, the baked PNG.</summary>
    private int AddWorldImage(BosWorldTextureChunk chunk, BosWorldTextureDescriptor descriptor, int palette,
        BosWorldAlphaClass alphaClass, ImagePart part, BosWorldTextureImage? decoded)
    {
        var culture = CultureInfo.InvariantCulture;
        var darkeningPart = part.Darkening;
        var light = part.Bake.Light;
        var stride = BosWorldTexturePack.DescriptorStride(chunk.Platform);
        var xbox = chunk.Platform == BosPlatform.Xbox;
        var location = new SceneSourceLocation(PackIdentity,
            string.Create(culture, $"cell:{chunk.CellNumber}/descriptor@0x{descriptor.Offset:X}"),
            PackBase + chunk.PackOffset + descriptor.Offset, stride, PackReference);
        var fields = new JsonObject
        {
            ["cell"] = chunk.CellNumber,
            ["chunkPackOffset"] = chunk.PackOffset,
            ["descriptorOffset"] = descriptor.Offset,
            ["width"] = descriptor.Width,
            ["height"] = descriptor.Height,
            ["paletteBlockOffset"] = descriptor.PaletteBlockOffset,
            ["blocks"] = descriptor.Blocks.Count,
            ["missingBlocks"] = descriptor.MissingBlocks,
            ["platform"] = chunk.Platform.ToString(),
            ["alphaClass"] = alphaClass.ToString(),
            ["alphaRuleId"] = BosLevelSceneFormat.AlphaRuleId(alphaClass),
            ["darkeningPart"] = darkeningPart,
            ["vertexAlpha"] = Ambient.Alpha,
            ["vertexAlphaSource"] = Ambient.Source.ToString(),
            ["lightBake"] = light.IsConstant ? "palette" : "texels",
            ["lightRuleId"] = BosLevelSceneFormat.LightBakeRuleId,
            ["vertexColor"] = light.IsConstant ? Color(light.Constant) : null,
            ["vertexColorMinimum"] = Color(light.Minimum),
            ["vertexColorMaximum"] = Color(light.Maximum)
        };
        if (xbox)
        {
            // The level streamer's loop boosts every world palette, with no opt-out test (see the type remarks).
            fields["saturationBoosted"] = true;
            fields["saturationRuleId"] = BosLevelSceneFormat.XboxSaturationRuleId;
            SaturationBoosted++;
        }

        var details = fields.ToJsonString();
        var reason = DecodeReason + " " + (xbox ? XboxBoostLowering + ", then " : string.Empty) +
                     BosLevelSceneFormat.LightLowering(light.IsConstant) + ", then " +
                     BosLevelSceneFormat.AlphaLowering(alphaClass, darkeningPart);
        var sourceDescriptor = SourceDescriptor(descriptor.Width, descriptor.Height, chunk.Platform, alphaClass);
        SceneImageSource source;
        if (decoded is null)
        {
            source = new SceneImageSource(WorldTextureContainer, sourceDescriptor, null, location,
                derivation: new SceneImageDerivation(DecodeRecipe, [], details, reason),
                origin: SceneImageOrigin.Derived, missingReason: InspectionReason, paletteIndex: palette);
        }
        else
        {
            var (png, pngDescriptor) = Baked(decoded, alphaClass, part);
            var payload = new SceneImagePayload(PngContainer, png);
            source = new SceneImageSource(WorldTextureContainer, sourceDescriptor, null, location,
                derivation: new SceneImageDerivation(DecodeRecipe, [], details, reason, payload, pngDescriptor),
                origin: SceneImageOrigin.Derived, paletteIndex: palette);
            Decoded++;
        }

        var name = string.Create(culture, $"cell{chunk.CellNumber}@0x{descriptor.Offset:X}");
        _images.Add(new SceneImage(darkeningPart ? name + DarkeningSuffix : name, source));
        return _images.Count - 1;
    }

    /// <summary>
    ///     The PNG of a decoded texture baked by its element's vertex colors and alpha class (see the type remarks): an
    ///     indexed PNG of the palette lowered for the one color, or a truecolor bake of the part's triangles.
    /// </summary>
    private (byte[] Png, SceneTextureDescriptor Descriptor) Baked(BosWorldTextureImage image,
        BosWorldAlphaClass alphaClass, ImagePart part)
    {
        // Both bakes read the palette the console draws: on the Xbox every entry boosted BEFORE the vertex color and the
        // alpha rule (see the type remarks), never a lit or darkened palette boosted afterwards.
        var drawn = BosLevelSceneBakeSource.Of(image);
        var light = part.Bake.Light;
        if (light.IsConstant)
        {
            var (rgb, transparency) = BosLevelSceneLightBake.Palette(drawn.Palette, drawn.Platform, alphaClass,
                light.Constant);
            return (_codec.EncodeIndexedPng(image.Width, image.Height, image.Indices, rgb, transparency),
                PngDescriptor(image.Width, image.Height, PngAlpha(alphaClass)));
        }

        var arrays = part.Bake.Arrays(image.Width, image.Height);
        var baked = BosLevelSceneLightBake.Texels(drawn, alphaClass, Triangles(arrays, light, part), light.Unlit);
        part.Bake.Statistics.Add(baked);
        return (_codec.EncodeTruecolorPng(image.Width, image.Height, baked.Pixels, baked.HasAlpha),
            TruecolorDescriptor(image.Width, image.Height, baked.HasAlpha));
    }

    /// <summary>
    ///     The kept triangles of an image's part in texel space with their pool vertices' colors: the darkening batches'
    ///     strips for a darkening image, the other strips for the base image of a split element, every strip otherwise.
    /// </summary>
    private static List<BosLevelSceneLitTriangle> Triangles(BosLevelScenePacketMesh arrays,
        BosLevelSceneElementLight light, ImagePart part)
    {
        var darkening = new HashSet<int>(part.Bake.Darkening);
        var triangles = new List<BosLevelSceneLitTriangle>(arrays.Triangles);
        for (var strip = 0; strip < arrays.Strips.Count; strip++)
        {
            if (darkening.Count > 0 && darkening.Contains(strip) != part.Darkening)
            {
                continue;
            }

            var range = arrays.Strips[strip];
            for (var i = range.FirstIndex; i < range.FirstIndex + range.IndexCount; i += 3)
            {
                triangles.Add(new BosLevelSceneLitTriangle(Corner(arrays, light, arrays.Indices[i]),
                    Corner(arrays, light, arrays.Indices[i + 1]), Corner(arrays, light, arrays.Indices[i + 2])));
            }
        }

        return triangles;
    }

    /// <summary>One vertex as a lit corner: its UV in texel units and its pool vertex's color.</summary>
    private static BosLevelSceneLitCorner Corner(BosLevelScenePacketMesh arrays, BosLevelSceneElementLight light,
        int vertex)
    {
        var uv = arrays.Vertices[vertex].TexCoord;
        return new BosLevelSceneLitCorner((double)uv.X * arrays.Width, (double)uv.Y * arrays.Height,
            light.Colors[arrays.VertexSources[vertex]]);
    }

    /// <summary>A vertex color as a JSON array (R, G, B, A).</summary>
    private static JsonArray Color(BosWorldVertexColor color)
    {
        return new JsonArray(color.Red, color.Green, color.Blue, color.Alpha);
    }

    /// <summary>The slot-7 water image (see the type remarks), or null with the reason.</summary>
    private (int? Image, string? Reason) BuildWater()
    {
        var culture = CultureInfo.InvariantCulture;
        if (_inputs.WaterTexture is not { } bytes)
        {
            return (null, "the slot-7 water texture does not resolve: " + (_inputs.WaterTextureProblem ?? "absent"));
        }

        if (_inputs.Level.Platform == BosPlatform.Xbox)
        {
            return BuildXboxWater(bytes);
        }

        if (!BosTexture.IsTexture(bytes))
        {
            return (null, "the slot-7 section is not a PS2 .tex (BosTexture shape)");
        }

        var width = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2));
        var identity = _inputs.WaterCompanion?.Identity ?? _inputs.Reference.ToString();
        var section = _inputs.Level.Slots[BosLevelRecord.WaterTextureSlot].Section;
        var location = new SceneSourceLocation(identity, "slot:7", section.Offset, bytes.Length,
            _inputs.WaterCompanion?.Item.Reference);
        var descriptor = new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)],
            pixelFormatNamespace: PixelFormatNamespace, pixelFormatCode: "tex/psmt8", bitsPerPixel: 8,
            channels: SceneTextureChannels.Indexed, colorSpace: SceneColorSpace.Srgb,
            colorSpaceProvenance: SceneValueProvenance.Assumed, colorSpaceEvidence: ColorSpaceEvidence,
            alphaMeaning: SceneAlphaMeaning.Straight, layout: "gs-block");
        var original = new SceneImagePayload(WaterContainer, bytes);
        if (!DecodesPixels)
        {
            _images.Add(new SceneImage("water", new SceneImageSource(WaterContainer, descriptor, original, location,
                origin: SceneImageOrigin.SourceReference)));
            return (_images.Count - 1, null);
        }

        if (!_codec.TryDecodeTexture(bytes, _inputs.FileName + " water texture", out var texture, out var error))
        {
            return (null, "the slot-7 water texture does not decode: " + error);
        }

        if (texture.Clut is not { } clut || texture.Indices is not { } indices || texture.Uploads.Count == 0)
        {
            return (null, "the slot-7 water texture is true color, which the water quad does not bind");
        }

        var clutUpload = texture.Uploads[0];
        var palette = new ScenePalette("water", ScenePaletteEncoding.Rgba8, WaterContainer,
            (ReadOnlyMemory<byte>)bytes.AsMemory(clutUpload.DataOffset, clutUpload.Length), Entries(clut),
            new ScenePaletteRule(WaterPaletteRuleId, SceneValueProvenance.ReverseEngineered, WaterPaletteEvidence),
            new SceneSourceLocation(identity, "slot:7/clut", section.Offset + clutUpload.DataOffset, clutUpload.Length,
                _inputs.WaterCompanion?.Item.Reference));
        _palettes.Add(palette);
        _paletteColors.Add(clut);
        var paletteIndex = _palettes.Count - 1;
        var transparency = new byte[clut.Length];
        for (var i = 0; i < clut.Length; i++)
        {
            var alpha = (byte)(clut[i] >> 24);
            transparency[i] = texture.AlphaIsFlag ? FlagAlpha(alpha) : BosTexture.ScaleAlpha(alpha);
        }

        var png = _codec.EncodeIndexedPng(texture.Width, texture.Height, indices, BosWorldAlpha.StoredRgb(clut),
            transparency);
        var details = new JsonObject
        {
            ["width"] = texture.Width,
            ["height"] = texture.Height,
            ["alphaIsFlag"] = texture.AlphaIsFlag,
            ["coveredTexels"] = texture.CoveredTexels
        }.ToJsonString();
        var derivation = new SceneImageDerivation(WaterRecipe, [], details,
            string.Create(culture, $"indices as decoded; PLTE the CLUT's RGB; tRNS: {BosLevelSceneFormat.WaterAlphaRule}"),
            new SceneImagePayload(PngContainer, png),
            PngDescriptor(texture.Width, texture.Height, SceneAlphaMeaning.Straight));
        _images.Add(new SceneImage("water", new SceneImageSource(WaterContainer, descriptor, original, location,
            derivation: derivation, origin: SceneImageOrigin.SourceReference, paletteIndex: paletteIndex)));
        return (_images.Count - 1, null);
    }

    /// <summary>
    ///     The Xbox slot-7 water image: the P8 section (<see cref="BosXboxTexture" />) as its original, and on a conversion
    ///     read an indexed PNG of its indices with the palette's RGB through the loader's saturation boost (unless the header
    ///     sets bit 0x08) and its stored alpha as the tRNS (see <see cref="BosLevelSceneFormat.WaterAlphaRule" />); or null
    ///     with the reason.
    /// </summary>
    private (int? Image, string? Reason) BuildXboxWater(byte[] bytes)
    {
        if (!BosXboxTexture.IsTexture(bytes))
        {
            return (null, "the slot-7 section is not an Xbox P8 texture (BosXboxTexture shape)");
        }

        var width = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2));

        // The clump upload (0x00085083) skips the boost when the header's flags at +4 set bit 0x08, as
        // BosXboxTexture.IsSaturationBoosted reads them; an inspection read decodes nothing, so it reads the bit here.
        var boosted = (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)) &
                       BosXboxTexture.SaturationSuppressedFlag) == 0;
        var identity = _inputs.WaterCompanion?.Identity ?? _inputs.Reference.ToString();
        var section = _inputs.Level.Slots[BosLevelRecord.WaterTextureSlot].Section;
        var location = new SceneSourceLocation(identity, "slot:7", section.Offset, bytes.Length,
            _inputs.WaterCompanion?.Item.Reference);
        var descriptor = new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)],
            pixelFormatNamespace: PixelFormatNamespace, pixelFormatCode: "xbox-tex/p8", bitsPerPixel: 8,
            channels: SceneTextureChannels.Indexed, colorSpace: SceneColorSpace.Srgb,
            colorSpaceProvenance: SceneValueProvenance.Assumed, colorSpaceEvidence: ColorSpaceEvidence,
            alphaMeaning: SceneAlphaMeaning.Straight, layout: "row-major");
        var original = new SceneImagePayload(XboxWaterContainer, bytes);
        if (!DecodesPixels)
        {
            _images.Add(new SceneImage("water", new SceneImageSource(XboxWaterContainer, descriptor, original, location,
                origin: SceneImageOrigin.SourceReference)));
            CountSaturation(boosted);
            return (_images.Count - 1, null);
        }

        if (!_codec.TryDecodeXboxTexture(bytes, _inputs.FileName + " water texture", out var texture, out var error))
        {
            return (null, "the slot-7 water texture does not decode: " + error);
        }

        var paletteBytes = bytes.AsMemory(texture.DataOffset, BosXboxTexture.PaletteLength);
        _palettes.Add(new ScenePalette("water", ScenePaletteEncoding.Rgba8, XboxWaterContainer,
            (ReadOnlyMemory<byte>)paletteBytes, Entries(texture.Palette),
            new ScenePaletteRule(XboxWaterPaletteRuleId, SceneValueProvenance.ReverseEngineered,
                XboxWaterPaletteEvidence),
            new SceneSourceLocation(identity, "slot:7/palette", section.Offset + texture.DataOffset,
                BosXboxTexture.PaletteLength, _inputs.WaterCompanion?.Item.Reference)));
        _paletteColors.Add(texture.Palette);
        var paletteIndex = _palettes.Count - 1;
        var transparency = new byte[texture.Palette.Length];
        for (var i = 0; i < transparency.Length; i++)
        {
            transparency[i] = (byte)(texture.Palette[i] >> 24);
        }

        // The tRNS above is the STORED alpha; the boost never changes alpha, so only the PLTE differs.
        var drawn = boosted ? BosXboxTexture.BoostPalette(texture.Palette) : texture.Palette;
        var png = _codec.EncodeIndexedPng(texture.Width, texture.Height, texture.Indices, BosWorldAlpha.StoredRgb(drawn),
            transparency);
        var details = new JsonObject
        {
            ["width"] = texture.Width,
            ["height"] = texture.Height,
            ["flags"] = texture.Flags,
            ["dataOffset"] = texture.DataOffset,
            ["saturationBoosted"] = boosted,
            ["saturationRuleId"] = BosLevelSceneFormat.XboxSaturationRuleId
        }.ToJsonString();
        var plte = boosted
            ? "PLTE the palette's RGB through the loader's saturation boost (" + BosLevelSceneFormat.XboxSaturationRuleId +
              ")"
            : "PLTE the palette's RGB as stored (the header's bit 0x08 suppresses the loader's saturation boost, " +
              BosLevelSceneFormat.XboxSaturationRuleId + ")";
        var derivation = new SceneImageDerivation(XboxWaterRecipe, [], details,
            "indices as stored; " + plte + "; tRNS the stored alpha: " + BosLevelSceneFormat.WaterAlphaRule,
            new SceneImagePayload(PngContainer, png),
            PngDescriptor(texture.Width, texture.Height, SceneAlphaMeaning.Straight));
        _images.Add(new SceneImage("water", new SceneImageSource(XboxWaterContainer, descriptor, original, location,
            derivation: derivation, origin: SceneImageOrigin.SourceReference, paletteIndex: paletteIndex)));
        CountSaturation(boosted);
        return (_images.Count - 1, null);
    }

    /// <summary>Counts one Xbox clump texture image as boosted, or as kept by its header's bit 0x08.</summary>
    private void CountSaturation(bool boosted)
    {
        if (boosted)
        {
            SaturationBoosted++;
        }
        else
        {
            SaturationKept++;
        }
    }

    /// <summary>A flag alpha (0 or 1 on every sampled texel) as 0 or 255, as BosTexture renders it.</summary>
    private static byte FlagAlpha(byte alpha)
    {
        return alpha == 0 ? (byte)0 : (byte)255;
    }

    /// <summary>
    ///     What a world texture's stored alpha means for its element (see the type remarks): Coverage for a cutout, Opaque
    ///     for a plain or flag-0x10 element (the engine draws those surfaces opaque), Unknown for an unclassified one.
    /// </summary>
    private static SceneAlphaMeaning SourceAlpha(BosWorldAlphaClass alphaClass)
    {
        return alphaClass switch
        {
            BosWorldAlphaClass.Cutout => SceneAlphaMeaning.Coverage,
            BosWorldAlphaClass.Unclassified => SceneAlphaMeaning.Unknown,
            _ => SceneAlphaMeaning.Opaque
        };
    }

    /// <summary>What a lowered PNG's alpha means: Coverage for a cutout's tRNS, Opaque for a PNG without one.</summary>
    private static SceneAlphaMeaning PngAlpha(BosWorldAlphaClass alphaClass)
    {
        return alphaClass == BosWorldAlphaClass.Cutout ? SceneAlphaMeaning.Coverage : SceneAlphaMeaning.Opaque;
    }

    /// <summary>The source descriptor of a world texture: indexed, Huffman-coded 16 x 16 blocks, alpha by its element's class.</summary>
    private static SceneTextureDescriptor SourceDescriptor(int width, int height, BosPlatform platform,
        BosWorldAlphaClass alphaClass)
    {
        return new SceneTextureDescriptor(width > 0 ? width : (int?)null, height > 0 ? height : (int?)null,
            mipLevels: width > 0 && height > 0
                ? new[] { new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height) }
                : null,
            pixelFormatNamespace: PixelFormatNamespace,
            pixelFormatCode: platform == BosPlatform.Ps2 ? "world-texture/psmt8" : "world-texture/p8", bitsPerPixel: 8,
            channels: SceneTextureChannels.Indexed, compression: "huffman-16x16-blocks", colorSpace: SceneColorSpace.Srgb,
            colorSpaceProvenance: SceneValueProvenance.Assumed, colorSpaceEvidence: ColorSpaceEvidence,
            alphaMeaning: SourceAlpha(alphaClass), layout: "16x16-blocks-row-major");
    }

    /// <summary>The descriptor of an indexed PNG payload.</summary>
    private static SceneTextureDescriptor PngDescriptor(int width, int height, SceneAlphaMeaning alpha)
    {
        return new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)], bitsPerPixel: 8,
            channels: SceneTextureChannels.Indexed, colorSpace: SceneColorSpace.Srgb,
            colorSpaceProvenance: SceneValueProvenance.Assumed, colorSpaceEvidence: ColorSpaceEvidence,
            alphaMeaning: alpha, layout: "row-major");
    }

    /// <summary>The descriptor of a truecolor PNG payload: RGB opaque, or RGBA whose alpha is a 0 / 255 coverage.</summary>
    private static SceneTextureDescriptor TruecolorDescriptor(int width, int height, bool alpha)
    {
        return new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)],
            bitsPerPixel: alpha ? 32 : 24, channels: alpha ? SceneTextureChannels.Rgba : SceneTextureChannels.Rgb,
            colorSpace: SceneColorSpace.Srgb, colorSpaceProvenance: SceneValueProvenance.Assumed,
            colorSpaceEvidence: ColorSpaceEvidence,
            alphaMeaning: alpha ? SceneAlphaMeaning.Coverage : SceneAlphaMeaning.Opaque, layout: "row-major");
    }

    /// <summary>Packed R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24 colors as palette entries, alpha raw.</summary>
    private static ScenePaletteEntry[] Entries(uint[] colors)
    {
        var entries = new ScenePaletteEntry[colors.Length];
        for (var i = 0; i < colors.Length; i++)
        {
            var color = colors[i];
            entries[i] = new ScenePaletteEntry((byte)color, (byte)(color >> 8), (byte)(color >> 16),
                (byte)(color >> 24));
        }

        return entries;
    }

    /// <summary>What one element's images are baked with: its lighting, its darkening batches and its arrays.</summary>
    /// <param name="Light">The element's vertex lighting.</param>
    /// <param name="Darkening">The darkening batches of a split element (its strips), else empty.</param>
    /// <param name="Arrays">The element's arrays for a texture size, built on demand.</param>
    private sealed record ImageBake(
        BosLevelSceneElementLight Light,
        IReadOnlyList<int> Darkening,
        Func<int, int, BosLevelScenePacketMesh> Arrays)
    {
        /// <summary>The truecolor bakes' counts summed over the element's images.</summary>
        public BosLevelSceneBakeStatistics Statistics { get; } = new();
    }

    /// <summary>One image of an element: the base image, or the darkening image of a split element.</summary>
    /// <param name="Bake">The element's bake context.</param>
    /// <param name="Darkening">True for the darkening image.</param>
    private sealed record ImagePart(ImageBake Bake, bool Darkening);
}
