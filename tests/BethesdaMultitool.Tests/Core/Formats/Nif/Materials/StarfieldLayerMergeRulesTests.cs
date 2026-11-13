using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Materials;

/// <summary>
///     Pins <see cref="StarfieldLayerMergeRules" /> to the layered shader's merge (SF-LAYERS). Every expected bit
///     pattern was computed with the verifier's model of the retail LayeredMaterial-MO_GBUFFER- program
///     (SF-LAYERS/verify/vmodel.py), which equals the executed program on 307,200 of 307,200 values (C5) and on every
///     loop run (C3); the stager's script is SF-LAYERS/stage/vectors_stage.py and its output vectors_stage.txt. Each
///     test names the near miss that its pin rejects.
/// </summary>
public sealed class StarfieldLayerMergeRulesTests
{
    // The vector script's layers: color, normal xy (already x intensity), roughness (+12), metalness (+8),
    // occlusion (+16).
    private static readonly StarfieldMergeLayerInput L0 =
        new(new Vector3(0.2f, 0.55f, 0.9f), new Vector2(0.1f, -0.2f), 0.8f, 0.2f, 0.9f);

    private static readonly StarfieldMergeLayerInput L1 =
        new(new Vector3(0.8f, 0.3f, 0.05f), new Vector2(0.4f, 0.3f), 0.3f, 0.9f, 0.1f);

    private static readonly StarfieldMergeLayerInput L2 =
        new(new Vector3(0.25f, 0.45f, 0.95f), new Vector2(0.2f, -0.6f), 0.7f, 0.05f, 0.95f);

    private static readonly StarfieldMergeLayerInput L3 =
        new(new Vector3(0.6f, 0.1f, 0.4f), new Vector2(-0.3f, 0.1f), 0.2f, 0.5f, 0.6f);

    private static readonly StarfieldMergeLayerInput L4 =
        new(new Vector3(0.05f, 0.9f, 0.3f), new Vector2(0f, 0.5f), 0.9f, 0.7f, 0.3f);

    private static readonly StarfieldMergeLayerInput L5 =
        new(new Vector3(0.95f, 0.95f, 0.1f), new Vector2(0.6f, 0f), 0.4f, 0.1f, 0.8f);

    private static readonly Vector4 NoVertexColor = Vector4.Zero;

    // Layer 0 exactly, in the order r, g, b, nx, ny, roughness, metalness, occlusion.
    private static readonly uint[] Layer0Bits =
        [0x3E4CCCCDu, 0x3F0CCCCDu, 0x3F666666u, 0x3DCCCCCDu, 0xBE4CCCCDu, 0x3F4CCCCDu, 0x3E4CCCCDu, 0x3F666666u];

    /// <summary>
    ///     C6: the factor is a position window from P followed by a contrast window. Near misses (vectors_stage.txt):
    ///     dropping the position stage (m2 = m) and using the raw mask, each a different value on these inputs.
    /// </summary>
    [Theory]
    [InlineData(0.3f, 0.8f, 0.7f, 0.3f, 0x3E04BDB2u, 0x00000000u, 0x3E99999Au)]
    [InlineData(1.0f, 0.5f, 0.95f, 0.3f, 0x00000000u, 0x3F800000u, 0x3F800000u)]
    [InlineData(0.9f, 0.25f, 0.5f, 0.5f, 0x3E999998u, 0x3F800000u, 0x3F666666u)]
    public void PositionContrast_IsTheTwoWindowFactor(
        float m, float h, float p, float c, uint expected, uint withoutPositionStage, uint rawMask)
    {
        var factor = StarfieldLayerMergeRules.PositionContrastFactor(m, h, p, c);

        Assert.Equal(expected, BitConverter.SingleToUInt32Bits(factor));
        Assert.NotEqual(withoutPositionStage, expected);
        Assert.NotEqual(rawMask, expected);
    }

