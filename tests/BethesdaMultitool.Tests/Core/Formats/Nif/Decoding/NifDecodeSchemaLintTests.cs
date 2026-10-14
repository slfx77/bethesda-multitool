using BethesdaMultitool.Core.Formats.Nif.Conditions;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;

/// <summary>
///     Schema lint for the cut-1a typed block types (the Typed rows of the plan's mapping table), since cut-2 package K6
///     for the types K6 types at the Fallout 4 key, since cut-2 package K7 for the types K7 types at the Fallout 76
///     key, since cut-2 package K8 for the 50 Morrowind types at NetImmerse 4.0.0.2, since cut-2 package K9 for each
///     Gamebryo 10.x key's bound at that key and since cut-2 package K10 for the types K10 reads at the three Starfield
///     keys: at 20.2.0.7, user 11 and every cut-1a BS version (BS 130 at user 12 for K6, BS 155 for K7; 4.0.0.2, user
///     0, BS 0 for K8; the ten 10.x keys for K9; user 12, BS 172, 173 and 175 for K10), every <c>cond</c>,
///     <c>vercond</c>, <c>length</c>, <c>width</c> and <c>arg</c> reachable from those types compiles strictly and
///     names only fields an enclosing definition declares; every <c>#ARG#</c> has an argument passed to it; every
///     vercond <c>#MACRO#</c> is known to <see cref="NifVersionExpr" />; every type resolves; every Ref/Ptr template is
///     a block type. The walk here is independent of the decoder's: it visits every branch without evaluating
///     conditions.
/// </summary>
public class NifDecodeSchemaLintTests
{
    private static readonly string[] CutOneATypedBlocks =
    [
        // Nodes and layers.
        "NiNode", "BSFadeNode", "BSValueNode", "BSOrderedNode", "BSMultiBoundNode", "BSBlastNode", "BSDamageStage",
        "BSDebrisNode", "BSRangeNode", "BSMasterParticleSystem", "NiBillboardNode", "NiSwitchNode", "NiLODNode",
        "NiRangeLODData", "NiScreenLODData", "NiDefaultAVObjectPalette",

        // Geometry and morphs.
        "NiTriShape", "NiTriStrips", "BSSegmentedTriShape", "NiTriShapeData", "NiTriStripsData",
        "BSPackedAdditionalGeometryData", "NiMorphData",

        // Skin.
        "NiSkinInstance", "BSDismemberSkinInstance", "NiSkinData", "NiSkinPartition",

        // Materials, properties and textures.
        "NiAlphaProperty", "NiStencilProperty", "NiZBufferProperty", "NiVertexColorProperty", "NiMaterialProperty",
        "BSShaderPPLightingProperty", "Lighting30ShaderProperty", "BSShaderNoLightingProperty", "SkyShaderProperty",
        "TileShaderProperty", "TallGrassShaderProperty", "BSShaderTextureSet", "NiTexturingProperty", "NiSourceTexture"
    ];

    /// <summary>
    ///     The block types cut-2 package K6 types at the Fallout 4 key (20.2.0.7, user 12, BS 130): the node types its
    ///     archives place, the three vertex-data shapes, the BSSkin pair and the shader, alpha and texture-set blocks.
    /// </summary>
    private static readonly string[] Fallout4TypedBlocks =
    [
        "NiNode", "BSFadeNode", "BSLeafAnimNode", "BSMultiBoundNode", "BSOrderedNode", "BSValueNode", "NiSwitchNode",
        "NiBillboardNode", "BSTriShape", "BSSubIndexTriShape", "BSMeshLODTriShape", "BSSkin::Instance",
        "BSSkin::BoneData", "BSLightingShaderProperty", "BSEffectShaderProperty", "NiAlphaProperty", "BSShaderTextureSet"
    ];

