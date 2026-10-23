using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Schema;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     Sentinel coverage for the classic FO3/FNV 196-byte WATR visual-data layout. In particular,
///     these tests keep WATER001's fog/refraction inputs tied to their authored offsets and prevent
///     the schema's <c>UnderWater</c> spelling from drifting away from the typed appearance model.
///     The two older forms (the 186-byte DATA and the 184-byte DNAM, which share the 196-byte DNAM's
///     first 184 bytes) decode to the same keys without amplitude scales, name their form, and draw with
///     what TESWaterForm::Load leaves (ClassicWaterLoadRule).
/// </summary>
public sealed class ClassicWaterDataParsingTests
{
    // Distinct authored values for the classic visual prefix (offsets 0..183) the older-form tests write.
    private const uint PrefixShallowColor = 0xAA_33_22_11u;
    private const uint PrefixDeepColor = 0xBB_66_55_44u;
    private const uint PrefixReflectionColor = 0xCC_99_88_77u;
    private const ushort LegacyDamage = 0x1234;
    private const ushort TwoByteDamage = 7;

    // The near misses a fixture must expose: 4 bytes off lands on a neighboring field (Oblivion's DATA keeps its
    // colors one field later), 2 bytes off is a damage-first reading of the legacy DATA.
    private static readonly int[] NearMissShifts = [-4, -2, 2, 4];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FalloutNvDnam196_ParsesClassicSurfaceOffsetsAliasesAndFnam(bool bigEndian)
    {
        var dnam = new byte[196];
        WriteFloat(dnam, 16, 116.25f, bigEndian); // SunPower
        WriteFloat(dnam, 20, 120.25f, bigEndian); // ReflectivityAmount
        WriteFloat(dnam, 24, 124.25f, bigEndian); // FresnelAmount
        WriteFloat(dnam, 32, 132.25f, bigEndian); // FogNear
        WriteFloat(dnam, 36, 136.25f, bigEndian); // FogFar
        WriteUInt32(dnam, 40, 0xAA_33_22_11u, bigEndian); // ShallowColor
        WriteUInt32(dnam, 44, 0xBB_66_55_44u, bigEndian); // DeepColor
        WriteUInt32(dnam, 48, 0xCC_99_88_77u, bigEndian); // ReflectionColor
        WriteFloat(dnam, 96, 196.25f, bigEndian); // NoiseScale
        WriteFloat(dnam, 100, 100.25f, bigEndian); // Layer 1 WindDir
        WriteFloat(dnam, 104, 104.25f, bigEndian); // Layer 2 WindDir
        WriteFloat(dnam, 108, 108.25f, bigEndian); // Layer 3 WindDir
        WriteFloat(dnam, 112, 112.25f, bigEndian); // Layer 1 WindSpeed
        WriteFloat(dnam, 116, 116.50f, bigEndian); // Layer 2 WindSpeed
        WriteFloat(dnam, 120, 120.75f, bigEndian); // Layer 3 WindSpeed
        WriteFloat(dnam, 124, 124.50f, bigEndian); // DepthFalloffStart
        WriteFloat(dnam, 128, 128.50f, bigEndian); // DepthFalloffEnd
        WriteFloat(dnam, 132, 0.625f, bigEndian); // AboveWaterFogAmount
        WriteFloat(dnam, 136, 136.50f, bigEndian); // NormalsUVScale
        WriteFloat(dnam, 140, 0.875f, bigEndian); // UnderWaterFogAmount
        WriteFloat(dnam, 144, 144.50f, bigEndian); // UnderWaterFogNear
        WriteFloat(dnam, 148, 148.50f, bigEndian); // UnderWaterFogFar
        WriteFloat(dnam, 152, 2.75f, bigEndian); // DistortionAmount
        WriteFloat(dnam, 156, 156.50f, bigEndian); // Shininess
        WriteFloat(dnam, 172, 172.25f, bigEndian); // Layer 1 UVScale
        WriteFloat(dnam, 176, 176.25f, bigEndian); // Layer 2 UVScale
        WriteFloat(dnam, 180, 180.25f, bigEndian); // Layer 3 UVScale
        WriteFloat(dnam, 184, 0.184f, bigEndian); // Layer 1 AmpScale
        WriteFloat(dnam, 188, 0.188f, bigEndian); // Layer 2 AmpScale
        WriteFloat(dnam, 192, 0.192f, bigEndian); // Layer 3 AmpScale

        var water = ParseWater(bigEndian,
            ("FNAM", new byte[] { 0x03 }), // WATR U8: bit 0 Causes Damage, bit 1 Reflective.
            ("DNAM", dnam));

        Assert.Equal(new byte[] { 0x03 }, water.WaterFlags);
        Assert.NotNull(water.VisualProperties);
        Assert.Equal(0.625f, water.VisualProperties!["AboveWaterFogAmount"]);
        Assert.Equal(0.875f, water.VisualProperties["UnderWaterFogAmount"]);
        Assert.Equal(144.50f, water.VisualProperties["UnderWaterFogNear"]);
        Assert.Equal(148.50f, water.VisualProperties["UnderWaterFogFar"]);
        Assert.Equal(2.75f, water.VisualProperties["DistortionAmount"]);
        Assert.DoesNotContain("UnderwaterFogAmount", water.VisualProperties.Keys);

        var appearance = Assert.IsType<WaterAppearance>(WaterAppearance.FromWaterRecord(water));
        Assert.True(appearance.CausesDamage);
        Assert.Equal((R: (byte)0x11, G: (byte)0x22, B: (byte)0x33), appearance.Shallow);
        Assert.Equal((R: (byte)0x44, G: (byte)0x55, B: (byte)0x66), appearance.Deep);
        Assert.Equal((R: (byte)0x77, G: (byte)0x88, B: (byte)0x99), appearance.Reflection);

        var surface = appearance.Surface;
        Assert.Equal(116.25f, surface.SunPower);
        Assert.Equal(120.25f, surface.ReflectivityAmount);
        Assert.Equal(124.25f, surface.FresnelAmount);
        Assert.Equal(132.25f, surface.FogNear);
        Assert.Equal(136.25f, surface.FogFar);
        Assert.Equal(196.25f, surface.NoiseScale);
        Assert.Equal(124.50f, surface.DepthFalloffStart);
        Assert.Equal(128.50f, surface.DepthFalloffEnd);
        Assert.Equal(0.625f, surface.AboveWaterFogAmount);
        Assert.Equal(136.50f, surface.NormalsUvScale);
        Assert.Equal(0.875f, surface.UnderwaterFogAmount);
        Assert.Equal(144.50f, surface.UnderwaterFogNear);
        Assert.Equal(148.50f, surface.UnderwaterFogFar);
        Assert.Equal(2.75f, surface.RefractionDistortionAmount);
        Assert.Equal(156.50f, surface.Shininess);
        Assert.Equal(new WaterNoiseLayer(172.25f, 100.25f, 112.25f, 0.184f), surface.Layer1);
        Assert.Equal(new WaterNoiseLayer(176.25f, 104.25f, 116.50f, 0.188f), surface.Layer2);
        Assert.Equal(new WaterNoiseLayer(180.25f, 108.25f, 120.75f, 0.192f), surface.Layer3);
        Assert.True(surface.HasAuthoredNoiseLayers);
        Assert.True(surface.HasAuthoredClassicRefractionInputs);
    }