    /// <summary>
    ///     C5: Linear saturates its weight (intensity 1.3 draws layer 1 fully, r = 0.8) for the lerped channels; with
    ///     channel bit 2 its normal is the reoriented blend with the UNSATURATED weight. Near miss: an unsaturated
    ///     lerp gives r = 0x3F7AE148 (0.98).
    /// </summary>
    [Fact]
    public void Linear_SaturatesItsWeight()
    {
        var lerped = Merge2(Blender(StarfieldMergeOperator.Linear, 1f, 59, intensity: 1.3f));
        var reoriented = Merge2(Blender(StarfieldMergeOperator.Linear, 1f, 63, intensity: 1.3f));

        Assert.Equal(
            [0x3F4CCCCDu, 0x3E99999Au, 0x3D4CCCD0u, 0x3ECCCCCDu, 0x3E99999Au, 0x3E99999Au, 0x3F666666u, 0x3DCCCCD0u],
            Bits(lerped));
        Assert.Equal([0x3F131A6Bu, 0x3E58806Cu], Bits(reoriented)[3..5]);
        Assert.NotEqual(0x3F7AE148u, Bits(lerped)[0]);
        Assert.Equal(0x3F7AE148u,
            BitConverter.SingleToUInt32Bits(StarfieldLayerMergeRules.Lerp(0.2f, 0.8f, 1.3f)));
    }

    /// <summary>
    ///     C5: Additive is b + l k, unclamped and with an unsaturated weight (r = 0.8 x 1.3 + 0.2 = 1.24). Near misses:
    ///     clamped (r = 1.0) and a saturated weight (r = 1.0).
    /// </summary>
    [Fact]
    public void Additive_IsUnclampedWithAnUnsaturatedWeight()
    {
        var merged = Merge2(Blender(StarfieldMergeOperator.Additive, 1f, 63, intensity: 1.3f));

        Assert.Equal(
            [0x3F9EB852u, 0x3F70A3D8u, 0x3F770A3Du, 0x3F131A6Bu, 0x3E58806Cu, 0x3F9851ECu, 0x3FAF5C29u, 0x3F83D70Au],
            Bits(merged));
        Assert.True(merged.Color.X > 1f);
        Assert.NotEqual(0x3F800000u, Bits(merged)[0]);
    }

    /// <summary>
    ///     C5: CharacterCombine overlays the color and the +12 channel, applies linear light to +8 and multiplies +16;
    ///     its normal is the reoriented blend. Near miss: overlay on the +8 channel gives a different value.
    /// </summary>
    [Fact]
    public void CharacterCombine_UsesOverlayLinearLightAndMultiply()
    {
        Assert.Equal(0x3EC7AE15u, BitConverter.SingleToUInt32Bits(StarfieldLayerMergeRules.Overlay(0.3f, 0.8f, 0.5f)));
        Assert.Equal(0x3F266666u,
            BitConverter.SingleToUInt32Bits(StarfieldLayerMergeRules.LinearLight(0.3f, 0.8f, 0.5f)));
        Assert.Equal(0x3E19999Au,
            BitConverter.SingleToUInt32Bits(StarfieldLayerMergeRules.LinearLight(0.3f, 0.3f, 0.5f)));
        Assert.Equal(0x3E8A3D71u,
            BitConverter.SingleToUInt32Bits(StarfieldLayerMergeRules.MultiplyBlend(0.3f, 0.8f, 0.5f)));

        var merged = Merge2(Blender(StarfieldMergeOperator.CharacterCombine, 0.5f, 63));

        Assert.Equal(
            [0x3E851EB8u, 0x3EE147AFu, 0x3EFD70A4u, 0x3E9BBC72u, 0xBD1F81F2u, 0x3F23D70Bu, 0x3F19999Au, 0x3EFD70A4u],
            Bits(merged));
        Assert.NotEqual(
            BitConverter.SingleToUInt32Bits(StarfieldLayerMergeRules.Overlay(0.2f, 0.9f, 0.5f)),
            BitConverter.SingleToUInt32Bits(merged.Metalness));
    }

    /// <summary>
    ///     C5: Skin changes only the normal (reoriented) and the +16 channel (multiply). Near miss: Skin read as
    ///     CharacterCombine changes the color (r 0x3E851EB8).
    /// </summary>
    [Fact]
    public void Skin_LeavesColorAndTheEightAndTwelveChannelsUnchanged()
    {
        var merged = Merge2(Blender(StarfieldMergeOperator.Skin, 0.5f, 63));

        Assert.Equal(
            [0x3E4CCCCDu, 0x3F0CCCCDu, 0x3F666666u, 0x3E9BBC72u, 0xBD1F81F2u, 0x3F4CCCCDu, 0x3E4CCCCDu, 0x3EFD70A4u],
            Bits(merged));
        Assert.NotEqual(0x3E851EB8u, Bits(merged)[0]);
    }

