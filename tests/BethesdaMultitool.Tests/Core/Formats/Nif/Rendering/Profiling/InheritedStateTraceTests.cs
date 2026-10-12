using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     The platform-neutral half of the inherited-state trace (R1 instrument C0.3c): the shadow-matrix hash and the
///     event fields one snapshot becomes. The snapshot is read by WorldView3DControl, which only the Windows build
///     compiles.
/// </summary>
public sealed class InheritedStateTraceTests
{
    [Fact]
    public void PassName_NamesEachRenderBody()
    {
        Assert.Equal("live", InheritedStateTrace.PassName(InheritedStateTracePass.Live));
        Assert.Equal("capture", InheritedStateTrace.PassName(InheritedStateTracePass.Capture));
        Assert.Equal("top-down", InheritedStateTrace.PassName(InheritedStateTracePass.TopDown));
        Assert.Equal("export", InheritedStateTrace.PassName(InheritedStateTracePass.Export));
    }

    [Fact]
    public void HashMatrices_OfIdentityMatricesIsTheFnv1aOfTheirBytes()
    {
        // Independent reference: FNV-1a 64 over the little-endian bytes of the 64 floats, row by row.
        var bytes = new List<byte>();
        for (var matrix = 0; matrix < 4; matrix++)
        {
            for (var row = 0; row < 4; row++)
            {
                for (var column = 0; column < 4; column++)
                {
                    bytes.AddRange(BitConverter.GetBytes(row == column ? 1f : 0f));
                }
            }
        }

        var expected = 14695981039346656037UL;
        foreach (var value in bytes)
        {
            expected ^= value;
            expected *= 1099511628211UL;
        }

        var identity = Matrix4x4.Identity;
        Assert.Equal(expected, InheritedStateTrace.HashMatrices(identity, identity, identity, identity));
    }

    [Fact]
    public void HashMatrices_SeesOneFlippedBitAndTheMatrixOrder()
    {
        var a = Matrix4x4.CreateTranslation(1f, 2f, 3f);
        var b = Matrix4x4.CreateScale(4f);
        var nudged = a;
        nudged.M43 = BitConverter.UInt32BitsToSingle(BitConverter.SingleToUInt32Bits(a.M43) ^ 1u);

        var baseline = InheritedStateTrace.HashMatrices(a, b, a, b);

        Assert.Equal(baseline, InheritedStateTrace.HashMatrices(a, b, a, b));
        Assert.NotEqual(baseline, InheritedStateTrace.HashMatrices(nudged, b, a, b));
        Assert.NotEqual(baseline, InheritedStateTrace.HashMatrices(b, a, a, b));
    }

    [Fact]
    public void ToFields_WritesEveryInheritedValue()
    {
        var state = Snapshot() with
        {
            LeafBillboardRight = new Vector4(1f, 0f, 0f, 0.4f),
            LeafBillboardUp = new Vector4(0f, 0f, 1f, 0f),
            Visibility = new ReferenceVisibilityKey(3, (1UL << 2) | (1UL << 9), true, false, true, false, 7),
            TransparencyStreamActive = true,
            ShadowCaptureArmed = true,
            ReferenceSceneDepthIndex = 41u,
            ReferenceSceneDepthSampleCount = 4,
            ShadowParams0 = new Vector4(1f, 0.5f, 0.25f, 2048f),
            ShadowMatricesHash = 0x0123456789ABCDEFUL,
            WaterSceneDepthIndex = 42u,
            WaterSceneDepthSampleCount = 4,
            WaterReflectionIndex = 43u,
            WaterReflectionSceneWidth = 1450u,
            WaterReflectionSceneHeight = 900u,
            WaterReflectionIsScene = true,
            DepthSrvIndex = 12u,
            WaterReflectionSrvIndex = 15u
        };

        var fields = InheritedStateTrace.ToFields(
            InheritedStateTracePass.TopDown, InheritedStateTracePhase.Enter, 1234, state);

        Assert.Equal("top-down", fields["pass"]);
        Assert.Equal("enter", fields["phase"]);
        Assert.Equal(1234L, fields["frame"]);
        Assert.Equal(new float?[] { 1f, 0f, 0f, 0.4f }, (float?[])fields["leafBillboardRight"]!);
        Assert.Equal(new float?[] { 0f, 0f, 1f, 0f }, (float?[])fields["leafBillboardUp"]!);
        Assert.Equal("0x0000000000000204", fields["hiddenCategoryMask"]);
        Assert.Equal(2, fields["hiddenCategoryCount"]);
        Assert.True((bool)fields["showInitiallyDisabled"]!);
        Assert.False((bool)fields["showGrass"]!);
        Assert.Equal(3, fields["enabledOverrideVersion"]);
        Assert.Equal(7, fields["dayNightVersion"]);
        Assert.True((bool)fields["transparencyStreamActive"]!);
        Assert.True((bool)fields["shadowCaptureArmed"]!);
        Assert.Equal(41u, fields["referenceSceneDepthIndex"]);
        Assert.Equal(4, fields["referenceSceneDepthSampleCount"]);
        var shadowParams = (float?[][])fields["shadowParams"]!;
        Assert.Equal(4, shadowParams.Length);
        Assert.Equal(new float?[] { 1f, 0.5f, 0.25f, 2048f }, shadowParams[0]);
        Assert.Equal("0x0123456789ABCDEF", fields["shadowMatricesHash"]);
        Assert.Equal(42u, fields["waterSceneDepthIndex"]);
        Assert.Equal(43u, fields["waterReflectionIndex"]);
        Assert.Equal(1450u, fields["waterReflectionSceneWidth"]);
        Assert.True((bool)fields["waterReflectionIsScene"]!);
        Assert.Equal(12u, fields["depthSrvIndex"]);
        Assert.Null(fields["captureDepthSrvIndex"]);
        Assert.Equal(15u, fields["waterReflectionSrvIndex"]);
    }