    [Fact]
    public void UnderwaterFogAliases_AcceptEitherSpellingWithCreationAuthoritative()
    {
        var classicProperties = CompleteRefractionProperties();
        classicProperties["UnderWaterFogAmount"] = 0.35f;
        classicProperties["UnderWaterFogNear"] = 12f;
        classicProperties["UnderWaterFogFar"] = 345f;
        var classic = AppearanceWith(classicProperties).Surface;
        Assert.Equal(0.35f, classic.UnderwaterFogAmount);
        Assert.Equal(12f, classic.UnderwaterFogNear);
        Assert.Equal(345f, classic.UnderwaterFogFar);
        Assert.True(classic.HasAuthoredClassicRefractionInputs);

        var creationProperties = CompleteRefractionProperties();
        creationProperties["UnderwaterFogAmount"] = 0.65f;
        creationProperties["UnderwaterFogNear"] = 21f;
        creationProperties["UnderwaterFogFar"] = 543f;
        var creation = AppearanceWith(creationProperties).Surface;
        Assert.Equal(0.65f, creation.UnderwaterFogAmount);
        Assert.Equal(21f, creation.UnderwaterFogNear);
        Assert.Equal(543f, creation.UnderwaterFogFar);
        Assert.True(creation.HasAuthoredClassicRefractionInputs);

        var bothProperties = CompleteRefractionProperties();
        bothProperties["UnderwaterFogAmount"] = 0.75f;
        bothProperties["UnderwaterFogNear"] = 31f;
        bothProperties["UnderwaterFogFar"] = 654f;
        bothProperties["UnderWaterFogAmount"] = 0.25f;
        bothProperties["UnderWaterFogNear"] = 13f;
        bothProperties["UnderWaterFogFar"] = 456f;
        var both = AppearanceWith(bothProperties).Surface;
        Assert.Equal(0.75f, both.UnderwaterFogAmount);
        Assert.Equal(31f, both.UnderwaterFogNear);
        Assert.Equal(654f, both.UnderwaterFogFar);
        Assert.True(both.HasAuthoredClassicRefractionInputs);
    }