    /// <summary>C5: the reoriented normal blend. Near miss: a lerp of the xy gives (0.25, 0.05).</summary>
    [Fact]
    public void Reoriented_MatchesTheListing()
    {
        var blended = StarfieldLayerMergeRules.Reoriented(new Vector2(0.1f, -0.2f), new Vector2(0.4f, 0.3f), 0.5f);

        Assert.Equal(0x3E9BBC72u, BitConverter.SingleToUInt32Bits(blended.X));
        Assert.Equal(0xBD1F81F2u, BitConverter.SingleToUInt32Bits(blended.Y));
        Assert.NotEqual(0x3E800000u, BitConverter.SingleToUInt32Bits(blended.X));
    }

    /// <summary>
    ///     C3: layer i is mixed by the blender in SLOT i - 1 of an explicit slot array. Slots [1, 0] put the
    ///     PositionContrast blender on layer 1 and the Linear one on layer 2; the near miss (the slot array ignored,
    ///     buffer entry i - 1 for layer i) gives r 0x3EAF9DB2. This test isolates the slot order only: with P 0.5 and
    ///     C 1 the PositionContrast factor equals the mask, so both blenders reduce to plain lerps (review note D9).
    /// </summary>
    [Fact]
    public void Merge_TakesTheBlenderInSlotIMinusOne()
    {
        StarfieldMergeLayerInput[] layers = [L0, L1, L2];
        StarfieldMergeBlenderInput[] entries =
        [
            Blender(StarfieldMergeOperator.Linear, 0.6f, 59),
            Blender(StarfieldMergeOperator.PositionContrast, 0.7f, 59)
        ];

        var winner = StarfieldLayerMergeRules.MergeWithSlots(
            layers, entries, [1, 0], 0u, 3, NoVertexColor, Vector4.One);
        var ignored = StarfieldLayerMergeRules.MergeWithSlots(
            layers, entries, [0, 1], 0u, 3, NoVertexColor, Vector4.One);

        Assert.Equal(
            [0x3ECBC6A8u, 0x3ED70A3Du, 0x3F3126EAu, 0x3E79DB23u, 0xBE99999Au, 0x3F19999Au, 0x3E9CAC08u, 0x3F34BC6Bu],
            Bits(winner));
        Assert.Equal(
            [0x3EAF9DB2u, 0x3EDEB852u, 0x3F483126u, 0x3E656042u, 0xBEC7AE16u, 0x3F23D70Au, 0x3E624DD4u, 0x3F4A7EF9u],
            Bits(ignored));
    }

    /// <summary>
    ///     C3: the vertex-color channel is keyed by LAYER position (CommonMaterialEntry +212, bits 2 (i - 1)), not
    ///     carried by the blender entry, so it stays with the layer when the slot array permutes the entries. Slots
    ///     [1, 0] with word 7 put PositionContrast on layer 1 reading A (0.9) and Linear on layer 2 reading G (0.25).
    ///     Near miss (pinned): the channel travelling with its entry (entry 0 carrying A, entry 1 carrying G, the
    ///     earlier form of this method) gives r 0x3E92A306, the model's result for word 13. Pins from
    ///     SF-LAYERS/stage/review_fix_vectors.txt (the verifier's model and the C# mirror agree).
    /// </summary>
    [Fact]
    public void MergeWithSlots_KeysTheVertexChannelByLayerNotByEntry()
    {
        StarfieldMergeLayerInput[] layers = [L0, L1, L2];
        var vertexColor = new Vector4(0.1f, 0.25f, 0.7f, 0.9f);
        StarfieldMergeBlenderInput[] entries =
        [
            Blender(StarfieldMergeOperator.Linear, 0.8f, 59, 1u, vertexChannel: 3),
            Blender(StarfieldMergeOperator.PositionContrast, 0.9f, 59, 1u, p: 0.5f, c: 0.5f, vertexChannel: 1)
        ];
        uint[] layerKeyed =
            [0x3F30A3D7u, 0x3EA8F5C3u, 0x3E6B851Fu, 0x3EB851ECu, 0x3DF5C290u, 0x3EC28F5Cu, 0x3F3AE147u, 0x3E8A3D72u];
        uint[] entryKeyed =
            [0x3E92A306u, 0x3EE9FBE7u, 0x3F5D566Du, 0x3E49EECCu, 0xBEE45A1Eu, 0x3F2F9DB2u, 0x3E1A6B52u, 0x3F5E69ADu];

        var merged = StarfieldLayerMergeRules.MergeWithSlots(
            layers, entries, [1, 0], 3u | (1u << 2), 3, vertexColor, Vector4.One);
        var channelWithEntry = StarfieldLayerMergeRules.Merge(
            layers, [entries[1], entries[0]], 3, vertexColor, Vector4.One, StarfieldLayerMergeRules.OpaqueLayerCap);
        var word13 = StarfieldLayerMergeRules.MergeWithSlots(
            layers, entries, [1, 0], 1u | (3u << 2), 3, vertexColor, Vector4.One);

        Assert.Equal(layerKeyed, Bits(merged));
        Assert.Equal(entryKeyed, Bits(channelWithEntry));
        Assert.Equal(entryKeyed, Bits(word13));
        Assert.NotEqual(entryKeyed, Bits(merged));
    }

