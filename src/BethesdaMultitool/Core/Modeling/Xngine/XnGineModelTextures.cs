using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     Resolves every primitive texture key of an XnGine read to an image, a solid color or nothing (cut-1c plan section 5,
///     slice 7), and builds the document's images, palettes, sampler and texture rows.
/// </summary>
/// <remarks>
///     <para>
///         Keys, per game. Daggerfall and Redguard: archive = key &gt;&gt; 7, record = key &amp; 0x7F; archives 0 and 1 are
///         the generated swatch tables (set names "Solid Colors A" and "Solid Colors B" in both games), so record r is
///         palette index r (set 000) or 128 + r (set 001), used as the BASE COLOR FACTOR with no image; any other archive
///         names <c>TEXTURE.aaa</c>, record r. Battlespire: a key at or above 0xFFF00000 is a solid color whose low word is
///         a 15-bit color shifted left one bit, read x555 with red high (reverse engineered and verified 2026-10-09,
///         <see cref="BattlespireTextureName.FillColor" />; only the 8-bit widening is Assumed); any other key is a base-40
///         BSI stem, image 0 of the BSI.BSA entry GAME.EXE takes for it, the FIRST in directory order that the findfirst
///         pattern <c>STEM*.BSI</c> matches (<see cref="BattlespireBsiLookup" />). The companion source is asked for that
///         pattern itself (<see cref="ClassicModelCompanions" /> answers it over BSI.BSA's directory); a longer entry name
///         raises <see cref="XnGineModelDiagnostics.TexturePrefixMatch" />, a stem no entry matches is GAME.EXE's solid fill
///         0xFFFE, white (<see cref="XnGineModelDiagnostics.TextureUnresolvedStem" />), and a source that answers no pattern
///         is asked for <c>STEM.BSI</c> by name (<see cref="XnGineModelDiagnostics.TextureLookupExactName" />). The material
///         row's <c>bsiLookup</c> records the stem, the pattern, the entry and the rule. A solid base color converts the
///         palette's display color from sRGB to linear (<see cref="SolidColorRuleId" />, Assumed), because
///         <see cref="SceneMaterial.BaseColor" /> is linear.
///     </para>
///     <para>
///         Daggerfall in a context (<see cref="XnGineTextureRequest.Variants" />: a scene's environment, climate, weather or
///         dungeon table, B5): a textured key draws the TEXTURE set FALL.EXE's sub_145CD picks for its stored set and record
///         (<see cref="DaggerfallTextureVariants" />), so the material, its image and its rows name the set drawn, the
///         material row keeps the stored set beside it (<c>drawnArchive</c>), and the remaps are reported
///         (<see cref="XnGineModelDiagnostics.TextureVariant" />). A read with no context keeps every stored set.
///     </para>
///     <para>
///         Palettes (<see cref="XnGineModelPalettes" />): Daggerfall ART_PAL.COL, or PAL.RAW when the source answers no
///         ART_PAL.COL at all (<see cref="DaggerfallTexturePalette" />, DF1995-TEXTURES: the 1995 demos ship none; the
///         choice raises <see cref="XnGineModelDiagnostics.PaletteAssumed" />, and its rows name the file); Redguard,
///         for a ROB segment, the world palette WORLD.INI names for the map the ROB's stem names, then <c>&lt;stem&gt;.COL</c>, then <c>art_pal.col</c>
///         (the rule of BMT's Redguard level loader), and for a loose mesh <c>redguard.col</c>, the palette RG.EXE holds
///         before any world (SysStart loads <c>3dart\REDGUARD.COL</c>, 0xAF4B3 then 0x18B60, Read; drawing a loose mesh
///         through it is a stated choice, Assumed, design review D6), else <c>art_pal.col</c> (Assumed); Battlespire, each BSI image's own HICL, the table GAME.EXE draws it through, or its CMAP when it carries
///         no HICL (<see cref="BsiDisplayPalette" />). Every image binds its palette by ordinal and its PNG's PLTE holds
///         exactly that palette's entries.
///     </para>
///     <para>
///         Images: one per distinct (companion, record or image). Original is the record's exact byte range (the 28-byte
///         descriptor to the end its headers imply; for a single-frame record that span crosses the 256-byte row stride)
///         or the whole (decompressed) BSI entry. On a conversion read the reader decodes frame 0 through the codec and
///         writes an indexed PNG (color type 3, 8-bit, PLTE from the palette, no tRNS because no transparent index is
///         declared): a <see cref="SceneStandardImagePayload" /> ("indices unchanged; palette expanded by ...") when frame 0
///         is the whole image, else a <see cref="SceneImageDerivation" /> with the recipe <see cref="Frame0Recipe" />
///         (a TEXTURE record with several frames, a BSI entry with several images, or a BSI image with several frames;
///         retail triggers: 4 Daggerfall records, 19 Redguard records, 12 Battlespire images, slice-2 measurement M-F),
///         which both writers report Degraded. On an inspection read (plan decision D9) the same image is built from the
///         record headers alone: descriptor, Original and location, the Derivation's provenance without its payload, and
///         no standard payload; nothing reaches the codec.
///     </para>
///     <para>
///         Sizes: a resolved image's portable UVs divide by its width and height; a solid key by the legacy swatch (32 for
///         Daggerfall and Redguard, 4 for Battlespire), which the legacy export divides by too; anything else by the
///         64-texel fallback (Assumed). A Redguard <c>.3DC</c> binds its images as a <c>.3D</c> does since RG-3DC (its UV
///         words are recovered from the stored gradients).
///     </para>
/// </remarks>
internal sealed class XnGineModelTextures
{
    /// <summary>The per-image native row kind.</summary>
    public const string TextureKind = "bmt.xngine.texture";

    /// <summary>The per-material native row kind.</summary>
    public const string MaterialKind = "bmt.xngine.material";

    /// <summary>The payload version of both row kinds.</summary>
    public const int PayloadVersion = 1;

    /// <summary>The derivation recipe of an image whose frame 0 is not the whole image.</summary>
    public const string Frame0Recipe = "bmt.xngine.frame0";

    /// <summary>The container of a TEXTURE record image.</summary>
    public const string TextureContainer = "TEXTURE.nnn";

    /// <summary>The container of a Battlespire BSI image.</summary>
    public const string BsiContainer = "BSI";

    /// <summary>The PNG container label of the standard and produced payloads.</summary>
    public const string PngContainer = "png";

    /// <summary>The source pixel-format namespace of the original images.</summary>
    public const string PixelFormatNamespace = "bmt.xngine";

    /// <summary>The rule a solid color's base color factor follows.</summary>
    public const string SolidColorRuleId = "bmt.xngine.solid-color-srgb-to-linear/1";

    /// <summary>The rule a Battlespire solid key's color follows.</summary>
    public const string BattlespireSolidRuleId = "bmt.xngine.battlespire-solid-x555/1";

    /// <summary>The rule a Battlespire stem's BSI.BSA entry follows (<see cref="BattlespireBsiLookup" />).</summary>
    public const string BattlespireLookupRuleId = "bmt.xngine.battlespire-bsi-first-match/1";

    /// <summary>The swatch edge the legacy export draws a Daggerfall or Redguard solid color with.</summary>
    public const int SwatchSize = DaggerfallTextureFile.SolidSize;

    /// <summary>The swatch edge the legacy export draws a Battlespire solid color with.</summary>
    public const int BattlespireSwatchSize = BattlespireTextureResolver.SolidColorTextureSize;

    /// <summary>
    ///     The Daggerfall texture palette (<see cref="DaggerfallTexturePalette.RawFileName" /> where a source answers none).
    /// </summary>
    public const string DaggerfallPaletteName = DaggerfallTexturePalette.ColFileName;

    /// <summary>The Redguard default palette, as the retail 3dart folder spells it.</summary>
    public const string RedguardDefaultPaletteName = "art_pal.col";

    /// <summary>
    ///     RG.EXE's startup palette (C8, Read: SysStart passes <c>REDGUARD.COL</c> to 0xA810C, 0xAF4B3 loads it through
    ///     0x18B60), byte-identical to <c>island.col</c> on retail; a loose mesh's palette before
    ///     <see cref="RedguardDefaultPaletteName" />.
    /// </summary>
    public const string RedguardStandalonePaletteName = "redguard.col";

    /// <summary>The color-space declaration every XnGine image carries.</summary>
    public const string ColorSpaceEvidence =
        "palette colors are display (sRGB) colors, as the games drew them on a VGA palette (Assumed)";

    private const string SolidColorEvidence =
        "the palette entry's 8-bit components are display (sRGB) values; SceneMaterial.BaseColor is linear, so each is " +
        "converted by the sRGB transfer function (c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055)^2.4), and a renderer that " +
        "encodes its output for display shows the palette byte again (Assumed; the legacy export drew a swatch image of " +
        "the color instead)";

    private const string BattlespireSolidEvidence =
        "the fill word is the plane key's low word, which GAME.EXE's bind stores verbatim in the hi-color mode 0x10 retail " +
        "runs (FUN_00073C6C 0x73CDE), or 0xFFFE for a stem no BSI.BSA entry matches (0x73E0A); the fill writer 0x8C094 " +
        "decodes the word as channels (w >> 11, w >> 6, w >> 1) onto an x555 frame buffer, exactly x555(w >> 1) at full " +
        "light on all twelve retail words, so the color is the word shifted right one bit with red in bits 10-14, green " +
        "5-9 and blue 0-4 (reverse engineered and independently verified 2026-10-09; bit 0 is clear on 1,639 of 1,639 " +
        "retail color planes)";

    private const string BattlespireWideningEvidence =
        "each 5-bit channel widened to 8 bits by bit replication (v << 3) | (v >> 2), the rule every Battlespire x555 color " +
        "takes (Assumed: the game writes 5-bit channels to a 15-bit VESA mode and holds no 8-bit value)";

    private readonly XnGineCompanionFiles _companions;
    private readonly List<SceneDiagnostic> _diagnostics = [];
    private readonly List<BattlespireTextureLookup> _exactNameLookups = [];
    private readonly List<BattlespireTextureLookup> _prefixLookups = [];
    private readonly List<BattlespireTextureLookup> _unresolvedLookups = [];
    private readonly List<SceneImage> _images = [];
    private readonly Dictionary<string, int> _imagesByIdentity = new(StringComparer.Ordinal);
    private readonly List<(int Image, JsonObject Payload)> _imageRows = [];
    private readonly XnGineModelPalettes _palettes = new();
    private readonly XnGineTextureRequest _request;
    private readonly List<(XnGineTextureKey Key, string Reason)> _missing = [];
    private readonly SortedDictionary<(int Stored, int Drawn), int> _variants = new();
    private readonly List<int> _frame0Images = [];
    private XnGinePaletteSelection? _selection;

    private XnGineModelTextures(XnGineTextureRequest request, CancellationToken cancellationToken)
    {
        _request = request;
        _companions = new XnGineCompanionFiles(request.Item, request.Context, request.AllowanceBytes, cancellationToken);
    }

    /// <summary>Whether this read builds pixel payloads (a conversion read) or headers only (an inspection read, D9).</summary>
    private bool DecodesPixels => _request.Context.Purpose != ModelReadPurpose.Inspection;

    /// <summary>Resolves every key of the request (see the type remarks).</summary>
    public static XnGineModelTexturesResult Resolve(XnGineTextureRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var textures = new XnGineModelTextures(request, cancellationToken);
        var resolutions = new XnGineTextureResolution[request.Keys.Count];
        for (var i = 0; i < resolutions.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            resolutions[i] = textures.ResolveKey(request.Keys[i]);
        }

        return textures.Finish(resolutions);
    }

    /// <summary>The linear value of an 8-bit sRGB component (<see cref="SolidColorRuleId" />).</summary>
    public static float SrgbToLinear(byte value)
    {
        var c = value / 255.0;
        return (float)(c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4));
    }

    private XnGineTextureResolution ResolveKey(XnGineTextureKey key)
    {
        return _request.Game switch
        {
            BethesdaGame.Daggerfall or BethesdaGame.Redguard => ResolveArchiveKey(key),
            BethesdaGame.Battlespire => ResolveBattlespireKey(key),
            _ => Missing(key, key.MaterialName,
                "the game is not established, so the texture key cannot be interpreted (name it with --game)")
        };
    }

    // ------------------------------------------------------------------ Daggerfall and Redguard

    private XnGineTextureResolution ResolveArchiveKey(XnGineTextureKey key)
    {
        var name = key.MaterialName;
        if (key.Archive is 0 or 1)
        {
            var selection = SelectPalette();
            if (selection.Palette is not { } paletteIndex)
            {
                return Missing(key, name, selection.Reason!);
            }

            var index = key.Archive == 0 ? key.Record : 128 + key.Record;
            var entry = _palettes.Palettes[paletteIndex].Entries[index];
            return new XnGineTextureResolution(key, XnGineTextureResolutionKind.Solid, name,
                new Vector4(SrgbToLinear(entry.R), SrgbToLinear(entry.G), SrgbToLinear(entry.B), 1f), null, paletteIndex,
                SwatchSize, SwatchSize, SceneValueProvenance.Assumed, "solid-swatch", null);
        }

        // B5: in a Daggerfall read with a context, FALL.EXE draws the plane from the set sub_145CD picks.
        var archive = _request.Game == BethesdaGame.Daggerfall && _request.Variants is { } variants
            ? variants.Archive(key.Archive, key.Record)
            : key.Archive;
        if (archive == key.Archive)
        {
            return ResolveArchiveImage(key, archive, name);
        }

        _variants[(key.Archive, archive)] = _variants.GetValueOrDefault((key.Archive, archive)) + 1;
        var drawnName = string.Create(CultureInfo.InvariantCulture, $"TEXTURE.{archive:D3}#{key.Record}");
        return ResolveArchiveImage(key, archive, drawnName) with { DrawnArchive = archive };
    }

    /// <summary>Binds a textured key's record of the TEXTURE set <paramref name="archive" /> (its stored set, or the set drawn).</summary>
    private XnGineTextureResolution ResolveArchiveImage(XnGineTextureKey key, int archive, string name)
    {
        var fileName = string.Create(CultureInfo.InvariantCulture, $"TEXTURE.{archive:D3}");
        if (_request.Game == BethesdaGame.Daggerfall && DaggerfallTextureFile.IsUnsupported(fileName))
        {
            return Missing(key, name, string.Create(CultureInfo.InvariantCulture,
                $"{fileName} is one of Daggerfall's three malformed TEXTURE files (215, 217, 436), refused by name"));
        }

        var file = _companions.TryRead(fileName, out var reason);
        if (file is null)
        {
            return Missing(key, name, reason!);
        }

        DaggerfallTextureFileHeaders headers;
        try
        {
            headers = DaggerfallTextureFile.ReadHeaders(file.Bytes, file.FileName);
        }
        catch (InvalidDataException error)
        {
            return Missing(key, name, file.FileName + " does not read: " + error.Message);
        }

        if (key.Record >= headers.Records.Count)
        {
            return Missing(key, name, string.Create(CultureInfo.InvariantCulture,
                $"{file.FileName} holds {headers.Records.Count} records; record {key.Record} does not exist"));
        }

        var record = headers.Records[key.Record];
        if (record.Form is DaggerfallTextureRecordForm.Empty or DaggerfallTextureRecordForm.Solid ||
            record.DeclaredEnd is not { } end || end > file.Bytes.Length || record.Width <= 0 || record.Height <= 0)
        {
            return Missing(key, name, string.Create(CultureInfo.InvariantCulture,
                $"{file.FileName} record {key.Record} holds no drawable image (form {record.Form}, {record.Width}x{record.Height}, " +
                $"{record.FrameCount} frame(s), declared end {record.DeclaredEnd} of {file.Bytes.Length} bytes)"));
        }

        var selectionForImage = SelectPalette();
        if (selectionForImage.Palette is not { } palette)
        {
            return Missing(key, name, selectionForImage.Reason!);
        }

        var identity = file.Identity + "#record:" + key.Record.ToString(CultureInfo.InvariantCulture);
        if (!_imagesByIdentity.TryGetValue(identity, out var imageIndex))
        {
            var built = BuildRecordImage(key, archive, name, file, record, (int)end, palette, selectionForImage);
            if (built.Image is null)
            {
                return Missing(key, name, built.Reason!);
            }

            imageIndex = built.Image.Value;
            _imagesByIdentity[identity] = imageIndex;
        }

        return new XnGineTextureResolution(key, XnGineTextureResolutionKind.Image, name, Vector4.One, imageIndex, palette,
            record.Width, record.Height, SceneValueProvenance.Authored, "image", null) { RecordScaleX = record.ScaleX };
    }

    private (int? Image, string? Reason) BuildRecordImage(XnGineTextureKey key, int archive, string name,
        XnGineCompanionFile file, DaggerfallTextureRecordHeader record, int end, int paletteIndex,
        XnGinePaletteSelection selection)
    {
        var culture = CultureInfo.InvariantCulture;
        var start = record.DescriptorOffset;
        var (form, compression, layout) = record.Form switch
        {
            DaggerfallTextureRecordForm.SingleFrame => ("single-frame", (string?)null, "row-stride-256"),
            DaggerfallTextureRecordForm.MultiFrame => ("multi-frame", "transparent-and-literal-runs", (string?)null),
            _ => ("rle", string.Create(culture, $"rle-0x{record.Compression:X4}"), (string?)null)
        };
        var palette = _palettes.Palettes[paletteIndex];
        var descriptor = OriginalDescriptor(record.Width, record.Height, "texture-record/" + form, compression, layout);
        var original = new SceneImagePayload(TextureContainer, file.Bytes.AsSpan(start, end - start));
        var location = new SceneSourceLocation(file.Identity, string.Create(culture, $"record:{record.Index}"), start,
            end - start, file.Item.Reference);
        var frame0 = record.FrameCount > 1
            ? string.Create(culture, $"1 images, {record.FrameCount} frames; image 0 frame 0 only")
            : null;
        SceneStandardImagePayload? standard = null;
        var derivation = frame0 is null
            ? null
            : Frame0Derivation(frame0, 1, record.FrameCount, null, record.Width, record.Height);
        if (DecodesPixels)
        {
            byte[] png;
            try
            {
                var indices = _request.Codec.DecodeTextureRecordFrame0(file.Bytes, file.FileName, record.Index, _request.Game);
                png = _request.Codec.EncodeIndexedPng(record.Width, record.Height, indices,
                    XnGineModelPalettes.PlteBytes(palette), XnGineModelPalettes.TransparencyBytes(palette));
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException)
            {
                return (null, string.Create(culture, $"{file.FileName} record {record.Index} does not decode: {error.Message}"));
            }

            (standard, derivation) = Payloads(png, record.Width, record.Height, palette, frame0, 1, record.FrameCount,
                string.Create(culture,
                    $"frame 0, the record's only frame, decoded by DaggerfallTextureFile.DecodeRecord from {file.FileName} " +
                    $"record {record.Index} ({form}) and written unchanged as 8-bit PNG palette samples"));
        }

        var source = new SceneImageSource(TextureContainer, descriptor, original, location, standard,
            derivation: derivation, origin: SceneImageOrigin.SourceReference, paletteIndex: paletteIndex);
        var index = AddImage(new SceneImage(name, source), frame0 is not null);
        var payload = new JsonObject
        {
            ["textureKey"] = key.Key,
            ["archive"] = archive,
            ["record"] = record.Index,
            ["container"] = TextureContainer,
            ["companion"] = file.RequestedName,
            ["companionReference"] = file.Identity,
            ["companionSha256"] = file.Sha256,
            ["form"] = form,
            ["width"] = record.Width,
            ["height"] = record.Height,
            ["frames"] = record.FrameCount,
            ["images"] = 1,
            ["descriptor"] = new JsonObject
            {
                ["offsetX"] = record.OffsetX,
                ["offsetY"] = record.OffsetY,
                ["compression"] = record.Compression,
                ["declaredSize"] = record.DeclaredSize,
                ["dataOffset"] = record.DataOffset,
                ["isNormal"] = record.IsNormal,
                ["unknown"] = record.Unknown,
                ["scaleX"] = record.ScaleX,
                ["scaleY"] = record.ScaleY,
                ["type1"] = record.Type1,
                ["type2"] = record.Type2,
                ["headerUnknown"] = record.HeaderUnknown
            },
            ["original"] = Range(start, end - start, original.Sha256),
            ["originalRule"] =
                "the 28-byte record descriptor to the end the headers imply (a single-frame record's rows sit on a 256-byte " +
                "stride, so its span also holds other records' strips; a multi-frame or RLE record ends at descriptor + " +
                "declared size)",
            ["palette"] = paletteIndex,
            ["paletteSelection"] = selection.ToJson()
        };
        if (archive != key.Archive)
        {
            payload["storedArchive"] = key.Archive;
            payload["variantRule"] = DaggerfallTextureVariants.RuleId;
        }

        AddPayloadFields(payload, standard, derivation);
        _imageRows.Add((index, payload));
        return (index, null);
    }

    // ------------------------------------------------------------------ Battlespire

    private XnGineTextureResolution ResolveBattlespireKey(XnGineTextureKey key)
    {
        var culture = CultureInfo.InvariantCulture;
        if (BattlespireTextureName.IsSolidColor(key.Key))
        {
            var word = (ushort)(key.Key & 0xFFFF);
            return BattlespireSolid(key, word, string.Create(culture, $"color_{word >> 1:x4}"));
        }

        if (BattlespireTextureName.Decode(key.Key) is not { } stem)
        {
            return Missing(key, key.MaterialName, string.Create(culture,
                $"the key 0x{key.Key:X8} decodes to no BSI name (a leading base-40 digit outside the alphabet)"));
        }

        var (file, lookup, reason) = FindBsi(stem);
        switch (lookup)
        {
            case { Match: BattlespireBsiMatch.Unresolved }:
                // GAME.EXE draws a stem no entry matches as the solid fill word 0xFFFE (FUN_00073C6C 0x73E0A): white.
                _unresolvedLookups.Add(lookup);
                return BattlespireSolid(key, BattlespireTextureName.UnresolvedFillWord, stem) with
                {
                    BattlespireLookup = lookup
                };
            case not null when file is not null:
                NoteLookup(lookup);
                return BindBsiImage(key, stem, file) with { BattlespireLookup = lookup };
            default:
                return Missing(key, key.MaterialName, reason ?? BattlespireBsiLookup.ExactNameFor(stem) + " was not found");
        }
    }

    /// <summary>
    ///     Finds the BSI entry a stem names by GAME.EXE's rule (<see cref="BattlespireBsiLookup" />). The companion source is
    ///     asked for the game's own findfirst pattern (<c>STRUT0*.BSI</c>), which <see cref="ClassicModelCompanions" />
    ///     answers with the FIRST BSI.BSA entry, in directory order, that the pattern matches. A pattern nothing answers is
    ///     then told apart by <see cref="BattlespireBsiLookup.AnyImagePattern" />: a source that answers it serves BSI.BSA's
    ///     directory, so no entry matches the stem (<see cref="BattlespireBsiMatch.Unresolved" />); a source that does not
    ///     either holds no BSI.BSA or answers names only (Shared's sibling resolver), and is asked for <c>STEM.BSI</c> by
    ///     name (<see cref="BattlespireBsiMatch.ExactNameOnly" />). Through the classic companions that last request never
    ///     finds what the pattern missed, since <c>STEM.BSI</c> matches the stem's pattern.
    /// </summary>
    /// <returns>
    ///     The entry that loaded, how the stem was found (null when nothing loaded and the stem is not unresolved), and why
    ///     nothing loaded.
    /// </returns>
    private (XnGineCompanionFile? File, BattlespireTextureLookup? Lookup, string? Reason) FindBsi(string stem)
    {
        var pattern = BattlespireBsiLookup.PatternFor(stem);
        var file = _companions.TryRead(pattern, out var reason);
        if (file is not null)
        {
            var match = BattlespireBsiLookup.Classify(stem, file.FileName);
            return (file, new BattlespireTextureLookup(stem, file.FileName, match), null);
        }

        if (_companions.Answers(pattern))
        {
            // The pattern found its entry, which did not load (the allowance, a read error): the reason says why.
            return (null, null, reason);
        }

        if (_companions.Answers(BattlespireBsiLookup.AnyImagePattern))
        {
            return (null, new BattlespireTextureLookup(stem, null, BattlespireBsiMatch.Unresolved), null);
        }

        var exact = _companions.TryRead(BattlespireBsiLookup.ExactNameFor(stem), out var exactReason);
        return exact is null
            ? (null, null, exactReason)
            : (exact, new BattlespireTextureLookup(stem, exact.FileName, BattlespireBsiMatch.ExactNameOnly), null);
    }

    /// <summary>Keeps a found lookup a diagnostic must name: a prefix match, or a lookup by exact name only.</summary>
    private void NoteLookup(BattlespireTextureLookup lookup)
    {
        if (lookup.Match == BattlespireBsiMatch.Prefix)
        {
            _prefixLookups.Add(lookup);
        }
        else if (lookup.Match == BattlespireBsiMatch.ExactNameOnly)
        {
            _exactNameLookups.Add(lookup);
        }
    }

    /// <summary>
    ///     A Battlespire solid plane: the fill word's color (<see cref="BattlespireTextureName.FillColor" />) as the base color
    ///     factor, on the 4-texel swatch the legacy export divides the UVs by.
    /// </summary>
    private static XnGineTextureResolution BattlespireSolid(XnGineTextureKey key, ushort word, string name)
    {
        var (r, g, b) = BattlespireTextureName.FillColor(word);
        return new XnGineTextureResolution(key, XnGineTextureResolutionKind.Solid, name,
            new Vector4(SrgbToLinear(r), SrgbToLinear(g), SrgbToLinear(b), 1f), null, null,
            BattlespireSwatchSize, BattlespireSwatchSize, SceneValueProvenance.Assumed, "solid-swatch", null)
        {
            BattlespireFillWord = word
        };
    }

    /// <summary>
    ///     Binds the BSI entry a stem's lookup found: its image 0 through the image's own palette, the image named after the
    ///     ENTRY (<c>STRUT01.BSI</c> is <c>strut01</c>), so two stems one entry answers share it (retail: gold and gold00 both
    ///     take GOLD00.BSI); the material keeps the key's stem.
    /// </summary>
    private XnGineTextureResolution BindBsiImage(XnGineTextureKey key, string stem, XnGineCompanionFile file)
    {
        BsiFileHeaders headers;
        try
        {
            headers = BsiFile.ReadHeaders(file.Bytes, file.FileName);
        }
        catch (InvalidDataException error)
        {
            return Missing(key, key.MaterialName, file.FileName + " does not read: " + error.Message);
        }

        if (headers.Images.Count == 0)
        {
            return Missing(key, key.MaterialName, file.FileName + " holds no image");
        }

        var image = headers.Images[0];
        var palette = _palettes.AddBsi(file, image, out var paletteReason);
        if (palette is not { } paletteIndex)
        {
            return Missing(key, key.MaterialName, paletteReason!);
        }

        var identity = file.Identity + "#image:0";
        if (!_imagesByIdentity.TryGetValue(identity, out var imageIndex))
        {
            var imageName = Path.GetFileNameWithoutExtension(file.FileName).ToLowerInvariant();
            var built = BuildBsiImage(key, imageName, file, headers, paletteIndex);
            if (built.Image is null)
            {
                return Missing(key, key.MaterialName, built.Reason!);
            }

            imageIndex = built.Image.Value;
            _imagesByIdentity[identity] = imageIndex;
        }

        return new XnGineTextureResolution(key, XnGineTextureResolutionKind.Image, stem, Vector4.One, imageIndex,
            paletteIndex, image.Width, image.Height, SceneValueProvenance.Authored, "image", null);
    }

    /// <summary>
    ///     Builds a BSI entry's document image and its <c>bmt.xngine.texture</c> row: <paramref name="stem" /> is the ENTRY's
    ///     stem (the image's name), and the row's <c>companion</c> is the name the lookup asked for (GAME.EXE's pattern,
    ///     <c>WALL35*.BSI</c>) beside the <c>entry</c> that answered it.
    /// </summary>
    private (int? Image, string? Reason) BuildBsiImage(XnGineTextureKey key, string stem, XnGineCompanionFile file,
        BsiFileHeaders headers, int paletteIndex)
    {
        var culture = CultureInfo.InvariantCulture;
        var image = headers.Images[0];
        var palette = _palettes.Palettes[paletteIndex];
        var compression = image.Compression == 0 ? null : string.Create(culture, $"line-table-{image.Compression}");
        var descriptor = OriginalDescriptor(image.Width, image.Height, "bsi-image", compression,
            image.Compression == 0 ? "row-major" : null);
        var original = new SceneImagePayload(BsiContainer, file.Bytes);
        var location = new SceneSourceLocation(file.Identity, "entry", 0, file.Bytes.Length, file.Item.Reference);
        var frame0 = headers.Images.Count > 1 || image.FrameCount > 1
            ? string.Create(culture, $"{headers.Images.Count} images, {image.FrameCount} frames; image 0 frame 0 only")
            : null;
        SceneStandardImagePayload? standard = null;
        var derivation = frame0 is null
            ? null
            : Frame0Derivation(frame0, headers.Images.Count, image.FrameCount, null, image.Width, image.Height);
        if (DecodesPixels)
        {
            byte[] png;
            try
            {
                var indices = _request.Codec.DecodeBsiImageFrame0(file.Bytes, file.FileName, 0);
                png = _request.Codec.EncodeIndexedPng(image.Width, image.Height, indices,
                    XnGineModelPalettes.PlteBytes(palette), XnGineModelPalettes.TransparencyBytes(palette));
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException)
            {
                return (null, string.Create(culture, $"{file.FileName} image 0 does not decode: {error.Message}"));
            }

            (standard, derivation) = Payloads(png, image.Width, image.Height, palette, frame0, headers.Images.Count,
                image.FrameCount, string.Create(culture,
                    $"frame 0, image 0's only frame and the entry's only image, decoded by BsiFile from {file.FileName} " +
                    $"(compression {image.Compression}) and written unchanged as 8-bit PNG palette samples"));
        }

        var source = new SceneImageSource(BsiContainer, descriptor, original, location, standard,
            derivation: derivation, origin: SceneImageOrigin.SourceReference, paletteIndex: paletteIndex);
        var index = AddImage(new SceneImage(stem, source), frame0 is not null);
        var highColor = BsiDisplayPalette.SourceOf(image) == BsiDisplayPaletteSource.HighColor;
        var chunk = highColor ? image.HighColor!.Value : image.ColorMap!.Value;
        var payload = new JsonObject
        {
            ["textureKey"] = key.Key,
            ["stem"] = stem,
            ["entry"] = file.FileName,
            ["image"] = 0,
            ["container"] = BsiContainer,
            ["companion"] = file.RequestedName,
            ["companionReference"] = file.Identity,
            ["companionSha256"] = file.Sha256,
            ["form"] = image.Compression == 0 ? "raw" : "line-table",
            ["width"] = image.Width,
            ["height"] = image.Height,
            ["frames"] = image.FrameCount,
            ["images"] = headers.Images.Count,
            ["descriptor"] = new JsonObject
            {
                ["name"] = image.Name,
                ["xOffset"] = image.XOffset,
                ["yOffset"] = image.YOffset,
                ["compression"] = image.Compression,
                ["headerOffset"] = image.HeaderOffset,
                ["chunks"] = Range(image.Chunks.Start, image.Chunks.End - image.Chunks.Start, null),
                ["data"] = Range(image.Data.Start, image.Data.End - image.Data.Start, null)
            },
            ["original"] = Range(0, file.Bytes.Length, original.Sha256),
            ["originalRule"] = "the whole BSI entry as BSI.BSA serves it (an LZSS entry decompressed)",
            ["palette"] = paletteIndex,
            ["paletteSource"] = chunk.Name,
            ["paletteChunk"] = Range(chunk.Start, chunk.Length, palette.OriginalSha256),
            ["paletteSelection"] = new JsonObject
            {
                ["rule"] = highColor ? "the image's own HICL" : "the image's own CMAP (it carries no HICL)",
                ["provenance"] = (highColor ? SceneValueProvenance.ReverseEngineered : SceneValueProvenance.Assumed)
                    .ToString(),
                ["evidence"] = highColor
                    ? BsiDisplayPalette.HighColorSelectionEvidence
                    : BsiDisplayPalette.ColorMapSelectionEvidence
            }
        };
        AddPayloadFields(payload, standard, derivation);
        _imageRows.Add((index, payload));
        return (index, null);
    }

    // ------------------------------------------------------------------ palettes

    /// <summary>The palette the read's Daggerfall or Redguard images and solid colors use, chosen once.</summary>
    private XnGinePaletteSelection SelectPalette()
    {
        return _selection ??= _request.Game == BethesdaGame.Daggerfall ? SelectDaggerfallPalette() : SelectRedguardPalette();
    }

    /// <summary>
    ///     ART_PAL.COL, as before, whenever the source answers the name at all: an ambiguous, oversize, unreadable or
    ///     malformed copy keeps its reason (<see cref="XnGineCompanionFiles.Answers" /> is true for each). Only when it
    ///     answers none (no occurrence, or a resolver refusal, which answers nothing) PAL.RAW
    ///     (<see cref="DaggerfallTexturePalette" />, DF1995-TEXTURES: the 1995 demos), which raises
    ///     <see cref="XnGineModelDiagnostics.PaletteAssumed" />. With neither the reason names both.
    /// </summary>
    private XnGinePaletteSelection SelectDaggerfallPalette()
    {
        var col = ColSelection(DaggerfallPaletteName, "Daggerfall texture palette", SceneValueProvenance.ReverseEngineered,
            "Daggerfall draws TEXTURE.nnn records through ARENA2's ART_PAL.COL (DaggerfallConnect; BMT's Daggerfall mesh " +
            "texture source)");
        if (col.Palette is not null || _companions.Answers(DaggerfallPaletteName))
        {
            return col;
        }

        var raw = PaletteSelection(DaggerfallTexturePalette.RawFileName, "Daggerfall DAC start palette",
            SceneValueProvenance.Assumed, DaggerfallTexturePalette.RawChoiceEvidence, _palettes.AddPalRaw);
        if (raw.Palette is null)
        {
            return raw with { Reason = col.Reason + "; " + raw.Reason };
        }

        AddPaletteDiagnostic(raw);
        return raw;
    }

    private XnGinePaletteSelection SelectRedguardPalette()
    {
        var culture = CultureInfo.InvariantCulture;
        if (_request.Container is not { Kind: ClassicContainerKind.RedguardRob } container)
        {
            var startup = ColSelection(RedguardStandalonePaletteName, "Redguard startup palette",
                SceneValueProvenance.Assumed,
                "a loose Redguard mesh names no map, so it is drawn through the palette RG.EXE holds before any world " +
                "(C8, Read: SysStart passes REDGUARD.COL to 0xA810C and 0xAF4B3 loads it through 0x18B60; that a mesh " +
                "outside a world is drawn through it is a stated choice)");
            if (startup.Palette is not null)
            {
                AddPaletteDiagnostic(startup);
                return startup;
            }

            var loose = ColSelection(RedguardDefaultPaletteName, "Redguard default palette", SceneValueProvenance.Assumed,
                string.Create(culture,
                    $"{startup.Reason}; a loose Redguard mesh names no map, so the default art_pal.col is assumed (plan " +
                    $"sections 5 and 12)"));
            AddPaletteDiagnostic(loose);
            return loose;
        }

        var stem = Path.GetFileNameWithoutExtension(container.ContainerName);
        var notes = new List<string>();
        var ini = _companions.TryRead(RedguardWorldIni.FileName, out var iniReason);
        if (ini is null)
        {
            notes.Add(iniReason!);
        }
        else
        {
            var registry = RedguardWorldIni.Parse(Encoding.Latin1.GetString(ini.Bytes));
            var world = registry.Worlds.FirstOrDefault(w => w.MapPath is { } map &&
                string.Equals(Path.GetFileNameWithoutExtension(Leaf(map)), stem, StringComparison.OrdinalIgnoreCase));
            if (world?.PalettePath is { } declared)
            {
                var selection = ColSelection(Leaf(declared), "Redguard world palette", SceneValueProvenance.ReverseEngineered,
                    string.Create(culture,
                        $"WORLD.INI world {world.Index} maps {world.MapPath} (the ROB's stem {stem}) and declares world_palette " +
                        $"{declared}; the rule of BMT's Redguard level loader (WORLD.INI, then <stem>.COL, then art_pal.col)"));
                if (selection.Palette is not null)
                {
                    return selection;
                }

                notes.Add(selection.Reason!);
            }
            else
            {
                notes.Add(string.Create(culture, $"WORLD.INI registers no world whose map is {stem} with a palette"));
            }
        }

        var noted = string.Join("; ", notes);
        var byStem = ColSelection(stem + ".COL", "Redguard map palette", SceneValueProvenance.Assumed,
            string.Create(culture, $"{noted}; the ROB's stem names {stem}.COL (Assumed)"));
        if (byStem.Palette is not null)
        {
            AddPaletteDiagnostic(byStem);
            return byStem;
        }

        notes.Add(byStem.Reason!);
        noted = string.Join("; ", notes);
        var fallback = ColSelection(RedguardDefaultPaletteName, "Redguard default palette", SceneValueProvenance.Assumed,
            string.Create(culture, $"{noted}; the default art_pal.col applies (Assumed)"));
        AddPaletteDiagnostic(fallback);
        return fallback;
    }

    /// <summary>
    ///     Adds a loaded palette file to the document's palettes (<see cref="XnGineModelPalettes.AddCol" />,
    ///     <see cref="XnGineModelPalettes.AddPalRaw" />).
    /// </summary>
    private delegate int? PaletteAdder(XnGineCompanionFile file, out string? reason);

    private XnGinePaletteSelection ColSelection(string fileName, string what, SceneValueProvenance provenance,
        string evidence)
    {
        return PaletteSelection(fileName, what, provenance, evidence, _palettes.AddCol);
    }

    /// <summary>
    ///     The palette in <paramref name="fileName" />, read once and added by <paramref name="add" /> (a COL file, or
    ///     Daggerfall's PAL.RAW), or the selection's reason when the file is unavailable or does not read.
    /// </summary>
    private XnGinePaletteSelection PaletteSelection(string fileName, string what, SceneValueProvenance provenance,
        string evidence, PaletteAdder add)
    {
        var file = _companions.TryRead(fileName, out var reason);
        if (file is null)
        {
            return new XnGinePaletteSelection(null, what, provenance, evidence,
                string.Create(CultureInfo.InvariantCulture, $"the {what} {fileName} is unavailable: {reason}"));
        }

        var index = add(file, out var addReason);
        return index is null
            ? new XnGinePaletteSelection(null, what, provenance, evidence, addReason)
            : new XnGinePaletteSelection(index, what, provenance, evidence + " (" + file.FileName + ")", null);
    }

    private void AddPaletteDiagnostic(XnGinePaletteSelection selection)
    {
        if (selection.Palette is not null)
        {
            _diagnostics.Add(XnGineModelDiagnostics.Create(XnGineModelDiagnostics.PaletteAssumed,
                "the " + selection.What + " is chosen by an assumed rule: " + selection.Evidence));
        }
    }

    // ------------------------------------------------------------------ shared pieces

    private static string Leaf(string path)
    {
        var normalized = path.Replace('\\', '/').Trim();
        return normalized[(normalized.LastIndexOf('/') + 1)..];
    }

    private static SceneTextureDescriptor OriginalDescriptor(int width, int height, string code, string? compression,
        string? layout)
    {
        return new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)],
            pixelFormatNamespace: PixelFormatNamespace, pixelFormatCode: code, bitsPerPixel: 8,
            channels: SceneTextureChannels.Indexed, compression: compression, colorSpace: SceneColorSpace.Srgb,
            colorSpaceProvenance: SceneValueProvenance.Assumed, colorSpaceEvidence: ColorSpaceEvidence,
            alphaMeaning: SceneAlphaMeaning.Opaque, layout: layout);
    }

    private static SceneTextureDescriptor PngDescriptor(int width, int height)
    {
        return new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)], bitsPerPixel: 8,
            channels: SceneTextureChannels.Indexed, colorSpace: SceneColorSpace.Srgb,
            colorSpaceProvenance: SceneValueProvenance.Assumed, colorSpaceEvidence: ColorSpaceEvidence,
            alphaMeaning: SceneAlphaMeaning.Opaque, layout: "row-major");
    }

    /// <summary>
    ///     The frame-0 derivation: its reason ("M images, N frames; image 0 frame 0 only"), its counts as details, and on a
    ///     conversion read the frame-0 PNG as its produced payload (an inspection read retains the provenance alone).
    /// </summary>
    private static SceneImageDerivation Frame0Derivation(string reason, int images, int frames, SceneImagePayload? payload,
        int width, int height)
    {
        var details = new JsonObject { ["images"] = images, ["frames"] = frames, ["image"] = 0, ["frame"] = 0 };
        return new SceneImageDerivation(Frame0Recipe, [], details.ToJsonString(), reason, payload,
            payload is null ? null : PngDescriptor(width, height));
    }

    /// <summary>
    ///     The conversion payloads of a decoded image: the PNG as a lossless standard payload when frame 0 is the whole
    ///     image, else as the frame-0 derivation's produced payload.
    /// </summary>
    private static (SceneStandardImagePayload? Standard, SceneImageDerivation? Derivation) Payloads(byte[] png, int width,
        int height, ScenePalette palette, string? frame0, int images, int frames, string evidence)
    {
        var payload = new SceneImagePayload(PngContainer, png);
        if (frame0 is not null)
        {
            return (null, Frame0Derivation(frame0, images, frames, payload, width, height));
        }

        var note = "indices unchanged; palette expanded by " + palette.ExpansionRule.Id;
        var full = string.Create(CultureInfo.InvariantCulture,
            $"{evidence}; PLTE holds the {palette.Entries.Count} entries of palette '{palette.Name}' exactly as expanded; " +
            $"no tRNS (the palette declares no transparent index)");
        return (new SceneStandardImagePayload(payload, PngDescriptor(width, height), note, full), null);
    }

    private static void AddPayloadFields(JsonObject payload, SceneStandardImagePayload? standard,
        SceneImageDerivation? derivation)
    {
        payload["payload"] = standard is not null ? "standard" : derivation?.Payload is not null ? "frame0-derivation"
            : "none (inspection read: headers only)";
        payload["frame0"] = derivation is null ? null : new JsonObject
        {
            ["recipe"] = derivation.Recipe,
            ["reason"] = derivation.Reason
        };
    }

    private static JsonObject Range(long offset, long length, string? sha256)
    {
        var range = new JsonObject { ["offset"] = offset, ["length"] = length };
        if (sha256 is not null)
        {
            range["sha256"] = sha256;
        }

        return range;
    }

    private int AddImage(SceneImage image, bool frame0)
    {
        _images.Add(image);
        if (frame0)
        {
            _frame0Images.Add(_images.Count - 1);
        }

        return _images.Count - 1;
    }

    private XnGineTextureResolution Missing(XnGineTextureKey key, string name, string reason)
    {
        _missing.Add((key, reason));
        return new XnGineTextureResolution(key, XnGineTextureResolutionKind.Missing, name, Vector4.One, null, null,
            XnGineModelGeometry.FallbackTextureSize, XnGineModelGeometry.FallbackTextureSize, SceneValueProvenance.Assumed,
            "fallback", reason);
    }

    private XnGineModelTexturesResult Finish(IReadOnlyList<XnGineTextureResolution> resolutions)
    {
        var culture = CultureInfo.InvariantCulture;
        var rows = new List<SceneNativeState>(_imageRows.Count + resolutions.Count);
        foreach (var (image, payload) in _imageRows)
        {
            rows.Add(new SceneNativeState(new SceneElementRef(SceneElementKind.Image, image), TextureKind, PayloadVersion,
                payload.ToJsonString()));
        }

        for (var i = 0; i < resolutions.Count; i++)
        {
            rows.Add(new SceneNativeState(new SceneElementRef(SceneElementKind.Material, i), MaterialKind, PayloadVersion,
                MaterialPayload(i, resolutions[i]).ToJsonString()));
        }

        if (_missing.Count > 0)
        {
            var listed = string.Join("; ", _missing.Take(16).Select(static m =>
                string.Create(CultureInfo.InvariantCulture, $"0x{m.Key.Key:X} ({m.Key.MaterialName}): {m.Reason}")));
            var more = _missing.Count > 16
                ? string.Create(culture, $"; and {_missing.Count - 16} more")
                : string.Empty;
            _diagnostics.Add(XnGineModelDiagnostics.Create(XnGineModelDiagnostics.TextureMissing, string.Create(culture,
                $"{_missing.Count} texture key(s) resolve to no image or color and keep a placeholder material: {listed}{more}")));
        }

        AddLookupDiagnostics();
        if (_variants.Count > 0 && _request.Variants is { } variants)
        {
            var pairs = string.Join(", ", _variants.Select(static pair => string.Create(CultureInfo.InvariantCulture,
                $"{pair.Key.Stored} -> {pair.Key.Drawn} ({pair.Value} key(s))")));
            _diagnostics.Add(new SceneDiagnostic(XnGineModelDiagnostics.TextureVariant,
                DocumentText.Raw(string.Create(culture,
                $"{_variants.Values.Sum()} Daggerfall texture key(s) are drawn from another TEXTURE set than they store, as " +
                $"FALL.EXE's sub_145CD remaps them in this read's context ({variants.Describe()}; " +
                $"{DaggerfallTextureVariants.RuleId}): {pairs}")), SceneDiagnosticSeverity.Information));
        }

        if (_frame0Images.Count > 0)
        {
            var frame0Images = string.Join(", ", _frame0Images);
            _diagnostics.Add(XnGineModelDiagnostics.Create(XnGineModelDiagnostics.TextureFrame0, string.Create(culture,
                $"{_frame0Images.Count} image(s) hold more than frame 0 (several frames, or several images in one BSI " +
                $"entry): each keeps its whole original, and the PNG a writer carries is image 0 frame 0 only (derivation " +
                $"{Frame0Recipe}, which both writers report Degraded); images {frame0Images}")));
        }

        var fallback = resolutions.Count(static r => r.SizeSource == "fallback");
        if (fallback > 0)
        {
            _diagnostics.Add(XnGineModelDiagnostics.Create(XnGineModelDiagnostics.TextureSizeAssumed, string.Create(culture,
                $"{fallback} of {resolutions.Count} primitive(s) have no resolved texture size, so their portable UVs divide " +
                $"the reference texel coordinates by the legacy {XnGineModelGeometry.FallbackTextureSize}-texel fallback " +
                $"(Assumed); bmt.xngine.uv-rule lists every primitive's size and bmt.xngine.material why")));
        }

        IReadOnlyList<SceneSampler> samplers = _images.Count == 0
            ? []
            : [new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat,
                _request.Game == BethesdaGame.Daggerfall ? SceneTextureFilter.Nearest : SceneTextureFilter.Automatic,
                _request.Game == BethesdaGame.Daggerfall ? SceneTextureFilter.Nearest : SceneTextureFilter.Automatic)];
        return new XnGineModelTexturesResult(resolutions, _images.AsReadOnly(), samplers, _palettes.Palettes, rows,
            _diagnostics.AsReadOnly(), _companions.BytesRead);
    }

    /// <summary>
    ///     The Battlespire lookup diagnostics, each listing its stems with their evidence: the stems a longer entry name
    ///     answered, the stems no entry matches (drawn white), and the stems a name-only source was asked for by exact name.
    /// </summary>
    private void AddLookupDiagnostics()
    {
        var culture = CultureInfo.InvariantCulture;
        if (_prefixLookups.Count > 0)
        {
            _diagnostics.Add(new SceneDiagnostic(XnGineModelDiagnostics.TexturePrefixMatch,
                DocumentText.Raw(string.Create(culture,
                $"{_prefixLookups.Count} Battlespire texture stem(s) take a longer BSI.BSA entry name, as GAME.EXE takes " +
                $"them: the first entry in directory order that the findfirst pattern matches ({BattlespireLookupRuleId}): " +
                $"{DescribeLookups(_prefixLookups)}")), SceneDiagnosticSeverity.Information));
        }

        if (_unresolvedLookups.Count > 0)
        {
            _diagnostics.Add(XnGineModelDiagnostics.Create(XnGineModelDiagnostics.TextureUnresolvedStem,
                string.Create(culture,
                    $"{_unresolvedLookups.Count} Battlespire texture stem(s) match no BSI.BSA entry, so their planes are " +
                    $"the solid fill word 0x{BattlespireTextureName.UnresolvedFillWord:X4} GAME.EXE draws for them " +
                    $"(FUN_00073C6C 0x73E0A), white: {DescribeLookups(_unresolvedLookups)}")));
        }

        if (_exactNameLookups.Count > 0)
        {
            _diagnostics.Add(XnGineModelDiagnostics.Create(XnGineModelDiagnostics.TextureLookupExactName,
                string.Create(culture,
                    $"{_exactNameLookups.Count} Battlespire texture stem(s) were found by exact name (STEM.BSI) only: the " +
                    $"read's companion source answers no findfirst pattern (BMT's classic companions do), so GAME.EXE's " +
                    $"first-match rule was not applied and an earlier, longer BSI.BSA entry would not be seen: " +
                    $"{DescribeLookups(_exactNameLookups)}")));
        }
    }

    /// <summary>The first 16 lookups' evidence, then how many more.</summary>
    private static string DescribeLookups(List<BattlespireTextureLookup> lookups)
    {
        const int shown = 16;
        var text = string.Join("; ", lookups.Take(shown).Select(static lookup => lookup.Describe()));
        return lookups.Count > shown
            ? string.Create(CultureInfo.InvariantCulture, $"{text}; and {lookups.Count - shown} more")
            : text;
    }

    private JsonObject MaterialPayload(int primitive, XnGineTextureResolution resolution)
    {
        var key = resolution.Key;
        var payload = new JsonObject
        {
            ["primitive"] = primitive,
            ["textureKey"] = key.Key,
            ["archive"] = key.Archive,
            ["record"] = key.Record,
            ["resolution"] = resolution.Kind.ToString(),
            ["image"] = resolution.ImageIndex,
            ["palette"] = resolution.PaletteIndex,
            ["textureSize"] = new JsonObject
            {
                ["width"] = resolution.Width,
                ["height"] = resolution.Height,
                ["provenance"] = resolution.SizeProvenance.ToString(),
                ["source"] = resolution.SizeSource
            },
            ["reason"] = resolution.Reason
        };
        if (resolution.Kind == XnGineTextureResolutionKind.Solid)
        {
            payload["solid"] = SolidPayload(resolution);
        }

        if (resolution.Kind is XnGineTextureResolutionKind.Image or XnGineTextureResolutionKind.Solid &&
            resolution.PaletteIndex is not null && _selection is { } selection)
        {
            payload["paletteSelection"] = selection.ToJson();
        }

        if (resolution.BattlespireLookup is { } lookup)
        {
            payload["bsiLookup"] = LookupPayload(lookup);
        }

        if (resolution.DrawnArchive is { } drawn)
        {
            payload["drawnArchive"] = drawn;
            payload["variantRule"] = DaggerfallTextureVariants.RuleId;
            payload["variantContext"] = _request.Variants?.Describe();
        }

        return payload;
    }

    /// <summary>
    ///     A Battlespire stem's lookup as its material row records it: the stem, GAME.EXE's pattern, the entry that answered
    ///     (null when none matched), the rule's label and its evidence.
    /// </summary>
    private static JsonObject LookupPayload(BattlespireTextureLookup lookup)
    {
        var provenance = lookup.Match == BattlespireBsiMatch.ExactNameOnly
            ? SceneValueProvenance.Assumed
            : SceneValueProvenance.ReverseEngineered;
        return new JsonObject
        {
            ["rule"] = BattlespireLookupRuleId,
            ["stem"] = lookup.Stem,
            ["pattern"] = lookup.Pattern,
            ["entry"] = lookup.EntryName,
            ["match"] = lookup.MatchLabel,
            ["provenance"] = provenance.ToString(),
            ["evidence"] = lookup.Describe()
        };
    }

    private JsonObject SolidPayload(XnGineTextureResolution resolution)
    {
        var key = resolution.Key;
        if (resolution.PaletteIndex is { } paletteIndex)
        {
            var index = key.Archive == 0 ? key.Record : 128 + key.Record;
            var entry = _palettes.Palettes[paletteIndex].Entries[index];
            return new JsonObject
            {
                ["rule"] = "set 000 record r is palette index r, set 001 record r is palette index 128 + r (the generated " +
                           "swatch tables 'Solid Colors A' and 'Solid Colors B')",
                ["paletteIndex"] = index,
                ["rgb8"] = new JsonArray(entry.R, entry.G, entry.B),
                ["baseColorRule"] = SolidColorRuleId,
                ["baseColorProvenance"] = SceneValueProvenance.Assumed.ToString(),
                ["baseColorEvidence"] = SolidColorEvidence
            };
        }

        var word = resolution.BattlespireFillWord ?? (ushort)(key.Key & 0xFFFF);
        var (r, g, b) = BattlespireTextureName.FillColor(word);
        return new JsonObject
        {
            ["rule"] = BattlespireSolidRuleId,
            ["fillWord"] = (int)word,
            ["color15"] = word >> 1,
            ["rgb8"] = new JsonArray(r, g, b),
            ["provenance"] = SceneValueProvenance.ReverseEngineered.ToString(),
            ["evidence"] = BattlespireSolidEvidence,
            ["wideningProvenance"] = SceneValueProvenance.Assumed.ToString(),
            ["wideningEvidence"] = BattlespireWideningEvidence,
            ["baseColorRule"] = SolidColorRuleId,
            ["baseColorProvenance"] = SceneValueProvenance.Assumed.ToString(),
            ["baseColorEvidence"] = SolidColorEvidence
        };
    }
}