    [Fact]
    public void Water001Inputs_MissingOrMalformedValuesUseDefaultsWithoutHidingBadPrimaryAlias()
    {
        Assert.Equal(0.75f, WaterSurfaceParams.Default.AboveWaterFogAmount);
        Assert.Equal(1f, WaterSurfaceParams.Default.UnderwaterFogAmount);
        Assert.Equal(-2500f, WaterSurfaceParams.Default.UnderwaterFogNear);
        Assert.Equal(5500f, WaterSurfaceParams.Default.UnderwaterFogFar);
        Assert.Equal(600f, WaterSurfaceParams.Default.RefractionDistortionAmount);
        Assert.False(WaterSurfaceParams.Default.HasAuthoredClassicRefractionInputs);

        var missing = AppearanceWith(new Dictionary<string, object?>()).Surface;
        Assert.Equal(WaterSurfaceParams.Default.AboveWaterFogAmount, missing.AboveWaterFogAmount);
        Assert.Equal(WaterSurfaceParams.Default.UnderwaterFogAmount, missing.UnderwaterFogAmount);
        Assert.Equal(WaterSurfaceParams.Default.UnderwaterFogNear, missing.UnderwaterFogNear);
        Assert.Equal(WaterSurfaceParams.Default.UnderwaterFogFar, missing.UnderwaterFogFar);
        Assert.Equal(
            WaterSurfaceParams.Default.RefractionDistortionAmount,
            missing.RefractionDistortionAmount);
        Assert.False(missing.HasAuthoredClassicRefractionInputs);

        var malformedProperties = CompleteRefractionProperties();
        malformedProperties["AboveWaterFogAmount"] = float.PositiveInfinity;
        malformedProperties["DistortionAmount"] = "not-a-number";
        // A present Creation spelling is authoritative. These valid classic aliases must not
        // conceal the malformed primary data by being selected as a second fallback source.
        malformedProperties["UnderwaterFogAmount"] = float.NaN;
        malformedProperties["UnderWaterFogAmount"] = 0.9f;
        malformedProperties["UnderwaterFogNear"] = "bad";
        malformedProperties["UnderWaterFogNear"] = 90f;
        malformedProperties["UnderwaterFogFar"] = double.NegativeInfinity;
        malformedProperties["UnderWaterFogFar"] = 900f;
        var malformed = AppearanceWith(malformedProperties).Surface;
        Assert.Equal(WaterSurfaceParams.Default.AboveWaterFogAmount, malformed.AboveWaterFogAmount);
        Assert.Equal(WaterSurfaceParams.Default.UnderwaterFogAmount, malformed.UnderwaterFogAmount);
        Assert.Equal(WaterSurfaceParams.Default.UnderwaterFogNear, malformed.UnderwaterFogNear);
        Assert.Equal(WaterSurfaceParams.Default.UnderwaterFogFar, malformed.UnderwaterFogFar);
        Assert.Equal(
            WaterSurfaceParams.Default.RefractionDistortionAmount,
            malformed.RefractionDistortionAmount);
        Assert.False(malformed.HasAuthoredClassicRefractionInputs);

        var malformedDuplicateProperties = CompleteRefractionProperties();
        malformedDuplicateProperties["UnderwaterFogAmount"] = 0.8f;
        malformedDuplicateProperties["UnderwaterFogNear"] = 80f;
        malformedDuplicateProperties["UnderwaterFogFar"] = 800f;
        malformedDuplicateProperties["UnderWaterFogNear"] = float.NaN;
        var malformedDuplicate = AppearanceWith(malformedDuplicateProperties).Surface;
        Assert.Equal(80f, malformedDuplicate.UnderwaterFogNear);
        Assert.False(malformedDuplicate.HasAuthoredClassicRefractionInputs);
    }