    /// <summary>
    ///     C3: n = min(count &amp; 15, cap). Count 7 merges five layers on the opaque route (the same as count 5); the
    ///     near miss with no cap merges the sixth layer too; count 16 draws layer 0 only.
    /// </summary>
    [Fact]
    public void Merge_CapsAtFiveAndMasksTheCount()
    {
        StarfieldMergeLayerInput[] six = [L0, L1, L2, L3, L4, L5];
        StarfieldMergeBlenderInput?[] linear =
        [
            Blender(StarfieldMergeOperator.Linear, 0.5f, 59),
            Blender(StarfieldMergeOperator.Linear, 0.4f, 59),
            Blender(StarfieldMergeOperator.Linear, 0.3f, 59),
            Blender(StarfieldMergeOperator.Linear, 0.2f, 59),
            Blender(StarfieldMergeOperator.Linear, 0.6f, 59)
        ];
        uint[] five = [0x3EC18938u, 0x3EE52BD4u, 0x3F074539u, 0x3D68A71Du, 0x3BD1B6F0u, 0x3F11D14Eu, 0x3EE978D5u, 0x3F15B574u];
        uint[] allSix = [0x3F38A090u, 0x3F3FC116u, 0x3E8AEFB2u, 0x3EC3F3E1u, 0x3B27C58Cu, 0x3EEF88B9u, 0x3E7837B4u, 0x3F36C376u];

        Assert.Equal(five, Bits(StarfieldLayerMergeRules.Merge(six, linear, 7, NoVertexColor)));
        Assert.Equal(five, Bits(StarfieldLayerMergeRules.Merge(six, linear, 5, NoVertexColor)));
        Assert.Equal(allSix, Bits(StarfieldLayerMergeRules.Merge(six, linear, 6, NoVertexColor, 15)));
        Assert.Equal(allSix, Bits(StarfieldLayerMergeRules.Merge(
            six, linear, 6, NoVertexColor, StarfieldLayerMergeRules.TranslucencyLayerCap)));
        Assert.Equal(Layer0Bits, Bits(StarfieldLayerMergeRules.Merge(six, linear, 16, NoVertexColor)));
    }

