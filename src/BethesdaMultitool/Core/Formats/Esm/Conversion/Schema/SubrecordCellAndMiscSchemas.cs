using F = BethesdaMultitool.Core.Formats.Esm.Conversion.Schema.SubrecordField;

namespace BethesdaMultitool.Core.Formats.Esm.Conversion.Schema;

/// <summary>
///     Cell, land, worldspace, region, weather, water, and misc record schemas.
/// </summary>
internal static class SubrecordCellAndMiscSchemas
{
    /// <summary>
    ///     Register cell, land, worldspace, region, weather, water, and misc record schemas.
    /// </summary>
    internal static void Register(Dictionary<SubrecordSchemaRegistry.SchemaKey, SubrecordSchema> schemas)
    {
        // ========================================================================
        // CELL SCHEMAS
        // ========================================================================

        // XCLL - Cell Lighting (40 bytes) — FO3/FNV and later.
        schemas[new SubrecordSchemaRegistry.SchemaKey("XCLL", null, 40)] = new SubrecordSchema(
            F.UInt32("AmbientColor"), F.UInt32("DirectionalColor"),
            F.UInt32("FogColor"), F.Float("FogNear"), F.Float("FogFar"),
            F.Int32("DirectionalRotationXY"), F.Int32("DirectionalRotationZ"),
            F.Float("DirectionalFade"), F.Float("FogClipDistance"), F.Float("FogPow"))
        {
            Description = "Cell Lighting"
        };

        // XCLL - Skyrim cell lighting (92 bytes). The generated Skyrim/xEdit schema is the
        // 40-byte FO3/FNV prefix followed by wbAmbientColors (six directional RGB colors,
        // specular RGB, and fresnel power), far-fog color/max, light fade distances, and the
        // embedded LTMP inheritance word. Retail Skyrim LE confirms this exact shape on
        // WhiterunDragonsreach (CELL 0x000165A3); its last word is 0x00000006. Keep this
        // length-specific instead of accepting arbitrary long XCLLs: FO4/FO76 append different
        // height-fog fields and must get their own reviewed schemas rather than a truncated parse.
        schemas[new SubrecordSchemaRegistry.SchemaKey("XCLL", null, 92)] = new SubrecordSchema(
            F.UInt32("AmbientColor"), F.UInt32("DirectionalColor"),
            F.UInt32("FogColor"), F.Float("FogNear"), F.Float("FogFar"),
            F.Int32("DirectionalRotationXY"), F.Int32("DirectionalRotationZ"),
            F.Float("DirectionalFade"), F.Float("FogClipDistance"), F.Float("FogPow"),
            F.UInt32("DirectionalAmbientPositiveX"), F.UInt32("DirectionalAmbientNegativeX"),
            F.UInt32("DirectionalAmbientPositiveY"), F.UInt32("DirectionalAmbientNegativeY"),
            F.UInt32("DirectionalAmbientPositiveZ"), F.UInt32("DirectionalAmbientNegativeZ"),
            F.UInt32("DirectionalAmbientSpecular"), F.Float("DirectionalAmbientFresnelPower"),
            F.UInt32("FogColorFar"), F.Float("FogMax"),
            F.Float("LightFadeBegin"), F.Float("LightFadeEnd"), F.UInt32("Inherits"))
        {
            Description = "Cell Lighting (Skyrim, directional ambient and embedded inheritance)"
        };

        // XCLL - Cell Lighting (36 bytes) — TES4. Identical to the 40-byte form MINUS the trailing
        // FogPow float (xEdit's TES4 CELL 'Lighting' ends at Fog Clip Dist; see the generated
        // OblivionSchema field list). Measured on retail masters: Oblivion.esm carries 1,770 XCLL
        // subrecords and EVERY one is 36 bytes, while FalloutNV.esm's 388 are all 40.
        // Without this entry the length-exact parse gate dropped every Oblivion cell's authored
        // lighting, so interiors fell back to neutral engine defaults — the "cave lighting seems too
        // bright" report (user 2026-08-11). Do NOT "fix" that symptom with an ambient scale.
        schemas[new SubrecordSchemaRegistry.SchemaKey("XCLL", null, 36)] = new SubrecordSchema(
            F.UInt32("AmbientColor"), F.UInt32("DirectionalColor"),
            F.UInt32("FogColor"), F.Float("FogNear"), F.Float("FogFar"),
            F.Int32("DirectionalRotationXY"), F.Int32("DirectionalRotationZ"),
            F.Float("DirectionalFade"), F.Float("FogClipDistance"))
        {
            Description = "Cell Lighting (TES4, no FogPow)"
        };

        // XCLC - Cell Grid (12 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("XCLC", null, 12)] = new SubrecordSchema(
            F.Int32("X"),
            F.Int32("Y"),
            F.UInt8("LandFlags"),
            F.Padding(3))
        {
            Description = "Cell Grid"
        };

        // XCLC - Cell Grid (8 bytes): older form without the Land Flags trailing byte.
        // xEdit FNV 'Grid' = S32 X, S32 Y, [U8 Land Flags, Unused(3)] — the trailing 4 bytes are optional.
        schemas[new SubrecordSchemaRegistry.SchemaKey("XCLC", null, 8)] = new SubrecordSchema(
            F.Int32("X"),
            F.Int32("Y"))
        {
            Description = "Cell Grid"
        };