    [Fact]
    public void WatrFnamSchema_IsU8AndDoesNotClaimPwatRenderCategoryBits()
    {
        // Generated FO3/FNV definitions put Refracts (bit 9), Refracts Land (bit 11), and Depth
        // (bit 28), plus their actor/dynamic/dead-body categories, on PWAT/DNAM's U32 placement
        // flags. WATR/FNAM is independently evidenced as this one-byte behavior field. A retail
        // FalloutNV.esm census found 78/78 WATR FNAM payloads were one byte (44 x 0, 34 x 0x02),
        // while all 29 PWAT records carried the separate 8-byte DNAM placement tuple.
        var schema = Assert.IsType<SubrecordSchema>(
            SubrecordSchemaRegistry.GetSchema("FNAM", "WATR", 1));
        var flags = Assert.Single(schema.Fields);
        Assert.Equal("Flags", flags.Name);
        Assert.Equal(SubrecordFieldType.UInt8, flags.Type);
        Assert.Null(SubrecordSchemaRegistry.GetSchema("FNAM", "WATR", 4));
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, true)]
    [InlineData(BethesdaGame.Fallout3, false)]
    [InlineData(BethesdaGame.Fallout3, true)]
    public void LegacyData186_DecodesTheDnamPrefixWithoutAmplitudeScales(BethesdaGame game, bool bigEndian)
    {
        // xEdit's legacy WATR 'Visual Data' DATA: the 196-byte DNAM's first 184 bytes, then U16 Damage (Old
        // Format). Retail: 8 of 78 FalloutNV.esm waters (MegatonWaterPlantWater among them), 11 of 53 Fallout3.esm.
        var data = new byte[186];
        WriteClassicVisualPrefix(data, bigEndian);
        WriteUInt16(data, 184, LegacyDamage, bigEndian);
        AssertShiftedReadsMissTheColors(data, bigEndian);

        var water = ParseWater(game, bigEndian, ("DATA", data));

        // The stored fields, as stored: the UV scales the bytes hold, no amplitude scale, the old damage.
        var properties = water.VisualProperties;
        Assert.NotNull(properties);
        Assert.Equal(ClassicWaterLoadRule.LegacyData186, properties[ClassicWaterLoadRule.FormKey]);
        Assert.Equal(PrefixShallowColor, properties["ShallowColor"]);
        Assert.Equal(180.25f, properties["NoiseLayer3UVScale"]);
        Assert.Equal(LegacyDamage, properties["DamageOldFormat"]);
        Assert.DoesNotContain("NoiseLayer1AmpScale", properties.Keys);
        Assert.DoesNotContain("NoiseLayer2AmpScale", properties.Keys);
        Assert.DoesNotContain("NoiseLayer3AmpScale", properties.Keys);

        // Damage is the 2-byte DATA's, which this record lacks.
        Assert.Equal(0, water.Damage);

        // Drawn as TESWaterForm::Load leaves it: UV scales 100, amplitude scales 1.0, 0.5, 0.25 (Read in FNV's
        // Load; Fallout 3 Inferred from it and Measured in its Xbox 360 twins).
        AssertClassicPrefixAppearance(
            Assert.IsType<WaterAppearance>(WaterAppearance.FromWaterRecord(water)),
            new WaterNoiseLayer(100f, 100.25f, 112.25f, 1f),
            new WaterNoiseLayer(100f, 104.25f, 116.50f, 0.5f),
            new WaterNoiseLayer(100f, 108.25f, 120.75f, 0.25f));
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, true)]
    [InlineData(BethesdaGame.Fallout3, false)]
    [InlineData(BethesdaGame.Fallout3, true)]
    public void Dnam184_DecodesTheDnamPrefixWithoutAmplitudeScales(BethesdaGame game, bool bigEndian)
    {
        // The 196-byte DNAM without its three trailing amplitude scales: LamplightWater 0002E318 in both masters.
        var dnam = new byte[184];
        WriteClassicVisualPrefix(dnam, bigEndian);
        AssertShiftedReadsMissTheColors(dnam, bigEndian);

        var water = ParseWater(game, bigEndian,
            ("DATA", Damage(TwoByteDamage, bigEndian)),
            ("DNAM", dnam));

        var properties = water.VisualProperties;
        Assert.NotNull(properties);
        Assert.Equal(ClassicWaterLoadRule.Dnam184, properties[ClassicWaterLoadRule.FormKey]);
        Assert.Equal(PrefixShallowColor, properties["ShallowColor"]);
        Assert.Equal(180.25f, properties["NoiseLayer3UVScale"]);
        Assert.DoesNotContain("NoiseLayer1AmpScale", properties.Keys);
        Assert.DoesNotContain("DamageOldFormat", properties.Keys);
        Assert.Equal(TwoByteDamage, water.Damage);

        // Drawn with its stored UV scales and the zero amplitudes the record's Xbox 360 twins store (Inferred).
        AssertClassicPrefixAppearance(
            Assert.IsType<WaterAppearance>(WaterAppearance.FromWaterRecord(water)),
            new WaterNoiseLayer(172.25f, 100.25f, 112.25f, 0f),
            new WaterNoiseLayer(176.25f, 104.25f, 116.50f, 0f),
            new WaterNoiseLayer(180.25f, 108.25f, 120.75f, 0f));
    }

    [Fact]
    public void LegacyDataFollowedByDnam196_KeepsTheDnam()
    {
        // xEdit's subrecord order (DATA before DNAM). The later chunk wins, as in TESWaterForm::Load's chunk loop,
        // so the amplitude scales the DNAM authors survive and the legacy DATA's keys do not leak in.
        var legacy = new byte[186];
        WriteClassicVisualPrefix(legacy, false);
        var dnam = new byte[196];
        WriteUInt32(dnam, 40, 0x00_0C_0B_0Au, false);
        WriteFloat(dnam, 184, 0.5f, false);

        var water = ParseWater(BethesdaGame.FalloutNewVegas, false, ("DATA", legacy), ("DNAM", dnam));

        var properties = water.VisualProperties;
        Assert.NotNull(properties);
        Assert.Equal(0x00_0C_0B_0Au, properties["ShallowColor"]);
        Assert.Equal(0.5f, properties["NoiseLayer1AmpScale"]);
        Assert.DoesNotContain("DamageOldFormat", properties.Keys);
        Assert.DoesNotContain(ClassicWaterLoadRule.FormKey, properties.Keys);
    }

    [Fact]
    public void EngineLoadValues_FollowTheStoredFormNotMissingOrZeroKeys()
    {
        // Near miss 1: the same legacy fields without the form fact draw with the generic defaults, so the rule
        // is keyed on the form the reader names, not on the absent amplitude keys.
        var legacy = new byte[186];
        WriteClassicVisualPrefix(legacy, false);
        var legacyProperties = ParseWater(BethesdaGame.FalloutNewVegas, false, ("DATA", legacy)).VisualProperties;
        Assert.NotNull(legacyProperties);
        var unnamed = new Dictionary<string, object?>(legacyProperties);
        Assert.True(unnamed.Remove(ClassicWaterLoadRule.FormKey));
        var unnamedAppearance = Assert.IsType<WaterAppearance>(WaterAppearance.FromVisualProperties(unnamed, null));
        var defaults = WaterSurfaceParams.Default;
        Assert.Equal(new WaterNoiseLayer(172.25f, 100.25f, 112.25f, defaults.Layer1.AmpScale),
            unnamedAppearance.Surface.Layer1);

        // The stored dictionary is never rewritten by the rule.
        Assert.Equal(172.25f, legacyProperties["NoiseLayer1UVScale"]);
        Assert.DoesNotContain("NoiseLayer1AmpScale", legacyProperties.Keys);

        // Near miss 2: a 196-byte DNAM that stores zero amplitude scales keeps them (the DATA rule would write
        // 1.0, 0.5, 0.25), and its dictionary passes through the rule as the same instance, so the 196-byte path
        // is unchanged.
        var dnam = new byte[196];
        WriteClassicVisualPrefix(dnam, false);
        var water = ParseWater(BethesdaGame.FalloutNewVegas, false, ("DNAM", dnam));
        var properties = water.VisualProperties;
        Assert.NotNull(properties);
        Assert.DoesNotContain(ClassicWaterLoadRule.FormKey, properties.Keys);
        Assert.Same(properties, ClassicWaterLoadRule.WithEngineLoadValues(properties));
        AssertClassicPrefixAppearance(
            Assert.IsType<WaterAppearance>(WaterAppearance.FromWaterRecord(water)),
            new WaterNoiseLayer(172.25f, 100.25f, 112.25f, 0f),
            new WaterNoiseLayer(176.25f, 104.25f, 116.50f, 0f),
            new WaterNoiseLayer(180.25f, 108.25f, 120.75f, 0f));
    }

    [Fact]
    public void Dampeners_ReachTheSurfaceUnderEitherSpelling()
    {
        // FO3/FNV: the WATR schema keeps xEdit's spelling (RainDampner at 68, DisplacementDampner at 88); the
        // engine's WaterShaderData names them fRainDampener and fDisplacementDampener (FNV PDB). Near miss:
        // before the alias both read as WaterSurfaceParams' default, 0.
        var dnam = new byte[196];
        WriteUInt32(dnam, 40, PrefixShallowColor, false);
        WriteFloat(dnam, 68, 2.5f, false);
        WriteFloat(dnam, 88, 9.5f, false);
        var water = ParseWater(BethesdaGame.FalloutNewVegas, false, ("DNAM", dnam));
        var properties = water.VisualProperties;
        Assert.NotNull(properties);
        Assert.Equal(2.5f, properties["RainDampner"]);
        var surface = Assert.IsType<WaterAppearance>(WaterAppearance.FromWaterRecord(water)).Surface;
        Assert.Equal(2.5f, surface.RainDampener);
        Assert.Equal(9.5f, surface.DisplacementDampener);
        Assert.Equal(0f, WaterSurfaceParams.Default.RainDampener);

        // Oblivion's 102-byte DATA reader already writes the engine's spelling (at 72 and 92): unchanged.
        var oblivion = new byte[102];
        WriteFloat(oblivion, 72, 3.5f, false);
        WriteFloat(oblivion, 92, 11.5f, false);
        var oblivionSurface = AppearanceWith(MiscEnvironmentHandler.ReadOblivionWaterData(oblivion, false)).Surface;
        Assert.Equal(3.5f, oblivionSurface.RainDampener);
        Assert.Equal(11.5f, oblivionSurface.DisplacementDampener);

        // FO4's DNAM (the Creation prefix) writes DisplacementDampener at 88 and no rain dampener: unchanged.
        var fallout4 = new byte[201];
        WriteFloat(fallout4, 88, 7.25f, false);
        var fallout4Surface = AppearanceWith(MiscEnvironmentHandler.ReadFallout4WaterData(fallout4, false)).Surface;
        Assert.Equal(7.25f, fallout4Surface.DisplacementDampener);
        Assert.Equal(WaterSurfaceParams.Default.RainDampener, fallout4Surface.RainDampener);

        // Both spellings present: the engine's is authoritative.
        var both = new Dictionary<string, object?> { ["RainDampener"] = 4f, ["RainDampner"] = 1f };
        Assert.Equal(4f, AppearanceWith(both).Surface.RainDampener);
    }

    [Fact]
    public void WaterWithoutAClassicVisualForm_KeepsNoVisualData()
    {
        // A record with only the 2-byte damage DATA keeps today's result: no visual data, so no appearance (the
        // caller's default tint).
        var damageOnly = ParseWater(BethesdaGame.FalloutNewVegas, false, ("DATA", Damage(TwoByteDamage, false)));
        Assert.Equal(TwoByteDamage, damageOnly.Damage);
        Assert.Null(damageOnly.VisualProperties);
        Assert.Null(WaterAppearance.FromWaterRecord(damageOnly));

        // The older forms are exact-length and game-gated. Near misses: a 185-byte DATA, a 188-byte DNAM, and the
        // 186-byte DATA under a scan whose game is Unknown.
        var shortData = new byte[185];
        WriteClassicVisualPrefix(shortData, false);
        Assert.Null(ParseWater(BethesdaGame.FalloutNewVegas, false, ("DATA", shortData)).VisualProperties);

        var longDnam = new byte[188];
        WriteClassicVisualPrefix(longDnam, false);
        Assert.Null(ParseWater(BethesdaGame.FalloutNewVegas, false, ("DNAM", longDnam)).VisualProperties);

        var legacy = new byte[186];
        WriteClassicVisualPrefix(legacy, false);
        Assert.Null(ParseWater(BethesdaGame.Unknown, false, ("DATA", legacy)).VisualProperties);
    }

    private static WaterAppearance AppearanceWith(Dictionary<string, object?> properties)
    {
        properties["ShallowColor"] = 0x00_30_20_10u;
        return Assert.IsType<WaterAppearance>(WaterAppearance.FromVisualProperties(properties, null));
    }

    private static Dictionary<string, object?> CompleteRefractionProperties()
    {
        return new Dictionary<string, object?>
        {
            ["FogNear"] = 100f,
            ["FogFar"] = 10_000f,
            ["DepthFalloffStart"] = 0f,
            ["DepthFalloffEnd"] = 0.01f,
            ["AboveWaterFogAmount"] = 0.5f,
            ["DistortionAmount"] = 250f
        };
    }

    private static WaterRecord ParseWater(
        bool bigEndian,
        params (string Signature, byte[] Data)[] subrecords)
    {
        return ParseWater(BethesdaGame.FalloutNewVegas, bigEndian, subrecords);
    }

    private static WaterRecord ParseWater(
        BethesdaGame game,
        bool bigEndian,
        params (string Signature, byte[] Data)[] subrecords)
    {
        var data = BuildSubrecords(bigEndian, subrecords);
        const int headerSize = 24;
        var file = new byte[headerSize + data.Length];
        data.CopyTo(file, headerSize);
        var record = new DetectedMainRecord("WATR", (uint)data.Length, 0, 0x0100_1234, 0, bigEndian)
        {
            HeaderSize = headerSize
        };
        var scan = new EsmRecordScanResult
        {
            Game = game,
            MainRecords = [record]
        };
        var context = new RecordParserContext(
            scan,
            null,
            new ByteArrayMemoryAccessor(file),
            file.Length,
            null);

        return Assert.Single(new MiscEnvironmentHandler(context).ParseWater());
    }

    private static byte[] BuildSubrecords(
        bool bigEndian,
        IEnumerable<(string Signature, byte[] Data)> subrecords)
    {
        var result = new List<byte>();
        foreach (var (signature, data) in subrecords)
        {
            var signatureBytes = Encoding.ASCII.GetBytes(signature);
            if (bigEndian)
            {
                Array.Reverse(signatureBytes);
            }

            result.AddRange(signatureBytes);
            var length = new byte[2];
            if (bigEndian)
            {
                BinaryPrimitives.WriteUInt16BigEndian(length, checked((ushort)data.Length));
            }
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(length, checked((ushort)data.Length));
            }

            result.AddRange(length);
            result.AddRange(data);
        }

        return [.. result];
    }

    /// <summary>
    ///     Writes distinct values into the 184 bytes every classic form shares (the offsets of the 196-byte test),
    ///     leaving the unused dwords at 28 and 52 zero. Callers size the payload.
    /// </summary>
    private static void WriteClassicVisualPrefix(byte[] payload, bool bigEndian)
    {
        WriteFloat(payload, 16, 116.25f, bigEndian); // SunPower
        WriteFloat(payload, 20, 120.25f, bigEndian); // ReflectivityAmount
        WriteFloat(payload, 24, 124.25f, bigEndian); // FresnelAmount
        WriteFloat(payload, 32, 132.25f, bigEndian); // FogNear
        WriteFloat(payload, 36, 136.25f, bigEndian); // FogFar
        WriteUInt32(payload, 40, PrefixShallowColor, bigEndian);
        WriteUInt32(payload, 44, PrefixDeepColor, bigEndian);
        WriteUInt32(payload, 48, PrefixReflectionColor, bigEndian);
        WriteFloat(payload, 96, 196.25f, bigEndian); // NoiseScale
        WriteFloat(payload, 100, 100.25f, bigEndian); // Layer 1 WindDir
        WriteFloat(payload, 104, 104.25f, bigEndian); // Layer 2 WindDir
        WriteFloat(payload, 108, 108.25f, bigEndian); // Layer 3 WindDir
        WriteFloat(payload, 112, 112.25f, bigEndian); // Layer 1 WindSpeed
        WriteFloat(payload, 116, 116.50f, bigEndian); // Layer 2 WindSpeed
        WriteFloat(payload, 120, 120.75f, bigEndian); // Layer 3 WindSpeed
        WriteFloat(payload, 124, 124.50f, bigEndian); // DepthFalloffStart
        WriteFloat(payload, 128, 128.50f, bigEndian); // DepthFalloffEnd
        WriteFloat(payload, 132, 0.625f, bigEndian); // AboveWaterFogAmount
        WriteFloat(payload, 136, 136.50f, bigEndian); // NormalsUVScale
        WriteFloat(payload, 140, 0.875f, bigEndian); // UnderWaterFogAmount
        WriteFloat(payload, 144, 144.50f, bigEndian); // UnderWaterFogNear
        WriteFloat(payload, 148, 148.50f, bigEndian); // UnderWaterFogFar
        WriteFloat(payload, 152, 2.75f, bigEndian); // DistortionAmount
        WriteFloat(payload, 156, 156.50f, bigEndian); // Shininess
        WriteFloat(payload, 172, 172.25f, bigEndian); // Layer 1 UVScale
        WriteFloat(payload, 176, 176.25f, bigEndian); // Layer 2 UVScale
        WriteFloat(payload, 180, 180.25f, bigEndian); // Layer 3 UVScale
    }

    /// <summary>
    ///     The appearance of <see cref="WriteClassicVisualPrefix" />'s values, with the noise layers the stored
    ///     form draws with (stored or engine-loaded UV and amplitude scales, as the caller expects).
    /// </summary>
    private static void AssertClassicPrefixAppearance(
        WaterAppearance appearance, WaterNoiseLayer layer1, WaterNoiseLayer layer2, WaterNoiseLayer layer3)
    {
        Assert.Equal((R: (byte)0x11, G: (byte)0x22, B: (byte)0x33), appearance.Shallow);
        Assert.Equal((R: (byte)0x44, G: (byte)0x55, B: (byte)0x66), appearance.Deep);
        Assert.Equal((R: (byte)0x77, G: (byte)0x88, B: (byte)0x99), appearance.Reflection);

        var surface = appearance.Surface;
        Assert.Equal(116.25f, surface.SunPower);
        Assert.Equal(120.25f, surface.ReflectivityAmount);
        Assert.Equal(124.25f, surface.FresnelAmount);
        Assert.Equal(132.25f, surface.FogNear);
        Assert.Equal(136.25f, surface.FogFar);
        Assert.Equal(196.25f, surface.NoiseScale);
        Assert.Equal(124.50f, surface.DepthFalloffStart);
        Assert.Equal(128.50f, surface.DepthFalloffEnd);
        Assert.Equal(0.625f, surface.AboveWaterFogAmount);
        Assert.Equal(136.50f, surface.NormalsUvScale);
        Assert.Equal(0.875f, surface.UnderwaterFogAmount);
        Assert.Equal(144.50f, surface.UnderwaterFogNear);
        Assert.Equal(148.50f, surface.UnderwaterFogFar);
        Assert.Equal(2.75f, surface.RefractionDistortionAmount);
        Assert.Equal(156.50f, surface.Shininess);
        Assert.True(surface.HasAuthoredNoiseLayers);
        Assert.True(surface.HasAuthoredClassicRefractionInputs);
        Assert.Equal(layer1, surface.Layer1);
        Assert.Equal(layer2, surface.Layer2);
        Assert.Equal(layer3, surface.Layer3);
    }

    /// <summary>
    ///     The control: a reader off by any of <see cref="NearMissShifts" /> must not find the pinned colors in
    ///     this payload, so the color assertions can tell the right offsets from the near misses.
    /// </summary>
    private static void AssertShiftedReadsMissTheColors(byte[] payload, bool bigEndian)
    {
        foreach (var shift in NearMissShifts)
        {
            Assert.NotEqual(PrefixShallowColor, ReadUInt32(payload, 40 + shift, bigEndian));
            Assert.NotEqual(PrefixDeepColor, ReadUInt32(payload, 44 + shift, bigEndian));
            Assert.NotEqual(PrefixReflectionColor, ReadUInt32(payload, 48 + shift, bigEndian));
        }
    }

    private static byte[] Damage(ushort value, bool bigEndian)
    {
        var data = new byte[sizeof(ushort)];
        WriteUInt16(data, 0, value, bigEndian);
        return data;
    }

    private static void WriteUInt16(byte[] destination, int offset, ushort value, bool bigEndian)
    {
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(destination.AsSpan(offset, sizeof(ushort)), value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(destination.AsSpan(offset, sizeof(ushort)), value);
        }
    }

    private static uint ReadUInt32(byte[] source, int offset, bool bigEndian)
    {
        return bigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(source.AsSpan(offset, sizeof(uint)))
            : BinaryPrimitives.ReadUInt32LittleEndian(source.AsSpan(offset, sizeof(uint)));
    }

    private static void WriteFloat(byte[] destination, int offset, float value, bool bigEndian)
    {
        if (bigEndian)
        {
            BinaryPrimitives.WriteSingleBigEndian(destination.AsSpan(offset, sizeof(float)), value);
        }
        else
        {
            BinaryPrimitives.WriteSingleLittleEndian(destination.AsSpan(offset, sizeof(float)), value);
        }
    }

    private static void WriteUInt32(byte[] destination, int offset, uint value, bool bigEndian)
    {
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(destination.AsSpan(offset, sizeof(uint)), value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(destination.AsSpan(offset, sizeof(uint)), value);
        }
    }
}