    /// <summary>
    ///     C5: each channel bit gates its own channel (0 color, 1 normal, 3 +8, 4 +12, 5 +16), and bit 2 alone blends
    ///     nothing (it only turns Linear normals reoriented). Recast from the design's mask-59 test, which no output
    ///     can observe (review note D9). Near miss: blending every channel whenever any bit is set would make every row
    ///     equal the channel-63 row.
    /// </summary>
    [Theory]
    [InlineData(1u, new uint[] { 0x3F000000u, 0x3ED9999Au, 0x3EF33333u, 0x3DCCCCCDu, 0xBE4CCCCDu, 0x3F4CCCCDu, 0x3E4CCCCDu, 0x3F666666u })]
    [InlineData(2u, new uint[] { 0x3E4CCCCDu, 0x3F0CCCCDu, 0x3F666666u, 0x3E800000u, 0x3D4CCCCCu, 0x3F4CCCCDu, 0x3E4CCCCDu, 0x3F666666u })]
    [InlineData(4u, new uint[] { 0x3E4CCCCDu, 0x3F0CCCCDu, 0x3F666666u, 0x3DCCCCCDu, 0xBE4CCCCDu, 0x3F4CCCCDu, 0x3E4CCCCDu, 0x3F666666u })]
    [InlineData(6u, new uint[] { 0x3E4CCCCDu, 0x3F0CCCCDu, 0x3F666666u, 0x3E9BBC72u, 0xBD1F81F2u, 0x3F4CCCCDu, 0x3E4CCCCDu, 0x3F666666u })]
    [InlineData(8u, new uint[] { 0x3E4CCCCDu, 0x3F0CCCCDu, 0x3F666666u, 0x3DCCCCCDu, 0xBE4CCCCDu, 0x3F4CCCCDu, 0x3F0CCCCDu, 0x3F666666u })]
    [InlineData(16u, new uint[] { 0x3E4CCCCDu, 0x3F0CCCCDu, 0x3F666666u, 0x3DCCCCCDu, 0xBE4CCCCDu, 0x3F0CCCCDu, 0x3E4CCCCDu, 0x3F666666u })]
    [InlineData(32u, new uint[] { 0x3E4CCCCDu, 0x3F0CCCCDu, 0x3F666666u, 0x3DCCCCCDu, 0xBE4CCCCDu, 0x3F4CCCCDu, 0x3E4CCCCDu, 0x3F000000u })]
    [InlineData(63u, new uint[] { 0x3F000000u, 0x3ED9999Au, 0x3EF33333u, 0x3E9BBC72u, 0xBD1F81F2u, 0x3F0CCCCDu, 0x3F0CCCCDu, 0x3F000000u })]
    public void Merge_GatesEachChannelByItsOwnBit(uint channels, uint[] expected)
    {
        var merged = Merge2(Blender(StarfieldMergeOperator.Linear, 0.5f, channels));

        Assert.Equal(expected, Bits(merged));
        if (channels != 63u)
        {
            Assert.NotEqual(
                Bits(Merge2(Blender(StarfieldMergeOperator.Linear, 0.5f, 63u))),
                Bits(merged));
        }
    }

    /// <summary>
    ///     C5: flag bit 0 selects vertex-color channel UMin(2-bit field, 3): k = vc x m and h = vc. PositionContrast
    ///     (P 0.5, C 0.5, mask 0.9) with channel 1 (G = 0.25) gives f 0x3E999998 (r 0x3EC28F5C). Near misses: the flag
    ///     ignored (h 0.5, f 1, r 0x3F4CCCCD) and channel 0 (R 0.1, f 0: layer 0 unchanged).
    /// </summary>
    [Fact]
    public void Mask_FlagBitZeroUsesTheSelectedVertexChannel()
    {
        var vertexColor = new Vector4(0.1f, 0.25f, 0.7f, 0.9f);
        var green = Blender(StarfieldMergeOperator.PositionContrast, 0.9f, 59, 1u, p: 0.5f, c: 0.5f, vertexChannel: 1);

        var merged = Merge2(green, vertexColor);
        var flagIgnored = Merge2(green with { Flags = 0 }, vertexColor);
        var redChannel = Merge2(green with { VertexChannel = 0 }, vertexColor);
        var linearAlpha = Merge2(Blender(StarfieldMergeOperator.Linear, 0.8f, 59, 1u, vertexChannel: 3), vertexColor);

        Assert.Equal(
            [0x3EC28F5Cu, 0x3EF33334u, 0x3F251EB9u, 0x3E428F5Cu, 0xBD4CCCD4u, 0x3F266667u, 0x3ED1EB84u, 0x3F28F5C3u],
            Bits(merged));
        Assert.Equal(
            [0x3F4CCCCDu, 0x3E99999Au, 0x3D4CCCD0u, 0x3ECCCCCDu, 0x3E99999Au, 0x3E99999Au, 0x3F666666u, 0x3DCCCCD0u],
            Bits(flagIgnored));
        Assert.Equal(Layer0Bits, Bits(redChannel));
        Assert.Equal(
            [0x3F21CAC1u, 0x3EBD70A4u, 0x3E9374BEu, 0x3EA1CAC1u, 0x3E23D709u, 0x3EE147AFu, 0x3F343957u, 0x3EA5E356u],
            Bits(linearAlpha));
    }

