using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Materials;

/// <summary>
///     Pins <see cref="StarfieldMaterialDatabase.ResolveLayerStack" /> and
///     <see cref="StarfieldMaterialDatabase.BuildLayerStackCensus" /> (SF-LAYERS R1 to R3) on synthetic compiled
///     databases. The builder is this class's own (review finding D7): canonical type roots under
///     <c>materials\layered\root</c>, then roots, layers, layer materials, texture sets, UV streams and blenders, with
///     every component in packed OBJT or indexed DIFF form.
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
        var fixture = new CdbFixture();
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
        var fixture = new CdbFixture();
        var root = fixture.AddRoot(MaterialPath, 3);
        var first = fixture.AddBlender(root, 0);
        fixture.Add(Float(first, 2, 0.25f));
        fixture.Add(Float(first, 4, 0.75f));
        fixture.Add(Bool(first, 0, true));
        fixture.Add(Bool(first, 5, false));
        fixture.Add(StringValue(first, "BSMaterial::MRTextureFile", @"Data\Textures\Test\blend_mask.dds"));
        fixture.Add(StringValue(first, "BSMaterial::ColorChannelTypeComponent", "Blue"));
        var baseBlender = fixture.Object(CdbFixture.BlendersRoot);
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
        var fixture = new CdbFixture();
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
        var fixture = new CdbFixture();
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
        var fixture = new CdbFixture();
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
        var fixture = new CdbFixture();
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
        var fixture = new CdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var stream = fixture.Object(CdbFixture.UvStreamsRoot);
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
        var fixture = new CdbFixture();
        var root = fixture.AddRoot(MaterialPath, 1);
        fixture.AddLayer(root, 1, CdbFixture.MaterialsRoot);

        var stack = fixture.Parse(false).ResolveLayerStack(MaterialPath);

        Assert.False(stack.IsResolved);
        Assert.Contains(stack.Issues, issue => issue.StartsWith("malformed:", StringComparison.Ordinal));
    }

    [Fact]
    public void ResolveLayerStack_UnknownPathIsUnresolvedWithoutIssues()
    {
        var fixture = new CdbFixture();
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
        var fixture = new CdbFixture();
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
        var fixture = new CdbFixture();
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
        var fixture = new CdbFixture();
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
        fixture.Add(Float(CdbFixture.BlendersRoot, 0, 0.25f));
        fixture.AddBlender(one, 0, CdbFixture.MaterialsRoot);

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
        var fixture = new CdbFixture();
        var two = fixture.AddRoot(@"materials\test\two.mat", 2);
        var baseBlender = fixture.Object(CdbFixture.BlendersRoot);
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
        var fixture = new CdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var baseBlender = fixture.Object(CdbFixture.BlendersRoot);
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
        var fixture = new CdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var baseBlender = fixture.Object(CdbFixture.BlendersRoot);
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
        var fixture = new CdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var baseBlender = fixture.Object(CdbFixture.BlendersRoot);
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
        var fixture = new CdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var baseBlender = fixture.Object(CdbFixture.BlendersRoot);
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
        var fixture = new CdbFixture();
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
        var fixture = new CdbFixture();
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
        var fixture = new CdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var baseBlender = fixture.Object(CdbFixture.BlendersRoot);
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
        var fixture = new CdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var baseBlender = fixture.Object(CdbFixture.BlendersRoot);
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
        var fixture = new CdbFixture();
        var root = fixture.AddRoot(MaterialPath, 2);
        var baseBlender = fixture.Object(CdbFixture.BlendersRoot);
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

    private static Component Id(uint owner, uint slot, string className, uint value)
    {
        return new Component(owner, slot, className, U32(value), Concat(U16(0), U16(0), U32(value)));
    }

    private static Component StringValue(uint owner, string className, string value, uint slot = 0)
    {
        return new Component(owner, slot, className, Str(value), Concat(U16(0), Str(value), U16(0xFFFF)));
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

    private static byte[] Chunk(string tag, byte[] body)
    {
        return Concat(Encoding.ASCII.GetBytes(tag), U32((uint)body.Length), body);
    }

    private static byte[] Str(string value)
    {
        return Concat(U16((ushort)value.Length), Encoding.ASCII.GetBytes(value));
    }

    private static byte[] F32(float value)
    {
        return BitConverter.GetBytes(value);
    }

    private static byte[] U32(uint value)
    {
        return BitConverter.GetBytes(value);
    }

    private static byte[] U16(ushort value)
    {
        return BitConverter.GetBytes(value);
    }

    private static byte[] Concat(params byte[][] parts)
    {
        var result = new List<byte>();
        foreach (var part in parts)
        {
            result.AddRange(part);
        }

        return [.. result];
    }

    private readonly record struct Component(uint Owner, uint Slot, string ClassName, byte[] Packed, byte[] Diff);

    /// <summary>
    ///     A compiled-database builder: 21-byte ObjectInfo records, a ComponentInfo table and one payload chunk per
    ///     component in table order (the database pairs them positionally).
    /// </summary>
    private sealed class CdbFixture
    {
        internal const uint LayeredMaterialsRoot = 1;
        internal const uint LayersRoot = 2;
        internal const uint MaterialsRoot = 3;
        internal const uint TextureSetsRoot = 4;
        internal const uint BlendersRoot = 5;
        internal const uint UvStreamsRoot = 6;

        private static readonly string[] ClassNames =
        [
            "BSComponentDB2::DBFileIndex::ObjectInfo",
            "BSComponentDB2::DBFileIndex::ComponentInfo",
            "BSMaterial::LayerID",
            "BSMaterial::BlenderID",
            "BSMaterial::MaterialID",
            "BSMaterial::TextureSetID",
            "BSMaterial::UVStreamID",
            "BSMaterial::Channel",
            "BSMaterial::MRTextureFile",
            "BSMaterial::BlendModeComponent",
            "BSMaterial::MaterialParamFloat",
            "BSMaterial::ParamBool",
            "BSMaterial::BlendParamFloat",
            "BSMaterial::ColorChannelTypeComponent",
            "BSMaterial::MaterialOverrideColorTypeComponent"
        ];

        private readonly List<(uint Id, uint Base, string? Path)> _objects = [];
        private readonly List<Component> _components = [];
        private uint _next = 100;

        internal CdbFixture()
        {
            _objects.Add((LayeredMaterialsRoot, 0, @"materials\layered\root\layeredmaterials.mat"));
            _objects.Add((LayersRoot, 0, @"materials\layered\root\layers.mat"));
            _objects.Add((MaterialsRoot, 0, @"materials\layered\root\materials.mat"));
            _objects.Add((TextureSetsRoot, 0, @"materials\layered\root\texturesets.mat"));
            _objects.Add((BlendersRoot, 0, @"materials\layered\root\blenders.mat"));
            _objects.Add((UvStreamsRoot, 0, @"materials\layered\root\uvstreams.mat"));
        }

        /// <summary>(root, layer slot) to the layer object.</summary>
        internal Dictionary<(uint Root, int Slot), uint> Layers { get; } = [];

        /// <summary>(root, layer slot) to the layer's material object.</summary>
        internal Dictionary<(uint Root, int Slot), uint> Materials { get; } = [];

        internal uint Object(uint baseId, string? path = null)
        {
            var id = _next++;
            _objects.Add((id, baseId, path));
            return id;
        }

        internal void Add(Component component)
        {
            _components.Add(component);
        }

        /// <summary>A file-backed root with layers 0 .. count - 1, each with a material and a texture set.</summary>
        internal uint AddRoot(string path, int layerCount)
        {
            var root = Object(LayeredMaterialsRoot, path);
            for (var slot = 0; slot < layerCount; slot++)
            {
                AddLayer(root, slot);
            }

            return root;
        }

        /// <summary>One layer at <paramref name="slot" />: layer, material and texture set with color and normal.</summary>
        internal uint AddLayer(uint root, int slot, uint layerBase = LayersRoot)
        {
            var layer = Object(layerBase);
            var material = Object(MaterialsRoot);
            var textureSet = Object(TextureSetsRoot);
            Add(Id(root, (uint)slot, "BSMaterial::LayerID", layer));
            Add(Id(layer, 0, "BSMaterial::MaterialID", material));
            Add(Id(material, 0, "BSMaterial::TextureSetID", textureSet));
            Add(StringValue(textureSet, "BSMaterial::MRTextureFile", $@"Data\Textures\Test\l{slot}_color.dds"));
            Add(StringValue(textureSet, "BSMaterial::MRTextureFile", $@"Data\Textures\Test\l{slot}_normal.dds", 1));
            Layers[(root, slot)] = layer;
            Materials[(root, slot)] = material;
            return layer;
        }

        /// <summary>A blender object under <paramref name="baseId" /> linked at BlenderID <paramref name="slot" />.</summary>
        internal uint AddBlender(uint root, int slot, uint baseId = BlendersRoot)
        {
            var blender = Object(baseId);
            Add(Id(root, (uint)slot, "BSMaterial::BlenderID", blender));
            return blender;
        }

        internal StarfieldMaterialDatabase Parse(bool diff)
        {
            return Assert.IsType<StarfieldMaterialDatabase>(StarfieldMaterialDatabase.Parse(Build(diff)));
        }

        private byte[] Build(bool diff)
        {
            var offsets = new Dictionary<string, uint>(StringComparer.Ordinal);
            var strings = new List<byte>();
            foreach (var className in ClassNames)
            {
                offsets[className] = (uint)strings.Count;
                strings.AddRange(Encoding.ASCII.GetBytes(className));
                strings.Add(0);
            }

            var chunks = new List<byte[]>
            {
                Chunk("CLAS", Concat(U32(offsets["BSComponentDB2::DBFileIndex::ObjectInfo"]), U32(1), U16(0), U16(4)))
            };

            var objects = new List<byte>();
            objects.AddRange(U32(offsets["BSComponentDB2::DBFileIndex::ObjectInfo"]));
            objects.AddRange(U32((uint)_objects.Count));
            foreach (var (id, baseId, path) in _objects)
            {
                var resource = path is null ? default : StarfieldMaterialDatabase.ComputeResourceId(path);
                objects.AddRange(Concat(
                    U32(resource.File), U32(resource.Ext), U32(resource.Dir), U32(id), U32(baseId), [1]));
            }

            chunks.Add(Chunk("LIST", [.. objects]));

            var table = new List<byte>();
            table.AddRange(U32(offsets["BSComponentDB2::DBFileIndex::ComponentInfo"]));
            table.AddRange(U32((uint)_components.Count));
            foreach (var component in _components)
            {
                table.AddRange(U32(component.Owner));
                table.AddRange(U32(component.Slot));
            }

            chunks.Add(Chunk("LIST", [.. table]));
            foreach (var component in _components)
            {
                chunks.Add(Chunk(diff ? "DIFF" : "OBJT", Concat(
                    U32(offsets[component.ClassName]),
                    diff ? component.Diff : component.Packed)));
            }

            var file = new List<byte>();
            file.AddRange(Encoding.ASCII.GetBytes("BETH"));
            file.AddRange(U32(8));
            file.AddRange(U32(4));
            file.AddRange(U32((uint)chunks.Count + 2));
            file.AddRange(Encoding.ASCII.GetBytes("STRT"));
            file.AddRange(U32((uint)strings.Count));
            file.AddRange(strings);
            foreach (var chunk in chunks)
            {
                file.AddRange(chunk);
            }

            return [.. file];
        }
    }
}
