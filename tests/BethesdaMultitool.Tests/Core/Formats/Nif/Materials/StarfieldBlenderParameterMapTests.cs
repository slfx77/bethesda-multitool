using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Materials.StarfieldCdbFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Materials;

/// <summary>
///     Pins <see cref="StarfieldBlenderParameterMap" /> (SF-LAYERS Part B, N1): SF-E2a's parameter table, the code
///     root's values, the gap descriptor, the game's drawn count (SF-E4), eligibility (B1), the constants of SF-E3 and
///     the CPU mirrors of the shader's tint and color-space arithmetic. Stacks are built directly (one helper, whose
///     MaterialLayerSlotMask defaults to every authored layer, RESOLUTIONS U14) or, where the value comes from the
///     database, through <see cref="StarfieldCdbFixture" />. The owner choices are the answers read in Starfield.exe
///     November 12 (part-b2), plants drawn standing still (SF-PLANTS-STILL).
/// </summary>
public sealed class StarfieldBlenderParameterMapTests
{
    private const string MaterialPath = @"materials\test\stack.mat";
    private const string OtherPath = @"materials\test\other.mat";

    private const string DefaultsOnlyLayer1 =
        "defaults-only-layer: layer 1 has no color, normal or mask of its own and its mixer takes the root values " +
        "(a template's empty layer; black over the albedo)";

    /// <summary>The note a drawn VegetationStandard2Layer stack carries first (SF-PLANTS-STILL), spelled out.</summary>
    private const string WindLiteral =
        "wind: not drawn, the plant stands still (Read: the game moves its positions in the wind and keeps the stored mesh only with no wind or past its fade distance)";

    /// <summary>The note a draw with a layer or mask on UV channel Two carries once (part-b2, 8.4).</summary>
    private const string SecondUvNote =
        "uv-second-set: no second UV set on the mesh; channel Two reads the game's default (0, 1) (Read)";

    /// <summary>
    ///     A mesh with raw UVs, no base loop, a complete or absent COLOR stream (an absent one draws white paint,
    ///     part-b2) and no second UV set (channel Two reads the game's default (0, 1), part-b2): every database-side
    ///     check decides.
    /// </summary>
    private static readonly StarfieldLayerStackBaseFacts Raw = new(
        MeshUvTransformed: false,
        BaseUvAnimated: false,
        HasCompleteOrNoVertexColors: true,
        HasSecondUvSet: false);

    /// <summary>
    ///     Test 1 (SF-E2a row 7): all 64 combinations of ParamBool 0, 3, 4, 1, 2, 6 give bits 0..5 in that order. Near
    ///     miss (asserted): "bool k to bit k" agrees on exactly 8 of the 64 (b1 = b3, b2 = b4, b6 = 0).
    /// </summary>
    [Fact]
    public void Channels_FollowTheReadPermutation()
    {
        var agreements = 0;
        for (var word = 0; word < 64; word++)
        {
            var b0 = (word & 1) != 0;
            var b3 = (word & 2) != 0;
            var b4 = (word & 4) != 0;
            var b1 = (word & 8) != 0;
            var b2 = (word & 16) != 0;
            var b6 = (word & 32) != 0;
            bool?[] bools = [b0, b1, b2, b3, b4, false, b6, false];

            var channels = StarfieldBlenderParameterMap.PackChannels(bools);

            Assert.Equal((uint)word, channels);
            var boolKBitK = (b0 ? 1u : 0u) | (b1 ? 2u : 0u) | (b2 ? 4u : 0u) | (b3 ? 8u : 0u) | (b4 ? 16u : 0u);
            if (boolKBitK == channels)
            {
                agreements++;
            }
        }

        Assert.Equal(8, agreements);
    }

    /// <summary>
    ///     Test 2 (SF-E2a rows 1, 2): flags bit 0 = ParamBool 5, bit 1 = ParamBool 7. Near miss (asserted): table (A),
    ///     bool 0 the vertex flag and bool 1 the detail flag, differs on (b5, b7) = (1, 0) with b0 = 0.
    /// </summary>
    [Theory]
    [InlineData(false, false, 0u)]
    [InlineData(false, true, 2u)]
    [InlineData(true, false, 1u)]
    [InlineData(true, true, 3u)]
    public void Flags_AreBool5AndBool7(bool b5, bool b7, uint expected)
    {
        bool?[] bools = [false, false, false, false, false, b5, false, b7];

        var flags = StarfieldBlenderParameterMap.PackFlags(bools);

        Assert.Equal(expected, flags);
        if (b5 && !b7)
        {
            var tableA = (bools[0] == true ? 1u : 0u) | (bools[1] == true ? 2u : 0u);
            Assert.NotEqual(tableA, flags);
        }
    }

    /// <summary>
    ///     Test 3 (SF-E2a rows 5, 8, 9): intensity = float 4, P = float 2, C = float 3, raw. Near misses (asserted):
    ///     table (A) (intensity 0.11, P 0.44, C 0.55) and the CK's display of C (1 - C = 0.56).
    /// </summary>
    [Fact]
    public void Floats_AreIntensityFourPositionTwoContrastThree()
    {
        var blender = Blender(0) with { Floats = [0.11f, 0.22f, 0.33f, 0.44f, 0.55f] };

        var input = StarfieldBlenderParameterMap.MapBlender(blender);

        Assert.Equal(0.55f, input.Intensity);
        Assert.Equal(0.33f, input.Position);
        Assert.Equal(0.44f, input.Contrast);
        Assert.NotEqual(0.11f, input.Intensity);
        Assert.NotEqual(0.44f, input.Position);
        Assert.NotEqual(0.55f, input.Contrast);
        Assert.NotEqual(1f - 0.44f, input.Contrast);
    }

    /// <summary>
    ///     Test 4 (SF-E2a row 3): a stored Height becomes Linear, so mask 1, intensity 0.5, base 0.2 and layer 0.8 merge
    ///     to 0.5. Near miss (asserted): Part A's OperatorFor(Height) = 0 leaves the base 0.2.
    /// </summary>
    [Fact]
    public void Height_BecomesLinear()
    {
        var blender = Blender(0) with
        {
            Mode = StarfieldLayerBlendMode.Height,
            Floats = [null, null, null, null, 0.5f]
        };

        var input = StarfieldBlenderParameterMap.MapBlender(blender);

        Assert.Equal(StarfieldMergeOperator.Linear, input.Operator);
        Assert.Equal(0.5f, MergedRed(0.2f, 0.8f, input), 1e-6f);
        var shaderSwitch = input with { Operator = StarfieldLayerMergeRules.OperatorFor(StarfieldLayerBlendMode.Height) };
        Assert.Equal(0.2f, MergedRed(0.2f, 0.8f, shaderSwitch), 1e-6f);
    }

    /// <summary>
    ///     Test 5 (B4): a blender with no authored component maps to the code root's values (Linear, flags 0,
    ///     intensity 1, channels 63, P 0.5, C 1, Red, white mask) and covers its base. Near miss (asserted): the getter
    ///     fallbacks (intensity 0, channels 0) leave the base unchanged.
    /// </summary>
    [Fact]
    public void Unauthored_TakesTheRootValues()
    {
        var input = StarfieldBlenderParameterMap.MapBlender(Blender(0));

        Assert.Equal(
            new StarfieldMergeBlenderInput(StarfieldMergeOperator.Linear, 0u, 1f, 1f, 63u, 0.5f, 1f, 0),
            input);
        Assert.Equal(StarfieldBlenderParameterMap.RootDescriptor, input);
        Assert.Equal(0.8f, MergedRed(0.2f, 0.8f, input), 1e-6f);
        var getterFallbacks = input with { Intensity = 0f, Channels = 0u };
        Assert.Equal(0.2f, MergedRed(0.2f, 0.8f, getterFallbacks), 1e-6f);
    }

    /// <summary>
    ///     Test 6 (SF-E2a row 4): an absent mask is white, so Linear with intensity 0.7 merges 0.2 and 0.8 to 0.62. Near
    ///     miss (asserted): a heap-0 mask (m 0) leaves 0.2.
    /// </summary>
    [Fact]
    public void AbsentMask_IsWhite()
    {
        var blender = Blender(0) with
        {
            Mode = StarfieldLayerBlendMode.Linear,
            Floats = [null, null, null, null, 0.7f]
        };

        var input = StarfieldBlenderParameterMap.MapBlender(blender);

        Assert.Equal(1f, input.Mask);
        Assert.Equal(0.62f, MergedRed(0.2f, 0.8f, input), 1e-6f);
        Assert.Equal(0.2f, MergedRed(0.2f, 0.8f, input with { Mask = 0f }), 1e-6f);
    }

    /// <summary>
    ///     Test 7 (B2, B5): three layers with a material, BlenderID slot 1 only: c = 1, descriptor 0 is the gap descriptor
    ///     (Additive, flags 1, intensity 1, channels 0x3B, P 0, C 0, Red, white mask), n = 2 and layer 2 is past the
    ///     count. Near misses (asserted): Part A's layer-keyed view (slot 1's blender mixing layer 2) and October's SA-4
    ///     (layer 1 skipped, no descriptor).
    /// </summary>
    [Fact]
    public void GapSlot_TakesTheDescriptorInitialValues()
    {
        var x = Blender(1) with { Mode = StarfieldLayerBlendMode.PositionContrast };
        var stack = Stack(3, [null, x]);

        var draw = Draw(stack);

        Assert.Equal(0b10, stack.BlenderSlotMask);
        Assert.Equal(2, draw.DrawnCount);
        Assert.Single(draw.Blenders);
        Assert.Equal(
            new StarfieldMergeBlenderInput(StarfieldMergeOperator.Additive, 1u, 1f, 1f, 0x3Bu, 0f, 0f, 0),
            draw.Blenders[0].Input);
        Assert.Equal(StarfieldBlenderParameterMap.GapDescriptor, draw.Blenders[0].Input);
        Assert.Equal(0xFFFFFFFFu, draw.Blenders[0].MaskConstant);
        Assert.NotEqual(StarfieldBlenderParameterMap.MapBlender(x), draw.Blenders[0].Input);
        Assert.Equal(2, draw.Layers.Count);
        Assert.Contains("past-count: layers 2..2 not drawn (the game's cut, Read)", draw.Notes);
    }