    /// <summary>
    ///     C5: flag bit 1 alone multiplies the mask by the detail red; bits 0 and 1 together multiply the vertex-color
    ///     vector by the detail RGBA. Near miss: the detail ignored, r = lerp(0.2, 0.8, 0.8) = 0.68 (0x3F2E147B).
    /// </summary>
    [Fact]
    public void DetailFlags_ScaleTheMaskOrTheVertexColor()
    {
        var vertexColor = new Vector4(0.1f, 0.25f, 0.7f, 0.9f);
        var detail = new Vector4(0.5f, 0.25f, 0.75f, 1f);
        StarfieldMergeLayerInput[] layers = [L0, L1];

        var maskOnly = StarfieldLayerMergeRules.Merge(
            layers, [Blender(StarfieldMergeOperator.Linear, 0.8f, 59, 2u)], 2, vertexColor, detail,
            StarfieldLayerMergeRules.OpaqueLayerCap);
        var vertex = StarfieldLayerMergeRules.Merge(
            layers, [Blender(StarfieldMergeOperator.Linear, 0.8f, 59, 3u, vertexChannel: 2)], 2, vertexColor, detail,
            StarfieldLayerMergeRules.OpaqueLayerCap);

        Assert.Equal(
            [0x3EE147AEu, 0x3EE66667u, 0x3F0F5C28u, 0x3E6147AEu, 0x00000000u, 0x3F19999Au, 0x3EF5C290u, 0x3F147AE1u],
            Bits(maskOnly));
        Assert.Equal(
            [0x3EE76C8Cu, 0x3EE3D70Bu, 0x3F0B020Cu, 0x3E676C8Cu, 0x3C23D700u, 0x3F170A3Eu, 0x3EFCED92u, 0x3F10624Eu],
            Bits(vertex));
        Assert.NotEqual(
            BitConverter.SingleToUInt32Bits(StarfieldLayerMergeRules.Lerp(0.2f, 0.8f, 0.8f)),
            Bits(maskOnly)[0]);
    }

    /// <summary>
    ///     C5 and C6: PositionContrast blends every channel by f (P 0.7, C 0.3, mask 0.3, flag bit 0, channel 2 =
    ///     0.8); with channel bit 2 its normal is reoriented by f, without it lerped by f. Near miss: the two normal
    ///     rows differ.
    /// </summary>
    [Fact]
    public void PositionContrast_BlendsEveryChannelAndHonorsTheReorientedBit()
    {
        var vertexColor = new Vector4(0.1f, 0.25f, 0.8f, 0.9f);
        var reorientedBlender = Blender(
            StarfieldMergeOperator.PositionContrast, 0.3f, 63, 1u, p: 0.7f, c: 0.3f, vertexChannel: 2);

        var reoriented = Merge2(reorientedBlender, vertexColor);
        var lerped = Merge2(reorientedBlender with { Channels = 59 }, vertexColor);

        Assert.Equal(
            [0x3E8E38E9u, 0x3F0480F2u, 0x3F4A314Au, 0x3E1C3B6Eu, 0xBE2430D3u, 0x3F3C3517u, 0x3E94DBFEu, 0x3F4BDA0Fu],
            Bits(reoriented));
        Assert.Equal(
            [0x3E8E38E9u, 0x3F0480F2u, 0x3F4A314Au, 0x3E0E38E9u, 0xBE0A6DF4u, 0x3F3C3517u, 0x3E94DBFEu, 0x3F4BDA0Fu],
            Bits(lerped));
    }

    /// <summary>
    ///     C11: the vertex-tint polynomial with the listing's exact float32 coefficients. Near misses: the same
    ///     polynomial with float32 of the rounded decimals (the design's first form; review finding D1), x^2.2 and the
    ///     raw value.
    /// </summary>
    [Theory]
    [InlineData(0, 0x00000000u, 0x00000000u, 0x00000000u)]
    [InlineData(1, 0x3A8397ADu, 0x3A8397AAu, 0x36AA5B8Du)]
    [InlineData(64, 0x3D522052u, 0x3D522056u, 0x3D43B084u)]
    [InlineData(128, 0x3E5D0467u, 0x3E5D046Cu, 0x3E60C9C9u)]
    [InlineData(255, 0x3F800439u, 0x3F80043Bu, 0x3F800000u)]
    public void DecodeVertexTint_IsTheShaderPolynomial(int value, uint expected, uint decimalCoefficients, uint gamma22)
    {
        var x = value / 255f;

        var decoded = BitConverter.SingleToUInt32Bits(StarfieldLayerMergeRules.DecodeVertexTint(x));

        Assert.Equal(expected, decoded);
        if (value != 0)
        {
            Assert.NotEqual(decimalCoefficients, decoded);
            Assert.NotEqual(gamma22, decoded);
            Assert.NotEqual(BitConverter.SingleToUInt32Bits(x), decoded);
        }
    }