    [Fact]
    public void ToFields_WritesNoSrvAndNonFiniteValuesAsNull()
    {
        var state = Snapshot() with
        {
            LeafBillboardRight = new Vector4(float.NaN, 0f, float.PositiveInfinity, 0f),
            AnimationClockSeconds = double.NaN,
            ShadowParams3 = new Vector4(float.NegativeInfinity, 0f, 0f, 0f),
            ReferenceSceneDepthIndex = InheritedStateTrace.NoBindlessIndex,
            WaterSceneDepthIndex = InheritedStateTrace.NoBindlessIndex,
            WaterReflectionIndex = InheritedStateTrace.NoBindlessIndex
        };

        var fields = InheritedStateTrace.ToFields(
            InheritedStateTracePass.Export, InheritedStateTracePhase.Exit, 0, state);

        Assert.Equal("exit", fields["phase"]);
        Assert.Equal(new float?[] { null, 0f, null, 0f }, (float?[])fields["leafBillboardRight"]!);
        Assert.Null(fields["animationClockSeconds"]);
        Assert.Equal(new float?[] { null, 0f, 0f, 0f }, ((float?[][])fields["shadowParams"]!)[3]);
        Assert.Null(fields["referenceSceneDepthIndex"]);
        Assert.Null(fields["waterSceneDepthIndex"]);
        Assert.Null(fields["waterReflectionIndex"]);
    }

    [Fact]
    public void ToFields_SerializesThroughTheTraceWriter()
    {
        var state = Snapshot() with
        {
            LeafBillboardRight = new Vector4(float.NaN, 1f, 2f, 3f),
            AnimationClockSeconds = double.PositiveInfinity
        };

        var json = RendererProfilerTraceJson.Serialize(
            InheritedStateTrace.ToFields(InheritedStateTracePass.Live, InheritedStateTracePhase.Exit, 9, state));

        Assert.Contains("\"pass\":\"live\"", json, StringComparison.Ordinal);
        Assert.Contains("\"leafBillboardRight\":[null,1,2,3]", json, StringComparison.Ordinal);
        Assert.Contains("\"animationClockSeconds\":null", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Snapshot_ComparesByValue()
    {
        var left = Snapshot() with { ShadowCaptureArmed = true, WaterReflectionSrvIndex = 15u };
        var right = Snapshot() with { ShadowCaptureArmed = true, WaterReflectionSrvIndex = 15u };

        Assert.Equal(left, right);
        Assert.NotEqual(left, right with { TransparencyStreamActive = true });
    }

    private static InheritedStateSnapshot Snapshot()
    {
        return new InheritedStateSnapshot(
            HasReferences: true,
            LeafBillboardRight: Vector4.UnitX,
            LeafBillboardUp: Vector4.UnitZ,
            Visibility: default,
            TransparencyStreamActive: false,
            ShadowCaptureArmed: false,
            CaptureWindActive: false,
            AnimationClockSeconds: 0d,
            ReferenceSceneDepthIndex: InheritedStateTrace.NoBindlessIndex,
            ReferenceSceneDepthSampleCount: 0,
            ShadowParams0: Vector4.Zero,
            ShadowParams1: Vector4.Zero,
            ShadowParams2: Vector4.Zero,
            ShadowParams3: Vector4.Zero,
            ShadowMatricesHash: 0UL,
            HasWater: true,
            WaterSceneDepthIndex: InheritedStateTrace.NoBindlessIndex,
            WaterSceneDepthSampleCount: 1,
            WaterReflectionIndex: InheritedStateTrace.NoBindlessIndex,
            WaterReflectionSceneWidth: 0u,
            WaterReflectionSceneHeight: 0u,
            WaterReflectionIsScene: false,
            ShowLighting: true,
            ShowFog: true,
            ShowSky: true,
            DepthSrvIndex: null,
            CaptureDepthSrvIndex: null,
            CaptureWaterOpaqueSnapshotSrvIndex: null,
            OpaqueDepthSnapshotSrvIndex: null,
            WaterOpaqueSnapshotSrvIndex: null,
            WaterReflectionSrvIndex: null);
    }
}
