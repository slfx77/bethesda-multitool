using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using DDXConv;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Turns every texture path a typed material binds into one <see cref="SceneImage" /> (plan section 4; design section
///     5.1): resolution through the read context's companion resolver, bytes read once through the
///     <see cref="NifModelReadCache" /> and deduplicated by SHA-256, descriptors without pixel decoding, the DDX gate, and
///     the Xbox specular companion rule.
/// </summary>
/// <remarks>
///     <para>
///         Resolution: the authored string goes to <see cref="ModelReadContext.CompanionResolver" /> unchanged (BMT's
///         <c>BethesdaTextureCompanions</c> normalizes it and falls back from <c>.dds</c> to <c>.ddx</c>). Shared's default
///         resolver accepts basenames only and throws <see cref="ArgumentException" /> for a path, so the source retries
///         with the basename. No match is a missing image with a reason; several are a missing image, "ambiguous". The
///         image's Name is always the authored string; the lookup key (<see cref="NifTexturePathUtility.Normalize" />)
///         only deduplicates requests.
///     </para>
///     <para>
///         Content: a DDS keeps its original bytes with a descriptor from Shared's inspection (header, extent and the BC1
///         selector scan; no decode), or BMT's minimal header for cube maps and formats inspection refuses; BC5 gets a
///         <see cref="SceneNormalZReconstruction" /> (Assumed), whose input is signed for BC5_SNORM (DXGI 84 or FourCC
///         BC5S) and unsigned otherwise. A DDX keeps its original bytes; its header is read by
///         <see cref="NifDdxHeader" />, DDXConv relayouts it with a fresh <see cref="DecodeDiagnostics" />, fabricated
///         all-zero levels beyond the declared count are trimmed, and <see cref="NifDdxGate" /> decides between a
///         <see cref="SceneStandardImagePayload" /> and a <c>bmt.ddx-recovery</c> derivation. A relayout that throws
///         leaves the original alone, with a diagnostic. Relayout is allowed during inspection (owner decision,
///         2026-09-24: block relayout is not pixel decoding); nothing here decodes a pixel, merges channels or makes a
///         PNG, and all image work goes through <see cref="INifTextureCodec" />.
///     </para>
///     <para>
///         Numeric domain (cut-2 plan TEXTURES-BC, slice T1): on the header path the declared format is also read through
///         <see cref="DdsFormatFacts" /> (the DXGI value, a legacy FourCC such as BC4S, BC5S or the numeric 0x71, or the
///         DDPF_BUMPDUDV signed masks BMT's BA2 extraction writes), which states the descriptor's compression (BC1 to BC7,
///         or none, as the <c>dds</c> facts also do), channels, bits per pixel and an sRGB format's color space. A format
///         whose samples are not unsigned normalized (signed normalized, floating point, or typeless) also gets a
///         <see cref="TextureDomainKind" /> native row with its domain, because Shared's
///         <see cref="SceneTextureDescriptor" /> has no numeric-domain member yet (TEXTURES-BC ask S1), and a
///         <see cref="TextureDomainDiagnostic" /> diagnostic: no lossless representation in another domain is made, so
///         whether a writer reproduces such a texture exactly is reported, not assumed.
///     </para>
///     <para>
///         Material files (cut-2 package K6, <see cref="ReadMaterialFile" />): the .bgsm or .bgem a Fallout 4 shader's Name
///         names resolves through the same resolver (the lookup key roots a material path at <c>materials\</c>) and is read
///         through the same budgeted cache, once per lookup key; its bytes are not an image, add no image and are parsed
///         by <see cref="BgsmMaterial" />.
///     </para>
///     <para>
///         Starfield geometry (cut-2 package K10, <see cref="ReadStarfieldMesh" />): the external <c>.mesh</c> a
///         <c>BSGeometry</c> slot names resolves through the same resolver under the path
///         <see cref="NifStarfieldGeometryData.MeshPath" /> builds (rooted at <c>geometries\</c>, which the lookup key
///         keeps) and is read through the same budgeted cache, once per path; its bytes are not an image and add no
///         image.
///     </para>
///     <para>
///         The Xbox specular companion (<see cref="TryResolveSpecularCompanion" />) applies only to a normal-map slot
///         whose file resolved to a DDX and whose path follows the <c>_n</c> convention
///         (<see cref="NormalMapMerge.IsNormalMapPath" />): <see cref="NormalMapMerge.ComputeSpecularPath" /> names the
///         companion, which becomes its own image with origin PlatformCompanion when found. BC5 and BC4 are never merged.
///     </para>
///     <para>
///         Morrowind (cut-2 package K8; MW-K8, <see cref="MorrowindDdsRule" />): at the NetImmerse 4.0.0.2 key a name
///         whose last four characters are '.' and "tga" or "bmp" (ASCII case folded) is looked up by its <c>.dds</c>
///         spelling first, then as stored; any other name only as stored
///         (<see cref="NifTexturePathUtility.TrySwapTes3TextureExtension" />). The image keeps the authored name; the
///         request records the spelling that resolved, and a name missing every way says which spellings were tried. The
///         legacy viewer's resolvers keep BMT's game-agnostic rule (NifTextureResolver, NifGpuTextureResolver:
///         <see cref="NifTexturePathUtility.TrySwapToDdsExtension" />, stored name first).
///     </para>
/// </remarks>
internal sealed class NifModelTextureSource
{
    /// <summary>
    ///     The texture-name rule at the 4.0.0.2 key (MW-K8 rule R4). Retail (the three Morrowind archives' 22,021
    ///     NiSourceTexture references to 4,420 names: .tga 1,910 names, .bmp 1,799, .dds 702, .nif 8, .psd 1): the rule
    ///     resolves 4,367 names (21,928 references) and leaves 53 (93), every hit a .dds; 3,668 names (18,527 references)
    ///     resolve only by the .dds spelling (verifier K8-4d, CONFIRMED). The tga/bmp-only set is that census's: BMT's
    ///     former any-extension rule resolved 8 more names (the textures named *.nif) the engine does not. The .dds-first
    ///     order is the verifier's read of ResolveFile (K8-4a's confirmed part, a PARTIAL verdict): retail cannot tell it
    ///     from stored-first (no .tga or .bmp ships in the archives), so it is a stated approximation.
    /// </summary>
    public const string MorrowindDdsRule =
        "Morrowind.exe ResolveFile (0x47a960) swaps tga and bmp after a '.' at length - 4 to dds first and retries as " +
        "stored; other extensions are tried as stored only (the extension set CONFIRMED by K8-4d; the order the " +
        "verifier's confirmed part of K8-4a, a stated approximation); the image keeps the authored name";

    /// <summary>The native-state kind of the per-image rows.</summary>
    public const string TextureKind = "bmt.nif.texture";

    /// <summary>The payload version of <see cref="TextureKind" /> rows.</summary>
    public const int TexturePayloadVersion = 1;

    /// <summary>
    ///     The native-state kind of the per-image numeric-domain rows: one for each header-path DDS whose declared format
    ///     is not unsigned normalized (cut-2 plan TEXTURES-BC, slice T1), until Shared types the domain (ask S1).
    /// </summary>
    public const string TextureDomainKind = "bmt.nif.texture-domain";

    /// <summary>The payload version of <see cref="TextureDomainKind" /> rows.</summary>
    public const int TextureDomainPayloadVersion = 1;

    /// <summary>Diagnostic code for a missing or ambiguous texture.</summary>
    public const string MissingDiagnostic = "bmt.nif.texture-missing";

    /// <summary>Diagnostic code for a DDS that Shared's inspection refused.</summary>
    public const string DdsHeaderDiagnostic = "bmt.nif.dds-header";

    /// <summary>Diagnostic for an explicit HALF fallback refusal; original bytes and source metadata remain available.</summary>
    public const string HalfFallbackDiagnostic = "bmt.nif.half-fallback";

    /// <summary>A conversion-only signed normal projection was refused; original bytes remain.</summary>
    public const string SnormFallbackDiagnostic = "bmt.nif.snorm-fallback";

    /// <summary>
    ///     Diagnostic code for a DDS whose declared format is signed normalized, floating point or typeless (one per such
    ///     image; see <see cref="TextureDomainKind" />).
    /// </summary>
    public const string TextureDomainDiagnostic = "bmt.nif.texture-domain";

    /// <summary>Diagnostic code for a DDX whose header could not be read.</summary>
    public const string DdxHeaderDiagnostic = "bmt.nif.ddx-header";

    /// <summary>Diagnostic code for a DDX that failed the gate (kept as a recovery derivation).</summary>
    public const string DdxGateDiagnostic = "bmt.nif.ddx-gate";

    /// <summary>Diagnostic code for a DDX whose relayout threw (kept as its original only).</summary>
    public const string DdxRelayoutDiagnostic = "bmt.nif.ddx-relayout-failed";

    /// <summary>
    ///     Diagnostic code for a PlayStation 3 3PZO container whose rebuild was refused or exceeds the companion budget
    ///     (kept as its original only, container <c>3pzo</c>).
    /// </summary>
    public const string Ps3TextureDiagnostic = "bmt.nif.ps3-texture";

    /// <summary>The derivation recipe of a gate-failing relayout.</summary>
    public const string DdxRecoveryRecipe = "bmt.ddx-recovery";

    /// <summary>The note of a gate-passing relayout's standard payload.</summary>
    public const string RelayoutNote = "DDXConv relayout: untile and endian swap, no pixel change";

    private const string NormalZEvidence =
        "BC5 (ATI2) stores the normal's X and Y; Z is reconstructed in the positive hemisphere from unsigned R/G " +
        "(Assumed, plan section 4)";

    private const string SignedNormalZEvidence =
        "BC5_SNORM (DXGI 84 or FourCC BC5S) stores the normal's X and Y as signed normalized values; Z is " +
        "reconstructed in the positive hemisphere from signed R/G (Assumed, plan section 4; cut-2 TEXTURES-BC T1)";

    private const string SrgbEvidence = "the DXGI format is an sRGB format";

    private const string DomainEvidence =
        "the DDS header's declared format; Shared's SceneTextureDescriptor has no numeric-domain member yet " +
        "(cut-2 TEXTURES-BC ask S1)";

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly Dictionary<(string Sha256, SceneImageOrigin Origin), int> _bySha = [];
    private readonly Dictionary<(AssetReference Reference, SceneImageOrigin Origin), int> _byReference = [];
    private readonly Dictionary<string, int?> _byRequest = new(StringComparer.Ordinal);
    private readonly NifModelReadCache _cache;
    private readonly CancellationToken _cancellationToken;
    private readonly INifTextureCodec _codec;
    private readonly Dictionary<int, int?> _companions = [];
    private readonly Dictionary<string, NifFallout4MaterialFile> _materialFiles = new(StringComparer.Ordinal);
    private readonly ModelReadContext _context;
    private readonly NifModelDiagnosticSink _diagnostics = new();
    private readonly Dictionary<int, NifModelBlockDisposition> _dispositions = [];
    private readonly Dictionary<int, DdsFormatFacts> _domains = [];
    private readonly Dictionary<int, int> _imageByFedBlock = [];
    private readonly List<NifModelTextureImage> _images = [];
    private readonly NifModelReadState _state;
    private readonly Dictionary<string, NifStarfieldMeshRead> _starfieldMeshes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates the source for one read.</summary>
    public NifModelTextureSource(NifModelReadState state, ModelReadContext context, NifModelReadCache cache,
        INifTextureCodec codec, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(codec);
        _state = state;
        _context = context;
        _cache = cache;
        _codec = codec;
        _cancellationToken = cancellationToken;
    }

    /// <summary>The DDXConv build the relayout evidence names.</summary>
    public static string DdxConvVersion { get; } = "DDXConv " +
        (typeof(DdxParser).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ??
         typeof(DdxParser).Assembly.GetName().Version?.ToString() ?? "unknown");

    /// <summary>The number of images so far.</summary>
    public int Count => _images.Count;

    /// <summary>Resolves (or reuses) the image an authored texture path names.</summary>
    /// <param name="authored">The authored path, exactly as stored.</param>
    /// <param name="raw">The authored bytes (for native state when a byte is at or above 0x80).</param>
    /// <param name="role">The layer role binding it.</param>
    /// <param name="sourceBlock">The block that authored it (NiSourceTexture, texture set or shader).</param>
    /// <returns>The document image index; a missing image when it does not resolve.</returns>
    public int Resolve(string authored, ReadOnlyMemory<byte> raw, SceneTextureLayerRole role, int sourceBlock)
    {
        ArgumentNullException.ThrowIfNull(authored);
        var index = ResolveCore(authored, raw, role, sourceBlock, SceneImageOrigin.SourceReference, null, true)!.Value;
        if (sourceBlock >= 0 && string.Equals(_state.Blocks[sourceBlock].Type, "NiSourceTexture", StringComparison.Ordinal))
        {
            _dispositions[sourceBlock] = NifModelBlockDisposition.Typed;
        }

        return index;
    }

    /// <summary>
    ///     Resolves, reads and parses the Fallout 4 material file a shader's Name names (cut-2 package K6), once per lookup
    ///     key: missing or ambiguous (the resolver's answer), unread (the companion read failed), unparsed
    ///     (<see cref="BgsmMaterial.Parse" /> refused it), or resolved. Nothing is added to the images.
    /// </summary>
    /// <param name="authored">The Name, exactly as stored (a .bgsm or .bgem path).</param>
    public NifFallout4MaterialFile ReadMaterialFile(string authored)
    {
        ArgumentNullException.ThrowIfNull(authored);
        _cancellationToken.ThrowIfCancellationRequested();
        var lookup = LookupKey(authored);
        if (_materialFiles.TryGetValue(lookup, out var known))
        {
            return known;
        }

        var (matches, retried, resolverFailure) = Candidates(authored);
        var facts = new JsonObject
        {
            ["authored"] = authored,
            ["lookupKey"] = lookup,
            ["basenameRetry"] = retried,
            ["candidates"] = matches.Count
        };
        NifFallout4MaterialFile result;
        if (matches.Count != 1)
        {
            string detail;
            if (matches.Count == 0)
            {
                detail = string.Create(CultureInfo.InvariantCulture,
                    $"no companion matches '{authored}' (lookup key '{lookup}')" +
                    $"{(resolverFailure is null ? "" : ": " + resolverFailure)}");
            }
            else
            {
                detail = string.Create(CultureInfo.InvariantCulture,
                    $"'{authored}' is ambiguous across {matches.Count} occurrences");
            }

            result = NifFallout4MaterialFile.Failed(authored, matches.Count == 0 ? "missing" : "ambiguous", detail,
                facts);
        }
        else
        {
            var match = matches[0];
            facts["path"] = match.Reference.Path;
            facts["sourceId"] = match.Reference.SourceId;
            facts["provenance"] = match.Entry.Provenance;
            var read = _cache.ReadCompanion(match, _cancellationToken);
            if (read.Bytes is not { } bytes)
            {
                result = NifFallout4MaterialFile.Failed(authored, "unread", string.Create(CultureInfo.InvariantCulture,
                    $"'{authored}' resolved to {match.Reference.Path}, but {read.FailureReason}"), facts);
            }
            else
            {
                facts["bytes"] = bytes.Length;
                facts["sha256"] = read.Sha256;
                result = BgsmMaterial.Parse(bytes) is { } material
                    ? NifFallout4MaterialFile.Read(authored, material, facts)
                    : NifFallout4MaterialFile.Failed(authored, "unparsed", string.Create(CultureInfo.InvariantCulture,
                        $"'{match.Reference.Path}' is not a Fallout 4 or 76 BGSM or BGEM file BgsmMaterial reads"), facts);
            }
        }

        _materialFiles.Add(lookup, result);
        return result;
    }

    /// <summary>
    ///     Resolves and reads the external <c>.mesh</c> a Starfield <c>BSGeometry</c> slot names (cut-2 package K10),
    ///     once per path (<see cref="NifStarfieldGeometryData.MeshPath" />, compared without regard to case): missing
    ///     or ambiguous (the resolver's answer), unread (the companion read failed), or resolved. The bytes are not
    ///     decoded here and nothing is added to the images.
    /// </summary>
    /// <param name="authored">The slot's Mesh Path, exactly as stored.</param>
    public NifStarfieldMeshRead ReadStarfieldMesh(string authored)
    {
        ArgumentNullException.ThrowIfNull(authored);
        _cancellationToken.ThrowIfCancellationRequested();
        var path = NifStarfieldGeometryData.MeshPath(authored);
        if (_starfieldMeshes.TryGetValue(path, out var known))
        {
            return known;
        }

        var (matches, retried, resolverFailure) = Candidates(path);
        var facts = new JsonObject
        {
            ["authored"] = authored,
            ["lookupPath"] = path,
            ["basenameRetry"] = retried,
            ["candidates"] = matches.Count
        };
        NifStarfieldMeshRead result;
        if (matches.Count == 0)
        {
            result = NifStarfieldMeshRead.Failed("missing", string.Create(CultureInfo.InvariantCulture,
                $"no companion matches '{path}'{(resolverFailure is null ? "" : ": " + resolverFailure)}"), facts);
        }
        else if (matches.Count > 1)
        {
            result = NifStarfieldMeshRead.Failed("ambiguous", string.Create(CultureInfo.InvariantCulture,
                $"'{path}' is ambiguous across {matches.Count} occurrences"), facts);
        }
        else
        {
            var match = matches[0];
            facts["path"] = match.Reference.Path;
            facts["sourceId"] = match.Reference.SourceId;
            facts["provenance"] = match.Entry.Provenance;
            var read = _cache.ReadCompanion(match, _cancellationToken);
            if (read.Bytes is { } bytes)
            {
                facts["bytes"] = bytes.Length;
                facts["sha256"] = read.Sha256;
                result = NifStarfieldMeshRead.Succeeded(bytes, read.Sha256!, facts);
            }
            else
            {
                result = NifStarfieldMeshRead.Failed("unread", string.Create(CultureInfo.InvariantCulture,
                    $"'{path}' resolved to {match.Reference.Path}, but {read.FailureReason}"), facts);
            }
        }

        _starfieldMeshes.Add(path, result);
        return result;
    }

    /// <summary>
    ///     A missing image for an NiSourceTexture that embeds its pixels (Use External 0): embedded NiPixelData is
    ///     later-cut(2), so the texture block stays NativeOnly while the layer keeps its binding.
    /// </summary>
    public int ResolveEmbedded(string authored, int sourceBlock, int pixelDataBlock)
    {
        ArgumentNullException.ThrowIfNull(authored);
        var key = string.Create(CultureInfo.InvariantCulture, $"embedded|{sourceBlock}");
        if (!_byRequest.TryGetValue(key, out var known) || known is not { } index)
        {
            var reason = string.Create(CultureInfo.InvariantCulture,
                $"NiSourceTexture block {sourceBlock} embeds its image (Pixel Data block {pixelDataBlock}); " +
                $"embedded pixel data is later-cut(2)");
            var name = authored.Length > 0
                ? authored
                : string.Create(CultureInfo.InvariantCulture, $"block:{sourceBlock}");
            index = AddMissing(name, "NiPixelData", SceneImageOrigin.SourceReference, reason, sourceBlock,
                new JsonObject { ["outcome"] = "embedded" });
            _byRequest[key] = index;
        }

        _images[index].AddRequest(RequestFacts(authored, Encoding.Latin1.GetBytes(authored), "",
            SceneTextureLayerRole.BaseColor, sourceBlock, null));
        _imageByFedBlock.TryAdd(sourceBlock, index);
        if (!_dispositions.TryGetValue(sourceBlock, out var existing) || !existing.IsTyped)
        {
            _dispositions[sourceBlock] = NifModelBlockDisposition.NativeOnly(NifModelCoverage.PixelDataReason);
        }

        return index;
    }

    /// <summary>
    ///     The Xbox specular companion of a normal-map image, when the image is a DDX named by the <c>_n</c> convention and
    ///     its <c>_s</c> companion resolves; null otherwise (nothing is added for a companion that does not resolve).
    /// </summary>
    public int? TryResolveSpecularCompanion(int normalImage, int sourceBlock)
    {
        if (_companions.TryGetValue(normalImage, out var known))
        {
            return known;
        }

        var normal = _images[normalImage];
        int? result = null;
        if (IsXboxNormalMap(normalImage))
        {
            var specularPath = NormalMapMerge.ComputeSpecularPath(normal.Reference!.Path)!.Replace('\\', '/');
            result = ResolveCore(specularPath, Encoding.Latin1.GetBytes(specularPath), SceneTextureLayerRole.Specular,
                sourceBlock, SceneImageOrigin.PlatformCompanion, normalImage, false);
            normal.Facts["xboxSpecularCompanion"] = new JsonObject
            {
                ["path"] = specularPath,
                ["rule"] = "NormalMapMerge.ComputeSpecularPath of the resolved _n.ddx",
                ["image"] = result
            };
        }

        _companions[normalImage] = result;
        return result;
    }

    /// <summary>
    ///     Resolves the unreferenced _n.dds sibling of a legacy Base image as an engine convention. A missing,
    ///     ambiguous or unreadable optional companion adds no invented image; explicit non-Oblivion games opt out.
    /// </summary>
    public int? TryResolveOblivionNormalCompanion(int baseImage, string authoredBasePath, int sourceBlock)
    {
        ArgumentNullException.ThrowIfNull(authoredBasePath);
        var info = _state.Info;
        if (!NifModelProbe.IsLegacySceneGraphKey(info.BinaryVersion, info.UserVersion, info.BsVersion,
                info.IsBigEndian) ||
            (_context.AppOptions.TryGetValue(BethesdaModelRegistration.GameOption, out var game) &&
             !game.Equals("auto", StringComparison.OrdinalIgnoreCase) &&
             !game.Trim().Equals("Oblivion", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var original = _images[baseImage];
        // Content deduplication may have given this image another path's name. Resolve from this occurrence's
        // authored path, so equal diffuse bytes never alias two different normal companions.
        var path = OblivionNormalPath(authoredBasePath);
        var result = path is null ? null : ResolveCore(path, ReadOnlyMemory<byte>.Empty,
            SceneTextureLayerRole.Normal, sourceBlock, SceneImageOrigin.PlatformCompanion, baseImage, false);
        if (original.Facts["oblivionNormalCompanions"] is not JsonArray requests)
        {
            requests = new JsonArray();
            original.Facts["oblivionNormalCompanions"] = requests;
        }

        var facts = new JsonObject
        {
            ["basePath"] = authoredBasePath,
            ["path"] = path,
            ["image"] = result,
            ["rule"] = "engine convention: authored Base path without extension, then _n.dds",
            ["provenance"] = nameof(SceneValueProvenance.Assumed),
            ["outcome"] = result is null ? "no unique readable companion" : "resolved"
        };
        if (requests.Count < NifModelNativeValues.MaximumInlineElements)
        {
            requests.Add((JsonNode)facts);
        }
        if (result is { } resolved)
        {
            _images[resolved].Facts["engineConvention"] = "Oblivion Base _n.dds sibling; Assumed, not an authored NIF reference";
        }

        return result;
    }

    /// <summary>Pure naming rule shared by production lookup and independently specified naming controls.</summary>
    public static string? OblivionNormalPath(string basePath)
    {
        ArgumentNullException.ThrowIfNull(basePath);
        var normalized = NifTexturePathUtility.Normalize(basePath).Replace('\\', '/');
        var extension = normalized.LastIndexOf('.');
        var separator = normalized.LastIndexOf('/');
        return extension > separator + 1 ? normalized[..extension] + "_n.dds" : null;
    }

    /// <summary>Positive source-format evidence for a normal alpha channel, excluding the ordinary BC1 case.</summary>
    public bool HasOblivionSpecularAlpha(int image)
    {
        var record = _images[image];
        return record.Container == "dds" && record.Image.Source is { Original: not null } source &&
               record.DdsCompression is not null && record.DdsCompression != "BC1" &&
               source.Descriptor.Channels == SceneTextureChannels.Rgba;
    }

    /// <summary>True when the image resolved to a DDX whose path follows the <c>_n</c> normal-map convention.</summary>
    public bool IsXboxNormalMap(int image)
    {
        var record = _images[image];
        return record.Reference is { } reference && string.Equals(record.Container, "ddx", StringComparison.Ordinal) &&
               NormalMapMerge.IsNormalMapPath(reference.Path);
    }

    /// <summary>True when the image is BC5 (a DDX with format byte 0x71, or a DDS whose compression is BC5).</summary>
    public bool IsBc5(int image)
    {
        var record = _images[image];
        return record.DdxFormatByte == 0x71 || string.Equals(record.DdsCompression, "BC5", StringComparison.Ordinal);
    }

    /// <summary>Records a note on an image's native row (for example why a specular layer was not bound).</summary>
    public void Note(int image, string key, JsonNode? value)
    {
        _images[image].Facts[key] = value;
    }

    /// <summary>
    ///     Finishes the read: images, native rows (a <see cref="TextureKind" /> row per image, followed by a
    ///     <see cref="TextureDomainKind" /> row for an image whose declared format is not unsigned normalized),
    ///     dispositions and diagnostics.
    /// </summary>
    public NifModelTextureResult Complete()
    {
        var rows = new List<SceneNativeState>(_images.Count + _domains.Count);
        foreach (var record in _images)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var target = new SceneElementRef(SceneElementKind.Image, record.Index);
            rows.Add(new SceneNativeState(target, TextureKind, TexturePayloadVersion, Payload(record).ToJsonString(),
                Location(record)));
            if (_domains.TryGetValue(record.Index, out var format))
            {
                rows.Add(new SceneNativeState(target, TextureDomainKind, TextureDomainPayloadVersion,
                    DomainPayload(record, format).ToJsonString(), Location(record)));
            }
        }

        return new NifModelTextureResult(_images.Select(r => r.Image).ToArray(), rows.AsReadOnly(), _dispositions,
            _imageByFedBlock, _diagnostics.ToList());
    }

    /// <summary>Resolves a texture request once, retaining source identity, lookup spelling and any missing-image reason.</summary>
    /// <param name="name">Authored texture name, retained even when the Morrowind DDS spelling resolves.</param>
    /// <param name="raw">Borrowed original name bytes for native provenance.</param>
    /// <param name="role">Material role that requested the image.</param>
    /// <param name="sourceBlock">Owning source block recorded for a resolved image.</param>
    /// <param name="origin">Image origin used in the request and source caches.</param>
    /// <param name="companionOf">Optional source image index for a platform companion.</param>
    /// <param name="addMissing">Whether an unresolved or ambiguous request should produce a missing-image entry.</param>
    /// <returns>The existing or appended image index, or null when a missing companion is not materialized.</returns>
    /// <remarks>Uses the existing caches and resolver. Morrowind adds at most one DDS-first candidate lookup and a
    /// path-sized spelling allocation; actual source reads and image decoding remain delegated costs.</remarks>
    private int? ResolveCore(string name, ReadOnlyMemory<byte> raw, SceneTextureLayerRole role, int sourceBlock,
        SceneImageOrigin origin, int? companionOf, bool addMissing)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        var lookup = LookupKey(name);
        var request = RequestFacts(name, raw, lookup, role, sourceBlock, companionOf);
        var requestKey = origin + "|" + lookup;
        if (_byRequest.TryGetValue(requestKey, out var known))
        {
            if (known is { } existing)
            {
                Fed(existing, request, sourceBlock);
            }

            return known;
        }

        string? ddsSpelling = null;
        (IReadOnlyList<ModelSourceItem> Matches, string? Retried, string? Failure) found;
        if (IsMorrowind && NifTexturePathUtility.TrySwapTes3TextureExtension(name.Replace('/', '\\'), out var swapped))
        {
            // MW-K8 (MorrowindDdsRule): an authored .tga or .bmp name is looked up by its .dds spelling first, as
            // Morrowind.exe's ResolveFile does, then as stored.
            ddsSpelling = swapped;
            found = Candidates(swapped);
            if (found.Matches.Count > 0)
            {
                request["ddsSpelling"] = swapped;
                request["ddsRule"] = MorrowindDdsRule;
            }
            else
            {
                found = Candidates(name);
            }
        }
        else
        {
            found = Candidates(name);
        }

        var (matches, retried, resolverFailure) = found;

        int? index;
        if (matches.Count == 1)
        {
            var match = matches[0];
            index = _byReference.TryGetValue((match.Reference, origin), out var same)
                ? same
                : AddResolved(name, match, origin, lookup, retried, sourceBlock, addMissing);
        }
        else if (!addMissing)
        {
            index = null;
        }
        else
        {
            string reason;
            if (matches.Count == 0)
            {
                reason = string.Create(CultureInfo.InvariantCulture,
                    $"no companion matches '{name}' (lookup key '{lookup}'" +
                    $"{(retried is null ? "" : ", basename retry '" + retried + "'")}" +
                    $"{(ddsSpelling is null ? "" : ", .dds spelling '" + ddsSpelling + "' tried first")}" +
                    $"{(ddsSpelling is null && IsMorrowind ? ", no .dds spelling: Morrowind swaps .tga and .bmp" : "")}" +
                    $")" +
                    $"{(resolverFailure is null ? "" : ": " + resolverFailure)}");
            }
            else
            {
                reason = string.Create(CultureInfo.InvariantCulture,
                    $"'{name}' is ambiguous across {matches.Count} occurrences: " +
                    $"{string.Join(", ", matches.Take(4).Select(m => m.Reference.Path))}" +
                    $"{(matches.Count > 4 ? ", ..." : "")}");
            }

            index = AddMissing(name, ContainerFromName(name), origin, reason, sourceBlock, new JsonObject
            {
                ["outcome"] = matches.Count == 0 ? "missing" : "ambiguous",
                ["lookupKey"] = lookup,
                ["basenameRetry"] = retried,
                ["ddsSpelling"] = ddsSpelling,
                ["candidates"] = matches.Count
            });
        }

        _byRequest[requestKey] = index;
        if (index is { } resolved)
        {
            Fed(resolved, request, sourceBlock);
        }

        return index;
    }

    /// <summary>True for a file of the NetImmerse 4.0.0.2 key (cut-2 package K8).</summary>
    private bool IsMorrowind => NifModelProbe.IsMorrowindKey(_state.Info.BinaryVersion, _state.Info.UserVersion,
        _state.Info.BsVersion, _state.Info.IsBigEndian);

    private void Fed(int index, JsonObject request, int sourceBlock)
    {
        _images[index].AddRequest(request);
        if (sourceBlock >= 0)
        {
            _imageByFedBlock.TryAdd(sourceBlock, index);
        }
    }

    private (IReadOnlyList<ModelSourceItem> Matches, string? Retried, string? Failure) Candidates(string name)
    {
        try
        {
            return (Call(name), null, null);
        }
        catch (ArgumentException)
        {
            var basename = Basename(name);
            if (basename.Length == 0 || string.Equals(basename, name, StringComparison.Ordinal))
            {
                return (Array.Empty<ModelSourceItem>(), null, "the resolver refused the name");
            }

            try
            {
                return (Call(basename), basename, null);
            }
            catch (ArgumentException failure)
            {
                return (Array.Empty<ModelSourceItem>(), basename, "the resolver refused the basename: " + failure.Message);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                return (Array.Empty<ModelSourceItem>(), basename, "the resolver failed: " + failure.Message);
            }
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return (Array.Empty<ModelSourceItem>(), null, "the resolver failed: " + failure.Message);
        }
    }

    private IReadOnlyList<ModelSourceItem> Call(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return [];
        }

        return _context.CompanionResolver(_context.Item, name, _cancellationToken).AsTask().GetAwaiter().GetResult();
    }

    private int? AddResolved(string name, ModelSourceItem match, SceneImageOrigin origin, string lookup,
        string? retried, int sourceBlock, bool addMissing)
    {
        var resolution = new JsonObject
        {
            ["outcome"] = "resolved",
            ["lookupKey"] = lookup,
            ["basenameRetry"] = retried,
            ["sourceId"] = match.Reference.SourceId,
            ["path"] = match.Reference.Path,
            ["occurrenceId"] = match.Reference.OccurrenceId,
            ["provenance"] = match.Entry.Provenance,
            ["extensionFallback"] = !string.Equals(Path.GetExtension(match.Reference.Path),
                Path.GetExtension(name.Replace('\\', '/')), StringComparison.OrdinalIgnoreCase)
        };
        var read = _cache.ReadCompanion(match, _cancellationToken);
        if (read.Bytes is not { } bytes)
        {
            if (!addMissing)
            {
                return null;
            }

            resolution["outcome"] = "unread";
            var index = AddMissing(name, ContainerFromName(match.Reference.Path), origin,
                $"'{name}' resolved to {match.Reference.Path}, but {read.FailureReason}", sourceBlock, resolution);
            _byReference[(match.Reference, origin)] = index;
            return index;
        }

        resolution["bytes"] = bytes.Length;
        resolution["sha256"] = read.Sha256;
        if (_bySha.TryGetValue((read.Sha256!, origin), out var same))
        {
            _byReference[(match.Reference, origin)] = same;
            if (_images[same].Facts["sameContent"] is not JsonArray aliases)
            {
                aliases = new JsonArray();
                _images[same].Facts["sameContent"] = aliases;
            }

            if (aliases.Count < NifModelNativeValues.MaximumInlineElements)
            {
                aliases.Add((JsonNode)resolution);
            }

            return same;
        }

        var facts = new JsonObject { ["resolution"] = resolution };
        var content = RebuildPs3(name, bytes, facts);
        var container = DetectContainer(content, match.Reference.Path);
        var location = new SceneSourceLocation(match.Reference.SourceId, assetReference: match.Reference);
        SceneImageSource source;
        byte? ddxFormat = null;
        string? ddsCompression = null;
        DdsFormatFacts? domain = null;
        switch (container)
        {
            case "dds":
                (source, ddsCompression, domain) = BuildDds(name, content, location, origin, facts);
                break;
            case "ddx":
                (source, ddxFormat) = BuildDdx(name, content, location, origin, facts);
                break;
            default:
                source = new SceneImageSource(container, new SceneTextureDescriptor(),
                    new SceneImagePayload(container, content), location, origin: origin);
                break;
        }

        var record = new NifModelTextureImage(_images.Count, new SceneImage(name, source), container, origin)
        {
            Reference = match.Reference,
            FirstSourceBlock = sourceBlock,
            DdxFormatByte = ddxFormat,
            DdsCompression = ddsCompression
        };
        foreach (var (key, value) in facts.ToArray())
        {
            facts.Remove(key);
            record.Facts[key] = value;
        }

        _images.Add(record);
        if (domain is not null)
        {
            _domains[record.Index] = domain;
        }

        _bySha[(read.Sha256!, origin)] = record.Index;
        _byReference[(match.Reference, origin)] = record.Index;
        return record.Index;
    }

    /// <summary>
    ///     A PlayStation 3 3PZO companion rebuilt into its PC DDS (<see cref="Ps3TextureContainer" />), which then
    ///     takes the DDS route like any PC texture, so a writer keeps the rebuilt DDS and the Xbox 360 specular
    ///     companion rule (a <c>ddx</c> container) never applies to it; any other bytes come back as they are. A
    ///     refused container, or a rebuild over the companion budget, keeps its original bytes as a <c>3pzo</c> image
    ///     with no descriptor and a <see cref="Ps3TextureDiagnostic" />. The facts record the container, the rule and
    ///     the outcome.
    /// </summary>
    private byte[] RebuildPs3(string name, byte[] bytes, JsonObject facts)
    {
        if (!Ps3TextureContainer.IsContainer(bytes))
        {
            return bytes;
        }

        var ps3 = new JsonObject
        {
            ["container"] = Ps3TextureContainer.Magic,
            ["rule"] = Ps3TextureContainer.RebuildVersion
        };
        facts["ps3"] = ps3;
        if (!Ps3TextureContainer.TryRebuild(bytes, out var dds, out var refusal))
        {
            ps3["refusal"] = refusal;
            _diagnostics.Add(Ps3TextureDiagnostic,
                $"Texture '{name}': the PS3 3PZO container was refused ({refusal}); its original bytes are kept.");
            return bytes;
        }

        if (!_cache.TryAccount(dds.Length))
        {
            ps3["kept"] = "no: the rebuilt DDS exceeds the companion byte budget";
            _diagnostics.Add(Ps3TextureDiagnostic,
                $"Texture '{name}': the rebuilt DDS ({dds.Length} bytes) exceeds the companion byte budget; the " +
                "original container is kept.");
            return bytes;
        }

        ps3["outputBytes"] = dds.Length;
        return dds;
    }

    /// <summary>
    ///     A DDS image: Shared's inspection descriptor, or on refusal BMT's header descriptor restated with what the
    ///     declared format establishes (<see cref="Describe" />).
    /// </summary>
    /// <returns>
    ///     The source; the compression it names (for <see cref="IsBc5" />); and, for a header-path format that is not
    ///     unsigned normalized, its facts for the <see cref="TextureDomainKind" /> row (null otherwise).
    /// </returns>
    private (SceneImageSource Source, string? Compression, DdsFormatFacts? Domain) BuildDds(string name, byte[] bytes,
        SceneSourceLocation location, SceneImageOrigin origin, JsonObject facts)
    {
        var original = new SceneImagePayload("dds", bytes);
        try
        {
            var info = _codec.InspectDds(bytes, _cancellationToken);
            facts["dds"] = new JsonObject
            {
                ["descriptor"] = "DdsImageDecoder.Inspect (header, level-zero extent, BC1 selector scan; no decode)",
                ["formatId"] = info.FormatId,
                ["width"] = info.Width,
                ["height"] = info.Height,
                ["declaredMips"] = info.DeclaredMipCount,
                ["storedChannels"] = info.StoredChannels,
                ["compression"] = info.Compression,
                ["bitsPerPixel"] = info.BitsPerPixel
            };
            return (new SceneImageSource("dds", NifTextureDescriptors.FromDdsInfo(info, bytes), original, location,
                displayTransforms: NormalZ(info.Compression), origin: origin), info.Compression, null);
        }
        catch (Exception failure) when (failure is InvalidDataException or NotSupportedException or OverflowException)
        {
            if (NifDdsHeader.TryRead(bytes, out var header))
            {
                var format = DdsFormatFacts.TryRead(bytes, out var declared) ? declared : null;
                var headerFacts = header.ToJson();
                headerFacts["descriptor"] = "BMT minimal DDS header (Shared inspection refused the surface)";
                headerFacts["inspection"] = failure.Message;
                if (format is not null)
                {
                    // The header's own map names only the BC FourCCs and DXGI ranges; the table states the same
                    // compression for those and also names BC4S, BC5S and the uncompressed formats, as the descriptor does.
                    headerFacts["compression"] = format.Compression;
                    headerFacts["format"] = format.Name;
                    headerFacts["declaredBy"] = format.DeclaredBy;
                    headerFacts["numericDomain"] = format.DomainName;
                }

                facts["dds"] = headerFacts;
                if (!header.IsCube)
                {
                    _diagnostics.Add(DdsHeaderDiagnostic,
                        $"Texture '{name}': the shared DDS inspection refused it ({failure.Message}); its descriptor " +
                        "comes from the header alone.");
                }

                var domain = format is { Domain: not DdsNumericDomain.Unorm } ? format : null;
                if (domain is not null)
                {
                    _diagnostics.Add(TextureDomainDiagnostic,
                        $"Texture '{name}' declares {domain.Name} ({domain.DeclaredBy}): {domain.DomainDescription}. " +
                        "Its original bytes are kept and no lossless representation in another numeric domain is " +
                        "made, so whether a writer reproduces its samples exactly is not established (cut-2 " +
                        "TEXTURES-BC, slices T2 to T5).");
                }

                var compression = format?.Compression ?? header.Compression;
                var descriptor = Describe(NifTextureDescriptors.FromDdsHeader(header), format);
                SceneStandardImagePayload? standard = null;
                if (_context.Purpose == ModelReadPurpose.Conversion && format?.Name == "R16G16B16A16_FLOAT")
                {
                    standard = NifHalfTextureFallback.TryCreate(bytes, descriptor, _cache, _codec,
                        _cancellationToken, out var refused);
                    headerFacts["halfFallback"] = new JsonObject
                    {
                        ["status"] = standard is null ? "refused" : "finite-half-standard-payload",
                        ["reason"] = standard is null ? refused : standard.Note,
                        ["outputSha256"] = standard?.Payload.Sha256,
                        ["outputBytes"] = standard?.Payload.ByteLength,
                        ["nativePixelsQualified"] = false
                    };
                    if (standard is null)
                    {
                        _diagnostics.Add(HalfFallbackDiagnostic,
                            $"Texture '{name}': HALF fallback refused ({refused}); original DDS retained.");
                    }
                }

                SceneImageDerivation? signedProjection = null;
                if (_context.Purpose == ModelReadPurpose.Conversion && format?.Name == "BC5_SNORM")
                {
                    signedProjection = NifSnormTextureFallback.TryCreate(bytes, descriptor, _cache, _codec,
                        _cancellationToken, out var refused);
                    headerFacts["signedFallback"] = new JsonObject
                    {
                        ["status"] = signedProjection is null ? "refused" : "level-zero-float-derivation",
                        ["reason"] = signedProjection is null ? refused : signedProjection.Reason,
                        ["outputSha256"] = signedProjection?.Payload?.Sha256,
                        ["nativePixelsQualified"] = false
                    };
                    if (signedProjection is null)
                        _diagnostics.Add(SnormFallbackDiagnostic,
                            $"Texture '{name}': signed FLOAT preparation refused ({refused}); original DDS retained.");
                }
                return (new SceneImageSource("dds", descriptor, original, location, standard,
                    displayTransforms: NormalZ(compression, format?.Domain == DdsNumericDomain.Snorm),
                    derivation: signedProjection, origin: origin), compression, domain);
            }

            facts["dds"] = new JsonObject { ["inspection"] = failure.Message, ["header"] = "unreadable" };
            _diagnostics.Add(DdsHeaderDiagnostic,
                $"Texture '{name}' has no readable DDS header ({failure.Message}); its original bytes are kept.");
            return (new SceneImageSource("dds", new SceneTextureDescriptor(), original, location, origin: origin),
                null, null);
        }
    }

    /// <summary>
    ///     The header descriptor restated with what the declared format establishes (cut-2 plan TEXTURES-BC, slice T1):
    ///     the compression (BC1 to BC7, or none), the stored channels, the bits per pixel, an sRGB format's color space
    ///     (Authored, as <see cref="NifTextureDescriptors.FromDdsInfo" /> declares it) and, for a header that names neither
    ///     a FourCC nor a DXGI value, the mask family's identity. Every other field is the header descriptor's, unchanged;
    ///     a format the table does not describe leaves the descriptor as it is.
    /// </summary>
    private static SceneTextureDescriptor Describe(SceneTextureDescriptor header, DdsFormatFacts? format)
    {
        if (format is null)
        {
            return header;
        }

        var (formatNamespace, formatCode) = header.PixelFormatNamespace is null && format.MaskFormatId is { } maskId
            ? ("DDS", maskId)
            : (header.PixelFormatNamespace, header.PixelFormatCode);
        return new SceneTextureDescriptor(header.Width, header.Height, header.Depth, header.ArrayLayers, header.IsCube,
            header.MipLevels, formatNamespace, formatCode, format.BitsPerPixel, format.Channels, format.Compression,
            format.Srgb ? SceneColorSpace.Srgb : header.ColorSpace,
            format.Srgb ? SceneValueProvenance.Authored : header.ColorSpaceProvenance,
            format.Srgb ? SrgbEvidence : header.ColorSpaceEvidence, header.AlphaMeaning, header.Layout);
    }

    /// <summary>The <see cref="TextureDomainKind" /> payload of one image: its declared format and numeric domain.</summary>
    private static JsonObject DomainPayload(NifModelTextureImage record, DdsFormatFacts format)
    {
        return new JsonObject
        {
            ["index"] = record.Index,
            ["name"] = record.Image.Name,
            ["format"] = format.Name,
            ["declaredBy"] = format.DeclaredBy,
            ["domain"] = format.DomainName,
            ["range"] = format.DomainDescription,
            ["compression"] = format.Compression,
            ["channels"] = format.Channels.ToString(),
            ["bitsPerPixel"] = format.BitsPerPixel,
            ["srgb"] = format.Srgb,
            ["evidence"] = DomainEvidence
        };
    }

    private (SceneImageSource Source, byte? Format) BuildDdx(string name, byte[] bytes, SceneSourceLocation location,
        SceneImageOrigin origin, JsonObject facts)
    {
        var original = new SceneImagePayload("ddx", bytes);
        if (!NifDdxHeader.TryRead(bytes, out var header, out var headerFailure))
        {
            facts["ddx"] = new JsonObject { ["header"] = headerFailure };
            _diagnostics.Add(DdxHeaderDiagnostic,
                $"Texture '{name}': {headerFailure}; its original bytes are kept without a descriptor.");
            return (new SceneImageSource("ddx", new SceneTextureDescriptor(), original, location, origin: origin), null);
        }

        var ddxFacts = header.ToJson();
        facts["ddx"] = ddxFacts;
        var diagnostics = new DecodeDiagnostics();
        byte[] relayout;
        try
        {
            relayout = _codec.RelayoutDdx(bytes, diagnostics);
        }
        catch (Exception failure) when (failure is not OperationCanceledException and not OutOfMemoryException)
        {
            ddxFacts["relayout"] = new JsonObject
            {
                ["error"] = failure.GetType().Name,
                ["message"] = failure.Message,
                ["ddxconv"] = DdxConvVersion
            };
            _diagnostics.Add(DdxRelayoutDiagnostic,
                $"Texture '{name}': the DDXConv relayout failed ({failure.GetType().Name}: {failure.Message}); the " +
                "original DDX is kept without a standard payload or a recovery.");
            return (new SceneImageSource("ddx",
                NifTextureDescriptors.FromDdxHeader(header, null, SceneTextureMipPresence.Unknown), original, location,
                origin: origin), header.FormatByte);
        }

        _cancellationToken.ThrowIfCancellationRequested();
        var counters = NifDdxCounters.From(diagnostics);
        var trim = NifDdsMipTrim.Trim(relayout, header.DeclaredMipCount);
        var output = trim.Bytes;
        var relayoutFacts = new JsonObject
        {
            ["ddxconv"] = DdxConvVersion,
            ["counters"] = counters.ToJson(),
            ["trim"] = trim.ToJson(),
            ["outputBytes"] = output.Length
        };
        ddxFacts["relayout"] = relayoutFacts;
        if (!_cache.TryAccount(output.Length))
        {
            relayoutFacts["kept"] = "no: the output exceeds the companion byte budget";
            _diagnostics.Add(DdxRelayoutDiagnostic,
                $"Texture '{name}': the relayout output ({output.Length} bytes) exceeds the companion byte budget; " +
                "the original DDX is kept without a standard payload or a recovery.");
            return (new SceneImageSource("ddx",
                NifTextureDescriptors.FromDdxHeader(header, null, SceneTextureMipPresence.Unknown), original, location,
                origin: origin), header.FormatByte);
        }

        // The gate's facts come from the one evaluation the Assets gallery's texture tiles use as well
        // (NifDdxRelayoutVerdict), so the model reader and a tile cannot judge the same conversion differently.
        var verdict = NifDdxRelayoutVerdict.Evaluate(header, counters, trim, _codec, _cancellationToken);
        var info = verdict.Info;
        var outputHeader = verdict.OutputHeader;
        var outputDescriptor = verdict.OutputDescriptor;
        var outputFacts = verdict.Output;
        var gate = verdict.Gate;
        relayoutFacts["output"] = outputFacts.ToJson();
        relayoutFacts["gate"] = new JsonObject
        {
            ["passed"] = gate.Passed,
            ["failures"] = new JsonArray(gate.Failures.Select(f => (JsonNode?)f).ToArray())
        };
        var channels = info is not null ? NifTextureDescriptors.Channels(info.StoredChannels) : (SceneTextureChannels?)null;
        var ddxDescriptor = NifTextureDescriptors.FromDdxHeader(header, channels,
            gate.Passed ? SceneTextureMipPresence.Authored : SceneTextureMipPresence.Unknown);
        var outputPayload = new SceneImagePayload("dds", output);
        relayoutFacts["outputSha256"] = outputPayload.Sha256;
        var transforms = NormalZ(info?.Compression ?? outputHeader?.Compression);
        if (gate.Passed)
        {
            var evidence = string.Create(CultureInfo.InvariantCulture,
                $"{DdxConvVersion}; counters: {counters.ToEvidence()}; checks: format " +
                $"{NifDdxHeader.Hex(header.FormatByte)} admitted; {outputFacts.Width}x{outputFacts.Height} equals the " +
                $"header; {outputFacts.MipCount} mip level(s) equal the declared {header.DeclaredMipCount}; " +
                $"{trim.TrimmedLevels} fabricated all-zero level(s) trimmed ({trim.TrimmedBytes} bytes)");
            var note = header.Version == 5 ? "Skyrim Xbox 360 version-five texture relayout" : RelayoutNote;
            var standard = new SceneStandardImagePayload(outputPayload, outputDescriptor, note, evidence);
            relayoutFacts["representation"] = "standard payload";
            return (new SceneImageSource("ddx", ddxDescriptor, original, location, standard, transforms,
                origin: origin), header.FormatByte);
        }

        var details = new JsonObject
        {
            ["ddxconv"] = DdxConvVersion,
            ["counters"] = counters.ToJson(),
            ["header"] = header.ToJson(),
            ["output"] = outputFacts.ToJson(),
            ["trim"] = trim.ToJson()
        };
        var derivation = new SceneImageDerivation(DdxRecoveryRecipe, [], details.ToJsonString(), gate.Reason,
            outputPayload, outputDescriptor);
        relayoutFacts["representation"] = "recovery derivation";
        _diagnostics.Add(DdxGateDiagnostic,
            $"Texture '{name}' failed the DDX gate and is kept as a {DdxRecoveryRecipe} derivation: {gate.Reason}");
        return (new SceneImageSource("ddx", ddxDescriptor, original, location, displayTransforms: transforms,
            derivation: derivation, origin: origin), header.FormatByte);
    }

    private int AddMissing(string name, string container, SceneImageOrigin origin, string reason, int sourceBlock,
        JsonObject resolution)
    {
        var source = new SceneImageSource(container, new SceneTextureDescriptor(), null, origin: origin,
            missingReason: reason);
        var record = new NifModelTextureImage(_images.Count, new SceneImage(name, source), container, origin)
        {
            FirstSourceBlock = sourceBlock
        };
        record.Facts["resolution"] = resolution;
        record.Facts["missingReason"] = reason;
        _images.Add(record);
        _diagnostics.Add(MissingDiagnostic, $"Texture '{name}' is missing: {reason}.");
        return record.Index;
    }

    private JsonObject RequestFacts(string authored, ReadOnlyMemory<byte> raw, string lookup,
        SceneTextureLayerRole role, int sourceBlock, int? companionOf)
    {
        var request = new JsonObject
        {
            ["authored"] = raw.Length > 0 ? NifModelNativeValues.Text(raw.Span) : authored,
            ["lookupKey"] = lookup,
            ["role"] = role.ToString(),
            ["sourceBlock"] = sourceBlock,
            ["sourceType"] = sourceBlock >= 0 ? _state.Blocks[sourceBlock].Type : null
        };
        if (companionOf is { } normal)
        {
            request["companionOf"] = normal;
        }

        return request;
    }

    private JsonObject Payload(NifModelTextureImage record)
    {
        var payload = new JsonObject
        {
            ["index"] = record.Index,
            ["name"] = record.Image.Name,
            ["origin"] = record.Origin.ToString(),
            ["container"] = record.Container,
            ["requestCount"] = record.RequestCount,
            ["requests"] = record.Requests.DeepClone()
        };
        foreach (var (key, value) in record.Facts)
        {
            payload[key] = value?.DeepClone();
        }

        return payload;
    }

    private SceneSourceLocation Location(NifModelTextureImage record)
    {
        if (record.Reference is { } reference)
        {
            return new SceneSourceLocation(reference.SourceId, assetReference: reference);
        }

        var owner = _state.Item.Reference;
        if (record.FirstSourceBlock >= 0)
        {
            var block = _state.Blocks[record.FirstSourceBlock];
            return new SceneSourceLocation(owner.SourceId, NifModelCoverage.Identity(block.Index), block.Offset,
                block.Size, owner);
        }

        return new SceneSourceLocation(owner.SourceId, assetReference: owner);
    }

    /// <summary>
    ///     The BC5 normal's Z rule: positive hemisphere, Assumed, with signed input for a BC5_SNORM declaration
    ///     (<paramref name="signedInput" />) and unsigned input otherwise; no rule for any other compression.
    /// </summary>
    private static IEnumerable<SceneImageDisplayTransform> NormalZ(string? compression, bool signedInput = false)
    {
        return string.Equals(compression, "BC5", StringComparison.Ordinal)
            ?
            [
                new SceneNormalZReconstruction(signedInput, true, SceneValueProvenance.Assumed,
                    signedInput ? SignedNormalZEvidence : NormalZEvidence)
            ]
            : [];
    }

    private static string LookupKey(string name)
    {
        return NifTexturePathUtility.Normalize(name);
    }

    private static string Basename(string name)
    {
        var separator = name.LastIndexOfAny(['/', '\\']);
        return (separator < 0 ? name : name[(separator + 1)..]).Trim();
    }

    private static string DetectContainer(ReadOnlySpan<byte> bytes, string path)
    {
        if (bytes.StartsWith("DDS "u8))
        {
            return "dds";
        }

        if (bytes.StartsWith("3XDO"u8) || bytes.StartsWith("3XDR"u8))
        {
            return "ddx";
        }

        // Only a refused PlayStation 3 container reaches here with its mark (RebuildPs3 rebuilds every other one).
        if (Ps3TextureContainer.IsContainer(bytes))
        {
            return "3pzo";
        }

        return bytes.StartsWith(PngSignature) ? "png" : ContainerFromName(path);
    }

    private static string ContainerFromName(string name)
    {
        var extension = Path.GetExtension(name.Replace('\\', '/')).TrimStart('.').ToLowerInvariant();
        return extension.Length is > 0 and <= 16 && extension.All(char.IsAsciiLetterOrDigit) ? extension : "unknown";
    }
}