    /// <summary>
    ///     SF-LAYERS part-b2 test 1 (8.9, Read: SF-MESH-STREAMS): a mesh without COLOR reads white paint, and white paint
    ///     makes a vertex-weighted PositionContrast mixer cover fully. Base 0.25, layer 1 0.75, flat normals;
    ///     PositionContrast, flags 1, mask 0.25, intensity 1, channels 63, P 0.5, C 1, channel Red; count 2. White
    ///     (1, 1, 1, 1) gives 0.75 exactly (f = 1). Near misses: zero paint (0, 0, 0, 0), the rule an all-zero stream
    ///     would give, covers nothing (0.25, f = 0); half paint gives 0.375 (f = 0.25). The P = 1 edge (design 5a,
    ///     d_counts.txt line 2): white paint at P = 1 is not full cover, f(0, 1, 1, 1) = 0x3F795FD7 (0.9741186).
    /// </summary>
    [Fact]
    public void Merge_WhitePaintCoversFully_ZeroPaintCoversNothing()
    {
        StarfieldMergeLayerInput[] layers =
        [
            new(new Vector3(0.25f, 0.25f, 0.25f), Vector2.Zero, 0f, 0f, 0f),
            new(new Vector3(0.75f, 0.75f, 0.75f), Vector2.Zero, 0f, 0f, 0f)
        ];
        var blender = Blender(StarfieldMergeOperator.PositionContrast, 0.25f, 63, flags: 1, p: 0.5f, c: 1f);

        var white = StarfieldLayerMergeRules.Merge(layers, [blender], 2, Vector4.One);
        var zero = StarfieldLayerMergeRules.Merge(layers, [blender], 2, Vector4.Zero);
        var half = StarfieldLayerMergeRules.Merge(layers, [blender], 2, new Vector4(0.5f, 0.5f, 0.5f, 0.5f));

        Assert.Equal(new Vector3(0.75f, 0.75f, 0.75f), white.Color);
        Assert.Equal(new Vector3(0.25f, 0.25f, 0.25f), zero.Color);
        Assert.Equal(new Vector3(0.375f, 0.375f, 0.375f), half.Color);
        Assert.Equal(
            0x3F795FD7u,
            BitConverter.SingleToUInt32Bits(StarfieldLayerMergeRules.PositionContrastFactor(0f, 1f, 1f, 1f)));
        Assert.NotEqual(1f, StarfieldLayerMergeRules.PositionContrastFactor(0f, 1f, 1f, 1f));
    }

    /// <summary>
    ///     SF-LAYERS part-b2 test 2 (8.9, Read: C11): the vertex tint of white paint is the polynomial's value at 1,
    ///     1.0001289 (0x3F800439, d_counts.txt line 10), with no special case. Near miss: a rule that tinted white
    ///     paint by exactly 1. Zero paint decodes to 0 (line 11).
    /// </summary>
    [Fact]
    public void DecodeVertexTint_WhiteIsTheGamesValue()
    {
        var white = StarfieldLayerMergeRules.DecodeVertexTint(1f);

        Assert.Equal(0x3F800439u, BitConverter.SingleToUInt32Bits(white));
        Assert.NotEqual(1f, white);
        Assert.Equal(0u, BitConverter.SingleToUInt32Bits(StarfieldLayerMergeRules.DecodeVertexTint(0f)));
    }

    /// <summary>
    ///     The shader's switch also holds cases 6 (multiply), 7 (overlay) and 8 (linear light) on every channel, which
    ///     no BlendMode name reaches; 0 (Height), 9 and <see cref="StarfieldMergeOperator.None" /> change nothing.
    /// </summary>
    [Theory]
    [InlineData((byte)6, new uint[] { 0x3E3851EBu, 0x3EB70A3Du, 0x3EF1EB84u, 0x3D8F5C29u, 0xBE051EB8u, 0x3F051EB8u, 0x3E428F5Cu, 0x3EFD70A4u })]
    [InlineData((byte)7, new uint[] { 0x3E851EB8u, 0x3EE147AFu, 0x3EFD70A4u, 0x3DB851EBu, 0x00000000u, 0x3F23D70Bu, 0x3E8F5C29u, 0x3F0A3D71u })]
    [InlineData((byte)8, new uint[] { 0x3F19999Au, 0x3E8CCCCDu, 0x3EE66666u, 0x3D4CCCCDu, 0xBDCCCCCDu, 0x3EE66667u, 0x3F19999Au, 0x3EE66666u })]
    [InlineData((byte)0, new uint[] { 0x3E4CCCCDu, 0x3F0CCCCDu, 0x3F666666u, 0x3DCCCCCDu, 0xBE4CCCCDu, 0x3F4CCCCDu, 0x3E4CCCCDu, 0x3F666666u })]
    [InlineData((byte)9, new uint[] { 0x3E4CCCCDu, 0x3F0CCCCDu, 0x3F666666u, 0x3DCCCCCDu, 0xBE4CCCCDu, 0x3F4CCCCDu, 0x3E4CCCCDu, 0x3F666666u })]
    [InlineData((byte)255, new uint[] { 0x3E4CCCCDu, 0x3F0CCCCDu, 0x3F666666u, 0x3DCCCCCDu, 0xBE4CCCCDu, 0x3F4CCCCDu, 0x3E4CCCCDu, 0x3F666666u })]
    public void Modes6To8AndUnknown_FollowTheShaderSwitch(byte mode, uint[] expected)
    {
        var merged = Merge2(Blender((StarfieldMergeOperator)mode, 0.5f, 63));

        Assert.Equal(expected, Bits(merged));
    }