    /// <summary>
    ///     The block types cut-2 package K7 types at the Fallout 76 key (20.2.0.7, user 12, BS 155): the node types its
    ///     archives place (BSDistantObjectInstancedNode among them), the two vertex-data shapes, the BSSkin pair and the
    ///     shader, alpha and texture-set blocks.
    /// </summary>
    private static readonly string[] Fallout76TypedBlocks =
    [
        "NiNode", "BSFadeNode", "BSLeafAnimNode", "BSMultiBoundNode", "BSOrderedNode", "BSValueNode", "NiSwitchNode",
        "NiBillboardNode", "BSDistantObjectInstancedNode", "BSTriShape", "BSSubIndexTriShape", "BSSkin::Instance",
        "BSSkin::BoneData", "BSLightingShaderProperty", "BSEffectShaderProperty", "NiAlphaProperty", "BSShaderTextureSet"
    ];

    /// <summary>
    ///     The block types cut-2 package K10 reads at the Starfield keys (20.2.0.7, user 12, BS 172, 173 and 175): the
    ///     node types its archives place (BSFaceGenNiNode and BSWeakReferenceNode among them), BSGeometry, and the
    ///     BSSkin pair, shaders and alpha property it keeps native.
    /// </summary>
    private static readonly string[] StarfieldBlocks =
    [
        "NiNode", "BSFaceGenNiNode", "BSWeakReferenceNode", "BSValueNode", "BSOrderedNode", "BSBlastNode", "NiSwitchNode",
        "NiBillboardNode", "BSGeometry", "BSSkin::Instance", "BSSkin::BoneData", "BSLightingShaderProperty",
        "BSEffectShaderProperty", "NiAlphaProperty"
    ];

    /// <summary>The NetImmerse 4.0.0.2 key (Morrowind) cut-2 package K8 reads.</summary>
    private static readonly NifVersionContext Morrowind = new() { Version = 0x04000002, UserVersion = 0, BsVersion = 0 };

    /// <summary>The non-macro tokens a vercond may use (variables and operators), written out independently.</summary>
    private static readonly HashSet<string> VersionTokens = new(StringComparer.Ordinal)
    {
        "#VER#", "#BSVER#", "#USER#", "#AND#", "#OR#", "#NOT#", "#GT#", "#GTE#", "#LT#", "#LTE#", "#EQ#", "#NEQ#"
    };

