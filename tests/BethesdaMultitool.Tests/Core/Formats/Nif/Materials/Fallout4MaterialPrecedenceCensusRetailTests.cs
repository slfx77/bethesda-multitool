using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Materials;

/// <summary>
///     FO4-MATERIALS census (Bucket B): every .nif in Fallout4 - Meshes.ba2, one at a time, through BMT's NIF parser,
///     <c>NifShaderTexturePropertyReader.ReadFallout4LightingBlock</c> (the block facts, read per shape from the shape's
///     own shader and alpha links, not through ReadShaderMetadata: design review FM-2), <see cref="Fallout4MaterialName" />,
///     <see cref="BgsmMaterial" /> over Fallout4 - Materials.ba2 and <see cref="Fallout4MaterialPrecedence" />. It pins
///     the verifier's counts (verify/census_v.py, census_v3.py; the K6 definitions: a shape is a BSTriShape-family block
///     whose shader link is a BSLightingShaderProperty; a material resolves when its prepared, lower-cased,
///     backslash-normalized path is a .bgsm in Materials.ba2) and the designer's (design/census_d.py). It can fail: the
///     prefix-only control must give 40,148, not the read rule's 77,097. No master is loaded.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class Fallout4MaterialPrecedenceCensusRetailTests
{
    private static readonly string? DefaultDataDirectory =
        RealAssetPaths.SteamGameDirectory("Fallout 4", @"Data");

    private static readonly HashSet<string> ShapeTypes = new(StringComparer.Ordinal)
    {
        "BSTriShape", "BSSubIndexTriShape", "BSMeshLODTriShape", "BSDynamicTriShape"
    };

    [Fact]
    public void Census_PinsTheVerifiersAndTheDesignersCounts()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var dataDirectory = Environment.GetEnvironmentVariable("FALLOUT4_DATA_DIR") ?? DefaultDataDirectory;
        Assert.SkipWhen(dataDirectory is null,
            "Fallout 4 Data directory not found (set FALLOUT4_DATA_DIR to run this census).");
        var meshesPath = Path.Combine(dataDirectory, "Fallout4 - Meshes.ba2");
        var materialsPath = Path.Combine(dataDirectory, "Fallout4 - Materials.ba2");
        Assert.SkipUnless(File.Exists(meshesPath) && File.Exists(materialsPath),
            "Fallout 4 meshes/materials BA2s not installed (set FALLOUT4_DATA_DIR to run this census).");

        using var meshes = ArchiveReader.Open(meshesPath);
        using var materials = ArchiveReader.Open(materialsPath);
        var materialEntries = new Dictionary<string, ArchiveEntry>(StringComparer.Ordinal);
        foreach (var entry in materials.ListFiles())
        {
            materialEntries.TryAdd(Norm(entry.FullPath), entry);
        }

        var parsed = new Dictionary<string, (BgsmMaterial Material, byte Gradient)>(StringComparer.Ordinal);
        var c = new Counts();
        string? firstMissingFacts = null;
        foreach (var entry in meshes.ListFiles())
        {
            if (!entry.FullPath.EndsWith(".nif", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var data = meshes.Extract(entry);
            var nif = NifParser.Parse(data);
            if (nif is null)
            {
                c.NifErrors++;
                continue;
            }

            foreach (var shape in nif.Blocks)
            {
                if (!ShapeTypes.Contains(shape.TypeName) ||
                    !TryReadShapeLinks(data, shape, out var shaderIndex, out var alphaIndex) ||
                    shaderIndex < 0 || shaderIndex >= nif.Blocks.Count ||
                    nif.Blocks[shaderIndex].TypeName != "BSLightingShaderProperty")
                {
                    continue;
                }

                c.Lighting++;
                var alpha = alphaIndex >= 0 && alphaIndex < nif.Blocks.Count &&
                            nif.Blocks[alphaIndex].TypeName == "NiAlphaProperty"
                    ? NifShaderTexturePropertyReader.ReadFallout4AlphaProperty(data, nif.Blocks[alphaIndex])
                    : null;
                var facts = NifShaderTexturePropertyReader.ReadFallout4LightingBlock(
                    data, nif, nif.Blocks[shaderIndex], alpha);
                if (facts is null)
                {
                    c.MissingFacts++;
                    firstMissingFacts ??= entry.FullPath;
                    continue;
                }

                Count(c, facts, materials, materialEntries, parsed);
            }
        }

        Assert.True(c.MissingFacts == 0, $"{c.MissingFacts} lighting blocks did not read; first in {firstMissingFacts}.");
        Assert.Equal(0, c.NifErrors);
        Assert.Equal(95_826, c.Lighting);
        Assert.Equal(18_060, c.EmptyName);
        Assert.Equal(77_766, c.Named);
        Assert.Equal(77_097, c.Resolved);
        Assert.Equal(669, c.Unresolved);
        Assert.Equal(40_148, c.ResolvedPrefixOnly);
        Assert.Equal(1_874, c.TwoSidedChanged);
        Assert.Equal(84, c.TwoSidedBlockOnMaterialOff);
        Assert.Equal(28_166, c.SpecularChanged);
        Assert.Equal(28_152, c.SpecularGained);
        Assert.Equal(16_563, c.NoMaterialSpecularBit);
        Assert.Equal(14_866, c.NoMaterialSpecularBitWithSlot7);
        Assert.Equal(8_087, c.AlphaCreated);
        Assert.Equal(357, c.AlphaRemoved);
        Assert.Equal(835, c.AlphaModified);
        Assert.Equal(9_279, c.AlphaCreated + c.AlphaRemoved + c.AlphaModified);
        Assert.Equal(308, c.D2EmptyMaterialSlotFilledByBlock);
        Assert.Equal(398, c.D3SpecularOnEmptySmoothSpec);
        Assert.Equal(736, c.D5EnvironmentOnEmptyCube);
        Assert.Equal(22, c.D6EnvironmentOnSpecularOff);
        Assert.Equal(183, c.D7EnvironmentWeightZero);
        Assert.Equal(183, c.D8GrayscaleAlias);
        Assert.Equal(66, c.D9ReferenceFour);
    }

    private static void Count(Counts c, Fallout4LightingBlockFacts facts, ArchiveHandle materials,
        Dictionary<string, ArchiveEntry> materialEntries,
        Dictionary<string, (BgsmMaterial Material, byte Gradient)> parsed)
    {
        var blockSpecular = (facts.Flags1 & Fallout4MaterialPrecedence.SpecularFlag1) != 0;
        var blockSlot7 = facts.TextureSet.Count > 7 && !string.IsNullOrEmpty(facts.TextureSet[7]);
        if (string.IsNullOrEmpty(facts.MaterialName))
        {
            c.EmptyName++;
            CountNoMaterial(c, blockSpecular, blockSlot7);
            return;
        }

        c.Named++;
        var prepared = Norm(Fallout4MaterialName.Prepare(facts.MaterialName));
        var prefixOnly = Norm(facts.MaterialName.StartsWith(Fallout4MaterialName.Prefix, StringComparison.OrdinalIgnoreCase)
            ? facts.MaterialName
            : Fallout4MaterialName.Prefix + facts.MaterialName);
        if (prefixOnly.EndsWith(".bgsm", StringComparison.Ordinal) && materialEntries.ContainsKey(prefixOnly))
        {
            c.ResolvedPrefixOnly++;
        }

        if (!prepared.EndsWith(".bgsm", StringComparison.Ordinal) ||
            !materialEntries.TryGetValue(prepared, out var materialEntry))
        {
            c.Unresolved++;
            CountNoMaterial(c, blockSpecular, blockSlot7);
            return;
        }

        c.Resolved++;
        if (!parsed.TryGetValue(prepared, out var file))
        {
            var bytes = materials.Extract(materialEntry);
            file = (Assert.IsType<BgsmMaterial>(BgsmMaterial.Parse(bytes)), bytes[62]);
            parsed[prepared] = file;
        }

        var material = file.Material;
        var resolved = Fallout4MaterialPrecedence.Resolve(facts, material, prepared);
        Assert.True(resolved.HasMaterial);

        var blockTwoSided = (facts.Flags2 & Fallout4MaterialPrecedence.DoubleSidedFlag2) != 0;
        if (blockTwoSided != resolved.IsDoubleSided)
        {
            c.TwoSidedChanged++;
            if (blockTwoSided)
            {
                c.TwoSidedBlockOnMaterialOff++;
            }
        }

        if (blockSpecular != resolved.SpecularEnabled)
        {
            c.SpecularChanged++;
            if (resolved.SpecularEnabled)
            {
                c.SpecularGained++;
            }
        }

        var before = facts.AlphaProperty;
        var after = resolved.Alpha.State;
        if (before is null && after is not null)
        {
            c.AlphaCreated++;
        }
        else if (before is not null && after is null)
        {
            c.AlphaRemoved++;
        }
        else if (before is { } b && after is { } a && (b.Flags != a.Flags || b.Threshold != a.Threshold))
        {
            c.AlphaModified++;
        }

        for (var slot = 0; slot < 9; slot++)
        {
            if (string.IsNullOrEmpty(TexturePath(resolved.Slot(slot))) &&
                slot < facts.TextureSet.Count && !string.IsNullOrEmpty(TexturePath(facts.TextureSet[slot])))
            {
                c.D2EmptyMaterialSlotFilledByBlock++;
                break;
            }
        }

        if (material.SpecularEnabled && resolved.Slot(7) is null)
        {
            c.D3SpecularOnEmptySmoothSpec++;
        }

        var strings = material.Fallout4TextureStrings;
        if (material.StoredEnvironmentEnabled)
        {
            if (resolved.EngineDefaults[4] == Fallout4EngineTextureDefault.EyeCube)
            {
                c.D5EnvironmentOnEmptyCube++;
            }

            if (!material.SpecularEnabled)
            {
                c.D6EnvironmentOnSpecularOff++;
            }

            if (material.StoredEnvironmentScale > 0f && material.SpecularEnabled &&
                material.StoredSpecularStrength > 0f && (double)material.StoredSmoothness <= 0.3)
            {
                c.D7EnvironmentWeightZero++;
            }

            if (strings.Count == 9 && strings[3].Length > 0 && strings[4].Length == 0 && file.Gradient == 0)
            {
                c.D8GrayscaleAlias++;
            }
        }

        if (material.AlphaTestEnabled && material.AlphaTestThreshold == 4)
        {
            c.D9ReferenceFour++;
        }
    }

    private static void CountNoMaterial(Counts c, bool blockSpecular, bool blockSlot7)
    {
        if (!blockSpecular)
        {
            return;
        }

        c.NoMaterialSpecularBit++;
        if (blockSlot7)
        {
            c.NoMaterialSpecularBitWithSlot7++;
        }
    }

    /// <summary>A BS 130 BSTriShape-family block's shader and alpha links (nif.xml: after NiAVObject and the bound).</summary>
    private static bool TryReadShapeLinks(byte[] data, BlockInfo shape, out int shader, out int alpha)
    {
        shader = -1;
        alpha = -1;
        var pos = shape.DataOffset;
        var end = Math.Min(data.Length, shape.DataOffset + shape.Size);
        // Flags, Translation, Rotation, Scale and Collision Object (60), the bounding sphere (16), Skin (4).
        if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, false) || pos + 60 + 16 + 12 > end)
        {
            return false;
        }

        pos += 60 + 16 + 4;
        shader = BinaryUtils.ReadInt32(data, pos, false);
        alpha = BinaryUtils.ReadInt32(data, pos + 4, false);
        return true;
    }

    /// <summary>The census's texture-path comparison form: lower case, backslashes, a leading textures\ stripped.</summary>
    private static string TexturePath(string? path)
    {
        var normalized = Norm(path);
        return normalized.StartsWith(@"textures\", StringComparison.Ordinal) ? normalized[9..] : normalized;
    }

    private static string Norm(string? path) => (path ?? "").Replace('/', '\\').ToLowerInvariant();

    private sealed class Counts
    {
        public int NifErrors { get; set; }
        public int Lighting { get; set; }
        public int MissingFacts { get; set; }
        public int EmptyName { get; set; }
        public int Named { get; set; }
        public int Resolved { get; set; }
        public int Unresolved { get; set; }
        public int ResolvedPrefixOnly { get; set; }
        public int TwoSidedChanged { get; set; }
        public int TwoSidedBlockOnMaterialOff { get; set; }
        public int SpecularChanged { get; set; }
        public int SpecularGained { get; set; }
        public int NoMaterialSpecularBit { get; set; }
        public int NoMaterialSpecularBitWithSlot7 { get; set; }
        public int AlphaCreated { get; set; }
        public int AlphaRemoved { get; set; }
        public int AlphaModified { get; set; }
        public int D2EmptyMaterialSlotFilledByBlock { get; set; }
        public int D3SpecularOnEmptySmoothSpec { get; set; }
        public int D5EnvironmentOnEmptyCube { get; set; }
        public int D6EnvironmentOnSpecularOff { get; set; }
        public int D7EnvironmentWeightZero { get; set; }
        public int D8GrayscaleAlias { get; set; }
        public int D9ReferenceFour { get; set; }
    }
}