    /// <summary>
    ///     A null blender skips its layer (SA-4), and the authored ordinals cast to operators directly (C7).
    /// </summary>
    [Fact]
    public void Merge_SkipsANullBlenderAndMapsAuthoredModes()
    {
        var skipped = StarfieldLayerMergeRules.Merge([L0, L1], [null], 2, NoVertexColor);

        Assert.Equal(Layer0Bits, Bits(skipped));
        Assert.Equal(StarfieldMergeOperator.Linear, StarfieldLayerMergeRules.OperatorFor(StarfieldLayerBlendMode.Linear));
        Assert.Equal(StarfieldMergeOperator.Skin, StarfieldLayerMergeRules.OperatorFor(StarfieldLayerBlendMode.Skin));
        Assert.Equal(StarfieldMergeOperator.Height, StarfieldLayerMergeRules.OperatorFor(StarfieldLayerBlendMode.Height));
        Assert.Equal(StarfieldMergeOperator.None, StarfieldLayerMergeRules.OperatorFor(null));
    }

    /// <summary>
    ///     The post-loop z, sqrt(1 - saturate(x^2 + y^2)), of the slot-order winner's normal. Designer-Read only: the
    ///     verifier's rig stopped before this block (review finding D4), so this pins BMT's statement, not the engine.
    /// </summary>
    [Fact]
    public void ReconstructNormalZ_RebuildsFromXy()
    {
        var normal = new Vector2(BitConverter.UInt32BitsToSingle(0x3E79DB23u), BitConverter.UInt32BitsToSingle(0xBE99999Au));

        Assert.Equal(0x3F6C15B2u, BitConverter.SingleToUInt32Bits(StarfieldLayerMergeRules.ReconstructNormalZ(normal)));
    }

    [Fact]
    public void Merge_RejectsAnEmptyStackAndAnOutOfRangeCap()
    {
        Assert.Throws<ArgumentException>(() => StarfieldLayerMergeRules.Merge([], [], 1, NoVertexColor));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            StarfieldLayerMergeRules.Merge([L0], [], 1, NoVertexColor, 0));
    }

    private static StarfieldMergeResult Merge2(StarfieldMergeBlenderInput blender, Vector4 vertexColor = default)
    {
        return StarfieldLayerMergeRules.Merge([L0, L1], [blender], 2, vertexColor);
    }

    private static StarfieldMergeBlenderInput Blender(
        StarfieldMergeOperator op,
        float mask,
        uint channels,
        uint flags = 0,
        float intensity = 1f,
        float p = 0.5f,
        float c = 1f,
        int vertexChannel = 0)
    {
        return new StarfieldMergeBlenderInput(op, flags, mask, intensity, channels, p, c, vertexChannel);
    }

    private static uint[] Bits(StarfieldMergeResult result)
    {
        return
        [
            BitConverter.SingleToUInt32Bits(result.Color.X),
            BitConverter.SingleToUInt32Bits(result.Color.Y),
            BitConverter.SingleToUInt32Bits(result.Color.Z),
            BitConverter.SingleToUInt32Bits(result.Normal.X),
            BitConverter.SingleToUInt32Bits(result.Normal.Y),
            BitConverter.SingleToUInt32Bits(result.Roughness),
            BitConverter.SingleToUInt32Bits(result.Metalness),
            BitConverter.SingleToUInt32Bits(result.Occlusion)
        ];
    }
}