    [Fact]
    public void EveryReachableExpressionCompilesStrictlyAndNamesOnlyDeclaredFields()
    {
        var problems = Lint(NifSchema.LoadEmbedded(), CutOneATypedBlocks, out var checkedExpressions);

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));

        // The walk must actually reach the expressions that matter, or an empty problem list proves nothing.
        Assert.Contains("NiTriShapeData.UV Sets length", checkedExpressions);
        Assert.Contains("NiTriShapeData.Tangents cond", checkedExpressions);
        Assert.Contains("NiMaterialProperty.Emissive Mult vercond", checkedExpressions);
        Assert.Contains("NiSkinData.Bone List<BoneData>.Vertex Weights cond", checkedExpressions);
        Assert.Contains(
            "BSPackedAdditionalGeometryData.Blocks<NiAGDDataBlocks>.Data Block<NiAGDDataBlock>.Shader Index cond",
            checkedExpressions);
        Assert.Contains("NiTriStripsData.Points width", checkedExpressions);
    }

    /// <summary>
    ///     Cut-2 package K6: at the Fallout 4 key every expression reachable from the types K6 types compiles strictly and
    ///     names only declared fields, given the two decoder rules K6 adds: an abstract field is not stored, and
    ///     '#FLT_MAX#' and '#FLT_INF#' compare a float field. Control: walked as if abstract fields were stored, the walk
    ///     reaches the shaders' 'Material' fields, which no block stores, so the abstract rule decides what is walked
    ///     (since cut-2 package K7 their cond '$Name' compiles, as the presence of the Name string, so the control is the
    ///     reach, no longer a compile problem).
    /// </summary>
    [Fact]
    public void Fallout4TypedExpressionsCompileStrictly()
    {
        var fallout4 = new NifVersionContext { Version = 0x14020007, UserVersion = 12, BsVersion = 130 };
        var problems = Lint(NifSchema.LoadEmbedded(), Fallout4TypedBlocks, [fallout4], true, out var checkedExpressions);

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        Assert.Contains("BSTriShape.Vertex Data arg", checkedExpressions);
        Assert.Contains("BSTriShape.Vertex Data<BSVertexData>.Vertex cond", checkedExpressions);
        Assert.Contains("BSLightingShaderProperty.Backlight Power cond", checkedExpressions);
        Assert.Contains("BSSubIndexTriShape.Segment Data cond", checkedExpressions);
        Assert.Contains("BSSkin::BoneData.Bone List length", checkedExpressions);
        Assert.DoesNotContain("BSLightingShaderProperty.Material cond", checkedExpressions);

        Lint(NifSchema.LoadEmbedded(), Fallout4TypedBlocks, [fallout4], false, out var storedAbstract);
        Assert.Contains("BSLightingShaderProperty.Material cond", storedAbstract);
        Assert.Contains("BSEffectShaderProperty.Material cond", storedAbstract);
    }

    /// <summary>
    ///     Cut-2 package K7: at the Fallout 76 key every expression reachable from the types K7 types compiles strictly and
    ///     names only declared fields, given the decoder rule K7 adds: '$Name' is the presence of the Name string, the
    ///     shaders' 'Shader Property Data' cond '!$Name' (it names the declared field Name). The walk reaches the BS 155
    ///     Bounding Box, the shader data structs, their flag lists and their shader-type fields.
    /// </summary>
    [Fact]
    public void Fallout76TypedExpressionsCompileStrictly()
    {
        var fallout76 = new NifVersionContext { Version = 0x14020007, UserVersion = 12, BsVersion = 155 };
        var problems = Lint(NifSchema.LoadEmbedded(), Fallout76TypedBlocks, [fallout76], true, out var checkedExpressions);

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        Assert.Contains("BSTriShape.Bounding Box vercond", checkedExpressions);
        Assert.Contains("BSTriShape.Vertex Data<BSVertexData>.Vertex cond", checkedExpressions);
        Assert.Contains("BSLightingShaderProperty.Shader Property Data cond", checkedExpressions);
        Assert.Contains("BSLightingShaderProperty.Shader Property Data<BSLightingShaderPropertyDataGTEFO76>.SF1 length",
            checkedExpressions);
        Assert.Contains(
            "BSLightingShaderProperty.Shader Property Data<BSLightingShaderPropertyDataGTEFO76>.Hair Tint Color cond",
            checkedExpressions);
        Assert.Contains("BSEffectShaderProperty.Shader Property Data cond", checkedExpressions);
        Assert.Contains("BSSkin::BoneData.Bone List length", checkedExpressions);
    }

    /// <summary>
    ///     Cut-2 package K8: at the Morrowind key (4.0.0.2, user 0, BS 0) every expression reachable from the 50 block types
    ///     its archives use (<see cref="NifModelProbe.MorrowindBlockTypes" />) compiles strictly and names only declared
    ///     fields. The walk reaches the fields only 4.0.0.2 stores: the NiSourceTexture pixel data behind 'Use External == 0
    ///     #AND# Use Internal == 1', the NiKeyframeData quaternion keys and the keyed NiMorphData morphs (an independent
    ///     Python mirror of this walk: TestOutput/cut2-k8-morrowind-reader-20261013/receipts/k8-lint-reach.json, 62
    ///     expressions, 25 of them outside the earlier passes). Control: the same 50 types walked at 20.2.0.7, user 11, BS 34
    ///     do not reach the conditions only 4.0.0.2 stores (Has Bounding Volume's, Use Internal's and the morph keys'
    ///     argument), so the version context decides what is walked.
    /// </summary>
    [Fact]
    public void MorrowindTypedExpressionsCompileStrictly()
    {
        Assert.Equal(50, NifModelProbe.MorrowindBlockTypes.Count);
        var problems = Lint(NifSchema.LoadEmbedded(), NifModelProbe.MorrowindBlockTypes, [Morrowind], true,
            out var checkedExpressions);

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
        Assert.Contains("NiSourceTexture.Pixel Data cond", checkedExpressions);
        Assert.Contains("NiSourceTexture.Use Internal cond", checkedExpressions);
        Assert.Contains("NiNode.Bounding Volume cond", checkedExpressions);
        Assert.Contains("NiMorphData.Morphs<Morph>.Keys arg", checkedExpressions);
        Assert.Contains("NiKeyframeData.Quaternion Keys arg", checkedExpressions);
        Assert.Contains("NiKeyframeData.Quaternion Keys<QuatKey>.Value cond", checkedExpressions);
        Assert.Contains("NiMorphData.Morphs<Morph>.Vectors length", checkedExpressions);
        Assert.Contains("NiTriShapeData.UV Sets length", checkedExpressions);

        var later = new NifVersionContext { Version = 0x14020007, UserVersion = 11, BsVersion = 34 };
        Lint(NifSchema.LoadEmbedded(), NifModelProbe.MorrowindBlockTypes, [later], true, out var laterExpressions);
        Assert.DoesNotContain("NiSourceTexture.Use Internal cond", laterExpressions);
        Assert.DoesNotContain("NiNode.Bounding Volume cond", laterExpressions);
        Assert.DoesNotContain("NiMorphData.Morphs<Morph>.Keys arg", laterExpressions);
        Assert.Contains("NiTriShapeData.UV Sets length", laterExpressions);
    }

    /// <summary>
    ///     Cut-2 package K9: at each of the ten Gamebryo 10.x keys every expression reachable from that key's bound
    ///     (<see cref="NifModelLegacyGraphScope.Types" />) compiles strictly and names only declared fields (an independent
    ///     Python mirror of this walk: TestOutput/cut2-k9-oblivion-10x-reader-20261013/receipts/k9-lint-reach.json, 98
    ///     expressions over the ten keys, 0 problems; outside the earlier passes and the K3 bounds only the 10.0.1.2
    ///     SkinPartition strip conditions and the NiSourceTexture pixel-data condition K8 also reaches). The version decides
    ///     the walk, each key the other's control: 10.0.1.0 reaches 'Use Internal' (until 10.0.1.3) and not the conditions
    ///     on the strip Points and the triangle list (since 10.0.1.3); 10.1.0.106 the reverse; and the bound decides it too:
    ///     10.0.1.2 at BS 3 holds NiSkinPartition and reaches the SkinPartition strip conditions, 10.0.1.0 does not.
    /// </summary>
    [Fact]
    public void OblivionTenTypedExpressionsCompileStrictly()
    {
        var schema = NifSchema.LoadEmbedded();
        var reached = new Dictionary<(uint, uint, uint), HashSet<string>>();
        Assert.Equal(10, NifModelProbe.OblivionTenKeys.Count);
        foreach (var (version, user, bs) in NifModelProbe.OblivionTenKeys)
        {
            var types = NifModelLegacyGraphScope.Types(version, user, bs);
            Assert.NotEmpty(types);
            var context = new NifVersionContext { Version = version, UserVersion = user, BsVersion = (int)bs };
            var problems = Lint(schema, types, [context], true, out var expressions);
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
            reached[(version, user, bs)] = expressions;
        }

        var first = reached[(0x0A000100, 0, 0)];
        var skinned = reached[(0x0A000102, 0, 3)];
        var later = reached[(0x0A01006A, 10, 5)];
        Assert.Contains("NiSourceTexture.Use Internal cond", first);
        Assert.DoesNotContain("NiSourceTexture.Use Internal cond", later);
        Assert.Contains("NiTriStripsData.Points length", first);
        Assert.DoesNotContain("NiTriStripsData.Points cond", first);
        Assert.Contains("NiTriStripsData.Points cond", later);
        Assert.Contains("NiTriShapeData.Triangles cond", later);
        Assert.DoesNotContain("NiTriShapeData.Triangles cond", first);
        Assert.Contains("NiSkinPartition.Partitions<SkinPartition>.Strips cond", skinned);
        Assert.Contains("NiSkinPartition.Partitions<SkinPartition>.Triangles cond", skinned);
        Assert.DoesNotContain("NiSkinPartition.Partitions<SkinPartition>.Strips cond", first);
    }

    /// <summary>
    ///     Cut-2 package K10: at each Starfield key every expression reachable from the types K10 reads compiles
    ///     strictly and names only declared fields (an independent Python mirror of this walk:
    ///     TestOutput/cut2-k10-starfield-nif-reader-20261013/receipts/k10-lint-reach.json, 217, 217 and 218 expressions
    ///     at BS 172, 173 and 175, none using an operator outside the strict grammar). The walk reaches BSGeometry's
    ///     Meshes argument (NiAVObject Flags), the BSMeshArray argument (Flags bit 512) and condition, the Mesh Path
    ///     condition, the inline BSMeshData's triangle length (#DIV#) and cull-data argument, the shaders' '!$Name'
    ///     data condition and the BSWeakReference Form ID vercond. The version decides the walk: BS 175 reaches the
    ///     BSWeakReferenceNode unknown structs' condition, BS 173 does not.
    /// </summary>
    [Fact]
    public void StarfieldExpressionsCompileStrictly()
    {
        var schema = NifSchema.LoadEmbedded();
        var reached = new Dictionary<uint, HashSet<string>>();
        foreach (var bs in NifModelProbe.StarfieldBsVersions)
        {
            var context = new NifVersionContext { Version = 0x14020007, UserVersion = 12, BsVersion = (int)bs };
            var problems = Lint(schema, StarfieldBlocks, [context], true, out var expressions);
            Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
            reached[bs] = expressions;
        }

        var stf = reached[173];
        Assert.Contains("BSGeometry.Meshes arg", stf);
        Assert.Contains("BSGeometry.Meshes<BSMeshArray>.Mesh arg", stf);
        Assert.Contains("BSGeometry.Meshes<BSMeshArray>.Mesh cond", stf);
        Assert.Contains("BSGeometry.Meshes<BSMeshArray>.Mesh<BSMesh>.Mesh Path cond", stf);
        Assert.Contains("BSGeometry.Meshes<BSMeshArray>.Mesh<BSMesh>.Mesh Data<BSMeshData>.Triangles length", stf);
        Assert.Contains("BSGeometry.Meshes<BSMeshArray>.Mesh<BSMesh>.Mesh Data<BSMeshData>.Cull Data arg", stf);
        Assert.Contains("BSLightingShaderProperty.Shader Property Data cond", stf);
        Assert.Contains("BSWeakReferenceNode.Ref<BSWeakReference>.Form ID vercond", stf);
        Assert.Contains("BSSkin::BoneData.Bone List length", stf);
        Assert.Contains("BSWeakReferenceNode.Num Unknown Structs vercond", stf);
        Assert.DoesNotContain("BSWeakReferenceNode.Num Unknown Structs cond", stf);
        Assert.Contains("BSWeakReferenceNode.Num Unknown Structs cond", reached[175]);
    }

    /// <summary>Control: the lint reports each kind of defect in a deliberately broken definition.</summary>
    [Fact]
    public void Lint_ReportsEachKindOfDefect()
    {
        const string xml = """
            <niftoolsxml version="0.10.0.0">
              <basic name="uint" integral="true" size="4" />
              <basic name="Ref" integral="true" generic="true" size="4" />
              <niobject name="NiObject" abstract="true" />
              <niobject name="LintBad" inherit="NiObject">
                <field name="Count" type="uint" />
                <field name="Unsupported" type="uint" length="Count #MUL# 2" />
                <field name="Undeclared" type="uint" cond="Missing Field" />
                <field name="Macro" type="uint" vercond="#NOT_A_MACRO#" />
                <field name="Argument" type="uint" length="#ARG#" />
                <field name="Unknown" type="NoSuchType" />
                <field name="Link" type="Ref" template="NoSuchBlock" />
                <field name="Bound" type="uint" since="twenty" />
              </niobject>
            </niftoolsxml>
            """;
        var schema = NifDecodingTestSupport.SchemaFromXml(xml);

        var problems = Lint(schema, ["LintBad"], out _);

        foreach (var field in new[] { "Unsupported", "Undeclared", "Macro", "Argument", "Unknown", "Link", "Bound" })
        {
            Assert.Contains(problems, p => p.Contains($"LintBad.{field}", StringComparison.Ordinal));
        }

        Assert.DoesNotContain(problems, p => p.Contains("LintBad.Count", StringComparison.Ordinal));
    }

    private static List<string> Lint(NifSchema schema, IEnumerable<string> blockTypes, out HashSet<string> checkedAt)
    {
        var cutOneA = NifTestFileBuilder.CutOneABsVersions
            .Select(bs => new NifVersionContext { Version = 0x14020007, UserVersion = 11, BsVersion = (int)bs })
            .ToArray();
        return Lint(schema, blockTypes, cutOneA, true, out checkedAt);
    }

    /// <summary>
    ///     The lint at the given versions; <paramref name="skipAbstract" /> false walks abstract fields as if stored (the
    ///     cut-2 package K6 control).
    /// </summary>
    private static List<string> Lint(NifSchema schema, IEnumerable<string> blockTypes,
        IReadOnlyList<NifVersionContext> versions, bool skipAbstract, out HashSet<string> checkedAt)
    {
        var problems = new HashSet<string>(StringComparer.Ordinal);
        checkedAt = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in blockTypes)
        {
            var definition = schema.GetObject(type);
            if (definition is null || definition.IsAbstract)
            {
                problems.Add($"{type}: not a concrete block type in nif.xml");
                continue;
            }

            foreach (var version in versions)
            {
                var walk = new LintWalk(schema, type, version, problems, checkedAt, skipAbstract);
                walk.Fields(definition.AllFields, [Names(definition.AllFields)], false, null, type);
            }
        }

        return [.. problems.Order(StringComparer.Ordinal)];
    }

    private static HashSet<string> Names(IEnumerable<NifFieldDef> fields)
    {
        return fields.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>One block type at one version: visits every reachable field and struct.</summary>
    private sealed class LintWalk(
        NifSchema schema,
        string blockType,
        NifVersionContext version,
        HashSet<string> problems,
        HashSet<string> checkedAt,
        bool skipAbstract)
    {
        private readonly HashSet<string> _visited = new(StringComparer.Ordinal);

        public void Fields(
            IReadOnlyList<NifFieldDef> fields,
            IReadOnlyList<HashSet<string>> declared,
            bool hasArgument,
            string? template,
            string where)
        {
            foreach (var field in fields)
            {
                var at = $"{where}.{field.Name}";
                if (!IsReachable(field, at))
                {
                    continue;
                }

                Expression(field.Condition, NifStrictExpressionKind.Condition, "cond", declared, hasArgument, at);
                Expression(field.Length, NifStrictExpressionKind.Value, "length", declared, hasArgument, at);
                Expression(field.Width, NifStrictExpressionKind.Value, "width", declared, hasArgument, at);
                Expression(field.Arg, NifStrictExpressionKind.Value, "arg", declared, hasArgument, at);

                var fieldTemplate = field.Template == "#T#" ? template : field.Template;
                if (field.Template == "#T#" && template is null)
                {
                    problems.Add($"{at}: forwards #T# but no template reaches it");
                }

                var typeName = field.Type == "#T#" ? template : field.Type;
                if (typeName is null)
                {
                    problems.Add($"{at}: type #T# but no template reaches it");
                    continue;
                }

                Type(typeName, fieldTemplate, field.Arg is not null, declared, at);
            }
        }

        private void Type(
            string typeName,
            string? fieldTemplate,
            bool passesArgument,
            IReadOnlyList<HashSet<string>> declared,
            string at)
        {
            if (schema.BasicTypes.TryGetValue(typeName, out var basic))
            {
                if (basic.Name is "Ref" or "Ptr" && fieldTemplate is not null && schema.GetObject(fieldTemplate) is null)
                {
                    problems.Add($"{at}: {basic.Name} template '{fieldTemplate}' is not a block type");
                }

                return;
            }

            if (schema.Enums.ContainsKey(typeName))
            {
                return;
            }

            if (!schema.Structs.TryGetValue(typeName, out var structDef))
            {
                problems.Add($"{at}: type '{typeName}' is not a basic, enum or struct type");
                return;
            }

            if (_visited.Add($"{typeName}|{fieldTemplate}|{passesArgument}"))
            {
                Fields(structDef.Fields, [.. declared, Names(structDef.Fields)], passesArgument, fieldTemplate,
                    $"{at}<{typeName}>");
            }
        }

        private bool IsReachable(NifFieldDef field, string at)
        {
            // Cut-2 package K6: the decoder never reads an abstract field (NifFieldDef.IsAbstract).
            if (skipAbstract && field.IsAbstract)
            {
                return false;
            }

            if (field.OnlyT is { } onlyT)
            {
                var known = IsBlockType(onlyT, at, "onlyT");
                if (!known || !schema.Inherits(blockType, onlyT))
                {
                    return false;
                }
            }

            if (field.ExcludeT is { } excludeT && IsBlockType(excludeT, at, "excludeT") &&
                schema.Inherits(blockType, excludeT))
            {
                return false;
            }

            if (!InVersionRange(field.Since, at, "since", bound => version.Version >= bound) ||
                !InVersionRange(field.Until, at, "until", bound => version.Version <= bound))
            {
                return false;
            }

            if (field.VersionCond is not { } versionCondition)
            {
                return true;
            }

            foreach (var token in NifVersionExpr.GatherTokens(versionCondition))
            {
                if (!VersionTokens.Contains(token) && !NifVersionExpr.IsKnownMacro(token))
                {
                    problems.Add($"{at}: vercond uses {token}, which NifVersionExpr does not know");
                }
            }

            checkedAt.Add($"{at} vercond");
            if (!NifStrictExpressions.TryGetVersionCondition(versionCondition, out var evaluator, out var error))
            {
                problems.Add($"{at}: vercond '{versionCondition}' does not compile strictly: {error}");
                return false;
            }

            return evaluator(version);
        }

        private bool IsBlockType(string name, string at, string attribute)
        {
            if (schema.GetObject(name) is not null)
            {
                return true;
            }

            problems.Add($"{at}: {attribute} names '{name}', which is not a block type");
            return false;
        }

        private bool InVersionRange(string? text, string at, string attribute, Func<uint, bool> inRange)
        {
            if (text is null)
            {
                return true;
            }

            if (NifStrictExpressions.TryParseVersion(text, out var bound))
            {
                return inRange(bound);
            }

            problems.Add($"{at}: {attribute}=\"{text}\" is not a version");
            return false;
        }

        private void Expression(
            string? text,
            NifStrictExpressionKind kind,
            string attribute,
            IReadOnlyList<HashSet<string>> declared,
            bool hasArgument,
            string at)
        {
            if (text is null)
            {
                return;
            }

            checkedAt.Add($"{at} {attribute}");
            NifStrictExpression? compiled;
            string? error;
            var compiledOk = kind == NifStrictExpressionKind.Condition
                ? NifStrictExpressions.TryGetCondition(text, out compiled, out error)
                : NifStrictExpressions.TryGetValue(text, out compiled, out error);
            if (!compiledOk || compiled is null)
            {
                problems.Add($"{at}: {attribute} '{text}' does not compile strictly: {error}");
                return;
            }

            foreach (var name in compiled.ReferencedNames)
            {
                if (name == NifStrictExpression.ArgumentToken)
                {
                    if (!hasArgument)
                    {
                        problems.Add($"{at}: {attribute} '{text}' uses #ARG# but no argument is passed here");
                    }

                    continue;
                }

                if (!declared.Any(names => names.Contains(name)))
                {
                    problems.Add($"{at}: {attribute} '{text}' names '{name}', which no enclosing definition declares");
                }
            }
        }
    }
}