    /// <summary>
    ///     Test 8 (B2): three layers, BlenderID slots 0 and 2: c = 2, so n = 3; descriptor 0 is slot 0's blender and
    ///     descriptor 1 (slot 1 empty) the gap descriptor, which mixes layer 2. Near miss (asserted): counting slots
    ///     0..L - 2 only (c = 1) would stop at n = 2 with layer 2 past the count.
    /// </summary>
    [Fact]
    public void ExtraSlots_CountTowardTheDescriptorCount()
    {
        var a = Blender(0) with { Mode = StarfieldLayerBlendMode.Additive };
        var stack = Stack(3, [a, null], blenderSlotMask: 0b101);

        var draw = Draw(stack);

        Assert.Equal(3, draw.DrawnCount);
        Assert.Equal(3, draw.Layers.Count);
        Assert.Equal(2, draw.Blenders.Count);
        Assert.Equal(StarfieldBlenderParameterMap.MapBlender(a), draw.Blenders[0].Input);
        Assert.Equal(StarfieldBlenderParameterMap.GapDescriptor, draw.Blenders[1].Input);
        Assert.DoesNotContain(draw.Notes, note => note.StartsWith("past-count:", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Test 9 (B6): four layers with a material and BlenderID slot 0 only: n = min(4, 1 + 1, 4) = 2, and the notes
    ///     say the layers past it are the game's cut (Read). Near miss (asserted): n = 4 with the missing blenders
    ///     skipped.
    /// </summary>
    [Fact]
    public void PastCount_StopsTheMerge()
    {
        var stack = Stack(4, [Blender(0), null, null]);

        var draw = Draw(stack);

        Assert.Equal(2, StarfieldBlenderParameterMap.ReadLayerCount(stack));
        Assert.Equal(2, draw.DrawnCount);
        Assert.Equal(2, draw.Layers.Count);
        Assert.Single(draw.Blenders);
        Assert.NotEqual(4, draw.DrawnCount);
        Assert.Contains("past-count: layers 2..3 not drawn (the game's cut, Read)", draw.Notes);

        // Revision 4c's near miss, kept as a comment (RESOLUTIONS U15): the authored count with the cap 5,
        // min(Layers.Count & 15, 5, c + 1) = min(4, 5, 2), also gives 2 here; a hand-written copy of that superseded
        // formula would test no production code.
    }

    /// <summary>
    ///     Test 10 (B11): the TextureSet's float 0 clamped to [0, 1]; 1 when absent. Near misses (asserted): a constant
    ///     1 (the 0.5 case) and the zero fallback (the absent case). Through TryBuild, an authored 1.7 draws 1.
    /// </summary>
    [Fact]
    public void NormalIntensity_IsTheTextureSetFloatZeroClamped()
    {
        Assert.Equal(1f, StarfieldBlenderParameterMap.NormalIntensity(1.7f));
        Assert.Equal(0f, StarfieldBlenderParameterMap.NormalIntensity(-0.2f));
        Assert.Equal(1f, StarfieldBlenderParameterMap.NormalIntensity(null));
        Assert.Equal(0.5f, StarfieldBlenderParameterMap.NormalIntensity(0.5f));
        Assert.NotEqual(1f, StarfieldBlenderParameterMap.NormalIntensity(0.5f));
        Assert.NotEqual(0f, StarfieldBlenderParameterMap.NormalIntensity(null));

        var stack = WithLayer(Stack(2), 1, Layer(1) with { NormalIntensity = 1.7f });
        var half = WithLayer(Stack(2), 1, Layer(1) with { NormalIntensity = 0.5f });

        Assert.Equal(1f, Draw(stack).Layers[1].NormalIntensity);
        Assert.Equal(0.5f, Draw(half).Layers[1].NormalIntensity);
        Assert.Equal(1f, Draw(half).Layers[0].NormalIntensity);
    }

    /// <summary>
    ///     Test 11 (B10, SF-E2a rows 16, 17): the CPU decodes a constant tint from sRGB and stores bytes: 0.5 is 55,
    ///     0.23408 is 11, alpha 0.5 is 128 (half to even), and 0.04045 encodes to 1 (no claim about the strict compare).
    ///     Near miss (asserted): BMT's NifSkope polynomial, today's constant stream, gives 12 at 0.23408.
    /// </summary>
    [Fact]
    public void ConstantTint_FollowsTheCpuRule()
    {
        var word = StarfieldBlenderParameterMap.EncodeConstantTint(new Vector4(0.5f, 0.23408f, 0.04045f, 0.5f));

        Assert.Equal(55u, word & 0xFF);
        Assert.Equal(11u, (word >> 8) & 0xFF);
        Assert.Equal(1u, (word >> 16) & 0xFF);
        Assert.Equal(128u, word >> 24);

        var today = new StarfieldMaterialColorPolicy(
            true,
            false,
            StarfieldMaterialColorOverrideMode.Multiply,
            new Vector4(0.23408f, 0.23408f, 0.23408f, 1f)).ResolveSupportedVertexColors(null, 1);
        Assert.NotNull(today);
        Assert.Equal(12, today[0]);
        Assert.NotEqual((byte)((word >> 8) & 0xFF), today[0]);

        var tinted = Layer(1) with
        {
            Tint = new StarfieldMaterialColorPolicy(
                true,
                false,
                StarfieldMaterialColorOverrideMode.Multiply,
                new Vector4(0.5f, 0.23408f, 0.04045f, 0.5f))
        };
        var draw = Draw(WithLayer(Stack(2), 1, tinted));
        Assert.Equal(word, draw.Layers[1].TintRgba8);
        Assert.False(draw.Layers[1].TintLerp);
        Assert.True(draw.Layers[0].TintLerp);
        Assert.Contains("tint-mode: +28 bit Inferred", draw.Notes);
    }

    /// <summary>
    ///     Test 12 (B10, C11): the tint source is the LAYER material's ParamBool 0; the shader decodes the vertex color by
    ///     C11 (byte 128 gives 0x3E5D0467). Near miss (asserted): a blender's ParamBool 0 set tints nothing.
    /// </summary>
    [Fact]
    public void TintSource_IsTheLayerMaterialParamBoolZero()
    {
        var vertexTinted = Layer(1) with
        {
            Tint = new StarfieldMaterialColorPolicy(
                true,
                true,
                StarfieldMaterialColorOverrideMode.Lerp,
                new Vector4(1f, 1f, 1f, 0f))
        };
        var draw = Draw(WithLayer(Stack(2), 1, vertexTinted));

        Assert.True(draw.Layers[1].TintFromVertex);
        Assert.Equal(0u, draw.Layers[1].TintRgba8);
        Assert.False(draw.Layers[0].TintFromVertex);
        Assert.Equal(
            0x3E5D0467u,
            BitConverter.SingleToUInt32Bits(StarfieldLayerMergeRules.DecodeVertexTint(128f / 255f)));

        var blenderBool = Stack(2, [Blender(0) with { Bools = [true, null, null, null, null, null, null, null] }]);
        var blenderDraw = Draw(blenderBool);
        Assert.False(blenderDraw.Layers[1].TintFromVertex);
        Assert.False(blenderDraw.Layers[0].TintFromVertex);
    }

    /// <summary>
    ///     Test 13 (B1): one fixture per reason, each refused with its reason's prefix, with the admitted near misses the
    ///     design names. The enabled replacement mask with R 0x80 and B 0x40 is admitted with its constant, and no
    ///     reason starts with <c>mask-replacement:</c> (B1 i retired) and none with <c>no-vertex-colors:</c> (B1 h
    ///     deleted, part-b2: test 3). Five fixtures fail two checks each and pin the order (c's model before its route,
    ///     b before c, c before d, d before e, f before g); swapping any pair changes the exact text. B1 u (channel
    ///     Two, Zero and Three) and its order (d before u, u before e, u before g) are part-b2 test 4.
    /// </summary>
    [Fact]
    public void Eligibility_RefusesWithItsReason()
    {
        // a. Part A's issues and an unresolved stack.
        var unresolvedFloat = Stack(2, [Blender(0) with { Floats = [null, null, null, null, null] }]) with
        {
            IsResolved = false,
            Issues =
            [
                "malformed: blender slot 0 (object 200) BSMaterial::MaterialParamFloat 4 is unresolved: the nearest component, on object 200, cannot be read"
            ]
        };
        Assert.StartsWith("malformed:", Refusal(unresolvedFloat), StringComparison.Ordinal);
        Assert.StartsWith(
            "malformed:",
            Refusal(Stack(2) with { IsResolved = false }),
            StringComparison.Ordinal);

        // b.
        Assert.StartsWith("no-blender:", Refusal(Stack(2, [null])), StringComparison.Ordinal);
        Assert.StartsWith(
            "one-layer:",
            Refusal(Stack(2, materialLayerSlotMask: 0b01)),
            StringComparison.Ordinal);
        Assert.StartsWith(
            "layer-slots:",
            Refusal(Stack(3, shaderModel: "3LayerStandard", materialLayerSlotMask: 0b101)),
            StringComparison.Ordinal);

        // c. The model, then the route (RESOLUTIONS U5); plants drawn standing still (SF-PLANTS-STILL).
        var eye = Refusal(Stack(2, shaderModel: "Eye1Layer"));
        Assert.StartsWith("shader-model:", eye, StringComparison.Ordinal);
        Assert.Contains("is not a model BMT draws through the layered merge", eye, StringComparison.Ordinal);
        Draw(Stack(2, shaderModel: "VegetationStandard2Layer"));
        Draw(Stack(2, shaderModel: "2LayerStandard"));
        Assert.Equal(
            "shader-model: 2LayerStandard is on the Effect route; only its Deferred draw is read",
            Refusal(Stack(2) with { ShaderRoute = StarfieldMaterialShaderRoute.Effect }));

        // d.
        Assert.StartsWith(
            "uv-animation:",
            Refusal(WithLayer(Stack(2), 1, Layer(1) with { IsFlipbook = true })),
            StringComparison.Ordinal);
        Assert.StartsWith(
            "uv-animation:",
            Refusal(Stack(2), Raw with { BaseUvAnimated = true }),
            StringComparison.Ordinal);
        Assert.StartsWith(
            "uv-animation:",
            Refusal(Stack(2) with { UvAnimatedLayerMask = 0b10 }),
            StringComparison.Ordinal);
        var pastLoop = Stack(3, [Blender(0), null], shaderModel: "3LayerStandard") with { UvAnimatedLayerMask = 0b100 };
        Assert.Equal(2, Draw(pastLoop).DrawnCount);
        Assert.StartsWith(
            "uv-base:",
            Refusal(Stack(2), Raw with { MeshUvTransformed = true }),
            StringComparison.Ordinal);
        var ownBaseStream = WithLayer(
            Stack(2),
            0,
            Layer(0) with
            {
                Uv = new StarfieldMaterialUvStream(
                    new Vector2(2f, 2f),
                    new Vector2(0.1f, 0.1f),
                    StarfieldMaterialUvChannel.One,
                    StarfieldMaterialTextureAddressMode.Clamp)
            });
        Assert.True(Draw(ownBaseStream).Layers[0].Clamp);

        // e.
        Assert.StartsWith(
            "address-mirror:",
            Refusal(WithLayer(
                Stack(2),
                1,
                Layer(1) with
                {
                    Uv = StarfieldMaterialUvStream.Identity with
                    {
                        AddressMode = StarfieldMaterialTextureAddressMode.Mirror
                    }
                })),
            StringComparison.Ordinal);
        var mirrorMask = Blender(0) with
        {
            Uv = StarfieldMaterialUvStream.Identity with { AddressMode = StarfieldMaterialTextureAddressMode.Mirror }
        };
        Assert.Equal("address-mirror: mask 0 addresses Mirror", Refusal(Stack(2, [mirrorMask])));

        // f. Channel 63 swaps textures; channel 2 (normal only) is admitted.
        var combine = Blender(0) with { Mode = StarfieldLayerBlendMode.CharacterCombine };
        Assert.StartsWith("character-combine:", Refusal(Stack(2, [combine])), StringComparison.Ordinal);
        var normalOnly = combine with { Bools = [false, false, false, true, false, false, false, false] };
        Assert.Equal(2u, StarfieldBlenderParameterMap.MapBlender(normalOnly).Channels);
        Draw(Stack(2, [normalOnly]));

        // f reads only the descriptors 0 .. n - 2: CharacterCombine 63 in BlenderID slot 1 is admitted when slot 1 is
        // not set (c 1, n 2) and when it is set but past the count (L_m 2, n 2); counted (L_m 3, n 3) it refuses.
        var combineInSlotOne = Blender(1) with { Mode = StarfieldLayerBlendMode.CharacterCombine };
        Assert.Equal(
            2,
            Draw(Stack(3, [Blender(0), combineInSlotOne], shaderModel: "3LayerStandard", blenderSlotMask: 0b1))
                .DrawnCount);
        var combinePastCount = Stack(
            3,
            [Blender(0), combineInSlotOne],
            shaderModel: "3LayerStandard",
            materialLayerSlotMask: 0b011);
        Assert.Equal(0b11, combinePastCount.BlenderSlotMask);
        Assert.Equal(2, Draw(combinePastCount).DrawnCount);
        Assert.Equal(
            "character-combine: descriptor 1 swaps the layer's textures (channel bits 63)",
            Refusal(combinePastCount with { MaterialLayerSlotMask = 0b111 }));

        // g.
        Assert.StartsWith(
            "vertex-colors:",
            Refusal(Stack(2), Raw with { HasCompleteOrNoVertexColors = false }),
            StringComparison.Ordinal);

        // The order a to g: each fixture fails two checks and is refused by the earlier one. Eye1Layer on the Effect
        // route keeps the model's text (the model before the route).
        Assert.Equal(
            "shader-model: Eye1Layer is not a model BMT draws through the layered merge",
            Refusal(Stack(2, shaderModel: "Eye1Layer") with
            {
                ShaderRoute = StarfieldMaterialShaderRoute.Effect
            }));
        Assert.Equal(
            "one-layer: the game counts 1 layer(s) with a material and draws its single-layer program",
            Refusal(Stack(2, shaderModel: "Eye1Layer", materialLayerSlotMask: 0b01)));
        Assert.Equal(
            "shader-model: 1LayerStandard is category 6 but off the list (a count above 1 is not measured for it)",
            Refusal(WithLayer(Stack(2, shaderModel: "1LayerStandard"), 1, Layer(1) with { IsFlipbook = true })));
        Assert.Equal(
            "uv-animation: layer 1 is a flipbook",
            Refusal(WithLayer(
                Stack(2),
                1,
                Layer(1) with
                {
                    IsFlipbook = true,
                    Uv = StarfieldMaterialUvStream.Identity with
                    {
                        AddressMode = StarfieldMaterialTextureAddressMode.Mirror
                    }
                })));
        Assert.Equal(
            "character-combine: descriptor 0 swaps the layer's textures (channel bits 63)",
            Refusal(Stack(2, [combine]), Raw with { HasCompleteOrNoVertexColors = false }));

        // The retired B1 i: a replacement mask whose R and B differ draws, its mask reading R.
        var replacementMask = Stack(
            2,
            [Blender(0) with { Mask = new StarfieldMaterialSlot(null, 0xFF408080u) }]);
        Assert.True(StarfieldBlenderParameterMap.TryBuild(replacementMask, Raw, out var drawn, out var refusal));
        Assert.Equal(string.Empty, refusal);
        Assert.NotNull(drawn);
        Assert.Equal(0xFF408080u, drawn.Blenders[0].MaskConstant);
        Assert.Equal(0x80u, drawn.Blenders[0].MaskConstant!.Value & 0xFF);
        Assert.Equal(128f / 255f, drawn.Blenders[0].Input.Mask);
    }

    /// <summary>
    ///     part-b2 test 3 (8.9, Read: SF-MESH-STREAMS): a .mesh without a COLOR stream reads white paint in the game, so
    ///     the three stacks the deleted B1 h refused on such a mesh draw, each still reading the paint: a blender whose
    ///     flags bit 0 (ParamBool 5) weights its mask by the vertex color, the gap descriptor (flags bit 0, B5) and a
    ///     drawn layer tinted by the vertex color. Near miss kept: g still refuses a truncated COLOR stream, for the same
    ///     three fixtures, with its own text (B1 g alone, where the order fixture "g before h" was).
    /// </summary>
    [Fact]
    public void Eligibility_PaintReadersDrawWithoutAColorStream()
    {
        var vertexFlag = Stack(2, [Blender(0) with { Bools = [null, null, null, null, null, true, null, null] }]);
        var gapStack = Stack(3, [null, Blender(1)]);
        var vertexTintedLayer = WithLayer(
            Stack(2),
            1,
            Layer(1) with
            {
                Tint = new StarfieldMaterialColorPolicy(
                    true,
                    true,
                    StarfieldMaterialColorOverrideMode.Lerp,
                    new Vector4(1f, 1f, 1f, 0f))
            });

        // The draws read the paint (not a rule that drops the reader): the flag, the gap descriptor, the vertex tint.
        Assert.Equal(1u, Draw(vertexFlag).Blenders[0].Input.Flags & 1u);
        var gapDraw = Draw(gapStack);
        Assert.Equal(StarfieldBlenderParameterMap.GapDescriptor, gapDraw.Blenders[0].Input);
        Assert.Equal(1u, gapDraw.Blenders[0].Input.Flags & 1u);
        Assert.True(Draw(vertexTintedLayer).Layers[1].TintFromVertex);

        var truncated = Raw with { HasCompleteOrNoVertexColors = false };
        foreach (var stack in new[] { vertexFlag, gapStack, vertexTintedLayer })
        {
            Assert.True(StarfieldBlenderParameterMap.TryBuild(stack, Raw, out _, out var refusal));
            Assert.DoesNotContain("no-vertex-colors:", refusal, StringComparison.Ordinal);
            Assert.Equal(
                "vertex-colors: the mesh COLOR stream does not hold 4 bytes for every vertex",
                Refusal(stack, truncated));
        }
    }

    /// <summary>
    ///     part-b2 test 4 (8.4, Read: SF-MESH-STREAMS; B1 u): a drawn layer or mask on UV channel Two draws on a mesh
    ///     without the second set (the game reads its default (0, 1)) with its SamplesSecondUv set and one note, and is
    ///     refused with <c>uv-second-set:</c> on a mesh that has the set; Zero and Three refuse with
    ///     <c>uv-channel:</c> either way; Part A's <c>uv-channel:</c> issue no longer refuses (B1 a). Near misses: the
    ///     base layer on Two (layer 0 is checked like the others), a layer on Two past the count, a mask on Two in a set
    ///     BlenderID slot past the count and a mask on Two in an unset slot (the gap descriptor) are never checked. Order: d before u, u before e, u before g.
    /// </summary>
    [Fact]
    public void Eligibility_SecondUvSet()
    {
        var onTwo = StarfieldMaterialUvStream.Identity with { Channel = StarfieldMaterialUvChannel.Two };
        var withSet = Raw with { HasSecondUvSet = true };

        // Layer 1 on Two, with Part A's issue (which rule a no longer reads).
        var layerOnTwo = WithLayer(Stack(2), 1, Layer(1) with { Uv = onTwo }) with
        {
            Issues = ["uv-channel: layer 1 samples UV channel index 2 (CE2's One is index 1)"]
        };
        var layerDraw = Draw(layerOnTwo);
        Assert.False(layerDraw.Layers[0].SamplesSecondUv);
        Assert.True(layerDraw.Layers[1].SamplesSecondUv);
        Assert.False(layerDraw.Blenders[0].SamplesSecondUv);
        Assert.Single(layerDraw.Notes, note => note == SecondUvNote);
        Assert.Equal("linear-merge: loaded-texture view Inferred", layerDraw.Notes[^1]);
        Assert.Equal(
            "uv-second-set: layer 1 samples the mesh's second UV set, which BMT does not carry yet",
            Refusal(layerOnTwo, withSet));

        // Mask 0 on Two.
        var maskOnTwo = Stack(2, [Blender(0) with { Uv = onTwo }]);
        var maskDraw = Draw(maskOnTwo);
        Assert.True(maskDraw.Blenders[0].SamplesSecondUv);
        Assert.False(maskDraw.Layers[0].SamplesSecondUv);
        Assert.False(maskDraw.Layers[1].SamplesSecondUv);
        Assert.Single(maskDraw.Notes, note => note == SecondUvNote);
        Assert.Equal(
            "uv-second-set: mask 0 samples the mesh's second UV set, which BMT does not carry yet",
            Refusal(maskOnTwo, withSet));

        // Zero and Three: no read source, with or without the set.
        var onThree = onTwo with { Channel = StarfieldMaterialUvChannel.Three };
        var onZero = onTwo with { Channel = StarfieldMaterialUvChannel.Zero };
        foreach (var facts in new[] { Raw, withSet })
        {
            Assert.Equal(
                "uv-channel: layer 1 samples UV channel index 3, whose source is not read",
                Refusal(WithLayer(Stack(2), 1, Layer(1) with { Uv = onThree }), facts));
            Assert.Equal(
                "uv-channel: mask 0 samples UV channel index 0, whose source is not read",
                Refusal(Stack(2, [Blender(0) with { Uv = onZero }]), facts));
        }

        // Near miss: the base layer is checked like the others (its cut-out sample keeps raw UV0: an Open).
        var baseOnTwo = WithLayer(Stack(2), 0, Layer(0) with { Uv = onTwo });
        var baseDraw = Draw(baseOnTwo);
        Assert.True(baseDraw.Layers[0].SamplesSecondUv);
        Assert.False(baseDraw.Layers[1].SamplesSecondUv);
        Assert.Equal(
            "uv-second-set: layer 0 samples the mesh's second UV set, which BMT does not carry yet",
            Refusal(baseOnTwo, withSet));

        // Near miss: layer 2 on Two past the count (L_m 3, one blender, n 2) is not checked, even with the set.
        var pastCount = WithLayer(
            Stack(3, [Blender(0), null], shaderModel: "3LayerStandard", materialLayerSlotMask: 0b111),
            2,
            Layer(2) with { Uv = onTwo });
        var pastDraw = Draw(pastCount, withSet);
        Assert.Equal(2, pastDraw.DrawnCount);
        Assert.DoesNotContain(pastDraw.Layers, layer => layer.SamplesSecondUv);
        Assert.DoesNotContain(pastDraw.Blenders, blender => blender.SamplesSecondUv);
        Assert.DoesNotContain(SecondUvNote, pastDraw.Notes);

        // Near miss (review BR-2, final verification V-1): mask 2 on Two in a SET slot past the drawn count (L 4,
        // L_m 4, c 2, n = min(4, 3, 4) = 3: descriptors 0 and 1, the gap, are drawn) is not checked, even with the
        // set. A rule u whose mask loop runs over 0..3, 0..L - 2 or 0..L_m - 2 reaches slot 2 and refuses with
        // "uv-second-set: mask 2".
        var maskPastCount = Stack(
            4,
            [Blender(0), null, Blender(2) with { Uv = onTwo }],
            shaderModel: "4LayerStandard",
            blenderSlotMask: 0b101);
        var maskPastDraw = Draw(maskPastCount, withSet);
        Assert.Equal(3, maskPastDraw.DrawnCount);
        Assert.Equal(2, maskPastDraw.Blenders.Count);
        Assert.Equal(StarfieldBlenderParameterMap.GapDescriptor, maskPastDraw.Blenders[1].Input);
        Assert.DoesNotContain(maskPastDraw.Layers, layer => layer.SamplesSecondUv);
        Assert.DoesNotContain(maskPastDraw.Blenders, blender => blender.SamplesSecondUv);
        Assert.DoesNotContain(SecondUvNote, maskPastDraw.Notes);

        // Near miss: a blender record on Two in an unset slot 0 is the gap descriptor, never checked.
        var gapOverTwo = Stack(
            3,
            [Blender(0) with { Uv = onTwo }, Blender(1)],
            shaderModel: "3LayerStandard",
            blenderSlotMask: 0b10);
        var gapDraw = Draw(gapOverTwo, withSet);
        Assert.Equal(2, gapDraw.DrawnCount);
        Assert.Equal(StarfieldBlenderParameterMap.GapDescriptor, gapDraw.Blenders[0].Input);
        Assert.False(gapDraw.Blenders[0].SamplesSecondUv);

        // Order: d before u, u before e, u before g.
        Assert.Equal(
            "uv-animation: layer 1 is a flipbook",
            Refusal(WithLayer(Stack(2), 1, Layer(1) with { IsFlipbook = true, Uv = onTwo }), withSet));
        Assert.Equal(
            "uv-second-set: layer 1 samples the mesh's second UV set, which BMT does not carry yet",
            Refusal(
                WithLayer(
                    Stack(2),
                    1,
                    Layer(1) with { Uv = onTwo with { AddressMode = StarfieldMaterialTextureAddressMode.Mirror } }),
                withSet));
        var vertexFlag = Stack(2, [Blender(0) with { Bools = [null, null, null, null, null, true, null, null] }]);
        Assert.Equal(
            "uv-second-set: layer 1 samples the mesh's second UV set, which BMT does not carry yet",
            Refusal(
                WithLayer(vertexFlag, 1, Layer(1) with { Uv = onTwo }),
                Raw with { HasCompleteOrNoVertexColors = false, HasSecondUvSet = true }));
    }

    /// <summary>
    ///     part-b2 review BR-1 and D2: <see cref="StarfieldBlenderParameterMap.BaseFactsFor" />, the facts the extractor
    ///     hands TryBuild, read from the submesh itself (three vertices). No COLOR stream and a 12-byte stream pass g; an
    ///     11-byte and a 16-byte stream fail it; a shape that is not a BSGeometry fails it without colors; the second-set
    ///     member and both UV facts pass through. Through TryBuild: layer 1 on Two draws on the submesh without the set
    ///     and refuses with the exact <c>uv-second-set:</c> text on the one with it; a paint reader draws on the
    ///     colorless BSGeometry. Near misses: a hardcoded HasSecondUvSet (false draws the with-set case, true refuses the
    ///     without-set case); "no colors passes" dropped (the null case refuses with <c>vertex-colors:</c>, rule h under
    ///     another name); the BSGeometry test dropped (the last case draws).
    /// </summary>
    [Fact]
    public void BaseFactsFor_ReadsTheSubmeshsOwnStreams()
    {
        static RenderableSubmesh Mesh(byte[]? colors, bool secondSet) => new()
        {
            Positions = new float[9],
            Triangles = [0, 1, 2],
            StarfieldMeshVertexColors = colors,
            StarfieldMeshHasSecondUvSet = secondSet,
        };

        var withoutSet = StarfieldBlenderParameterMap.BaseFactsFor(
            Mesh(null, false), isBsGeometry: true, meshUvTransformed: false, baseUvAnimated: false);
        var withSet = StarfieldBlenderParameterMap.BaseFactsFor(
            Mesh(null, true), isBsGeometry: true, meshUvTransformed: false, baseUvAnimated: false);
        Assert.Equal(
            new StarfieldLayerStackBaseFacts(
                MeshUvTransformed: false,
                BaseUvAnimated: false,
                HasCompleteOrNoVertexColors: true,
                HasSecondUvSet: false),
            withoutSet);
        Assert.Equal(
            new StarfieldLayerStackBaseFacts(
                MeshUvTransformed: false,
                BaseUvAnimated: false,
                HasCompleteOrNoVertexColors: true,
                HasSecondUvSet: true),
            withSet);
        Assert.Equal(
            new StarfieldLayerStackBaseFacts(
                MeshUvTransformed: true,
                BaseUvAnimated: false,
                HasCompleteOrNoVertexColors: true,
                HasSecondUvSet: false),
            StarfieldBlenderParameterMap.BaseFactsFor(
                Mesh(new byte[12], false), isBsGeometry: true, meshUvTransformed: true, baseUvAnimated: false));
        Assert.Equal(
            new StarfieldLayerStackBaseFacts(
                MeshUvTransformed: false,
                BaseUvAnimated: true,
                HasCompleteOrNoVertexColors: false,
                HasSecondUvSet: true),
            StarfieldBlenderParameterMap.BaseFactsFor(
                Mesh(new byte[11], true), isBsGeometry: true, meshUvTransformed: false, baseUvAnimated: true));
        Assert.False(
            StarfieldBlenderParameterMap.BaseFactsFor(
                Mesh(new byte[16], false), isBsGeometry: true, meshUvTransformed: false, baseUvAnimated: false)
                .HasCompleteOrNoVertexColors);
        var notBsGeometry = StarfieldBlenderParameterMap.BaseFactsFor(
            Mesh(null, false), isBsGeometry: false, meshUvTransformed: false, baseUvAnimated: false);
        Assert.False(notBsGeometry.HasCompleteOrNoVertexColors);

        var onTwo = StarfieldMaterialUvStream.Identity with { Channel = StarfieldMaterialUvChannel.Two };
        var layerOnTwo = WithLayer(Stack(2), 1, Layer(1) with { Uv = onTwo });
        Assert.True(Draw(layerOnTwo, withoutSet).Layers[1].SamplesSecondUv);
        Assert.Equal(
            "uv-second-set: layer 1 samples the mesh's second UV set, which BMT does not carry yet",
            Refusal(layerOnTwo, withSet));

        var vertexFlag = Stack(2, [Blender(0) with { Bools = [null, null, null, null, null, true, null, null] }]);
        Assert.Equal(1u, Draw(vertexFlag, withoutSet).Blenders[0].Input.Flags & 1u);
        Assert.Equal(
            "vertex-colors: the mesh COLOR stream does not hold 4 bytes for every vertex",
            Refusal(vertexFlag, notBsGeometry));
    }

    /// <summary>
    ///     part-b2 test 5: <see cref="StarfieldBlenderParameterMap.LayerCoordinate" />, the CPU mirror of the shader's
    ///     <c>SfStackCoordinate</c>. Transform (2, 4, 0.125, -0.5) over uv (0.25, 0.75): channel Two gives (0.125, 3.5),
    ///     the first set (0.625, 2.5); channel Two over uv (0.9, 0.1) gives (0.125, 3.5) again (independent of uv). The
    ///     product is rounded before the add: uv x 0x3C24A9CF through scale 7 and offset -0.3 gives 0xBE6B28EA (a fused
    ///     multiply-add gives 0xBE6B28E9). Near misses: no fallback to the first set (the first-set case), a uv-dependent
    ///     Two (the third case), a fused mirror (the last).
    /// </summary>
    [Fact]
    public void LayerCoordinate_ChannelTwoIsConstant()
    {
        var transform = new Vector4(2f, 4f, 0.125f, -0.5f);
        var uv = new Vector2(0.25f, 0.75f);

        Assert.Equal(new Vector2(0f, 1f), StarfieldBlenderParameterMap.SecondUvDefault);
        Assert.Equal(new Vector2(0.125f, 3.5f), StarfieldBlenderParameterMap.LayerCoordinate(uv, transform, true));
        Assert.Equal(new Vector2(0.625f, 2.5f), StarfieldBlenderParameterMap.LayerCoordinate(uv, transform, false));
        Assert.Equal(
            new Vector2(0.125f, 3.5f),
            StarfieldBlenderParameterMap.LayerCoordinate(new Vector2(0.9f, 0.1f), transform, true));
        Assert.Equal(
            StarfieldBlenderParameterMap.ApplyUvTransform(uv, transform),
            StarfieldBlenderParameterMap.LayerCoordinate(uv, transform, false));

        var rounded = StarfieldBlenderParameterMap.LayerCoordinate(
            new Vector2(BitConverter.UInt32BitsToSingle(0x3C24A9CFu), 0.75f), new Vector4(7f, 4f, -0.3f, -0.5f), false);
        Assert.Equal(0xBE6B28EAu, BitConverter.SingleToUInt32Bits(rounded.X));
        Assert.NotEqual(0xBE6B28E9u, BitConverter.SingleToUInt32Bits(rounded.X));
        Assert.Equal(2.5f, rounded.Y);
    }

    /// <summary>
    ///     Test 14 (B14, B15): every layer samples at its OWN stream over the raw UV0, the base included, binary16
    ///     rounded; Clamp clamps and Border wraps. Base (2, 2) / (0.1, 0.1) Clamp, layer 1 (4, 4) / (0.5, 0.5) Wrap, mask
    ///     0 (1, 1) / (0, 0.25) Border. A base scale (0, 1) with offset (0.4, 0) is drawn as stored (no division, no
    ///     refusal). Near misses (asserted): revision 2's relative rule (layer 1 (2, 2, 0.3, 0.3), sampling (0.8, 1.8));
    ///     today's base (identity, wrap: (0.25, 0.75)); the float32 offset 0.1 (sample 0.6).
    /// </summary>
    [Fact]
    public void UvTransform_IsEachLayersOwnStreamOverRawUv0()
    {
        var baseLayer = Layer(0) with
        {
            Uv = new StarfieldMaterialUvStream(
                new Vector2(2f, 2f),
                new Vector2(0.1f, 0.1f),
                StarfieldMaterialUvChannel.One,
                StarfieldMaterialTextureAddressMode.Clamp)
        };
        var upper = Layer(1) with
        {
            Uv = new StarfieldMaterialUvStream(
                new Vector2(4f, 4f),
                new Vector2(0.5f, 0.5f),
                StarfieldMaterialUvChannel.One,
                StarfieldMaterialTextureAddressMode.Wrap)
        };
        var mask = Blender(0) with
        {
            Uv = new StarfieldMaterialUvStream(
                Vector2.One,
                new Vector2(0f, 0.25f),
                StarfieldMaterialUvChannel.One,
                StarfieldMaterialTextureAddressMode.Border)
        };
        var stack = WithLayer(WithLayer(Stack(2, [mask]), 0, baseLayer), 1, upper);

        var draw = Draw(stack);

        Assert.Equal(new Vector4(2f, 2f, 0.0999755859375f, 0.0999755859375f), draw.Layers[0].UvTransform);
        Assert.True(draw.Layers[0].Clamp);
        Assert.Equal(new Vector4(4f, 4f, 0.5f, 0.5f), draw.Layers[1].UvTransform);
        Assert.False(draw.Layers[1].Clamp);
        Assert.Equal(new Vector4(1f, 1f, 0f, 0.25f), draw.Blenders[0].UvTransform);
        Assert.False(draw.Blenders[0].Clamp);
        var uv = new Vector2(0.25f, 0.75f);
        var baseSample = StarfieldBlenderParameterMap.ApplyUvTransform(uv, draw.Layers[0].UvTransform);
        var upperSample = StarfieldBlenderParameterMap.ApplyUvTransform(uv, draw.Layers[1].UvTransform);
        Assert.Equal(new Vector2(0.5999755859375f, 1.5999755859375f), baseSample);
        Assert.Equal(new Vector2(1.5f, 3.5f), upperSample);
        Assert.NotEqual(new Vector4(2f, 2f, 0.3f, 0.3f), draw.Layers[1].UvTransform);
        Assert.NotEqual(new Vector2(0.8f, 1.8f), upperSample);
        Assert.NotEqual(uv, baseSample);
        Assert.NotEqual(0.6f, baseSample.X);
        Assert.Contains("base-uv: drawn with its own stream (today's base layer ignores it)", draw.Notes);

        var zeroScale = WithLayer(
            Stack(2),
            0,
            Layer(0) with
            {
                Uv = StarfieldMaterialUvStream.Identity with
                {
                    Scale = new Vector2(0f, 1f),
                    Offset = new Vector2(0.4f, 0f)
                }
            });
        Assert.Equal(new Vector4(0f, 1f, 0.39990234375f, 0f), Draw(zeroScale).Layers[0].UvTransform);
        Assert.DoesNotContain(
            Draw(Stack(2)).Notes,
            note => note.StartsWith("base-uv:", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Test 15 (B17, item 4's method): the fallback state a stack candidate carries is today's stream: a Multiply
    ///     constant 0.5 is today's byte 55 / 255; a Multiply with no stream today is white; Multiply with the vertex tint
    ///     is VertexMultiply; the Lerps are today's states. Near miss (asserted): the unquantized SrgbExpand(0.5) =
    ///     0.21378 is not 55 / 255.
    /// </summary>
    [Fact]
    public void FallbackState_IsPixelIdenticalToTodaysStream()
    {
        var gray = new StarfieldMaterialColorPolicy(
            true,
            false,
            StarfieldMaterialColorOverrideMode.Multiply,
            new Vector4(0.5f, 0.5f, 0.5f, 1f));
        var grayState = gray.ResolveLayerStackFallbackState(4, false);
        var todayStream = gray.ResolveSupportedVertexColors(null, 4);

        Assert.Equal(StarfieldMaterialColorRenderMode.ConstantMultiply, grayState.Mode);
        Assert.True(grayState.IsConstantMultiply);
        Assert.Equal(new Vector4(55f / 255f, 55f / 255f, 55f / 255f, 1f), grayState.LinearTint);
        Assert.NotNull(todayStream);
        Assert.Equal(55, todayStream[0]);
        Assert.True(MathF.Abs(grayState.LinearTint.X - 0.21378447f) > 1e-3f);

        var white = new StarfieldMaterialColorPolicy(
            true,
            false,
            StarfieldMaterialColorOverrideMode.Multiply,
            Vector4.One);
        Assert.Null(white.ResolveSupportedVertexColors(null, 4));
        var whiteState = white.ResolveLayerStackFallbackState(4, false);
        Assert.Equal(StarfieldMaterialColorRenderMode.ConstantMultiply, whiteState.Mode);
        Assert.Equal(Vector4.One, whiteState.LinearTint);

        var vertexMultiply = new StarfieldMaterialColorPolicy(
            true,
            true,
            StarfieldMaterialColorOverrideMode.Multiply,
            Vector4.One);
        var vertexState = vertexMultiply.ResolveLayerStackFallbackState(4, true);
        Assert.Equal(StarfieldMaterialColorRenderMode.VertexMultiply, vertexState.Mode);
        Assert.True(vertexState.IsVertexMultiply);

        var constantLerp = new StarfieldMaterialColorPolicy(
            true,
            false,
            StarfieldMaterialColorOverrideMode.Lerp,
            new Vector4(0.25f, 0.5f, 0.75f, 0.4f));
        Assert.Equal(constantLerp.ResolveRenderState(), constantLerp.ResolveLayerStackFallbackState(4, false));
        Assert.Equal(
            StarfieldMaterialColorRenderMode.ConstantLerp,
            constantLerp.ResolveLayerStackFallbackState(4, false).Mode);

        var vertexLerp = new StarfieldMaterialColorPolicy(
            true,
            true,
            StarfieldMaterialColorOverrideMode.Lerp,
            Vector4.One);
        Assert.Equal(vertexLerp.ResolveRenderState(new byte[8], 2), vertexLerp.ResolveLayerStackFallbackState(2, true));
        Assert.Equal(
            StarfieldMaterialColorRenderMode.VertexLerp,
            vertexLerp.ResolveLayerStackFallbackState(2, true).Mode);
    }

    /// <summary>
    ///     Test 35 (B14, SF-E3 (a)): binary16 round to nearest even. Near misses (asserted): truncation gives
    ///     1.0009765625 for 1 + 3 x 2^-11; float32 keeps 2.2.
    /// </summary>
    [Theory]
    [InlineData(2.2f, 2.19921875f)]
    [InlineData(-0.51f, -0.509765625f)]
    [InlineData(0.002f, 0.0020008087158203125f)]
    [InlineData(0.1f, 0.0999755859375f)]
    [InlineData(1.00048828125f, 1f)]
    [InlineData(1.00146484375f, 1.001953125f)]
    public void UvTransform_IsStoredAsBinary16RoundToNearestEven(float value, float expected)
    {
        var stored = StarfieldBlenderParameterMap.ToBinary16(value);

        Assert.Equal(expected, stored);
        if (value == 1.00146484375f)
        {
            Assert.NotEqual(1.0009765625f, stored);
        }

        if (value == 2.2f)
        {
            Assert.NotEqual(2.2f, stored);
        }
    }

    /// <summary>
    ///     Test 36 (B8, SF-E3 (c)): a replacement mask built through Part A's database, (0.5, 0.25, 0.75, 1), packs to
    ///     0xFFBF4080; the draw carries that word unchanged and the mask reads its R, 128 / 255. R 0x80 with B 0x40 is
    ///     admitted with the same mask. Near misses (asserted): the B byte (191 / 255), the G byte (64 / 255) and
    ///     truncation (127 / 255). The half-even tie is pinned by the database test.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReplacementMask_ReadsTheAuthoredRedRounded(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = AddDrawableRoot(fixture, MaterialPath);
        fixture.Add(Replacement(fixture.AddBlender(root, 0), 0, true, 0.5f, 0.25f, 0.75f, 1f));
        var other = AddDrawableRoot(fixture, OtherPath);
        fixture.Add(Replacement(fixture.AddBlender(other, 0), 0, true, 0.5f, 0.5f, 0.25f, 1f));
        var db = fixture.Parse(diff);

        var stack = db.ResolveLayerStack(MaterialPath);
        var draw = Draw(stack);
        var otherDraw = Draw(db.ResolveLayerStack(OtherPath));

        Assert.Equal(0xFFBF4080u, stack.Blenders[0]!.Mask.ReplacementRgba);
        Assert.Equal(stack.Blenders[0]!.Mask.ReplacementRgba, draw.Blenders[0].MaskConstant);
        Assert.Equal(128f / 255f, draw.Blenders[0].Input.Mask);
        Assert.NotEqual(191f / 255f, draw.Blenders[0].Input.Mask);
        Assert.NotEqual(64f / 255f, draw.Blenders[0].Input.Mask);
        Assert.NotEqual(127f / 255f, draw.Blenders[0].Input.Mask);
        Assert.Equal(0xFF408080u, otherDraw.Blenders[0].MaskConstant);
        Assert.Equal(128f / 255f, otherDraw.Blenders[0].Input.Mask);
    }

    /// <summary>
    ///     Test 37 (B8, B16; owner choice 5's recommended inherit reading, provisional): Enabled-only replacements built
    ///     through the database: the drawn mask is 0xFFFFFFFF (m = intensity), the upper color 0xFF000000 and the normal
    ///     SNORM (0, 0); the notes name the reading, and B1 j's predicate counts the stack without refusing it. Near
    ///     misses (asserted): a black mask (m = 0) and the default-construct normal (-127, -127). DIFF only (packed form
    ///     always authors all four components).
    /// </summary>
    [Fact]
    public void UnsetReplacement_TakesTheInheritRootValues()
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 1);
        fixture.Add(StringValue(root, "BSMaterial::ShaderModelComponent", "2LayerStandard"));
        fixture.AddLayer(root, 1, colorPath: false, normalPath: false);
        fixture.Add(Replacement(fixture.TextureSets[(root, 1)], 0, true));
        fixture.Add(Replacement(fixture.TextureSets[(root, 1)], 1, true));
        fixture.Add(Replacement(fixture.AddBlender(root, 0), 0, true));
        var stack = fixture.Parse(true).ResolveLayerStack(MaterialPath);

        var draw = Draw(stack);

        Assert.Equal(0xFFFFFFFFu, draw.Blenders[0].MaskConstant);
        Assert.Equal(1f, draw.Blenders[0].Input.Mask * draw.Blenders[0].Input.Intensity);
        Assert.Equal(0xFF000000u, draw.Layers[1].ColorConstant);
        Assert.Equal(0u, draw.Layers[1].NormalConstant);
        Assert.Contains("replacement-default: inherit reading (Inferred)", draw.Notes);
        Assert.True(StarfieldBlenderParameterMap.HasUnsetReplacement(stack, draw.DrawnCount));
        Assert.NotEqual(0xFF000000u, draw.Blenders[0].MaskConstant);
        Assert.NotEqual(0f, draw.Blenders[0].Input.Mask);
        Assert.NotEqual(0x8181u, draw.Layers[1].NormalConstant);
    }

    /// <summary>
    ///     Test 38 (B16, SF-E3 (d)): an absent color is black on a layer with a texture set and white without one; an
    ///     absent normal is 0 and an absent mask 0xFFFFFFFF; the base layer the same. Near miss (asserted): white for the
    ///     absent color on a texture set.
    /// </summary>
    [Fact]
    public void AbsentSlot_IsTheGamesConstant()
    {
        var absentBase = Layer(0) with { Color = default, Normal = default };
        var absentUpper = Layer(1) with { Color = default, Normal = default };
        var onTextureSet = WithLayer(WithLayer(Stack(2), 0, absentBase), 1, absentUpper);
        var noTextureSet = WithLayer(
            WithLayer(Stack(2), 0, absentBase with { HasTextureSet = false }),
            1,
            absentUpper with { HasTextureSet = false });

        var draw = Draw(onTextureSet);
        var bare = Draw(noTextureSet);

        Assert.Equal(0xFF000000u, draw.Layers[1].ColorConstant);
        Assert.Equal(0xFF000000u, draw.Layers[0].ColorConstant);
        Assert.Equal(0u, draw.Layers[1].NormalConstant);
        Assert.Equal(0u, draw.Layers[0].NormalConstant);
        Assert.Equal(0xFFFFFFFFu, draw.Blenders[0].MaskConstant);
        Assert.Equal(0xFFFFFFFFu, bare.Layers[1].ColorConstant);
        Assert.Equal(0xFFFFFFFFu, bare.Layers[0].ColorConstant);
        Assert.NotEqual(0xFFFFFFFFu, draw.Layers[1].ColorConstant);
        Assert.Contains("absent-color: game constant (black on a texture set)", draw.Notes);
        Assert.DoesNotContain("absent-color: game constant (black on a texture set)", bare.Notes);
        var pathed = Draw(Stack(
            2,
            [Blender(0) with { Mask = new StarfieldMaterialSlot(@"textures\test\mask.dds", null) }]));
        Assert.Null(pathed.Layers[1].ColorConstant);
        Assert.Null(pathed.Layers[1].NormalConstant);
        Assert.Null(pathed.Blenders[0].MaskConstant);
        Assert.Equal(1f, pathed.Blenders[0].Input.Mask);
    }

    /// <summary>
    ///     Test 39 (B9, B16): the normal replacement (0.7, 0.3, 1, 1) built through the database is copied as the
    ///     database's SNORM bytes, 50 and -50 (trunc of 127 x 0.4 and 127 x -0.4). Near misses (asserted): rounding gives
    ///     51 and -51; the packed word (76 / 255) gives -51 for y.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NormalReplacement_TruncatesToSnorm(bool diff)
    {
        var fixture = new StarfieldCdbFixture();
        var root = fixture.AddRoot(MaterialPath, 1);
        fixture.Add(StringValue(root, "BSMaterial::ShaderModelComponent", "2LayerStandard"));
        fixture.AddLayer(root, 1, normalPath: false);
        fixture.Add(Replacement(fixture.TextureSets[(root, 1)], 1, true, 0.7f, 0.3f, 1f, 1f));
        fixture.AddBlender(root, 0);

        var draw = Draw(fixture.Parse(diff).ResolveLayerStack(MaterialPath));

        Assert.Equal(0x0000CE32u, draw.Layers[1].NormalConstant);
        var word = draw.Layers[1].NormalConstant.GetValueOrDefault();
        var x = unchecked((sbyte)(byte)(word & 0xFF));
        var y = unchecked((sbyte)(byte)((word >> 8) & 0xFF));
        Assert.Equal(50, x);
        Assert.Equal(-50, y);
        Assert.NotEqual(51, x);
        Assert.NotEqual(-51, y);
        Assert.Null(draw.Layers[0].NormalConstant);
    }

    /// <summary>
    ///     Test 40 (B23, SF-E3 (f)): a color constant is stored sRGB bytes and is decoded like a sample:
    ///     SrgbToLinear(128 / 255) = 0.2158605; a color replacement 0.5 is byte 128. Near miss (asserted): the
    ///     display-space 0.50196.
    /// </summary>
    [Fact]
    public void ColorConstant_IsDecodedAsSrgb()
    {
        Assert.Equal(0.2158605f, StarfieldBlenderParameterMap.SrgbToLinear(128f / 255f), 1e-6f);

        var replaced = Layer(1) with { Color = new StarfieldMaterialSlot(null, 0xFF808080u) };
        var draw = Draw(WithLayer(Stack(2), 1, replaced));

        Assert.Equal(0xFF808080u, draw.Layers[1].ColorConstant);
        var decoded = StarfieldBlenderParameterMap.SrgbToLinear(
            StarfieldBlenderParameterMap.UnpackRgba8(draw.Layers[1].ColorConstant!.Value).X);
        Assert.Equal(0.2158605f, decoded, 1e-6f);
        Assert.True(MathF.Abs(decoded - 128f / 255f) > 0.1f);
    }

    /// <summary>
    ///     Test 42 (B10, B23): the decode and re-encode round-trip every byte within 1e-6; a 50% Linear mix of black and
    ///     white is 0.7353570; material Color 0.5 is tint byte 55, read as 55 / 255, and a gray 0.5 texel (0.2140411 in
    ///     linear light) under its Multiply tint shows 0.2378998. Near misses (asserted, each at least 9e-4 away): bytes
    ///     54 and 56, the unquantized tint, 128 / 255 undecoded, the exact linear 0.5, today's 0.5 x 55 / 255 and the
    ///     display-space mix 0.5.
    /// </summary>
    [Fact]
    public void LinearMerge_RoundTripsAndMixesInLinearLight()
    {
        for (var value = 0; value < 256; value++)
        {
            var stored = value / 255f;
            var roundTrip = StarfieldBlenderParameterMap.LinearToSrgb(StarfieldBlenderParameterMap.SrgbToLinear(stored));
            Assert.True(MathF.Abs(roundTrip - stored) <= 1e-6f, $"byte {value}: {roundTrip} for {stored}");
        }

        var mix = Blender(0) with
        {
            Mode = StarfieldLayerBlendMode.Linear,
            Floats = [null, null, null, null, 0.5f]
        };
        var mixed = MergedRed(
            StarfieldBlenderParameterMap.SrgbToLinear(0f),
            StarfieldBlenderParameterMap.SrgbToLinear(1f),
            StarfieldBlenderParameterMap.MapBlender(mix));
        var shown = StarfieldBlenderParameterMap.LinearToSrgb(mixed);
        Assert.Equal(0.7353570f, shown, 1e-6f);
        Assert.True(MathF.Abs(shown - 0.5f) >= 9e-4f);

        var word = StarfieldBlenderParameterMap.EncodeConstantTint(new Vector4(0.5f, 0.5f, 0.5f, 1f));
        Assert.Equal(55u, word & 0xFF);
        var tint = StarfieldBlenderParameterMap.UnpackRgba8(word);
        Assert.Equal(55f / 255f, tint.X);
        var texel = StarfieldBlenderParameterMap.SrgbToLinear(0.5f);
        Assert.Equal(0.2140411f, texel, 1e-6f);
        var result = StarfieldBlenderParameterMap.LinearToSrgb(
            StarfieldBlenderParameterMap.ApplyTint(new Vector3(texel), tint, lerp: false).X);
        Assert.Equal(0.2378998f, result, 1e-6f);
        float[] nearMisses = [0.2356689f, 0.2401071f, 0.2369668f, 0.3614588f, 0.3607802f, 0.1078431f, 0.5f];
        foreach (var nearMiss in nearMisses)
        {
            Assert.True(MathF.Abs(result - nearMiss) >= 9e-4f, $"{result} is within 9e-4 of {nearMiss}");
        }
    }

    /// <summary>
    ///     Test 43 (B22): a stream that a binding node targets draws static with a note; an unread directory adds its own
    ///     note and still draws. Near misses (asserted): no binding, no <c>uv-binding:</c> note; B1 d's resolved loop
    ///     still refuses with <c>uv-animation:</c>.
    /// </summary>
    [Fact]
    public void UvBinding_DrawsStaticWithANote()
    {
        var bound = Stack(2) with { UvBindings = [new StarfieldUvBindingTarget(false, 0, "UVOffset", false)] };

        var draw = Draw(bound);

        Assert.Contains(
            draw.Notes,
            note => note.StartsWith("uv-binding: layer 0 UVOffset", StringComparison.Ordinal));
        Assert.Contains("uv-binding: layer 0 UVOffset drawn static (run-time value not evaluated)", draw.Notes);
        Assert.Equal(new Vector4(1f, 1f, 0f, 0f), draw.Layers[0].UvTransform);
        var unread = Draw(Stack(2) with { UvBindingsUnread = true });
        Assert.Contains("uv-binding: directory unread", unread.Notes);
        Assert.DoesNotContain(
            Draw(Stack(2)).Notes,
            note => note.StartsWith("uv-binding:", StringComparison.Ordinal));
        Assert.StartsWith(
            "uv-animation:",
            Refusal(bound, Raw with { BaseUvAnimated = true }),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test 49 (B16, owner choice 1's recommended root values, provisional): a layer 1 with a material and a texture
    ///     set but no color, normal or replacement, mixed by a blender that authors only Linear and ParamBool 4 = true,
    ///     draws black over the albedo and is named. Near misses (asserted): an authored MaskIntensity 0.5, a color path,
    ///     or no texture set (white) gives no note; layer 1 without a MaterialID refuses with <c>one-layer:</c>.
    /// </summary>
    [Fact]
    public void DefaultsOnlyLayer_IsNamedInTheNotes()
    {
        var emptyLayer = Layer(1) with { Color = default, Normal = default };
        var linearOnly = Blender(0) with
        {
            Mode = StarfieldLayerBlendMode.Linear,
            Bools = [null, null, null, null, true, null, null, null]
        };
        var template = WithLayer(Stack(2, [linearOnly]), 1, emptyLayer);

        var draw = Draw(template);

        Assert.Equal(2, draw.DrawnCount);
        Assert.Equal(0xFF000000u, draw.Layers[1].ColorConstant);
        Assert.Equal(StarfieldBlenderParameterMap.RootDescriptor, draw.Blenders[0].Input);
        Assert.Contains(DefaultsOnlyLayer1, draw.Notes);
        Assert.Contains("defaults: root binding Inferred (O3)", draw.Notes);

        var halfMask = WithBlender(template, 0, linearOnly with { Floats = [null, null, null, null, 0.5f] });
        Assert.DoesNotContain(DefaultsOnlyLayer1, Draw(halfMask).Notes);
        var colored = WithLayer(template, 1, emptyLayer with { Color = Layer(1).Color });
        Assert.DoesNotContain(DefaultsOnlyLayer1, Draw(colored).Notes);
        var bare = WithLayer(template, 1, emptyLayer with { HasTextureSet = false });
        var bareDraw = Draw(bare);
        Assert.Equal(0xFFFFFFFFu, bareDraw.Layers[1].ColorConstant);
        Assert.DoesNotContain(DefaultsOnlyLayer1, bareDraw.Notes);
        Assert.StartsWith(
            "one-layer:",
            Refusal(template with { MaterialLayerSlotMask = 0b01 }),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Test 50 (b) (B6): a 2LayerStandard stack whose layer 1 has no material (mask 0b01) counts 1 and refuses with
    ///     <c>one-layer:</c>; with mask 0b11 it counts 2 and draws. Near miss (asserted): the 0b11 stack draws.
    /// </summary>
    [Fact]
    public void ReadLayerCount_CountsLayersWithAMaterial()
    {
        var single = Stack(2, materialLayerSlotMask: 0b01);
        var both = Stack(2, materialLayerSlotMask: 0b11);

        Assert.Equal(1, StarfieldBlenderParameterMap.ReadLayerCount(single));
        Assert.Equal(
            "one-layer: the game counts 1 layer(s) with a material and draws its single-layer program",
            Refusal(single));
        Assert.Equal(2, StarfieldBlenderParameterMap.ReadLayerCount(both));
        Assert.Equal(2, Draw(both).DrawnCount);
        Assert.Equal(2, single.Layers.Count);

        // Revision 4c's count, min(Layers.Count & 15, 5, c + 1) = 2 for both stacks, is the superseded rule; it stays a
        // comment, not an assert (it would test a hand-written formula, not production code).
    }

    /// <summary>
    ///     Test 51 (B6): a category-6 count cuts to 4 and to c + 1: 4LayerStandard with five material layers and four
    ///     blenders counts 4 (past-count 4..4); three material layers and one blender count 2 (past-count 2..2). Near
    ///     misses (asserted): the second case's 2 and note; the first case's note text (revision 4d's c + 1 template
    ///     would write "layers 5..4").
    /// </summary>
    [Fact]
    public void ReadLayerCount_CategorySixCutsToFourAndToTheBlenders()
    {
        var capped = Stack(5, shaderModel: "4LayerStandard", materialLayerSlotMask: 0b11111, blenderSlotMask: 0b1111);
        var cut = Stack(
            3,
            [Blender(0), null],
            shaderModel: "4LayerStandard",
            materialLayerSlotMask: 0b111,
            blenderSlotMask: 0b1);

        var cappedDraw = Draw(capped);
        var cutDraw = Draw(cut);

        Assert.Equal(4, StarfieldBlenderParameterMap.ReadLayerCount(capped));
        Assert.Equal(4, cappedDraw.DrawnCount);
        Assert.Contains("past-count: layers 4..4 not drawn (the game's cut, Read)", cappedDraw.Notes);
        Assert.DoesNotContain("past-count: layers 5..4 not drawn (the game's cut, Read)", cappedDraw.Notes);
        Assert.Equal(2, StarfieldBlenderParameterMap.ReadLayerCount(cut));
        Assert.Equal(2, cutDraw.DrawnCount);
        Assert.Contains("past-count: layers 2..2 not drawn (the game's cut, Read)", cutDraw.Notes);

        // Revision 4c's count would draw 5 for the first stack (min(5 & 15, 5, 4 + 1)); a comment, not an assert.
    }

    /// <summary>
    ///     Test 52 (B1 b): three contiguous layers but only slots 0 and 2 with a material (mask 0b101) and two blenders:
    ///     L_m 2, n 2, and the game would pack slot 2 into place 1, so the stack is refused with <c>layer-slots:</c>.
    ///     Near miss (asserted): mask 0b011 with the same blenders draws n = 2.
    /// </summary>
    [Fact]
    public void ReadLayerCount_RefusesUnpackableSlots()
    {
        var holed = Stack(3, shaderModel: "3LayerStandard", materialLayerSlotMask: 0b101);
        var packed = Stack(3, shaderModel: "3LayerStandard", materialLayerSlotMask: 0b011);

        Assert.Equal(0b11, holed.BlenderSlotMask);
        Assert.Equal(2, StarfieldBlenderParameterMap.ReadLayerCount(holed));
        Assert.Equal(
            "layer-slots: the layers with a material are slots 0, 2; the game packs slots 0..1",
            Refusal(holed));
        Assert.Equal(2, Draw(packed).DrawnCount);
    }

    /// <summary>
    ///     Test 53 (B1 c, 8.6: the core list; part-b2 test 7): the category-6 names are exactly the six and the plant
    ///     admission list is exactly VegetationStandard2Layer; a drawable two-layer stack draws as 2LayerStandard, is
    ///     refused as BodySkin2Layer and 2LayerStandardEmissive with the "not a model BMT draws through the layered
    ///     merge" text, and draws as VegetationStandard2Layer (standing still, SF-PLANTS-STILL) without joining the core
    ///     list. Near miss (asserted): as 1LayerStandard it counts 2
    ///     and is refused with the "category 6 but off the list" text. No text says "is not category 6".
    /// </summary>
    [Fact]
    public void ShaderModel_CoreListIsTheReadCategory()
    {
        Assert.Equal(
            ["1LayerStandard", "2LayerStandard", "3LayerStandard", "4LayerStandard", "BaseMaterial", "Terrain1Layer"],
            StarfieldBlenderParameterMap.CategorySixShaderModels.Order(StringComparer.Ordinal));
        Assert.Equal(
            ["2LayerStandard", "3LayerStandard", "4LayerStandard"],
            StarfieldBlenderParameterMap.CoreShaderModels.Order(StringComparer.Ordinal));
        Assert.Equal(
            ["VegetationStandard2Layer"],
            StarfieldBlenderParameterMap.VegetationLayeredShaderModels.Order(StringComparer.Ordinal));
        Assert.DoesNotContain("2layerstandard", StarfieldBlenderParameterMap.CoreShaderModels);
        Assert.DoesNotContain("vegetationstandard2layer", StarfieldBlenderParameterMap.VegetationLayeredShaderModels);
        Draw(Stack(2, shaderModel: "2LayerStandard"));

        foreach (var model in new[] { "BodySkin2Layer", "2LayerStandardEmissive" })
        {
            var refusal = Refusal(Stack(2, shaderModel: model));
            Assert.Equal($"shader-model: {model} is not a model BMT draws through the layered merge", refusal);
            Assert.DoesNotContain("is not category 6", refusal, StringComparison.Ordinal);
        }

        Assert.Equal(2, Draw(Stack(2, shaderModel: "VegetationStandard2Layer")).DrawnCount);

        var oneLayerModel = Stack(2, shaderModel: "1LayerStandard");
        Assert.Equal(2, StarfieldBlenderParameterMap.ReadLayerCount(oneLayerModel));
        var offList = Refusal(oneLayerModel);
        Assert.Equal(
            "shader-model: 1LayerStandard is category 6 but off the list (a count above 1 is not measured for it)",
            offList);
        Assert.DoesNotContain("is not category 6", offList, StringComparison.Ordinal);
    }

    /// <summary>
    ///     SF-PLANTS-STILL (8.6, the owner's answer of November 13): the Vegetation technique's pixel programs are the
    ///     layered merge's (Read) and its vertex program adds wind that moves positions only (Read, SF-PLANTS), which BMT
    ///     does not draw, so a VegetationStandard2Layer stack draws on the Deferred route at the game's count, standing
    ///     still, its FIRST note the wind note (spelled out here, never compared with itself); on the Effect route it
    ///     takes the route text like every model. Near misses (asserted): the other Vegetation models, body skin, a
    ///     single-layer eye, an emissive standard model and a case-folded plant name take the "not a model" text; a
    ///     2LayerStandard draw carries no wind note; no note says "Inferred: wind"; the note holds no ';' (the log joins
    ///     notes with "; ") and no em or en dash.
    /// </summary>
    [Fact]
    public void Vegetation_DrawsStandingStillWithTheWindNote()
    {
        var draw = Draw(Stack(2, shaderModel: "VegetationStandard2Layer"));
        Assert.Equal(2, draw.DrawnCount);
        Assert.Equal(WindLiteral, draw.Notes[0]);
        Assert.Equal(WindLiteral, StarfieldBlenderParameterMap.WindNote);
        Assert.Contains("linear-merge: loaded-texture view Inferred", draw.Notes);
        Assert.DoesNotContain(draw.Notes, note => note.Contains("Inferred: wind", StringComparison.Ordinal));
        Assert.DoesNotContain(';', StarfieldBlenderParameterMap.WindNote);
        Assert.DoesNotContain((char)0x2014, StarfieldBlenderParameterMap.WindNote);
        Assert.DoesNotContain((char)0x2013, StarfieldBlenderParameterMap.WindNote);

        Assert.Equal(
            "shader-model: VegetationStandard2Layer is on the Effect route; only its Deferred draw is read",
            Refusal(Stack(2, shaderModel: "VegetationStandard2Layer") with
            {
                ShaderRoute = StarfieldMaterialShaderRoute.Effect
            }));

        foreach (var model in new[]
                 {
                     "VegetationTranslucent2Layer", "VegetationEmissive2Layer", "BodySkin2Layer", "Eye1Layer",
                     "2LayerStandardEmissive"
                 })
        {
            Assert.Equal(
                $"shader-model: {model} is not a model BMT draws through the layered merge",
                Refusal(Stack(2, shaderModel: model)));
        }

        Assert.Equal(
            "shader-model: vegetationstandard2layer is not a model BMT draws through the layered merge",
            Refusal(Stack(2, shaderModel: "vegetationstandard2layer")));

        var core = Draw(Stack(2, shaderModel: "2LayerStandard"));
        Assert.Equal(2, core.DrawnCount);
        Assert.DoesNotContain(core.Notes, note => note.StartsWith("wind:", StringComparison.Ordinal));
    }

    /// <summary>
    ///     SF-PLANTS-STILL: <see cref="StarfieldBlenderParameterMap.HasStillPlant" /> is true only when some submesh draws a
    ///     plant stack (its draw carries the wind note), wherever it sits in the list. Near misses (asserted): a drawn
    ///     2LayerStandard stack, a refused stack (whose text names a Vegetation model), a submesh without a stack and an
    ///     empty list give false; a null list throws.
    /// </summary>
    [Fact]
    public void HasStillPlant_FindsOnlyADrawnPlantStack()
    {
        var plant = Submesh(new StarfieldLayerStackSource(
            Draw(Stack(2, shaderModel: "VegetationStandard2Layer")),
            null,
            null,
            default));
        var core = Submesh(new StarfieldLayerStackSource(
            Draw(Stack(2, shaderModel: "2LayerStandard")),
            null,
            null,
            default));
        var refused = Submesh(new StarfieldLayerStackSource(
            null,
            "shader-model: VegetationEmissive2Layer is not a model BMT draws through the layered merge",
            null,
            default));
        var bare = Submesh(null);

        Assert.True(StarfieldBlenderParameterMap.HasStillPlant([plant]));
        Assert.True(StarfieldBlenderParameterMap.HasStillPlant([bare, core, refused, plant]));
        Assert.False(StarfieldBlenderParameterMap.HasStillPlant([bare, core, refused]));
        Assert.False(StarfieldBlenderParameterMap.HasStillPlant([]));
        Assert.Throws<ArgumentNullException>(() => StarfieldBlenderParameterMap.HasStillPlant(null!));
    }

    /// <summary>
    ///     Test 54 (F27, Part A's merge): the black class: a layer 1 of black with a flat normal, mixed by the root
    ///     values (Linear, intensity 1, channels 63, flags 0, mask 1), turns the color black and keeps the base normal
    ///     (the reoriented blend over a flat normal). Near miss (asserted): channels 59 (no reoriented bit) gives the
    ///     flat normal.
    /// </summary>
    [Fact]
    public void BlackClass_KeepsTheBaseNormal()
    {
        StarfieldMergeLayerInput[] layers =
        [
            new(new Vector3(0.6f, 0.5f, 0.4f), new Vector2(0.3f, -0.2f), 0f, 0f, 0f),
            new(Vector3.Zero, Vector2.Zero, 0f, 0f, 0f)
        ];
        var root = StarfieldBlenderParameterMap.MapBlender(Blender(0));

        var merged = StarfieldLayerMergeRules.Merge(layers, new StarfieldMergeBlenderInput?[] { root }, 2, Vector4.One);
        var linear = StarfieldLayerMergeRules.Merge(
            layers,
            new StarfieldMergeBlenderInput?[] { root with { Channels = 59u } },
            2,
            Vector4.One);

        Assert.Equal(StarfieldBlenderParameterMap.RootDescriptor, root);
        Assert.Equal(Vector3.Zero, merged.Color);
        Assert.Equal(0.3f, merged.Normal.X, 1e-6f);
        Assert.Equal(-0.2f, merged.Normal.Y, 1e-6f);
        Assert.Equal(0f, linear.Normal.X, 1e-6f);
        Assert.Equal(0f, linear.Normal.Y, 1e-6f);
    }

    /// <summary>
    ///     B1 j's predicate as a counter (owner choice 5's recommended answer, provisional): only a drawn UPPER layer's
    ///     color or normal (1 .. n - 1) and a drawn mask (0 .. n - 2) count; the base and a slot past n do not, and the
    ///     stack still draws. Near miss (asserted): an unfiltered predicate counts the base's and layer 2's names.
    /// </summary>
    [Fact]
    public void HasUnsetReplacement_CountsOnlyTheDrawnUpperSlots()
    {
        var stack = Stack(3, [Blender(0), null], blenderSlotMask: 0b1);

        Assert.False(StarfieldBlenderParameterMap.HasUnsetReplacement(
            stack with { DefaultedReplacementSlots = ["layer 0 color", "layer 2 normal", "blender 1 mask"] },
            2));
        Assert.True(StarfieldBlenderParameterMap.HasUnsetReplacement(
            stack with { DefaultedReplacementSlots = ["layer 1 normal"] },
            2));
        Assert.True(StarfieldBlenderParameterMap.HasUnsetReplacement(
            stack with { DefaultedReplacementSlots = ["blender 0 mask"] },
            2));
        var named = stack with { DefaultedReplacementSlots = ["layer 1 color"] };
        Assert.Equal(2, Draw(named).DrawnCount);
        Assert.Contains("replacement-default: inherit reading (Inferred)", Draw(named).Notes);
        Assert.DoesNotContain(
            "replacement-default: inherit reading (Inferred)",
            Draw(stack with { DefaultedReplacementSlots = ["layer 2 color"] }).Notes);
    }

    /// <summary>
    ///     part-b2 test 9: the owner-answer string the tile identity carries (RESOLUTIONS U3), the six answers as read in
    ///     Starfield.exe November 12, with the plants drawn standing still (8.6=core+veg2, owner November 13). Near
    ///     misses (asserted): the provisional answers 8.4=refuse and 8.9=keep, and the held-back 8.6=core. The
    ///     decoded-mesh cache moves with it (SF-PLANTS-STILL: version 109).
    /// </summary>
    [Fact]
    public void OwnerAnswerRevision_NamesTheSixReadAnswers()
    {
        Assert.Equal(
            "8.1a=root;8.4=default01;8.6=core+veg2;8.8=inherit;8.9=white;8.10=draw",
            StarfieldBlenderParameterMap.OwnerAnswerRevision);
        Assert.Equal(69, StarfieldBlenderParameterMap.OwnerAnswerRevision.Length);
        Assert.DoesNotContain("8.4=refuse", StarfieldBlenderParameterMap.OwnerAnswerRevision, StringComparison.Ordinal);
        Assert.DoesNotContain("8.9=keep", StarfieldBlenderParameterMap.OwnerAnswerRevision, StringComparison.Ordinal);
        // The held-back answer would serve the tiles drawn with plants on the base layer.
        Assert.DoesNotContain("8.6=core;", StarfieldBlenderParameterMap.OwnerAnswerRevision, StringComparison.Ordinal);
        Assert.DoesNotContain("8.2=", StarfieldBlenderParameterMap.OwnerAnswerRevision, StringComparison.Ordinal);
        // The answer and the decoded-mesh cache move together (the class comment): a v108 entry holds the plants'
        // held-back refusal.
        Assert.True(
            global::BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12.ReferenceDecodedMeshDiskCache12.DecoderVersion >= 109);
    }

    /// <summary>Every drawn stack states that the merge runs in linear light on an Inferred view of the loaded texture.</summary>
    [Fact]
    public void EveryDraw_NotesTheLinearMerge()
    {
        var notes = Draw(Stack(2)).Notes;

        Assert.Equal("linear-merge: loaded-texture view Inferred", notes[^1]);
        Assert.Single(notes, note => note.StartsWith("linear-merge:", StringComparison.Ordinal));
    }

    private static StarfieldStackLayer Layer(int slot)
    {
        return new StarfieldStackLayer(
            slot,
            (uint)(100 + slot),
            new StarfieldMaterialSlot($@"textures\test\l{slot}_color.dds", null),
            new StarfieldMaterialSlot($@"textures\test\l{slot}_normal.dds", null),
            default,
            default,
            default,
            default,
            new StarfieldMaterialColorPolicy(
                true,
                false,
                StarfieldMaterialColorOverrideMode.Lerp,
                new Vector4(1f, 1f, 1f, 0f)),
            false,
            StarfieldMaterialUvStream.Identity,
            HasTextureSet: true);
    }

    private static StarfieldStackBlender Blender(int slot)
    {
        return new StarfieldStackBlender(
            slot,
            (uint)(200 + slot),
            null,
            new float?[StarfieldLayerStack.BlenderFloatCount],
            new bool?[StarfieldLayerStack.BlenderBoolCount],
            default,
            null,
            StarfieldMaterialUvStream.Identity);
    }

    /// <summary>
    ///     A resolved stack of <paramref name="layerCount" /> layers with paths, as Part A lists it (Blenders[j] for
    ///     layer j + 1). The masks default to the game's view of that list (RESOLUTIONS U14): every authored layer has a
    ///     material, and BlenderID slot j (0..3) is set where Blenders[j] is.
    /// </summary>
    private static StarfieldLayerStack Stack(
        int layerCount,
        StarfieldStackBlender?[]? blenders = null,
        string shaderModel = "2LayerStandard",
        byte? materialLayerSlotMask = null,
        byte? blenderSlotMask = null)
    {
        var layers = Enumerable.Range(0, layerCount).Select(Layer).ToArray();
        blenders ??= Enumerable.Range(0, layerCount - 1).Select(slot => (StarfieldStackBlender?)Blender(slot)).ToArray();
        byte setSlots = 0;
        for (var slot = 0; slot < Math.Min(blenders.Length, 4); slot++)
        {
            if (blenders[slot] is not null)
            {
                setSlots |= (byte)(1 << slot);
            }
        }

        var count = layerCount & 15;
        return new StarfieldLayerStack(
            true,
            layers,
            blenders,
            Math.Min(count, StarfieldLayerStack.OpaqueLayerCap),
            Math.Min(count, StarfieldLayerStack.TranslucencyLayerCap),
            [],
            BlenderSlotMask: blenderSlotMask ?? setSlots,
            ShaderModel: shaderModel,
            MaterialLayerSlotMask: materialLayerSlotMask ?? (byte)((1 << layerCount) - 1));
    }

    private static StarfieldLayerStack WithLayer(StarfieldLayerStack stack, int index, StarfieldStackLayer layer)
    {
        var layers = stack.Layers.ToArray();
        layers[index] = layer;
        return stack with { Layers = layers };
    }

    private static StarfieldLayerStack WithBlender(StarfieldLayerStack stack, int index, StarfieldStackBlender blender)
    {
        var blenders = stack.Blenders.ToArray();
        blenders[index] = blender;
        return stack with { Blenders = blenders };
    }

    private static StarfieldLayerStackDraw Draw(StarfieldLayerStack stack, StarfieldLayerStackBaseFacts? facts = null)
    {
        var accepted = StarfieldBlenderParameterMap.TryBuild(stack, facts ?? Raw, out var draw, out var refusal);

        Assert.True(accepted, refusal);
        Assert.NotNull(draw);
        Assert.Equal(string.Empty, refusal);
        return draw;
    }

    private static string Refusal(StarfieldLayerStack stack, StarfieldLayerStackBaseFacts? facts = null)
    {
        var accepted = StarfieldBlenderParameterMap.TryBuild(stack, facts ?? Raw, out var draw, out var refusal);

        Assert.False(accepted);
        Assert.Null(draw);
        Assert.NotEqual(string.Empty, refusal);
        return refusal;
    }

    /// <summary>A one-vertex submesh with no triangles carrying <paramref name="layers" /> (null: no stack).</summary>
    private static RenderableSubmesh Submesh(StarfieldLayerStackSource? layers) => new()
    {
        Positions = [0f, 0f, 0f],
        Triangles = [],
        StarfieldLayers = layers
    };

    /// <summary>Layer 1 mixed over the base by one blender (count 2, no detail), red channel of the merged color.</summary>
    private static float MergedRed(float baseValue, float layerValue, StarfieldMergeBlenderInput blender)
    {
        StarfieldMergeLayerInput[] layers =
        [
            new(new Vector3(baseValue), Vector2.Zero, 0f, 0f, 0f),
            new(new Vector3(layerValue), Vector2.Zero, 0f, 0f, 0f)
        ];
        return StarfieldLayerMergeRules.Merge(layers, new StarfieldMergeBlenderInput?[] { blender }, 2, Vector4.One)
            .Color.X;
    }

    /// <summary>A two-layer 2LayerStandard root (layers with color and normal paths) for the database-built tests.</summary>
    private static uint AddDrawableRoot(StarfieldCdbFixture fixture, string path)
    {
        var root = fixture.AddRoot(path, 2);
        fixture.Add(StringValue(root, "BSMaterial::ShaderModelComponent", "2LayerStandard"));
        return root;
    }

    /// <summary>
    ///     A <c>BSMaterial::TextureReplacement</c>, copied from StarfieldLayerStackDatabaseTests: packed, the Enabled byte
    ///     and the four floats (only when all four are given); indexed, Enabled (field 0) and the components given in the
    ///     Color wrapper (field 1, its Value field 0, the XMFLOAT4 fields 0..3, then the two wrapper terminators), then
    ///     the terminator.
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
}
