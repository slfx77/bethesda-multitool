using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Gate-1c hop A4x (cut-1c plan section 9; slice 7): the images, palettes and materials the XnGine <c>.3D</c> reader
///     declares for every static cover row, read with the classic companion source over the row's data roots, against
///     the independent Python oracle <c>tools/scripts/gate1c/texture_probe_json.py</c> (<c>texture_probe.py</c>), which
///     resolves each texture key on its own: the companion file and where it is looked for, the Original byte range of a
///     TEXTURE record (the descriptor to the end its headers imply) or the whole BSI entry and its SHA-256, the decoded
///     frame-0 indices, the palette rule (ART_PAL.COL; WORLD.INI, then the stem, then art_pal.col; a loose Redguard mesh's
///     redguard.col, then art_pal.col (RG-3DC R7); the image's own HICL, its CMAP only without one) and the palette expansion (8-bit RGB copied; an HICL entry t = word t &gt;&gt; 1 shifted
///     right one bit, read x555 and bit-replicated; 6-bit VGA bit-replicated), and the solid colors (sets 000/001 as
///     palette index r or 128 + r; Battlespire keys at or above 0xFFF00000 as x555). The reader's PNG payload is judged
///     twice without its encoder: its chunks are read back here, and the oracle decodes it with zlib alone.
/// </summary>
/// <remarks>
///     Controls (on Daggerfall 44005, the design row with five textured keys): a PNG with one index flipped and one with
///     a PLTE channel off by one are both detected by the oracle's decode; an Original one byte short is detected by the
///     digest; and an inspection read (plan decision D9) keeps every Original and descriptor while building no payload.
///     Shared's document-aware inspection names the palette an image binds. The oracle's own synthetic self-check is
///     <c>TestOutput/cut1c-20261002/scratch/slice7/selfcheck_texture_probe.py</c>; its retail receipt over these rows
///     (22 rows, 86 images, 29 palettes, 11 solid keys, no missing key, no frame-0 derivation) is
///     <c>receipts/slice7/a4x_cover_rows.json</c>.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Cut1cXnGineTextureOracleTests : IAsyncDisposable
{
    private const string AnchorRow = "Daggerfall 44005";

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-cut1c-a4x-").FullName;
    private readonly List<IAsyncDisposable> _owned = [];

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        foreach (var owned in _owned)
        {
            await owned.DisposeAsync();
        }

        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Theory]
    [MemberData(nameof(Cut1cXnGineCover.StaticRows), MemberType = typeof(Cut1cXnGineCover))]
    public async Task A4x_ImagesPalettesAndMaterialsAgreeWithTheIndependentProbe(string name, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut1cCoverManifest.Require(name);
        Assert.Equal(sha256, file.Sha256);

        var (read, roots) = await ReadWithCompanionsAsync(file, ModelReadPurpose.Conversion);
        var probe = Probe(read, roots, file);

        // Not vacuous: the oracle resolves every key of every cover row to an image or a color (retail receipt: 0 missing
        // keys over the 22 rows), so a row whose companions neither side finds cannot pass on two empty lists.
        var unresolved = probe["resolutions"]!.AsArray().Where(static r => r!["kind"]!.GetValue<string>() == "missing")
            .Select(static r => r!["material"]!.GetValue<string>() + ": " + r!["reason"]!.GetValue<string>()).ToList();
        Assert.True(unresolved.Count == 0,
            $"{file}: the oracle resolved {unresolved.Count} key(s) to nothing: {string.Join("; ", unresolved)}");

        var failures = Compare(read.Result.Document, probe, file.ToString());
        Assert.True(failures.Count == 0,
            $"{file}: {failures.Count} A4x difference(s):{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");

        // The loose Redguard rule's control (RG-3DC R7): where the oracle took redguard.col for a loose mesh that binds a
        // palette, its near miss art_pal.col must differ on some entry (retail 3dart: 254 of 256), or the palette
        // comparison above could not tell the rule from the former one.
        if (probe["palette_control"] is JsonObject control && probe["palettes"]!.AsArray().Count > 0)
        {
            var differing = control["differing_entries"]!.GetValue<int>();
            Assert.True(differing > 0,
                $"{file}: {control["chosen"]} and {control["rival"]} agree on every entry, so the loose rule is not tested");
        }
    }

    [Fact]
    public async Task A4xControls_AFlippedIndexAChangedChannelAndAShortOriginalAreDetected_AndInspectionBuildsNoPayload()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut1cCoverManifest.Require(AnchorRow);
        var (read, roots) = await ReadWithCompanionsAsync(file, ModelReadPurpose.Conversion);
        var probe = Probe(read, roots, file);
        var document = read.Result.Document;

        // The anchor is not vacuous: the oracle and the reader resolve five textured keys through ART_PAL.COL.
        Assert.Equal(5, probe["images"]!.AsArray().Count);
        Assert.Equal(5, document.Images.Count);
        var palette = Assert.Single(document.Palettes);
        Assert.Equal(ScenePaletteEncoding.Rgb8, palette.Encoding);
        Assert.Equal(0, ModelTextureInspector.Inspect(0, document).PaletteIndex);
        Assert.Equal(palette.Name, ModelTextureInspector.Inspect(0, document).Palette);
        Assert.Empty(Compare(document, probe, file.ToString()));

        var image = probe["images"]![0]!;
        var source = document.Images[0].Source!;
        var png = source.StandardPayload!.Payload.CopyContent();
        var indices = XnGineTextureTestSupport.Indices(png);
        var plte = XnGineTextureTestSupport.Plte(png);
        var width = source.Descriptor.Width!.Value;
        var height = source.Descriptor.Height!.Value;

        // Control 1: one index flipped in a re-encoded PNG; the oracle's decode no longer matches the record's frame 0,
        // and the comparison itself reports the image when that PNG is the image's standard payload.
        var flipped = (byte[])indices.Clone();
        flipped[0] ^= 1;
        var flippedBytes = IndexedPngEncoder.Encode(width, height, flipped, plte);
        var flippedPng = DecodePng(flippedBytes, "flipped");
        Assert.NotEqual(image["frame0_sha256"]!.GetValue<string>(), flippedPng["indices_sha256"]!.GetValue<string>());
        Assert.Equal(probe["palettes"]![0]!["plte_sha256"]!.GetValue<string>(), flippedPng["plte_sha256"]!.GetValue<string>());
        var flippedDocument = XnGineTextureTestSupport.WithImageSources(document, (position, candidate) => position != 0
            ? candidate
            : new SceneImageSource(candidate.Container, candidate.Descriptor, candidate.Original, candidate.Location,
                new SceneStandardImagePayload(new SceneImagePayload(XnGineModelTextures.PngContainer, flippedBytes),
                    candidate.StandardPayload!.Descriptor, candidate.StandardPayload.Note, candidate.StandardPayload.Evidence),
                candidate.DisplayTransforms, candidate.Derivation, candidate.Origin, candidate.MissingReason,
                candidate.PaletteIndex));
        var flippedFailures = Compare(flippedDocument, probe, file + " (one index flipped)");
        Assert.Contains(flippedFailures, static f => f.StartsWith("image 0: PNG indices (read back here)", StringComparison.Ordinal));
        Assert.Contains(flippedFailures, static f => f.StartsWith("image 0: PNG indices (oracle decode)", StringComparison.Ordinal));

        // Control 2: one PLTE channel off by one; the oracle's PLTE digest no longer matches the palette's expansion.
        var shifted = (byte[])plte.Clone();
        shifted[7] = (byte)(shifted[7] + 1);
        var shiftedPng = DecodePng(IndexedPngEncoder.Encode(width, height, indices, shifted), "shifted");
        Assert.NotEqual(probe["palettes"]![0]!["plte_sha256"]!.GetValue<string>(), shiftedPng["plte_sha256"]!.GetValue<string>());
        Assert.Equal(image["frame0_sha256"]!.GetValue<string>(), shiftedPng["indices_sha256"]!.GetValue<string>());

        // Control 3: an Original one byte short, its location one byte shorter too, is caught by the comparison itself:
        // neither its digest nor its range is the record the oracle sliced.
        var original = source.Original!.CopyContent();
        Assert.Equal(image["original"]!["sha256"]!.GetValue<string>(), Sha256(original));
        var shortened = XnGineTextureTestSupport.WithImageSources(document, (position, candidate) => position != 0
            ? candidate
            : new SceneImageSource(candidate.Container, candidate.Descriptor,
                new SceneImagePayload(candidate.Original!.Container, original.AsSpan(0, original.Length - 1)),
                new SceneSourceLocation(candidate.Location!.SourceIdentity, candidate.Location.ElementIdentity,
                    candidate.Location.ByteOffset, candidate.Location.ByteLength - 1, candidate.Location.AssetReference),
                candidate.StandardPayload, candidate.DisplayTransforms, candidate.Derivation, candidate.Origin,
                candidate.MissingReason, candidate.PaletteIndex));
        var shortFailures = Compare(shortened, probe, file + " (Original one byte short)");
        Assert.Contains(shortFailures, static f => f.StartsWith("image 0: Original digest", StringComparison.Ordinal));
        Assert.Contains(shortFailures, static f => f.StartsWith("image 0: Original range", StringComparison.Ordinal));

        // Plan decision D9: an inspection read keeps every Original and descriptor and builds no payload.
        var (inspection, _) = await ReadWithCompanionsAsync(file, ModelReadPurpose.Inspection);
        var inspected = inspection.Result.Document;
        Assert.True(new XnGineModelReader().SupportsInspectionWithoutPixelDecoding);
        Assert.Equal(document.Images.Count, inspected.Images.Count);
        for (var i = 0; i < inspected.Images.Count; i++)
        {
            var conversion = document.Images[i].Source!;
            var inspectedSource = inspected.Images[i].Source!;
            Assert.Equal(conversion.Original!.Sha256, inspectedSource.Original!.Sha256);
            Assert.Equal((conversion.Descriptor.Width, conversion.Descriptor.Height, conversion.PaletteIndex),
                (inspectedSource.Descriptor.Width, inspectedSource.Descriptor.Height, inspectedSource.PaletteIndex));
            Assert.Null(inspectedSource.StandardPayload);
            Assert.Null(inspectedSource.Derivation?.Payload);
        }

        Assert.Equal(document.Palettes.Select(static p => p.OriginalSha256),
            inspected.Palettes.Select(static p => p.OriginalSha256));
    }

    /// <summary>
    ///     Reads a cover row through <see cref="Cut1cXnGineCover.ReadAsync" /> with the classic companion source over the
    ///     roots <see cref="ClassicModelCompanions.ChooseDataRoots" /> picks for the row's location (the detected install,
    ///     then the archive's or loose file's own folder), the roots the oracle searches too.
    /// </summary>
    private async Task<(Cut1cXnGineCover.Read Read, IReadOnlyList<string> Roots)> ReadWithCompanionsAsync(
        Cut1cCoverFile file, ModelReadPurpose purpose)
    {
        var location = Cut1cXnGineCover.Location(file);
        Assert.SkipWhen(location is null, $"{file}: {file.Source} is not on this machine. " +
                                          RealAssetPaths.SkipMessage("the cut-1c cover corpus"));
        var roots = ClassicModelCompanions.ChooseDataRoots(location!, null);
        var companions = ClassicModelCompanions.OpenDataRoots(roots);
        _owned.Add(companions);
        var read = await Cut1cXnGineCover.ReadAsync(file, ModelNativeDetail.Metadata, _owned, companions, purpose);
        return (read, roots);
    }

    /// <summary>Runs the A4x driver's <c>mesh</c> mode over the row's payload and roots, or skips without Python.</summary>
    private JsonObject Probe(Cut1cXnGineCover.Read read, IReadOnlyList<string> roots, Cut1cCoverFile file)
    {
        Assert.SkipWhen(Cut1cOracleProcess.Interpreter is null,
            "hop A4x needs a Python interpreter with numpy on the PATH (python, py -3 or python3).");
        var input = Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".bin");
        var output = Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllBytes(input, read.Bytes);
        var stem = string.Equals(file.Container, Cut1cCoverFile.RobContainer, StringComparison.Ordinal)
            ? Path.GetFileNameWithoutExtension(file.Source)
            : "-";
        var arguments = new List<string>
        {
            "mesh", input, read.PlaneHeaderLength.ToString(CultureInfo.InvariantCulture), file.Game.ToLowerInvariant(),
            stem, output
        };
        arguments.AddRange(roots);
        var (exitCode, error) = Cut1cOracleProcess.Run("texture_probe_json.py", arguments,
            TestContext.Current.CancellationToken);
        Assert.True(exitCode == 0, $"{file}: texture_probe_json.py mesh exited {exitCode}: {error}");
        return JsonNode.Parse(File.ReadAllText(output))!.AsObject();
    }

    /// <summary>Runs the driver's <c>png</c> mode over one PNG: its IHDR fields and the PLTE and index digests.</summary>
    private JsonObject DecodePng(byte[] png, string label)
    {
        var input = Path.Combine(_directory, label + "-" + Guid.NewGuid().ToString("N") + ".png");
        var output = Path.ChangeExtension(input, ".json");
        File.WriteAllBytes(input, png);
        var (exitCode, error) = Cut1cOracleProcess.Run("texture_probe_json.py", ["png", input, output],
            TestContext.Current.CancellationToken);
        Assert.True(exitCode == 0, $"{label}: texture_probe_json.py png exited {exitCode}: {error}");
        return JsonNode.Parse(File.ReadAllText(output))!.AsObject();
    }

    /// <summary>
    ///     Every A4x difference between the reader's document and the oracle's rows: the images (name, container, Original
    ///     range and digest, size, palette binding, derivation form, the PNG's indices and PLTE read back here and decoded
    ///     by the oracle), the palettes (digest, encoding, expanded entries, tables, no transparent index) and the
    ///     materials (name, binding, base color, the <c>bmt.xngine.material</c> row's resolution).
    /// </summary>
    private List<string> Compare(ModelDocument document, JsonObject probe, string label)
    {
        var failures = new List<string>();
        var images = probe["images"]!.AsArray();
        var palettes = probe["palettes"]!.AsArray();
        var resolutions = probe["resolutions"]!.AsArray();
        Check(failures, document.Images.Count == images.Count, $"images: reader {document.Images.Count}, probe {images.Count}");
        Check(failures, document.Palettes.Count == palettes.Count,
            $"palettes: reader {document.Palettes.Count}, probe {palettes.Count}");
        Check(failures, document.Materials.Count == resolutions.Count,
            $"materials: reader {document.Materials.Count}, probe {resolutions.Count}");
        Check(failures, document.Images.Count == 0 ? document.Samplers.Count == 0 : document.Samplers.Count == 1,
            $"samplers: {document.Samplers.Count} for {document.Images.Count} image(s)");

        for (var i = 0; i < Math.Min(document.Palettes.Count, palettes.Count); i++)
        {
            var palette = document.Palettes[i];
            var expected = palettes[i]!;
            Check(failures, palette.OriginalSha256 == expected["sha256"]!.GetValue<string>(), $"palette {i}: original digest");
            var encoding = expected["encoding"]!.GetValue<string>() switch
            {
                "rgb8" => ScenePaletteEncoding.Rgb8,
                "x555" => ScenePaletteEncoding.X555,
                "vga6" => ScenePaletteEncoding.Vga6,
                var other => throw new InvalidDataException("The probe declared an unknown palette encoding " + other + ".")
            };
            Check(failures, palette.Encoding == encoding, $"palette {i}: encoding {palette.Encoding} vs {encoding}");
            Check(failures, Sha256(XnGineTextureTestSupport.Rgb(palette)) == expected["plte_sha256"]!.GetValue<string>(),
                $"palette {i}: expanded entries differ from the oracle's expansion");
            Check(failures, palette.TransparentIndices.Count == 0, $"palette {i}: transparent indices declared");
            var tables = expected["tables"]!.AsArray();
            Check(failures, palette.AuxiliaryTables.Count == tables.Count,
                $"palette {i}: {palette.AuxiliaryTables.Count} table(s), probe {tables.Count}");
            for (var t = 0; t < Math.Min(palette.AuxiliaryTables.Count, tables.Count); t++)
            {
                Check(failures, palette.AuxiliaryTables[t].Name == tables[t]!["name"]!.GetValue<string>() &&
                                palette.AuxiliaryTables[t].Sha256 == tables[t]!["sha256"]!.GetValue<string>(),
                    $"palette {i} table {t}: name or digest");
            }
        }

        for (var i = 0; i < Math.Min(document.Images.Count, images.Count); i++)
        {
            var image = document.Images[i];
            var expected = images[i]!;
            var source = image.Source;
            if (source is null)
            {
                failures.Add($"image {i}: no source form");
                continue;
            }

            Check(failures, image.Name == expected["material"]!.GetValue<string>(),
                $"image {i}: name {image.Name} vs {expected["material"]}");
            Check(failures, source.Container == expected["container"]!.GetValue<string>(),
                $"image {i}: container {source.Container} vs {expected["container"]}");
            var original = expected["original"]!;
            Check(failures, source.Original?.Sha256 == original["sha256"]!.GetValue<string>(), $"image {i}: Original digest");
            Check(failures, source.Location?.ByteOffset == original["offset"]!.GetValue<long>() &&
                            source.Location?.ByteLength == original["length"]!.GetValue<long>(),
                $"image {i}: Original range {source.Location?.ByteOffset}+{source.Location?.ByteLength} vs " +
                $"{original["offset"]}+{original["length"]}");
            Check(failures, source.Descriptor.Width == expected["width"]!.GetValue<int>() &&
                            source.Descriptor.Height == expected["height"]!.GetValue<int>(),
                $"image {i}: size {source.Descriptor.Width}x{source.Descriptor.Height} vs {expected["width"]}x{expected["height"]}");
            Check(failures, source.PaletteIndex == expected["palette"]!.GetValue<int>(),
                $"image {i}: palette {source.PaletteIndex} vs {expected["palette"]}");
            var derivation = expected["frame0_derivation"]!.GetValue<bool>();
            Check(failures, (source.Derivation is not null) == derivation && (source.StandardPayload is null) == derivation,
                $"image {i}: frame-0 derivation {source.Derivation is not null} vs {derivation}");
            var payload = source.StandardPayload?.Payload ?? source.Derivation?.Payload;
            if (payload is null)
            {
                failures.Add($"image {i}: no PNG payload");
                continue;
            }

            var png = payload.CopyContent();
            var frame0 = expected["frame0_sha256"]!.GetValue<string>();
            var plte = palettes[expected["palette"]!.GetValue<int>()]!["plte_sha256"]!.GetValue<string>();
            Check(failures, Sha256(XnGineTextureTestSupport.Indices(png)) == frame0, $"image {i}: PNG indices (read back here)");
            Check(failures, Sha256(XnGineTextureTestSupport.Plte(png)) == plte, $"image {i}: PNG PLTE (read back here)");
            Check(failures, !XnGineTextureTestSupport.HasTransparency(png), $"image {i}: tRNS written");
            var decoded = DecodePng(png, "image" + i.ToString(CultureInfo.InvariantCulture));
            Check(failures, decoded["indices_sha256"]!.GetValue<string>() == frame0, $"image {i}: PNG indices (oracle decode)");
            Check(failures, decoded["plte_sha256"]!.GetValue<string>() == plte, $"image {i}: PNG PLTE (oracle decode)");
            Check(failures, decoded["width"]!.GetValue<int>() == source.Descriptor.Width &&
                            decoded["height"]!.GetValue<int>() == source.Descriptor.Height, $"image {i}: PNG size (oracle decode)");
        }

        var rows = XnGineModelTestSupport.Rows(document, XnGineModelTextures.MaterialKind);
        for (var i = 0; i < Math.Min(document.Materials.Count, resolutions.Count); i++)
        {
            var material = document.Materials[i];
            var expected = resolutions[i]!;
            var kind = expected["kind"]!.GetValue<string>();
            Check(failures, material.Name == expected["material"]!.GetValue<string>(),
                $"material {i}: name {material.Name} vs {expected["material"]}");
            switch (kind)
            {
                case "image":
                    Check(failures, material.Texture?.ImageIndex == expected["image"]!.GetValue<int>() &&
                                    material.BaseColor == Vector4.One,
                        $"material {i}: image binding {material.Texture?.ImageIndex} vs {expected["image"]}");
                    break;
                case "solid":
                    var rgb = expected["rgb8"]!.AsArray().Select(static v => (byte)v!.GetValue<int>()).ToArray();
                    var linear = new Vector4(XnGineTextureTestSupport.Linear(rgb[0]), XnGineTextureTestSupport.Linear(rgb[1]),
                        XnGineTextureTestSupport.Linear(rgb[2]), 1f);
                    Check(failures, material.Texture is null && material.BaseColor == linear,
                        $"material {i}: solid {material.BaseColor} vs {linear} ({rgb[0]}, {rgb[1]}, {rgb[2]})");
                    break;
                default:
                    Check(failures, material.Texture is null && material.BaseColor == Vector4.One,
                        $"material {i}: expected a placeholder ({expected["reason"]})");
                    break;
            }

            var row = rows.FirstOrDefault(r => r.Target.Index == i);
            var resolution = row is null ? null : JsonNode.Parse(row.PayloadJson)!["resolution"]!.GetValue<string>();
            var expectedResolution = kind switch { "image" => "Image", "solid" => "Solid", _ => "Missing" };
            Check(failures, resolution == expectedResolution, $"material {i}: row resolution {resolution} vs {expectedResolution}");
        }

        return failures;
    }

    private static void Check(List<string> failures, bool condition, string message)
    {
        if (!condition)
        {
            failures.Add(message);
        }
    }

    private static string Sha256(ReadOnlySpan<byte> bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}