        // XCLR - Cell Regions (array of FormIDs)
        schemas[new SubrecordSchemaRegistry.SchemaKey("XCLR")] = SubrecordSchema.FormIdArray;

        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "CELL", 1)] =
            new SubrecordSchema(F.UInt8("Flags"))
            {
                Description = "Cell flags"
            };

        // ========================================================================
        // LAND SCHEMAS
        // ========================================================================

        // VTXT - Vertex Texture Blend (repeating 8-byte entries)
        schemas[new SubrecordSchemaRegistry.SchemaKey("VTXT", "LAND")] = new SubrecordSchema(
            F.UInt16("Position"),
            F.Bytes("Unused", 2),
            F.Float("Opacity"))
        {
            ExpectedSize = -1,
            Description = "Land Vertex Texture Blend Array"
        };

        // ATXT/BTXT - Texture Alpha (8 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("ATXT", null, 8)] = new SubrecordSchema(
            F.FormId("Texture"),
            F.UInt8("Quadrant"),
            F.UInt8("PlatformFlag"),
            F.UInt16("Layer"))
        {
            Description = "Alpha Texture"
        };
        schemas[new SubrecordSchemaRegistry.SchemaKey("BTXT", null, 8)] = new SubrecordSchema(
            F.FormId("Texture"),
            F.UInt8("Quadrant"),
            F.UInt8("PlatformFlag"),
            F.UInt16("Layer"))
        {
            Description = "Base Texture"
        };

        // VHGT - Height Data (1096 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("VHGT", null, 1096)] = new SubrecordSchema(
            F.Float("HeightOffset"),
            F.Bytes("HeightData", 1089),
            F.Padding(3))
        {
            Description = "Vertex Height Data"
        };

        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "LAND", 4)] = new SubrecordSchema(F.UInt32("Flags"));
        schemas[new SubrecordSchemaRegistry.SchemaKey("HNAM", "LTEX", 3)] = new SubrecordSchema(
            F.UInt8("MaterialType"),
            F.UInt8("Friction"),
            F.UInt8("Restitution"))
        {
            Description = "Landscape texture Havok data"
        };
        schemas[new SubrecordSchemaRegistry.SchemaKey("SNAM", "LTEX", 1)] =
            new SubrecordSchema(F.UInt8("TextureSpecularExponent"))
            {
                Description = "Landscape texture specular exponent"
            };

        // ========================================================================
        // WORLDSPACE SCHEMAS (WRLD)
        // ========================================================================

        schemas[new SubrecordSchemaRegistry.SchemaKey("CNAM", "WRLD", 4)] =
            SubrecordSchema.Simple4Byte("Climate FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM2", "WRLD", 4)] = SubrecordSchema.Simple4Byte("NAM2 FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "WRLD", 1)] =
            new SubrecordSchema(F.UInt8("Flags"))
            {
                Description = "Worldspace flags"
            };

        // DNAM - WRLD (8 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("DNAM", "WRLD", 8)] =
            new SubrecordSchema(F.Float("Value1"), F.Float("Value2"))
            {
                Description = "World Default Land Height/Water Height"
            };

        // MNAM - World Map Data (16 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("MNAM", "WRLD", 16)] = new SubrecordSchema(
            F.Int32("UsableX"),
            F.Int32("UsableY"),
            F.Int16("NWCellX"),
            F.Int16("NWCellY"),
            F.Int16("SECellX"),
            F.Int16("SECellY"))
        {
            Description = "World Map Data"
        };

        // NAM0/NAM9 - Worldspace Bounds (8 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM0", "WRLD", 8)] =
            new SubrecordSchema(F.Float("X"), F.Float("Y"))
            {
                Description = "Worldspace Bounds Min"
            };
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM9", "WRLD", 8)] =
            new SubrecordSchema(F.Float("X"), F.Float("Y"))
            {
                Description = "Worldspace Bounds Max"
            };

        // ONAM - Worldspace persistent cell list (array of FormIDs)
        schemas[new SubrecordSchemaRegistry.SchemaKey("ONAM", "WRLD")] = SubrecordSchema.FormIdArray;

        // OFST - Worldspace offset table (array of uint32)
        schemas[new SubrecordSchemaRegistry.SchemaKey("OFST", "WRLD")] = SubrecordSchema.FormIdArray;

        // ========================================================================
        // REGION SCHEMAS (REGN)
        // ========================================================================

        // RDAT - Region Data Header (8 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("RDAT", null, 8)] = new SubrecordSchema(
            F.UInt32("Type"),
            F.UInt8("Override"),
            F.UInt8("Priority"),
            F.Padding(2))
        {
            Description = "Region Data Header"
        };

        // RDSD - Region Sounds (12 bytes per entry)
        schemas[new SubrecordSchemaRegistry.SchemaKey("RDSD")] = new SubrecordSchema(
            F.FormId("Sound"),
            F.UInt32("Flags"),
            F.UInt32("Chance"))
        {
            ExpectedSize = -1,
            Description = "Region Sounds Array"
        };

        // RDID - Region Imposters (array of FormIDs)
        schemas[new SubrecordSchemaRegistry.SchemaKey("RDID")] = SubrecordSchema.FormIdArray;

        // RDWT - Region Weather Types (12 bytes per entry)
        schemas[new SubrecordSchemaRegistry.SchemaKey("RDWT")] = new SubrecordSchema(
            F.FormId("Weather"),
            F.UInt32("Chance"),
            F.FormId("Global"))
        {
            ExpectedSize = -1,
            Description = "Region Weather Types Array"
        };

        // RPLD - Region Point List Data (array of X,Y float pairs)
        schemas[new SubrecordSchemaRegistry.SchemaKey("RPLD")] = SubrecordSchema.FloatArray;

        // RDOT - Region Objects (52 bytes per entry)
        schemas[new SubrecordSchemaRegistry.SchemaKey("RDOT")] = new SubrecordSchema(
            F.FormId("Object"),
            F.UInt16("ParentIndex"),
            F.Padding(2),
            F.Float("Density"),
            F.UInt8("Clustering"),
            F.UInt8("MinSlope"),
            F.UInt8("MaxSlope"),
            F.UInt8("Flags"),
            F.UInt16("RadiusWrtParent"),
            F.UInt16("Radius"),
            F.Float("MinHeight"),
            F.Float("MaxHeight"),
            F.Float("Sink"),
            F.Float("SinkVariance"),
            F.Float("SizeVariance"),
            F.UInt16("AngleVarianceX"),
            F.UInt16("AngleVarianceY"),
            F.UInt16("AngleVarianceZ"),
            F.Padding(6))
        {
            ExpectedSize = -1,
            Description = "Region Objects Array"
        };

        // ========================================================================
        // WEATHER SCHEMAS (WTHR)
        // ========================================================================

        // FNAM - Weather Fog Distance (24 bytes = 6 floats)
        schemas[new SubrecordSchemaRegistry.SchemaKey("FNAM", "WTHR", 24)] = SubrecordSchema.FloatArray;

        // PNAM - Weather Cloud Colors (96 bytes; shorter color-array versions also occur)
        schemas[new SubrecordSchemaRegistry.SchemaKey("PNAM", "WTHR", 96)] = SubrecordSchema.FormIdArray;
        schemas[new SubrecordSchemaRegistry.SchemaKey("PNAM", "WTHR", 64)] = SubrecordSchema.FormIdArray;

        // NAM0 - Weather Colors (240 bytes; shorter color-array versions also occur)
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM0", "WTHR", 240)] = SubrecordSchema.FormIdArray;
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM0", "WTHR", 160)] = SubrecordSchema.FormIdArray;

        // INAM - Weather Image Spaces (304 bytes = 76 floats)
        schemas[new SubrecordSchemaRegistry.SchemaKey("INAM", "WTHR", 304)] = SubrecordSchema.FloatArray;

        // WLST - Weather Types (12 bytes per entry)
        schemas[new SubrecordSchemaRegistry.SchemaKey("WLST")] = new SubrecordSchema(
            F.FormId("Weather"),
            F.Int32("Chance"),
            F.FormId("Global"))
        {
            ExpectedSize = -1,
            Description = "Weather Types Array"
        };

        // SNAM - WTHR (8 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("SNAM", "WTHR", 8)] =
            new SubrecordSchema(F.FormId("Sound"), F.UInt32("Type"))
            {
                Description = "Weather Sound"
            };

        // IAD - WTHR (4 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("IAD", "WTHR", 4)] =
            SubrecordSchema.Simple4Byte("Image Adapter Float");

        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "WTHR", 15)] = new SubrecordSchema(
            F.UInt8("WindSpeed"),
            F.Padding(2),
            F.UInt8("TransDelta"),
            F.UInt8("SunGlare"),
            F.UInt8("SunDamage"),
            F.UInt8("PrecipitationBeginFadeIn"),
            F.UInt8("PrecipitationEndFadeOut"),
            F.UInt8("ThunderLightningBeginFadeIn"),
            F.UInt8("ThunderLightningEndFadeOut"),
            F.UInt8("ThunderLightningFrequency"),
            F.UInt8("Flags"),
            F.UInt8("LightningColorRed"),
            F.UInt8("LightningColorGreen"),
            F.UInt8("LightningColorBlue"))
        {
            Description = "Weather data"
        };

        // ========================================================================
        // WATER SCHEMAS (WATR)
        // ========================================================================

        // DNAM - WATR (196 bytes). The two simulator starting sizes take the engine's names (Read): the
        // 2010-8-22 FNV MemDebug PDB's WaterShaderData (Core/Formats/Esm/Runtime/pdb_layouts.json) names the
        // float at +72 fRainSize and the one at +92 fDisplacementSize, after fRainForce/Velocity/Falloff/
        // Dampener at +56..+68 and fDisplacementForce/Velocity/Falloff/Dampener at +76..+88: Oblivion's order,
        // a rain block then a displacement block. xEdit (wbDefinitionsFNV/FO3) labels them the other way,
        // 'Displacement Simulator - Starting Size' at +72 and 'Rain Simulator - Starting Size' at +92, and BMT
        // followed xEdit until 2026-10-22. Measured agreement: Oblivion.esm's rain size is 0.01 (16 of 17) and
        // its displacement size 0.05 (17 of 17); FalloutNV.esm's +72 is 0.01 on 52 of 78 and +92 0.05 on 71 of
        // 78. Labels only: every offset and type is unchanged, so the converter and the round trip through
        // SchemaDictionarySerializer are byte-identical.
        schemas[new SubrecordSchemaRegistry.SchemaKey("DNAM", "WATR", 196)] = new SubrecordSchema(
            F.Float("Unknown1"), F.Float("Unknown2"), F.Float("Unknown3"), F.Float("Unknown4"),
            F.Float("SunPower"), F.Float("ReflectivityAmount"), F.Float("FresnelAmount"),
            F.Padding(4),
            F.Float("FogNear"), F.Float("FogFar"),
            F.UInt32("ShallowColor"), F.UInt32("DeepColor"), F.UInt32("ReflectionColor"),
            F.Padding(4),
            F.Float("RainForce"), F.Float("RainVelocity"), F.Float("RainFalloff"), F.Float("RainDampner"),
            F.Float("RainStartingSize"), F.Float("DisplacementForce"), F.Float("DisplacementVelocity"),
            F.Float("DisplacementFalloff"), F.Float("DisplacementDampner"), F.Float("DisplacementStartingSize"),
            F.Float("NoiseScale"), F.Float("NoiseLayer1WindDir"), F.Float("NoiseLayer2WindDir"),
            F.Float("NoiseLayer3WindDir"), F.Float("NoiseLayer1WindSpeed"), F.Float("NoiseLayer2WindSpeed"),
            F.Float("NoiseLayer3WindSpeed"), F.Float("DepthFalloffStart"), F.Float("DepthFalloffEnd"),
            F.Float("AboveWaterFogAmount"), F.Float("NormalsUVScale"), F.Float("UnderWaterFogAmount"),
            F.Float("UnderWaterFogNear"), F.Float("UnderWaterFogFar"), F.Float("DistortionAmount"),
            F.Float("Shininess"), F.Float("ReflectionHDRMult"), F.Float("LightRadius"), F.Float("LightBrightness"),
            F.Float("NoiseLayer1UVScale"), F.Float("NoiseLayer2UVScale"), F.Float("NoiseLayer3UVScale"),
            F.Float("NoiseLayer1AmpScale"), F.Float("NoiseLayer2AmpScale"), F.Float("NoiseLayer3AmpScale"))
        {
            Description = "Water Visual Data"
        };

        // Shared 184-byte water-visual body: the 196-byte DNAM minus the 3 trailing Noise-Layer
        // Amplitude-Scale floats (xEdit marks those wbEmpty in the legacy form). Used by the two
        // PC-side-only variants below (Xbox master is always DATA=2 + DNAM=196 -> conversion no-ops).
        // Its starting sizes carry the engine's names, as the 196-byte schema above explains.
        static SubrecordField[] WaterVisualBody()
        {
            return
            [
                F.Float("Unknown1"), F.Float("Unknown2"), F.Float("Unknown3"), F.Float("Unknown4"),
                F.Float("SunPower"), F.Float("ReflectivityAmount"), F.Float("FresnelAmount"),
                F.Padding(4),
                F.Float("FogNear"), F.Float("FogFar"),
                F.UInt32("ShallowColor"), F.UInt32("DeepColor"), F.UInt32("ReflectionColor"),
                F.Padding(4),
                F.Float("RainForce"), F.Float("RainVelocity"), F.Float("RainFalloff"), F.Float("RainDampner"),
                F.Float("RainStartingSize"), F.Float("DisplacementForce"), F.Float("DisplacementVelocity"),
                F.Float("DisplacementFalloff"), F.Float("DisplacementDampner"), F.Float("DisplacementStartingSize"),
                F.Float("NoiseScale"), F.Float("NoiseLayer1WindDir"), F.Float("NoiseLayer2WindDir"),
                F.Float("NoiseLayer3WindDir"), F.Float("NoiseLayer1WindSpeed"), F.Float("NoiseLayer2WindSpeed"),
                F.Float("NoiseLayer3WindSpeed"), F.Float("DepthFalloffStart"), F.Float("DepthFalloffEnd"),
                F.Float("AboveWaterFogAmount"), F.Float("NormalsUVScale"), F.Float("UnderWaterFogAmount"),
                F.Float("UnderWaterFogNear"), F.Float("UnderWaterFogFar"), F.Float("DistortionAmount"),
                F.Float("Shininess"), F.Float("ReflectionHDRMult"), F.Float("LightRadius"), F.Float("LightBrightness"),
                F.Float("NoiseLayer1UVScale"), F.Float("NoiseLayer2UVScale"), F.Float("NoiseLayer3UVScale")
            ];
        }

        // DNAM - WATR (184 bytes): version without the 3 trailing amplitude-scale floats.
        schemas[new SubrecordSchemaRegistry.SchemaKey("DNAM", "WATR", 184)] = new SubrecordSchema(WaterVisualBody())
        {
            Description = "Water Visual Data (no amplitude scales)"
        };

        // DATA - WATR (186 bytes): legacy visual-data form (xEdit wbRUnion alternative to DNAM) -
        // the 184-byte body plus a trailing U16 'Damage (Old Format)'.
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "WATR", 186)] =
            new SubrecordSchema([.. WaterVisualBody(), F.UInt16("DamageOldFormat")])
            {
                Description = "Water Visual Data (legacy DATA form)"
            };

        // GNAM - WATR Related Waters (12 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("GNAM", "WATR", 12)] = new SubrecordSchema(
            F.FormId("Daytime"),
            F.FormId("Nighttime"),
            F.FormId("Underwater"))
        {
            Description = "Water Related Waters"
        };

        // LNAM - LSCR Location (12 bytes, repeated): Direct (CELL/WRLD), Indirect (WRLD), Grid Y,
        // Grid X per xEdit. Until 2026-09-02 a 12-byte LSCR LNAM fell through to the generic
        // 4-byte "Load Screen FormID" LNAM schema, which happens to be byte-correct on retail
        // (every retail Indirect/grid tail is zero, so a whole-dword swap of two int16s cannot be
        // told from the right one) but is wrong by construction for a nonzero grid pair.
        // Measured three-way 2026-09-02: all LSCR convert byte-identical to PC apart from two
        // records whose LNAM ORDER the Xbox master itself reverses (genuine content, unordered).
        schemas[new SubrecordSchemaRegistry.SchemaKey("LNAM", "LSCR", 12)] = new SubrecordSchema(
            F.FormId("Direct"),
            F.FormId("Indirect"),
            F.Int16("Grid Y"),
            F.Int16("Grid X"))
        {
            Description = "Load Screen Location"
        };

        schemas[new SubrecordSchemaRegistry.SchemaKey("SNAM", "WATR", 4)] = SubrecordSchema.Simple4Byte("Sound FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "WATR", 2)] = new SubrecordSchema(F.UInt16("Damage"))
        {
            Description = "Water Damage"
        };

        // ========================================================================
        // DOBJ DATA (DefaultObjectManager)
        // ========================================================================

        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "DOBJ", 136)] = SubrecordSchema.FormIdArray;

        // ========================================================================
        // LIGHTING TEMPLATE (LGTM)
        // ========================================================================

        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "LGTM", 40)] = new SubrecordSchema(
            F.UInt32("AmbientColor"),
            F.UInt32("DirectionalColor"),
            F.UInt32("FogColor"),
            F.Float("FogNear"),
            F.Float("FogFar"),
            F.Int32("DirectionalRotationXY"),
            F.Int32("DirectionalRotationZ"),
            F.Float("DirectionalFade"),
            F.Float("FogClipDist"),
            F.Float("FogPower"))
        {
            Description = "Lighting Template Data"
        };

        // Skyrim LGTM DATA is also 92 bytes, but unlike CELL XCLL the generated schema leaves the
        // 32 bytes at offset 40 opaque (the template's directional ambient cube is the separate
        // DALC subrecord). Preserve that block byte-for-byte without assigning semantics: retail
        // template 0x0006175D used by Dragonsreach has a nonzero word inside it and confirms the
        // far-fog color starts at offset 72.
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "LGTM", 92)] = new SubrecordSchema(
            F.UInt32("AmbientColor"),
            F.UInt32("DirectionalColor"),
            F.UInt32("FogColor"),
            F.Float("FogNear"),
            F.Float("FogFar"),
            F.Int32("DirectionalRotationXY"),
            F.Int32("DirectionalRotationZ"),
            F.Float("DirectionalFade"),
            F.Float("FogClipDist"),
            F.Float("FogPower"),
            F.Bytes("OpaqueLightingExtension", 32),
            F.UInt32("FogColorFar"),
            F.Float("FogMax"),
            F.Float("LightFadeBegin"),
            F.Float("LightFadeEnd"),
            F.Padding(4))
        {
            Description = "Lighting Template Data (Skyrim)"
        };

        // ========================================================================
        // ENCOUNTER ZONE (ECZN)
        // ========================================================================

        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "ECZN", 8)] = new SubrecordSchema(
            F.FormId("Owner"),
            F.Int8("Rank"),
            F.Int8("MinimumLevel"),
            F.UInt8("Flags"),
            F.Padding(1))
        {
            Description = "Encounter Zone Data"
        };

        // ========================================================================
        // GRASS SCHEMAS (GRAS)
        // ========================================================================

        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "GRAS", 32)] = new SubrecordSchema(
            F.UInt8("Density"),
            F.UInt8("MinSlope"),
            F.UInt8("MaxSlope"),
            F.Padding(1),
            F.UInt16("UnitsFromWaterAmount"),
            F.Padding(2),
            F.UInt32("UnitsFromWaterType"),
            F.Float("PositionRange"),
            F.Float("HeightRange"),
            F.Float("ColorRange"),
            F.Float("WavePeriod"),
            F.UInt8("Flags"),
            F.Padding(3))
        {
            Description = "Grass Data"
        };

        // ========================================================================
        // TREE SCHEMAS
        // ========================================================================

        schemas[new SubrecordSchemaRegistry.SchemaKey("CNAM", "TREE", 32)] = new SubrecordSchema(
            F.Float("LeafCurvature"), F.Float("MinLeafAngle"), F.Float("MaxLeafAngle"),
            F.Float("BranchDimmingValue"), F.Float("LeafDimmingValue"),
            F.Float("ShadowRadius"), F.Float("RockSpeed"),
            F.Float("RustleSpeed"))
        {
            Description = "Tree Data"
        };

        schemas[new SubrecordSchemaRegistry.SchemaKey("BNAM", "TREE", 8)] = new SubrecordSchema(
            F.Float("Width"),
            F.Float("Height"))
        {
            Description = "Billboard Dimensions"
        };

        schemas[new SubrecordSchemaRegistry.SchemaKey("SNAM", "TREE", 4)] = SubrecordSchema.Simple4Byte("Sound FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("SNAM", "TREE")] = new SubrecordSchema(F.UInt32("Seed"))
        {
            ExpectedSize = -1,
            Description = "SpeedTree seed array"
        };

        // ========================================================================
        // STATIC COLLECTION (SCOL)
        // ========================================================================

        schemas[new SubrecordSchemaRegistry.SchemaKey("ONAM", "SCOL", 4)] =
            SubrecordSchema.Simple4Byte("Static Object FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "SCOL")] = SubrecordSchema.FloatArray;

        // ========================================================================
        // LOAD SCREEN TYPE (LSCT)
        // ========================================================================

        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "LSCT", 88)] = new SubrecordSchema(
            F.UInt32("Type"),
            F.UInt32("X"),
            F.UInt32("Y"),
            F.UInt32("Width"),
            F.UInt32("Height"),
            F.Float("Orientation"),
            F.UInt32("Font1"),
            F.Float("FontColor1R"),
            F.Float("FontColor1G"),
            F.Float("FontColor1B"),
            F.UInt32("FontAlignment1"),
            F.UInt32("Unknown1"),
            F.UInt32("Unknown2"),
            F.UInt32("Unknown3"),
            F.UInt32("Unknown4"),
            F.UInt32("Unknown5"),
            F.UInt32("Font2"),
            F.Float("FontColor2R"),
            F.Float("FontColor2G"),
            F.Float("FontColor2B"),
            F.UInt32("Unknown6"),
            F.UInt32("Stats"))
        {
            Description = "Load Screen Type Data"
        };

        // ========================================================================
        // MISC RECORD-SPECIFIC SCHEMAS
        // ========================================================================

        schemas[new SubrecordSchemaRegistry.SchemaKey("OBND", null, 12)] = new SubrecordSchema(
            F.Int16("X1"), F.Int16("Y1"), F.Int16("Z1"),
            F.Int16("X2"), F.Int16("Y2"), F.Int16("Z2"))
        {
            Description = "Object Bounds"
        };

        // DODT - Decal Data (36 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("DODT", null, 36)] = new SubrecordSchema(
            F.Float("MinWidth"), F.Float("MaxWidth"),
            F.Float("MinHeight"), F.Float("MaxHeight"),
            F.Float("Depth"), F.Float("Shininess"), F.Float("ParallaxScale"),
            F.UInt8("Passes"), F.UInt8("Flags"), F.Padding(2),
            F.ColorArgb("Color"))
        {
            Description = "Decal Data"
        };

        // SNDD - Sound Data (36 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("SNDD", "SOUN", 36)] = new SubrecordSchema(
            F.UInt8("MinAttenuationDistance"),
            F.UInt8("MaxAttenuationDistance"),
            F.Int8("FreqAdjustment"),
            F.Padding(1),
            F.UInt32("Flags"),
            F.Int16("StaticAttenuation"),
            F.UInt8("EndTime"),
            F.UInt8("StartTime"),
            F.Int16("Attenuation1"), F.Int16("Attenuation2"), F.Int16("Attenuation3"),
            F.Int16("Attenuation4"), F.Int16("Attenuation5"),
            F.Int16("ReverbAttenuation"),
            F.Int32("Priority"),
            F.Int32("LoopBegin"),
            F.Int32("LoopEnd"))
        {
            Description = "Sound Data"
        };

        // IMGS - HDR/Cinematic/Tint/DoF parameter subrecords. All-float, fixed sizes per
        // fopdoc; the DNAM is variable-length (DoF data, typically 24-48 bytes).
        schemas[new SubrecordSchemaRegistry.SchemaKey("HNAM", "IMGS", 36)] = new SubrecordSchema(
            F.Float("EyeAdaptSpeed"), F.Float("BlurRadius"), F.Float("BlurPasses"),
            F.Float("EmissiveMult"), F.Float("TargetLum"), F.Float("UpperLumClamp"),
            F.Float("BrightScale"), F.Float("BrightClamp"), F.Float("LumRampNoTex"))
        {
            Description = "Image Space HDR"
        };

        schemas[new SubrecordSchemaRegistry.SchemaKey("CNAM", "IMGS", 12)] = new SubrecordSchema(
            F.Float("Saturation"), F.Float("Brightness"), F.Float("Contrast"))
        {
            Description = "Image Space Cinematic"
        };

        schemas[new SubrecordSchemaRegistry.SchemaKey("TNAM", "IMGS", 16)] = new SubrecordSchema(
            F.Float("Amount"), F.Float("Red"), F.Float("Green"), F.Float("Blue"))
        {
            Description = "Image Space Tint"
        };

        // DNAM - IMGS (variable float array, DoF parameters)
        schemas[new SubrecordSchemaRegistry.SchemaKey("DNAM", "IMGS")] = SubrecordSchema.FloatArray;

        // DNAM - PWAT (8 bytes). Per xEdit wbRecord(PWAT) this is the reflection/refraction
        // flag word FOLLOWED BY the WATR FormID, not the two floats declared here before.
        // (An intermediate revision had these two the other way round and wrongly cited xEdit
        // for it; retail confirms flags first — bytes 4..7 resolve to a WATR in 29/29.)
        // Byte-neutral for the endian swap either way — all field kinds here are a 4-byte
        // swap — but the field names surfaced by semdiff and report validate were wrong.
        schemas[new SubrecordSchemaRegistry.SchemaKey("DNAM", "PWAT", 8)] =
            new SubrecordSchema(F.UInt32("Flags"), F.FormId("Water"))
            {
                Description = "Placeable Water Data"
            };

        schemas[new SubrecordSchemaRegistry.SchemaKey("DNAM", "VTYP", 1)] =
            new SubrecordSchema(F.UInt8("Flags"))
            {
                Description = "Voice type flags"
            };

        // DATA - ANIO (4 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "ANIO", 4)] = new SubrecordSchema(F.FormId("Animation"))
        {
            Description = "Animation FormID"
        };

        // DATA - GMST (4 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "GMST", 4)] = SubrecordSchema.Simple4Byte();
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "GMST")] = SubrecordSchema.ByteArray;

        // DATA - CDCK (4 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "CDCK", 4)] = new SubrecordSchema(F.UInt32("Count"))
        {
            Description = "Caravan Deck Count"
        };

        // DATA - CCRD (4 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "CCRD", 4)] = new SubrecordSchema(F.UInt32("Value"))
        {
            Description = "Caravan Card Value"
        };

        // DATA - REPU (4 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "REPU", 4)] = new SubrecordSchema(F.Float("Value"))
        {
            Description = "Reputation Value"
        };

        // DATA - REPU (8 bytes = 2 floats)
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "REPU", 8)] = new SubrecordSchema(
            F.Float("PositiveValue"), F.Float("NegativeValue"))
        {
            Description = "Reputation Data"
        };

        // DATA - CMNY (4 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "CMNY", 4)] =
            new SubrecordSchema(F.UInt32("AbsoluteValue"))
            {
                Description = "Caravan Money Value"
            };

        // DATA - CSNO (56 bytes)
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "CSNO", 56)] = new SubrecordSchema(
            F.Float("DecksPercentBeforeShuffle"),
            F.Float("BlackJackPayoutRatio"),
            F.UInt32("SlotReelStop1"),
            F.UInt32("SlotReelStop2"),
            F.UInt32("SlotReelStop3"),
            F.UInt32("SlotReelStop4"),
            F.UInt32("SlotReelStop5"),
            F.UInt32("SlotReelStop6"),
            F.UInt32("SlotReelStopW"),
            F.UInt32("NumberOfDecks"),
            F.UInt32("MaxWinnings"),
            F.FormId("Currency"),
            F.FormId("CasinoWinningsQuest"),
            F.UInt32("Flags"))
        {
            Description = "Casino Data"
        };

        // Survival mode stage data (DEHY, HUNG, RADS, SLPD)
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "DEHY", 8)] = new SubrecordSchema(
            F.UInt32("TriggerThreshold"),
            F.FormId("ActorEffect"))
        {
            Description = "Dehydration Stage Data"
        };

        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "HUNG", 8)] = new SubrecordSchema(
            F.UInt32("TriggerThreshold"),
            F.FormId("ActorEffect"))
        {
            Description = "Hunger Stage Data"
        };

        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "RADS", 8)] = new SubrecordSchema(
            F.UInt32("TriggerThreshold"),
            F.FormId("ActorEffect"))
        {
            Description = "Radiation Stage Data"
        };

        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "SLPD", 8)] = new SubrecordSchema(
            F.UInt32("TriggerThreshold"),
            F.FormId("ActorEffect"))
        {
            Description = "Sleep Deprivation Stage Data"
        };

        // DATA - HAIR/HDPT/EYES/MSTT (1 byte flags)
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "HAIR", 1)] =
            new SubrecordSchema(F.UInt8("Flags"))
            {
                Description = "Hair flags"
            };
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "HDPT", 1)] =
            new SubrecordSchema(F.UInt8("Playable"))
            {
                Description = "Head part playable flag"
            };
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "EYES", 1)] =
            new SubrecordSchema(F.UInt8("Flags"))
            {
                Description = "Eye flags"
            };
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "MSTT", 1)] =
            new SubrecordSchema(F.UInt8("OnLocalMap"))
            {
                Description = "Moveable static local map flag"
            };

        // MSET (Media Set) schemas
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM1", "MSET", 4)] =
            SubrecordSchema.Simple4Byte("Music Track FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM8", "MSET", 4)] =
            SubrecordSchema.Simple4Byte("Music Track FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM9", "MSET", 4)] =
            SubrecordSchema.Simple4Byte("Music Track FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM0", "MSET", 4)] =
            SubrecordSchema.Simple4Byte("Music Track FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("ANAM", "MSET", 4)] = SubrecordSchema.Simple4Byte("MSET FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("BNAM", "MSET", 4)] = SubrecordSchema.Simple4Byte("MSET FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("CNAM", "MSET", 4)] = SubrecordSchema.Simple4Byte("MSET FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("JNAM", "MSET", 4)] = SubrecordSchema.Simple4Byte("MSET FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("KNAM", "MSET", 4)] = SubrecordSchema.Simple4Byte("MSET FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("LNAM", "MSET", 4)] = SubrecordSchema.Simple4Byte("MSET FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("MNAM", "MSET", 4)] = SubrecordSchema.Simple4Byte("MSET FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("NNAM", "MSET", 4)] = SubrecordSchema.Simple4Byte("MSET FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("ONAM", "MSET", 4)] = SubrecordSchema.Simple4Byte("MSET FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("DNAM", "MSET", 4)] = SubrecordSchema.Simple4Byte("MSET FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("ENAM", "MSET", 4)] = SubrecordSchema.Simple4Byte("MSET FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("FNAM", "MSET", 4)] = SubrecordSchema.Simple4Byte("MSET FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("GNAM", "MSET", 4)] = SubrecordSchema.Simple4Byte("MSET FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("DATA", "MSET", 0)] = SubrecordSchema.Empty;

        // ALOC (Media Location Controller) schemas
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM1", "ALOC", 4)] =
            SubrecordSchema.Simple4Byte("Location Controller FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM2", "ALOC", 4)] =
            SubrecordSchema.Simple4Byte("Location Controller FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM3", "ALOC", 4)] =
            SubrecordSchema.Simple4Byte("Location Controller FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM4", "ALOC", 4)] =
            SubrecordSchema.Simple4Byte("Location Controller FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM5", "ALOC", 4)] =
            SubrecordSchema.Simple4Byte("Location Controller FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM6", "ALOC", 4)] =
            SubrecordSchema.Simple4Byte("Location Controller FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("NAM7", "ALOC", 4)] =
            SubrecordSchema.Simple4Byte("Location Controller FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("GNAM", "ALOC", 4)] =
            SubrecordSchema.Simple4Byte("Location Controller FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("LNAM", "ALOC", 4)] =
            SubrecordSchema.Simple4Byte("Location Controller FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("HNAM", "ALOC", 4)] =
            new SubrecordSchema(F.FormId("Location Controller FormID"));
        schemas[new SubrecordSchemaRegistry.SchemaKey("ZNAM", "ALOC", 4)] =
            new SubrecordSchema(F.FormId("Location Controller FormID"));
        schemas[new SubrecordSchemaRegistry.SchemaKey("XNAM", "ALOC", 4)] =
            new SubrecordSchema(F.FormId("Location Controller FormID"));
        schemas[new SubrecordSchemaRegistry.SchemaKey("YNAM", "ALOC", 4)] =
            new SubrecordSchema(F.FormId("Location Controller FormID"));
        schemas[new SubrecordSchemaRegistry.SchemaKey("RNAM", "ALOC", 4)] =
            new SubrecordSchema(F.FormId("Location Controller FormID"));
        schemas[new SubrecordSchemaRegistry.SchemaKey("FNAM", "ALOC", 4)] =
            SubrecordSchema.Simple4Byte("Location Controller Flags");

        // Other misc schemas
        schemas[new SubrecordSchemaRegistry.SchemaKey("SNAM", "ACTI", 4)] = SubrecordSchema.Simple4Byte("Sound FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("SNAM", "ASPC", 4)] = SubrecordSchema.Simple4Byte("Sound FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("SNAM", "TACT", 4)] = SubrecordSchema.Simple4Byte("Sound FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("SNAM", "DOOR", 4)] = SubrecordSchema.Simple4Byte("Sound FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("SNAM", "MSTT", 4)] = SubrecordSchema.Simple4Byte("Sound FormID");

        // FLOR (Flora) — harvestable plants. SCRI is registered globally; PFIG/PFPC/SNAM
        // are FLOR-specific. PFPC encodes per-season harvest chance as a 4-byte struct
        // (spring/summer/fall/winter, each 0-100); preserve as a raw byte array since we
        // don't currently semantically diff it.
        schemas[new SubrecordSchemaRegistry.SchemaKey("PFIG", "FLOR", 4)] =
            SubrecordSchema.Simple4Byte("Ingredient FormID");
        schemas[new SubrecordSchemaRegistry.SchemaKey("PFPC", "FLOR", 4)] = SubrecordSchema.ByteArray;
        schemas[new SubrecordSchemaRegistry.SchemaKey("SNAM", "FLOR", 4)] =
            SubrecordSchema.Simple4Byte("Sound FormID");
    }
}
