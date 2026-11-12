using BethesdaMultitool.Core.Formats.Nif.Materials;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Materials.StarfieldCdbFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Materials;

/// <summary>
///     Pins <see cref="StarfieldMaterialDatabase.ResolveLayerStack" /> and
///     <see cref="StarfieldMaterialDatabase.BuildLayerStackCensus" /> (SF-LAYERS R1 to R3, and the members SF-LAYERS
///     Part B adds) on synthetic compiled databases. The builder is <see cref="StarfieldCdbFixture" /> (review finding
///     D7; moved out of this class for Part B's test 47): canonical type roots under <c>materials\layered\root</c>,
///     then roots, layers, layer materials, texture sets, UV streams and blenders, with every component in packed OBJT
///     or indexed DIFF form.
/// </summary>
public sealed class StarfieldLayerStackDatabaseTests
{
    private const string MaterialPath = @"materials\test\stack.mat";

    /// <summary>
    ///     R1: layers in slot order, and BlenderID slot j for layer j + 1 (C3). Near miss: indexing the blenders by
    ///     layer (the blender in slot i for layer i) would pair layer 1 with the slot-1 object.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_ReadsLayersInSlotOrderAndBlenderJForLayerJPlusOne(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 3);
        var first = fixture.AddBlender(root, 0);
        var second = fixture.AddBlender(root, 1);
        var db = fixture.Parse(diff);

        var stack = db.ResolveLayerStack(MaterialPath);

        Assert.True(stack.IsResolved);
        Assert.Empty(stack.Issues);
        Assert.Equal([0, 1, 2], stack.Layers.Select(layer => layer.Slot));
        Assert.Equal(@"Data\Textures\Test\l0_color.dds", stack.Layers[0].Color.TexturePath);
        Assert.Equal(@"Data\Textures\Test\l2_normal.dds", stack.Layers[2].Normal.TexturePath);
        Assert.Equal(2, stack.Blenders.Count);
        Assert.Equal(first, stack.Blenders[0]!.BlenderObject);
        Assert.Equal(second, stack.Blenders[1]!.BlenderObject);
        Assert.NotEqual(second, stack.Blenders[0]!.BlenderObject);
        Assert.Equal(3, stack.DrawnCount);
        Assert.Equal(3, stack.TranslucencyDrawnCount);
    }

    /// <summary>
    ///     R3: the authored floats and bools are kept with presence, never interpreted (C8 is unverified). A derived
    ///     blender's float 3 replaces its base's while it inherits float 2; the mask and the channel are read raw.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_KeepsRawBlenderValuesWithPresence(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 3);
        var first = fixture.AddBlender(root, 0);
        fixture.Add(Float(first, 2, 0.25f));
        fixture.Add(Float(first, 4, 0.75f));
        fixture.Add(Bool(first, 0, true));
        fixture.Add(Bool(first, 5, false));
        fixture.Add(StringValue(first, "BSMaterial::MRTextureFile", @"Data\Textures\Test\blend_mask.dds"));
        fixture.Add(StringValue(first, "BSMaterial::ColorChannelTypeComponent", "Blue"));
        var baseBlender = fixture.Object(StarfieldCdbFixture.BlendersRoot);
        fixture.Add(Float(baseBlender, 2, 0.1f));
        fixture.Add(Float(baseBlender, 3, 0.2f));
        var derived = fixture.AddBlender(root, 1, baseBlender);
        fixture.Add(Float(derived, 3, 0.9f));
        var db = fixture.Parse(diff);

        var stack = db.ResolveLayerStack(MaterialPath);

        var a = stack.Blenders[0]!;
        Assert.Equal([null, null, 0.25f, null, 0.75f], a.Floats);
        Assert.Equal([true, null, null, null, null, false, null, null], a.Bools);
        Assert.Equal(@"Data\Textures\Test\blend_mask.dds", a.Mask.TexturePath);
        Assert.Equal(StarfieldMaterialColorChannel.Blue, a.Channel);
        var b = stack.Blenders[1]!;
        Assert.Equal([null, null, 0.1f, 0.9f, null], b.Floats);
        Assert.All(b.Bools, value => Assert.Null(value));
        Assert.False(b.Mask.IsResolved);
        Assert.Null(b.Channel);
        Assert.True(stack.IsResolved);
    }

    /// <summary>
    ///     R3 and C7: the BlendModeComponent maps BY NAME (ordinal, case ignored) to Starfield.exe's ordinals; an absent
    ///     component is null (unauthored) and an unknown name null plus an issue. Near misses: AlphaSettings' own enum
    ///     puts Linear at 0 and PositionContrast at 2 (review note D10), and a numeric string is not a name.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_MapsTheModeStringToTheEngineOrdinal(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 6);
        string?[] modes = ["PositionContrast", "skin", "Height", null, "Wave"];
        for (var slot = 0; slot < modes.Length; slot++)
        {
            var blender = fixture.AddBlender(root, slot);
            if (modes[slot] is { } mode)
            {
                fixture.Add(StringValue(blender, "BSMaterial::BlendModeComponent", mode));
            }
        }

        var numericRoot = fixture.AddRoot(@"materials\test\numeric.mat", 2);
        fixture.Add(StringValue(fixture.AddBlender(numericRoot, 0), "BSMaterial::BlendModeComponent", "3"));
        var linearRoot = fixture.AddRoot(@"materials\test\linear.mat", 2);
        fixture.Add(StringValue(fixture.AddBlender(linearRoot, 0), "BSMaterial::BlendModeComponent", "Linear"));
        var db = fixture.Parse(diff);

        var stack = db.ResolveLayerStack(MaterialPath);

        Assert.Equal(StarfieldLayerBlendMode.PositionContrast, stack.Blenders[0]!.Mode);
        Assert.Equal(3, (int)stack.Blenders[0]!.Mode!.Value);
        Assert.Equal(StarfieldLayerBlendMode.Skin, stack.Blenders[1]!.Mode);
        Assert.Equal(StarfieldLayerBlendMode.Height, stack.Blenders[2]!.Mode);
        Assert.Null(stack.Blenders[3]!.Mode);
        Assert.Null(stack.Blenders[4]!.Mode);
        Assert.Single(stack.Issues, issue => issue.StartsWith("blend-mode-unknown:", StringComparison.Ordinal));
        Assert.NotEqual((int)StarfieldMaterialAlphaBlenderMode.PositionContrast, (int)stack.Blenders[0]!.Mode!.Value);

        var numeric = db.ResolveLayerStack(@"materials\test\numeric.mat");
        Assert.Null(numeric.Blenders[0]!.Mode);
        Assert.Contains(numeric.Issues, issue => issue.StartsWith("blend-mode-unknown:", StringComparison.Ordinal));

        var linear = db.ResolveLayerStack(@"materials\test\linear.mat").Blenders[0]!.Mode!.Value;
        Assert.Equal(1, (int)linear);
        Assert.NotEqual((int)StarfieldMaterialAlphaBlenderMode.Linear, (int)linear);
    }

    /// <summary>
    ///     C3: the opaque merge draws min(L &amp; 15, 5) layers and the translucency merges six. A six-layer stack keeps
    ///     all six layers and records the cap. Near miss: no cap would draw six.
    /// </summary>
    [Fact]
    public void ResolveLayerStack_CapsDrawnLayersAtFiveAndRecordsSix()
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 6);
        for (var slot = 0; slot < 5; slot++)
        {
            fixture.AddBlender(root, slot);
        }

        var stack = fixture.Parse(false).ResolveLayerStack(MaterialPath);

        Assert.Equal(6, stack.Layers.Count);
        Assert.Equal(5, stack.Blenders.Count);
        Assert.Equal(5, stack.DrawnCount);
        Assert.Equal(6, stack.TranslucencyDrawnCount);
        Assert.Single(stack.Issues, issue => issue.StartsWith("over-five-layers:", StringComparison.Ordinal));
    }

    /// <summary>R1 and SA-4: an absent BlenderID slot leaves that layer unmixed, with an issue.</summary>
    [Fact]
    public void ResolveLayerStack_RecordsAMissingBlenderSlot()
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 3);
        var second = fixture.AddBlender(root, 1);

        var stack = fixture.Parse(false).ResolveLayerStack(MaterialPath);

        Assert.Null(stack.Blenders[0]);
        Assert.Equal(second, stack.Blenders[1]!.BlenderObject);
        Assert.Single(stack.Issues, issue => issue.StartsWith("blender-missing:", StringComparison.Ordinal));
        Assert.True(stack.IsResolved);
    }

    /// <summary>R1: a gap in the LayerID slots stops the stack at the gap, with an issue.</summary>
    [Fact]
    public void ResolveLayerStack_StopsAtALayerGap()
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        fixture.AddLayer(root, 3);

        var stack = fixture.Parse(false).ResolveLayerStack(MaterialPath);

        Assert.Equal(2, stack.Layers.Count);
        Assert.Single(stack.Issues, issue => issue.StartsWith("layer-gap:", StringComparison.Ordinal));
    }

    /// <summary>
    ///     R2: a layer's UV stream is resolved as the layer-0 policies resolve theirs; a stream off channel One is an
    ///     issue (BMT's submesh carries one UV stream, SA-10).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_ResolvesEachLayersUvStream(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var stream = fixture.Object(StarfieldCdbFixture.UvStreamsRoot);
        fixture.Add(Id(fixture.Layers[(root, 1)], 0, "BSMaterial::UVStreamID", stream));
        fixture.Add(StringValue(stream, "BSMaterial::Channel", "Two"));
        fixture.AddBlender(root, 0);
        var db = fixture.Parse(diff);

        var stack = db.ResolveLayerStack(MaterialPath);

        Assert.Equal(StarfieldMaterialUvStream.Identity, stack.Layers[0].Uv);
        Assert.Equal(StarfieldMaterialUvChannel.Two, stack.Layers[1].Uv.Channel);
        Assert.Single(stack.Issues, issue => issue.StartsWith("uv-channel:", StringComparison.Ordinal));
    }

    /// <summary>A layer whose base chain ends at the wrong type root is malformed: IsResolved false and an issue.</summary>
    [Fact]
    public void ResolveLayerStack_FailsClosedOnAMistypedLayer()
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 1);
        fixture.AddLayer(root, 1, StarfieldCdbFixture.MaterialsRoot);

        var stack = fixture.Parse(false).ResolveLayerStack(MaterialPath);

        Assert.False(stack.IsResolved);
        Assert.Contains(stack.Issues, issue => issue.StartsWith("malformed:", StringComparison.Ordinal));
    }

    [Fact]
    public void ResolveLayerStack_UnknownPathIsUnresolvedWithoutIssues()
    {
        var fixture = new StarfieldCdbFixture();
        fixture.AddRoot(MaterialPath, 2);

        var stack = fixture.Parse(false).ResolveLayerStack(@"materials\test\absent.mat");

        Assert.False(stack.IsResolved);
        Assert.Empty(stack.Layers);
        Assert.Empty(stack.Issues);
    }

    /// <summary>
    ///     The new per-slot ParamBool store keeps slot 0's owner-typed meanings: vertex tint on a layer material,
    ///     two-sided on a root. Near miss: a blender's ParamBool slot 0 must not become any layer's tint.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ParamBoolSlotZero_StillMeansVertexTintOnLayerMaterialsAndTwoSidedOnRoots(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        fixture.Add(Bool(root, 0, true));
        fixture.Add(Bool(fixture.Materials[(root, 1)], 0, true));
        var blender = fixture.AddBlender(root, 0);
        fixture.Add(Bool(blender, 0, true));
        var db = fixture.Parse(diff);

        var stack = db.ResolveLayerStack(MaterialPath);

        Assert.True(db.ResolveRootTwoSided(MaterialPath) == true);
        Assert.False(stack.Layers[0].Tint.UsesVertexColorAsTint);
        Assert.True(stack.Layers[1].Tint.UsesVertexColorAsTint);
        Assert.True(stack.Blenders[0]!.Bools[0] == true);
        Assert.False(db.ResolveBaseColorPolicy(MaterialPath).UsesVertexColorAsTint);
    }

    /// <summary>
    ///     The color-policy refactor (ResolveLayerColorPolicy) leaves ResolveBaseColorPolicy as it was: a two-layer
    ///     material whose layer 1 differs still reports layer 0's policy, and the stack's layer 0 equals it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveBaseColorPolicy_IsUnchangedByTheRefactor(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        fixture.Add(StringValue(
            fixture.Materials[(root, 1)], "BSMaterial::MaterialOverrideColorTypeComponent", "Multiply"));
        fixture.AddBlender(root, 0);
        var db = fixture.Parse(diff);

        var basePolicy = db.ResolveBaseColorPolicy(MaterialPath);
        var stack = db.ResolveLayerStack(MaterialPath);

        Assert.True(basePolicy.IsResolved);
        Assert.Equal(StarfieldMaterialColorOverrideMode.Lerp, basePolicy.OverrideMode);
        Assert.Equal(basePolicy, stack.Layers[0].Tint);
        Assert.Equal(StarfieldMaterialColorOverrideMode.Multiply, stack.Layers[1].Tint.OverrideMode);
    }

    /// <summary>
    ///     The census counts what the retail pin counts, on a fixture whose every number is known: two multi-layer
    ///     roots (2 and 6 layers), one single-layer root, blender modes PositionContrast (float 3 only), Linear and
    ///     unauthored, one empty read slot and one blender without a mask. Two relations the retail pin only bounds can
    ///     fail here (review finding S4): the root blender object (blenders.mat) owns one MaterialParamFloat, so a
    ///     (Dir, File, Ext) lookup that never found it would count 0, not 1; and one referenced blender is based on
    ///     the materials root, so a rooting check that always answered "rooted" would count 4, not 3.
    /// </summary>
    [Fact]
    public void BuildLayerStackCensus_CountsTheFixture()
    {
        var fixture = new StarfieldCdbFixture();
        var two = fixture.AddRoot(@"materials\test\two.mat", 2);
        var contrast = fixture.AddBlender(two, 0);
        fixture.Add(StringValue(contrast, "BSMaterial::BlendModeComponent", "PositionContrast"));
        fixture.Add(Float(contrast, 3, 0.5f));
        fixture.Add(StringValue(contrast, "BSMaterial::MRTextureFile", @"Data\Textures\Test\mask.dds"));
        var six = fixture.AddRoot(@"materials\test\six.mat", 6);
        var linear = fixture.AddBlender(six, 0);
        fixture.Add(StringValue(linear, "BSMaterial::BlendModeComponent", "Linear"));
        fixture.Add(StringValue(linear, "BSMaterial::MRTextureFile", @"Data\Textures\Test\mask2.dds"));
        fixture.AddBlender(six, 2);
        var one = fixture.AddRoot(@"materials\test\one.mat", 1);
        fixture.Add(new Component(linear, 0, "BSMaterial::BlendParamFloat", F32(1f), Concat(U16(0), F32(1f), U16(0xFFFF))));
        // The root blender object's own component, and a referenced blender rooted at materials.mat, not blenders.mat
        // (on the single-layer root, so no multi-layer count moves; its mode is unauthored).
        fixture.Add(Float(StarfieldCdbFixture.BlendersRoot, 0, 0.25f));
        fixture.AddBlender(one, 0, StarfieldCdbFixture.MaterialsRoot);

        var census = fixture.Parse(false).BuildLayerStackCensus();

        Assert.Equal(4, census.ReferencedBlenders);
        Assert.Equal(3, census.BlendersRootedAtBlendersRoot);
        Assert.Equal(1, census.RootBlenderOwnedComponents);
        Assert.Equal([0, 1, 0, 1, 0, 0, 2, 0], census.EffectiveModes);
        Assert.Equal(3, census.FileBackedRoots);
        Assert.Equal(2, census.MultiLayerRoots);
        Assert.Equal(1, census.RootsOverFiveLayers);
        Assert.Equal(0, census.RootsWithLayerGaps);
        // Read slots: two.mat slot 0; six.mat slots 0..3 (min(6, 5) - 1 = 4), of which 1 and 3 are empty.
        Assert.Equal(3, census.ReadSlots);
        Assert.Equal(2, census.EmptyReadSlots);
        Assert.Equal([0, 1, 0, 1, 0, 0, 1, 0], census.ReadSlotModes);
        Assert.Equal(1, census.RootsWithUnauthoredReadSlot);
        Assert.Equal(3, census.BlendersOnMultiLayerRoots);
        Assert.Equal(1, census.BlendersWithoutMask);
        Assert.Equal([0, 1, 0, 0], census.ReadPositionContrastFloatPresence);
        Assert.Equal(0, census.ReadPositionContrastUnresolvedFloats);
        Assert.Equal(1, census.BlendParamComponents);
    }

    /// <summary>
    ///     The census keeps an unresolved PositionContrast float apart: a read PositionContrast blender whose own float 3
    ///     cannot be read over a base that authors float 2 and float 3 is counted in
    ///     <c>ReadPositionContrastUnresolvedFloats</c> and in no presence bucket. Near miss: the reader before the
    ///     correction dropped the unreadable component and counted the base's floats, (yes, yes).
    /// </summary>
    [Fact]
    public void BuildLayerStackCensus_CountsAnUnresolvedPositionContrastFloatApart()
    {
        var fixture = new StarfieldCdbFixture();
        var two = fixture.AddRoot(@"materials\test\two.mat", 2);
        var baseBlender = fixture.Object(StarfieldCdbFixture.BlendersRoot);
        fixture.Add(StringValue(baseBlender, "BSMaterial::BlendModeComponent", "PositionContrast"));
        fixture.Add(Float(baseBlender, 2, 0.4f));
        fixture.Add(Float(baseBlender, 3, 0.6f));
        var contrast = fixture.AddBlender(two, 0, baseBlender);
        fixture.Add(TruncatedFloat(contrast, 3, 0.9f));

        var census = fixture.Parse(false).BuildLayerStackCensus();

        Assert.Equal([0, 0, 0, 1, 0, 0, 0, 0], census.ReadSlotModes);
        Assert.Equal([0, 0, 0, 0], census.ReadPositionContrastFloatPresence);
        Assert.Equal(1, census.ReadPositionContrastUnresolvedFloats);
    }

    /// <summary>
    ///     A truncated MaterialParamFloat over a valid base value: the nearest object that authored the slot holds an
    ///     unreadable component, so the slot is UNRESOLVED (null, a <c>malformed:</c> issue naming the blender slot, the
    ///     class, the index and the holding object, IsResolved false), not the base's value. The linked blender authors
    ///     nothing itself, so the walk passes it and stops at the malformed middle object. Near miss: the reader before
    ///     the correction dropped the unreadable component and returned the base's 0.1 with no issue and IsResolved true.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_TruncatedFloatOverAValidBaseIsUnresolved(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var baseBlender = fixture.Object(StarfieldCdbFixture.BlendersRoot);
        fixture.Add(Float(baseBlender, 2, 0.1f));
        fixture.Add(Float(baseBlender, 3, 0.2f));
        var middle = fixture.Object(baseBlender);
        fixture.Add(TruncatedFloat(middle, 2, 0.5f));
        var linked = fixture.AddBlender(root, 0, middle);
        var db = fixture.Parse(diff);

        var stack = db.ResolveLayerStack(MaterialPath);

        var blender = stack.Blenders[0]!;
        Assert.Equal([null, null, null, 0.2f, null], blender.Floats);
        Assert.All(blender.Bools, value => Assert.Null(value));
        Assert.Equal(
            $"malformed: blender slot 0 (object {linked}) BSMaterial::MaterialParamFloat 2 is unresolved: " +
            $"the nearest component, on object {middle}, cannot be read",
            Assert.Single(stack.Issues));
        Assert.False(stack.IsResolved);
    }

    /// <summary>
    ///     A truncated ParamBool over a valid base value is unresolved in the same way. Near miss: the reader before the
    ///     correction returned the base's true with no issue and IsResolved true.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_TruncatedBoolOverAValidBaseIsUnresolved(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var baseBlender = fixture.Object(StarfieldCdbFixture.BlendersRoot);
        fixture.Add(Bool(baseBlender, 1, true));
        fixture.Add(Bool(baseBlender, 5, false));
        var middle = fixture.Object(baseBlender);
        fixture.Add(TruncatedBool(middle, 1));
        var linked = fixture.AddBlender(root, 0, middle);
        var db = fixture.Parse(diff);

        var stack = db.ResolveLayerStack(MaterialPath);

        var blender = stack.Blenders[0]!;
        Assert.Equal([null, null, null, null, null, false, null, null], blender.Bools);
        Assert.All(blender.Floats, value => Assert.Null(value));
        Assert.Equal(
            $"malformed: blender slot 0 (object {linked}) BSMaterial::ParamBool 1 is unresolved: " +
            $"the nearest component, on object {middle}, cannot be read",
            Assert.Single(stack.Issues));
        Assert.False(stack.IsResolved);
    }

    /// <summary>
    ///     Absent-control inheritance: a blender that authors neither slot inherits the base's float 2 and bool 1, with
    ///     no issue, and the stack is well formed. Near miss: a lookup that stopped at the first object (no base walk)
    ///     would give null for both. Passes on the uncorrected reader too: it pins inheritance, not the correction.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_AnUnauthoredSlotInheritsTheBaseValue(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var baseBlender = fixture.Object(StarfieldCdbFixture.BlendersRoot);
        fixture.Add(Float(baseBlender, 2, 0.1f));
        fixture.Add(Bool(baseBlender, 1, true));
        var linked = fixture.AddBlender(root, 0, baseBlender);
        fixture.Add(Float(linked, 4, 0.7f));
        var db = fixture.Parse(diff);

        var stack = db.ResolveLayerStack(MaterialPath);

        var blender = stack.Blenders[0]!;
        Assert.Equal([null, null, 0.1f, null, 0.7f], blender.Floats);
        Assert.Equal([null, true, null, null, null, null, null, null], blender.Bools);
        Assert.Empty(stack.Issues);
        Assert.True(stack.IsResolved);
    }

    /// <summary>
    ///     A valid child over a malformed base: the nearest authoring object is the child, whose components read, so its
    ///     values win and the base's unreadable components raise no issue. Near miss: a rule that failed the slot
    ///     whenever any object of the chain is malformed would give null, an issue and IsResolved false. Passes on the
    ///     uncorrected reader too: it pins inheritance, not the correction.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_AValidChildOverAMalformedBaseIsValid(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var baseBlender = fixture.Object(StarfieldCdbFixture.BlendersRoot);
        fixture.Add(TruncatedFloat(baseBlender, 2, 0.1f));
        fixture.Add(TruncatedBool(baseBlender, 1));
        var linked = fixture.AddBlender(root, 0, baseBlender);
        fixture.Add(Float(linked, 2, 0.6f));
        fixture.Add(Bool(linked, 1, false));
        var db = fixture.Parse(diff);

        var stack = db.ResolveLayerStack(MaterialPath);

        var blender = stack.Blenders[0]!;
        Assert.Equal([null, null, 0.6f, null, null], blender.Floats);
        Assert.Equal([null, false, null, null, null, null, null, null], blender.Bools);
        Assert.Empty(stack.Issues);
        Assert.True(stack.IsResolved);
    }

    /// <summary>
    ///     The later component of the same owner and slot wins, as for BlendModeComponent: a readable float after an
    ///     unreadable one clears it (the value, no issue), and an unreadable float after a readable one drops that value
    ///     (unresolved, an issue). Near misses: keeping the malformed mark after a later value would raise an issue on
    ///     the first blender; keeping the earlier value under a later malformed component would give 0.3 with no issue.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_TheLaterComponentOfTheSameOwnerAndSlotWins(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 3);
        var repaired = fixture.AddBlender(root, 0);
        fixture.Add(TruncatedFloat(repaired, 2, 0.5f));
        fixture.Add(Float(repaired, 2, 0.4f));
        var broken = fixture.AddBlender(root, 1);
        fixture.Add(Float(broken, 2, 0.3f));
        fixture.Add(TruncatedFloat(broken, 2, 0.5f));
        var db = fixture.Parse(diff);

        var stack = db.ResolveLayerStack(MaterialPath);

        Assert.Equal([null, null, 0.4f, null, null], stack.Blenders[0]!.Floats);
        Assert.All(stack.Blenders[1]!.Floats, value => Assert.Null(value));
        Assert.Equal(
            $"malformed: blender slot 1 (object {broken}) BSMaterial::MaterialParamFloat 2 is unresolved: " +
            $"the nearest component, on object {broken}, cannot be read",
            Assert.Single(stack.Issues));
        Assert.False(stack.IsResolved);
    }

    /// <summary>
    ///     The same rule for ParamBool, in both orders: a readable bool after an unreadable one clears it (true, no
    ///     issue), and an unreadable bool after a readable one drops that value (unresolved, an issue). Slot 1, so the
    ///     slot-0 vertex-tint and two-sided branches stay out of the test. Near misses: keeping the malformed mark after a
    ///     later value would raise an issue on blender 0; keeping the earlier value under a later malformed component
    ///     would give true on blender 1 with no issue.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_TheLaterBoolComponentOfTheSameOwnerAndSlotWins(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 3);
        var repaired = fixture.AddBlender(root, 0);
        fixture.Add(TruncatedBool(repaired, 1));
        fixture.Add(Bool(repaired, 1, true));
        var broken = fixture.AddBlender(root, 1);
        fixture.Add(Bool(broken, 1, true));
        fixture.Add(TruncatedBool(broken, 1));
        var db = fixture.Parse(diff);

        var stack = db.ResolveLayerStack(MaterialPath);

        Assert.Equal([null, true, null, null, null, null, null, null], stack.Blenders[0]!.Bools);
        Assert.All(stack.Blenders[1]!.Bools, value => Assert.Null(value));
        Assert.Equal(
            $"malformed: blender slot 1 (object {broken}) BSMaterial::ParamBool 1 is unresolved: " +
            $"the nearest component, on object {broken}, cannot be read",
            Assert.Single(stack.Issues));
        Assert.False(stack.IsResolved);
    }

    /// <summary>
    ///     CV-1: an indexed DIFF that changes no field (the 0xFFFF terminator alone) authors nothing. Over a valid base it
    ///     leaves the base's float 2 and bool 1 in force, and after a readable value of the same object and slot it keeps
    ///     that value (float 3), with no issue and IsResolved true. DIFF only: the packed form has no fieldless
    ///     component. Near miss: the first correction marked every failed read malformed, giving null for all three
    ///     slots, three issues and IsResolved false. Passes on the uncorrected reader too (it stored nothing for a
    ///     fieldless DIFF); fails only on the first correction.
    /// </summary>
    [Fact]
    public void ResolveLayerStack_AFieldlessDiffLeavesTheBaseValueInForce()
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var baseBlender = fixture.Object(StarfieldCdbFixture.BlendersRoot);
        fixture.Add(Float(baseBlender, 2, 0.1f));
        fixture.Add(Bool(baseBlender, 1, true));
        var middle = fixture.Object(baseBlender);
        fixture.Add(DiffNamingField(middle, 2, "BSMaterial::MaterialParamFloat", ushort.MaxValue));
        fixture.Add(DiffNamingField(middle, 1, "BSMaterial::ParamBool", ushort.MaxValue));
        var linked = fixture.AddBlender(root, 0, middle);
        fixture.Add(Float(linked, 3, 0.3f));
        fixture.Add(DiffNamingField(linked, 3, "BSMaterial::MaterialParamFloat", ushort.MaxValue));
        var db = fixture.Parse(true);

        var stack = db.ResolveLayerStack(MaterialPath);

        var blender = stack.Blenders[0]!;
        Assert.Equal([null, null, 0.1f, 0.3f, null], blender.Floats);
        Assert.Equal([null, true, null, null, null, null, null, null], blender.Bools);
        Assert.Empty(stack.Issues);
        Assert.True(stack.IsResolved);
    }

    /// <summary>
    ///     CV-1's boundary: a DIFF whose first field is not field 0 (here field 1, which a one-field class does not have)
    ///     cannot be read and is not fieldless, so over a valid base the float 2 and bool 1 slots are unresolved, one
    ///     issue each, IsResolved false. Near miss: a rule that took every DIFF not starting with field 0 as fieldless
    ///     would give the base's 0.1 and true with no issue. Passes on the first correction too: it pins the refix's
    ///     boundary, not the fieldless rule.
    /// </summary>
    [Fact]
    public void ResolveLayerStack_ADiffNamingAnotherFieldIsUnresolved()
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var baseBlender = fixture.Object(StarfieldCdbFixture.BlendersRoot);
        fixture.Add(Float(baseBlender, 2, 0.1f));
        fixture.Add(Bool(baseBlender, 1, true));
        var middle = fixture.Object(baseBlender);
        fixture.Add(DiffNamingField(middle, 2, "BSMaterial::MaterialParamFloat", 1));
        fixture.Add(DiffNamingField(middle, 1, "BSMaterial::ParamBool", 1));
        var linked = fixture.AddBlender(root, 0, middle);
        var db = fixture.Parse(true);

        var stack = db.ResolveLayerStack(MaterialPath);

        var blender = stack.Blenders[0]!;
        Assert.All(blender.Floats, value => Assert.Null(value));
        Assert.All(blender.Bools, value => Assert.Null(value));
        Assert.Equal(
        [
            $"malformed: blender slot 0 (object {linked}) BSMaterial::MaterialParamFloat 2 is unresolved: " +
            $"the nearest component, on object {middle}, cannot be read",
            $"malformed: blender slot 0 (object {linked}) BSMaterial::ParamBool 1 is unresolved: " +
            $"the nearest component, on object {middle}, cannot be read"
        ], stack.Issues);
        Assert.False(stack.IsResolved);
    }

    /// <summary>
    ///     A packed OBJT body is never fieldless, even when its payload opens with FF FF: a packed MaterialParamFloat
    ///     whose payload is the two bytes FF FF cannot be read, so over a valid base its slot is unresolved. Only the
    ///     float is tested: a packed ParamBool reads its first payload byte, so any packed bool payload long enough to
    ///     hold FF FF is readable. Near miss: a fieldless test without the DIFF check would give the base's 0.1 with no
    ///     issue.
    /// </summary>
    [Fact]
    public void ResolveLayerStack_APackedFloatOpeningWithTheTerminatorIsUnresolved()
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var baseBlender = fixture.Object(StarfieldCdbFixture.BlendersRoot);
        fixture.Add(Float(baseBlender, 2, 0.1f));
        var middle = fixture.Object(baseBlender);
        fixture.Add(new Component(middle, 2, "BSMaterial::MaterialParamFloat", [0xFF, 0xFF], []));
        var linked = fixture.AddBlender(root, 0, middle);
        var db = fixture.Parse(false);

        var stack = db.ResolveLayerStack(MaterialPath);

        Assert.All(stack.Blenders[0]!.Floats, value => Assert.Null(value));
        Assert.Equal(
            $"malformed: blender slot 0 (object {linked}) BSMaterial::MaterialParamFloat 2 is unresolved: " +
            $"the nearest component, on object {middle}, cannot be read",
            Assert.Single(stack.Issues));
        Assert.False(stack.IsResolved);
    }

    /// <summary>
    ///     Part B (B11, B16): each layer's TextureSet MaterialParamFloat 0 as authored, with presence, and whether its
    ///     material has a texture set. Layer 1 authors 1.5 (kept raw: the map clamps), layer 0 nothing (null), layer 2
    ///     has a material without a texture set (null, HasTextureSet false). Near misses: a reader that clamped would
    ///     give 1; a reader that read float 0 from the layer material instead of its texture set would give null for
    ///     layer 1; a texture-set test on the material id would call layer 2's set present.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_ReadsTheNormalIntensityWithPresence(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        fixture.Add(Float(fixture.TextureSets[(root, 1)], 0, 1.5f));
        var bare = fixture.Object(StarfieldCdbFixture.LayersRoot);
        fixture.Add(Id(root, 2, "BSMaterial::LayerID", bare));
        fixture.Add(Id(bare, 0, "BSMaterial::MaterialID", fixture.Object(StarfieldCdbFixture.MaterialsRoot)));
        fixture.AddBlender(root, 0);
        fixture.AddBlender(root, 1);

        var stack = fixture.Parse(diff).ResolveLayerStack(MaterialPath);

        Assert.True(stack.IsResolved);
        Assert.Empty(stack.Issues);
        Assert.Equal(3, stack.Layers.Count);
        Assert.Null(stack.Layers[0].NormalIntensity);
        Assert.True(stack.Layers[0].HasTextureSet);
        Assert.Equal(1.5f, stack.Layers[1].NormalIntensity);
        Assert.True(stack.Layers[1].HasTextureSet);
        Assert.Null(stack.Layers[2].NormalIntensity);
        Assert.False(stack.Layers[2].HasTextureSet);
    }

    /// <summary>
    ///     B11: an unreadable nearest normal-intensity component over a valid base value is unresolved: null, a
    ///     <c>malformed:</c> issue naming the layer, the texture set and the holder, and IsResolved false. Near miss: a
    ///     reader that skipped the unreadable component would return the base's 0.5 with no issue.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_AnUnreadableNormalIntensityIsMalformed(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 1);
        var baseSet = fixture.Object(StarfieldCdbFixture.TextureSetsRoot);
        fixture.Add(Float(baseSet, 0, 0.5f));
        var textureSet = fixture.Object(baseSet);
        fixture.Add(TruncatedFloat(textureSet, 0, 0.25f));
        var layer = fixture.Object(StarfieldCdbFixture.LayersRoot);
        var material = fixture.Object(StarfieldCdbFixture.MaterialsRoot);
        fixture.Add(Id(root, 1, "BSMaterial::LayerID", layer));
        fixture.Add(Id(layer, 0, "BSMaterial::MaterialID", material));
        fixture.Add(Id(material, 0, "BSMaterial::TextureSetID", textureSet));
        fixture.AddBlender(root, 0);

        var stack = fixture.Parse(diff).ResolveLayerStack(MaterialPath);

        Assert.Null(stack.Layers[1].NormalIntensity);
        Assert.Equal(
            $"malformed: layer 1 (object {layer}) texture set {textureSet} BSMaterial::MaterialParamFloat 0 is " +
            $"unresolved: the nearest component, on object {textureSet}, cannot be read",
            Assert.Single(stack.Issues));
        Assert.False(stack.IsResolved);
    }

    /// <summary>
    ///     B2: BlenderSlotMask holds the root's effective BlenderID slots 0..3, whatever the layer count. A two-layer
    ///     root whose only blender sits in slot 3 gives 0b1000 (and a slot-4 blender is not in it). Near misses: a mask
    ///     over the Blenders list (slots below L - 1) would give 0; one without the 0..3 bound would give 0b11000.
    /// </summary>
    [Fact]
    public void ResolveLayerStack_SetsTheBlenderSlotMaskFromTheEffectiveSlots()
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        fixture.AddBlender(root, 3);
        fixture.AddBlender(root, 4);

        var stack = fixture.Parse(false).ResolveLayerStack(MaterialPath);

        Assert.Equal(0b1000, stack.BlenderSlotMask);
        Assert.Null(Assert.Single(stack.Blenders));
    }

    /// <summary>
    ///     B1 c: the root's ShaderModel and ShaderRoute, as authored, and their constructor defaults (BaseMaterial,
    ///     Deferred) when no object of the chain authors them. Near misses: an unauthored model read as null (it is
    ///     BaseMaterial, which B1 c's second text names); the route of the layer instead of the root.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_ReadsTheShaderModelAndRoute(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var authored = fixture.AddRoot(MaterialPath, 2);
        fixture.Add(StringValue(authored, "BSMaterial::ShaderModelComponent", "3LayerStandard"));
        fixture.Add(StringValue(authored, "BSMaterial::ShaderRouteComponent", "Effect"));
        fixture.AddRoot(@"materials\test\plain.mat", 2);
        var db = fixture.Parse(diff);

        var stack = db.ResolveLayerStack(MaterialPath);
        var plain = db.ResolveLayerStack(@"materials\test\plain.mat");

        Assert.Equal("3LayerStandard", stack.ShaderModel);
        Assert.Equal(StarfieldMaterialShaderRoute.Effect, stack.ShaderRoute);
        Assert.Equal("BaseMaterial", plain.ShaderModel);
        Assert.Equal(StarfieldMaterialShaderRoute.Deferred, plain.ShaderRoute);
        Assert.Null(StarfieldLayerStack.Unresolved.ShaderModel);
    }

    /// <summary>
    ///     B1 j's predicate (owner choice 5, provisional): an enabled blender-mask replacement whose R is authored on a
    ///     parent and whose B is authored nowhere is named (<c>blender 0 mask</c>) and packs the Blenders root's (1, 1,
    ///     1, 1) for its unset components; the same replacement with R and B authored is not named; the same
    ///     replacement under a mask path is not named (the slot does not resolve to it). DIFF only: the packed form
    ///     always authors all four components. Near misses (asserted): R and B authored gives an empty list; removing
    ///     the path names the slot (the first root); the TextureSets slot-0 default would pack 0xFF000040.
    /// </summary>
    [Fact]
    public void ResolveLayerStack_NamesTheReplacementSlotsWithUnsetComponents()
    {
        var fixture = new StarfieldCdbFixture();
        var partial = fixture.AddRoot(MaterialPath, 2);
        var partialParent = fixture.Object(StarfieldCdbFixture.BlendersRoot);
        fixture.Add(Replacement(partialParent, 0, true, r: 0.25f));
        fixture.AddBlender(partial, 0, partialParent);

        var whole = fixture.AddRoot(@"materials\test\whole.mat", 2);
        var wholeParent = fixture.Object(StarfieldCdbFixture.BlendersRoot);
        fixture.Add(Replacement(wholeParent, 0, true, r: 0.25f, b: 0.5f));
        fixture.AddBlender(whole, 0, wholeParent);

        var pathed = fixture.AddRoot(@"materials\test\pathed.mat", 2);
        var pathedParent = fixture.Object(StarfieldCdbFixture.BlendersRoot);
        fixture.Add(Replacement(pathedParent, 0, true, r: 0.25f));
        var pathedBlender = fixture.AddBlender(pathed, 0, pathedParent);
        fixture.Add(StringValue(pathedBlender, "BSMaterial::MRTextureFile", @"Data\Textures\Test\mask.dds"));
        var db = fixture.Parse(true);

        var partialStack = db.ResolveLayerStack(MaterialPath);
        var wholeStack = db.ResolveLayerStack(@"materials\test\whole.mat");
        var pathedStack = db.ResolveLayerStack(@"materials\test\pathed.mat");

        Assert.Equal(["blender 0 mask"], partialStack.DefaultedReplacementSlots);
        Assert.Equal(0xFFFFFF40u, partialStack.Blenders[0]!.Mask.ReplacementRgba);
        Assert.NotEqual(0xFF000040u, partialStack.Blenders[0]!.Mask.ReplacementRgba);
        Assert.Empty(wholeStack.DefaultedReplacementSlots);
        Assert.Empty(pathedStack.DefaultedReplacementSlots);
        Assert.Equal(@"Data\Textures\Test\mask.dds", pathedStack.Blenders[0]!.Mask.TexturePath);
        Assert.True(partialStack.IsResolved);
        Assert.Empty(partialStack.Issues);
    }

    /// <summary>
    ///     B8 and B16: an enabled replacement with no components set packs the Blenders root's 0xFFFFFFFF on a blender
    ///     mask while a texture set's slot 0 keeps the TextureSets root's 0xFF000000; both slots are named. DIFF only (an
    ///     Enabled-only replacement). Near miss (asserted): one default table for both would give the mask 0xFF000000.
    /// </summary>
    [Fact]
    public void ResolveLayerStack_TheBlenderMaskDefaultIsWhiteAndTheColorDefaultBlack()
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 1);
        fixture.AddLayer(root, 1, colorPath: false);
        fixture.Add(Replacement(fixture.TextureSets[(root, 1)], 0, true));
        var blender = fixture.AddBlender(root, 0);
        fixture.Add(Replacement(blender, 0, true));

        var stack = fixture.Parse(true).ResolveLayerStack(MaterialPath);

        Assert.Equal(StarfieldMaterialDatabase.BlenderMaskReplacementDefaultRgba, stack.Blenders[0]!.Mask.ReplacementRgba);
        Assert.Equal(0xFFFFFFFFu, stack.Blenders[0]!.Mask.ReplacementRgba);
        Assert.NotEqual(0xFF000000u, stack.Blenders[0]!.Mask.ReplacementRgba);
        Assert.Equal(0xFF000000u, stack.Layers[1].Color.ReplacementRgba);
        Assert.Equal(["layer 1 color", "blender 0 mask"], stack.DefaultedReplacementSlots);
    }

    /// <summary>
    ///     F13 and F20: a replacement red of float32 0x3E818182 (0.25294119119644165) is 64.5 after x 255 in float32,
    ///     and the word rounds it half to even: byte 0 is 64, on a layer's color slot and on a blender mask alike. Near
    ///     miss (asserted): rounding half up gives 65.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_AReplacementTieRoundsHalfToEven(bool diff)
    {
        var red = BitConverter.Int32BitsToSingle(0x3E818182);
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 1);
        fixture.AddLayer(root, 1, colorPath: false);
        fixture.Add(Replacement(fixture.TextureSets[(root, 1)], 0, true, red, 1f, 1f, 1f));
        var blender = fixture.AddBlender(root, 0);
        fixture.Add(Replacement(blender, 0, true, red, 1f, 1f, 1f));

        var stack = fixture.Parse(diff).ResolveLayerStack(MaterialPath);

        Assert.True(stack.Layers[1].Color.ReplacementRgba.HasValue);
        Assert.True(stack.Blenders[0]!.Mask.ReplacementRgba.HasValue);
        var colorRed = stack.Layers[1].Color.ReplacementRgba.GetValueOrDefault() & 0xFF;
        var maskRed = stack.Blenders[0]!.Mask.ReplacementRgba.GetValueOrDefault() & 0xFF;
        Assert.Equal(64u, colorRed);
        Assert.NotEqual(65u, colorRed);
        Assert.Equal(64u, maskRed);
        Assert.Empty(stack.DefaultedReplacementSlots);
    }

    /// <summary>
    ///     B9 and B16 (F20): a normal replacement (0.7, 0.3, 1, 1) packs to R8G8_SNORM from the RESOLVED floats:
    ///     trunc(127 x 0.4) = 50 and trunc(127 x -0.4) = -50, so the word is 0xCE32; a layer whose normal has a path
    ///     carries none. Near miss (asserted): truncating from the packed byte (0.3 packs to 76, and 76 / 255 gives
    ///     trunc(127 x -0.404) = -51).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_TruncatesTheNormalReplacementToSnorm(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 1);
        fixture.AddLayer(root, 1, normalPath: false);
        fixture.Add(Replacement(fixture.TextureSets[(root, 1)], 1, true, 0.7f, 0.3f, 1f, 1f));
        fixture.AddBlender(root, 0);

        var stack = fixture.Parse(diff).ResolveLayerStack(MaterialPath);

        var stored = stack.Layers[1].NormalReplacementSnorm;
        Assert.True(stored.HasValue);
        var snorm = stored.GetValueOrDefault();
        var x = unchecked((sbyte)(byte)(snorm & 0xFF));
        var y = unchecked((sbyte)(byte)(snorm >> 8));
        Assert.Equal((ushort)0xCE32, snorm);
        Assert.Equal(50, x);
        Assert.Equal(-50, y);
        Assert.NotEqual(-51, y);
        Assert.Null(stack.Layers[0].NormalReplacementSnorm);
        Assert.Null(stack.Layers[1].Color.ReplacementRgba);
    }

    /// <summary>
    ///     B1 d: UvAnimatedLayerMask has bit i when ResolveLayerUvAnimation resolves a loop for layer i with a nonzero
    ///     velocity. A controller mapping <c>UVOffset2</c> (layer 1) to a linear loop moving 0.2 a second gives 0b10.
    ///     Near miss (asserted): the same loop with zero velocity resolves (IsResolved true) and gives 0. Packed form
    ///     only (the controller fixture is the packed one Part A's controller tests use).
    /// </summary>
    [Fact]
    public void ResolveLayerStack_MarksTheLayersWithAMovingUvLoop()
    {
        var fixture = new StarfieldCdbFixture();
        AddControllerClasses(fixture);
        var moving = fixture.AddRoot(MaterialPath, 2);
        fixture.AddBlender(moving, 0);
        fixture.Add(UvOffsetController(moving, "UVOffset2", 1f, 0f));
        var still = fixture.AddRoot(@"materials\test\still.mat", 2);
        fixture.AddBlender(still, 0);
        fixture.Add(UvOffsetController(still, "UVOffset2", 0.5f, 0.5f));
        var db = fixture.Parse(false);

        var movingStack = db.ResolveLayerStack(MaterialPath);
        var stillStack = db.ResolveLayerStack(@"materials\test\still.mat");

        Assert.Equal(0b10, movingStack.UvAnimatedLayerMask);
        Assert.True(db.ResolveLayerUvAnimation(@"materials\test\still.mat", 1).IsResolved);
        Assert.Equal(0, stillStack.UvAnimatedLayerMask);
        Assert.True(movingStack.IsResolved);
    }

    /// <summary>
    ///     B22: the directory reader keeps a MaterialPropertyNode whose Binding moves a mask stream: BlenderUVOffset
    ///     with LayerIndex 0 on the root gives one target {mask, 0}, no controller addresses it, nothing is unread, no
    ///     issue, and the component after the directory's nested chunks still pairs (its blend mode reads). Near miss
    ///     (asserted): a FlowUVOffset node beside it yields no target.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_ReadsTheUvBindingNodesOfTheDirectory(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        AddDirectoryClasses(fixture);
        var root = fixture.AddRoot(MaterialPath, 2);
        fixture.Add(BindingDirectory(root, true, ("MaskOffset", "BlenderUVOffset", 0), ("Flow", "FlowUVOffset", 0)));
        var blender = fixture.AddBlender(root, 0);
        fixture.Add(StringValue(blender, "BSMaterial::BlendModeComponent", "Linear"));

        var stack = fixture.Parse(diff).ResolveLayerStack(MaterialPath);

        Assert.Equal([new StarfieldUvBindingTarget(true, 0, "BlenderUVOffset", false)], stack.UvBindings);
        Assert.False(stack.UvBindingsUnread);
        Assert.Empty(stack.Issues);
        Assert.True(stack.IsResolved);
        Assert.Equal(StarfieldLayerBlendMode.Linear, stack.Blenders[0]!.Mode);
    }

    /// <summary>
    ///     B22: a directory the reader cannot read (its Children map chunk is missing) sets UvBindingsUnread, never a
    ///     <c>malformed:</c> issue, and leaves the stream as it was: the database parses and the next component still
    ///     pairs. Near misses: a map read that took the next chunk without checking its type and kept the stream where
    ///     it left it would swallow the BlenderID component's OBJT or DIFF chunk and the database would not parse
    ///     (Parse asserts a database); a malformed mark would make IsResolved false.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_AnUnreadableDirectoryIsUnreadNeverMalformed(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        AddDirectoryClasses(fixture);
        var root = fixture.AddRoot(MaterialPath, 2);
        fixture.Add(BindingDirectory(root, false, ("MaskOffset", "BlenderUVOffset", 0)));
        var blender = fixture.AddBlender(root, 0);
        fixture.Add(StringValue(blender, "BSMaterial::BlendModeComponent", "Linear"));

        var stack = fixture.Parse(diff).ResolveLayerStack(MaterialPath);

        Assert.True(stack.UvBindingsUnread);
        Assert.Empty(stack.UvBindings);
        Assert.Empty(stack.Issues);
        Assert.True(stack.IsResolved);
        Assert.Equal(StarfieldLayerBlendMode.Linear, stack.Blenders[0]!.Mode);
    }

    /// <summary>
    ///     SF-E4 and B6 (test 50 a): MaterialLayerSlotMask has bit k when the effective LayerID slot k (0..4) holds a
    ///     layer with a nonzero MaterialID. Slots {0: A, 1: B, 2: C} with B lacking a MaterialID give 0b101; B's
    ///     MaterialID authored only on B's base object gives 0b111. A gap root (slots 0, 1, 3 and 5) gives 0b1011
    ///     although its list stops at 2 layers, and slot 5 is not counted. Near misses (asserted): Layers.Count is 3 for
    ///     both first roots (the authored count cannot tell them apart); a mask over the list would give 0b11 for the
    ///     gap root; a mask without the 0..4 bound 0b101011.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolveLayerStack_CountsTheLayerSlotsWithAMaterial(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var holed = fixture.AddRoot(MaterialPath, 1);
        fixture.Add(Id(holed, 1, "BSMaterial::LayerID", fixture.Object(StarfieldCdbFixture.LayersRoot)));
        fixture.AddLayer(holed, 2);

        var inherited = fixture.AddRoot(@"materials\test\inherited.mat", 1);
        var layerBase = fixture.Object(StarfieldCdbFixture.LayersRoot);
        fixture.Add(Id(layerBase, 0, "BSMaterial::MaterialID", fixture.Object(StarfieldCdbFixture.MaterialsRoot)));
        fixture.Add(Id(inherited, 1, "BSMaterial::LayerID", fixture.Object(layerBase)));
        fixture.AddLayer(inherited, 2);

        var gapped = fixture.AddRoot(@"materials\test\gapped.mat", 2);
        fixture.AddLayer(gapped, 3);
        fixture.AddLayer(gapped, 5);
        var db = fixture.Parse(diff);

        var holedStack = db.ResolveLayerStack(MaterialPath);
        var inheritedStack = db.ResolveLayerStack(@"materials\test\inherited.mat");
        var gappedStack = db.ResolveLayerStack(@"materials\test\gapped.mat");

        Assert.Equal(0b101, holedStack.MaterialLayerSlotMask);
        Assert.Equal(3, holedStack.Layers.Count);
        Assert.Equal(0b111, inheritedStack.MaterialLayerSlotMask);
        Assert.Equal(3, inheritedStack.Layers.Count);
        Assert.Equal(0b1011, gappedStack.MaterialLayerSlotMask);
        Assert.Equal(2, gappedStack.Layers.Count);
        Assert.True(holedStack.IsResolved);
        Assert.True(inheritedStack.IsResolved);
    }

    private static Component Float(uint owner, uint slot, float value)
    {
        return new Component(owner, slot, "BSMaterial::MaterialParamFloat", F32(value),
            Concat(U16(0), F32(value), U16(0xFFFF)));
    }

    private static Component Bool(uint owner, uint slot, bool value)
    {
        var raw = value ? (byte)1 : (byte)0;
        return new Component(owner, slot, "BSMaterial::ParamBool", [raw], Concat(U16(0), [raw], U16(0xFFFF)));
    }

    /// <summary>
    ///     A MaterialParamFloat cut after two of its four value bytes: packed, two bytes; indexed, the field index and
    ///     two bytes with no 0xFFFF terminator. Neither form can be read.
    /// </summary>
    private static Component TruncatedFloat(uint owner, uint slot, float value)
    {
        var cut = F32(value)[..2];
        return new Component(owner, slot, "BSMaterial::MaterialParamFloat", cut, Concat(U16(0), cut));
    }

    /// <summary>A ParamBool with no value byte: packed, an empty payload; indexed, the field index alone.</summary>
    private static Component TruncatedBool(uint owner, uint slot)
    {
        return new Component(owner, slot, "BSMaterial::ParamBool", [], U16(0));
    }

    /// <summary>
    ///     A one-field component as an indexed DIFF whose first field word is <paramref name="field" />: 0xFFFF alone
    ///     changes no field; another index is followed by four value bytes and the terminator. DIFF only (the packed
    ///     form is empty and unused).
    /// </summary>
    private static Component DiffNamingField(uint owner, uint slot, string className, ushort field)
    {
        if (field == ushort.MaxValue)
        {
            return new Component(owner, slot, className, [], U16(field));
        }

        return new Component(owner, slot, className, [], Concat(U16(field), F32(0.9f), U16(0xFFFF)));
    }

    /// <summary>
    ///     A <c>BSMaterial::TextureReplacement</c>: packed, the Enabled byte and the four floats (only when all four are
    ///     given); indexed, Enabled (field 0) and the components given, in the Color wrapper (field 1, its Value field 0,
    ///     the XMFLOAT4 fields 0..3, then the two wrapper terminators), then the terminator.
    /// </summary>
    private static Component Replacement(
        uint owner,
        uint slot,
        bool enabled,
        float? r = null,
        float? g = null,
        float? b = null,
        float? a = null)
    {
        byte[] flag = [enabled ? (byte)1 : (byte)0];
        byte[] packed = [];
        if (r is { } pr && g is { } pg && b is { } pb && a is { } pa)
        {
            packed = Concat(flag, F32(pr), F32(pg), F32(pb), F32(pa));
        }

        var color = new List<byte[]>();
        float?[] components = [r, g, b, a];
        for (var index = 0; index < components.Length; index++)
        {
            if (components[index] is { } component)
            {
                color.Add(Concat(U16((ushort)index), F32(component)));
            }
        }

        var diff = new List<byte[]> { U16(0), flag };
        if (color.Count > 0)
        {
            diff.Add(U16(1));
            diff.Add(U16(0));
            diff.AddRange(color);
            diff.Add(U16(0xFFFF));
            diff.Add(U16(0xFFFF));
        }

        diff.Add(U16(0xFFFF));
        return new Component(owner, slot, "BSMaterial::TextureReplacement", packed, Concat([.. diff]));
    }

    /// <summary>The controller classes Part A's controller fixture declares (StarfieldMaterialUvAnimationTests).</summary>
    private static void AddControllerClasses(StarfieldCdbFixture fixture)
    {
        fixture.AddClass("BSBind::ControllerComponent", 0, ("upControllers", "Ref"));
        fixture.AddClass("BSBind::Controllers", 0, ("MappingsA", "List"), ("UseRandomOffset", "Bool"));
        fixture.AddClass(
            "BSBind::Controllers::Mapping", 0, ("Address", "BSBind::Address"), ("Controller", "Ref"));
        fixture.AddClass("BSBind::Address", 0, ("Path", "List"));
        fixture.AddClass(
            "BSBind::Float2DCurveController",
            4,
            ("Curve", "BSFloat2DCurve"),
            ("Loop", "Bool"),
            ("Mask", "String"));
        fixture.AddClass("BSFloat2DCurve", 0, ("XCurve", "BSFloatCurve"), ("YCurve", "BSFloatCurve"));
        fixture.AddClass(
            "BSFloatCurve",
            0,
            ("Controls", "List"),
            ("Type", "String"),
            ("DefaultValue", "Float"),
            ("IsSampleInterpolating", "Bool"),
            ("MaxValue", "Float"),
            ("MinValue", "Float"),
            ("MaxInput", "Float"),
            ("InputDistance", "Float"),
            ("Edge", "String"));
        fixture.AddClass("BSFloatCurve::Control", 0, ("Input", "Float"), ("Value", "Float"));
    }

    /// <summary>
    ///     A packed <c>BSBind::ControllerComponent</c> on <paramref name="owner" /> with one mapping: address
    ///     <paramref name="target" />, a looping user Float2DCurveController with period 5 whose X curve holds one point
    ///     (velocity 0) and whose Y curve runs from <paramref name="yStart" /> at 0 to <paramref name="yEnd" /> at 5. The
    ///     nested chunks follow in the order the reader takes them: the mapping list, the address path, the controller's
    ///     USER chunk, then the X and Y control lists.
    /// </summary>
    private static Component UvOffsetController(uint owner, string target, float yStart, float yEnd)
    {
        return new Component(owner, 0, "BSBind::ControllerComponent", [], [], (type, _) =>
            new EmittedComponent(
                Concat(U32(type("BSBind::Controllers")), [0]),
                [
                    Chunk("LIST", Concat(
                        U32(type("BSBind::Controllers::Mapping")),
                        U32(1),
                        U32(type("BSBind::Float2DCurveController")))),
                    Chunk("LIST", Concat(U32(type("String")), U32(1), Str(target))),
                    Chunk("USER", Concat(
                        U32(type("BSBind::Float2DCurveController")),
                        U32(type("BSBind::Float2DCurveController")),
                        CurveBody(0f, 5f),
                        CurveBody(0f, 5f),
                        [1],
                        Str("X;Y"))),
                    Chunk("LIST", Concat(U32(type("BSFloatCurve::Control")), U32(1), F32(0f), F32(0.5f))),
                    Chunk("LIST", Concat(
                        U32(type("BSFloatCurve::Control")),
                        U32(2),
                        F32(0f), F32(yStart),
                        F32(5f), F32(yEnd)))
                ]));
    }

    /// <summary>One packed BSFloatCurve after its Controls list (a sibling LIST chunk, no inline bytes).</summary>
    private static byte[] CurveBody(float defaultValue, float period)
    {
        return Concat(
            Str("Linear"),
            F32(defaultValue),
            [1],
            F32(1f),
            F32(0f),
            F32(period),
            F32(period),
            Str("Clamp"));
    }

    /// <summary>
    ///     The binding directory's classes as the retail database declares them (census r4, explore_directory.txt):
    ///     DirectoryComponent (upDir, a reference), the user class Directory (Name, Children map, SourceDirectoryHash)
    ///     and MaterialPropertyNode (Name, Binding, LayerIndex).
    /// </summary>
    private static void AddDirectoryClasses(StarfieldCdbFixture fixture)
    {
        fixture.AddClass("BSBind::DirectoryComponent", 0, ("upDir", "Ref"));
        fixture.AddClass(
            "BSBind::Directory",
            4,
            ("Name", "String"),
            ("Children", "Map"),
            ("SourceDirectoryHash", "UInt64"));
        fixture.AddClass(
            "BSMaterialBinding::MaterialPropertyNode",
            0,
            ("Name", "String"),
            ("Binding", "String"),
            ("LayerIndex", "UInt16"));
    }

    /// <summary>
    ///     A <c>BSBind::DirectoryComponent</c> on <paramref name="owner" /> whose Directory (a USER chunk, USRD in DIFF
    ///     form) maps each key to a MaterialPropertyNode in a MAPC chunk after it, in the packed or indexed form of the
    ///     database. Without <paramref name="withMap" /> the MAPC chunk is left out, so the directory cannot be read.
    /// </summary>
    private static Component BindingDirectory(
        uint owner,
        bool withMap,
        params (string Key, string Binding, ushort LayerIndex)[] nodes)
    {
        return new Component(owner, 0, "BSBind::DirectoryComponent", [], [], (type, diff) =>
        {
            var directory = U32(type("BSBind::Directory"));
            var payload = diff ? Concat(U16(0), directory, U16(0xFFFF)) : directory;
            var user = diff
                ? Chunk("USRD", Concat(directory, directory, U16(1), U16(0xFFFF)))
                : Chunk("USER", Concat(directory, directory, Str(string.Empty), U32(0), U32(0)));
            var pairs = new List<byte[]> { U32(type("String")), U32(type("Ref")), U32((uint)nodes.Length) };
            foreach (var (key, binding, layerIndex) in nodes)
            {
                pairs.Add(Str(key));
                pairs.Add(U32(type("BSMaterialBinding::MaterialPropertyNode")));
                pairs.Add(diff
                    ? Concat(U16(0), Str(key), U16(1), Str(binding), U16(2), U16(layerIndex), U16(0xFFFF))
                    : Concat(Str(key), Str(binding), U16(layerIndex)));
            }

            var trailing = new List<byte[]> { user };
            if (withMap)
            {
                trailing.Add(Chunk("MAPC", Concat([.. pairs])));
            }

            return new EmittedComponent(payload, trailing);
        });
    }
}
