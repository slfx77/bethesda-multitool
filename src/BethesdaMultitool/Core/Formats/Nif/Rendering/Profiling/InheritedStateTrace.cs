using System.Globalization;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     The inherited-state trace (R1 instrument C0.3c): per-pass telemetry of the renderer state the World tab's four
///     render bodies (live, capture, top-down, export) inherit from one another, written as
///     <see cref="EventName" /> events to the profiler trace. Off unless
///     <c>FALLOUT_VIEWER_INHERITED_STATE_TRACE=1</c> (BethesdaRendererProfiler <c>--trace-inherited-state</c> sets it);
///     the switch is read once, so with it off every call site's guard is a constant the JIT removes.
/// </summary>
internal static class InheritedStateTrace
{
    /// <summary>The trace event name.</summary>
    internal const string EventName = "inherited-state";

    /// <summary>The renderers' "no SRV" bindless index (<c>NoSceneDepth</c>, <c>NoNormalMap</c>, <c>NoDepthSrv</c>).</summary>
    internal const uint NoBindlessIndex = 0xFFFFFFFFu;

    private const ulong FnvOffsetBasis = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;

    /// <summary>True when the trace is switched on for this process.</summary>
    internal static bool IsEnabled { get; } =
        EnvironmentVariables.IsEnabled(EnvironmentVariables.Viewer.InheritedStateTrace);

    /// <summary>The trace name of a render body.</summary>
    internal static string PassName(InheritedStateTracePass pass)
    {
        return pass switch
        {
            InheritedStateTracePass.Live => "live",
            InheritedStateTracePass.Capture => "capture",
            InheritedStateTracePass.TopDown => "top-down",
            InheritedStateTracePass.Export => "export",
            _ => throw new ArgumentOutOfRangeException(nameof(pass), pass, "Unknown render body.")
        };
    }

    /// <summary>
    ///     FNV-1a (64-bit) over the raw IEEE-754 bits of the four matrices, row by row: equal exactly when every bound
    ///     float is bit-identical, so it can stand in for 64 floats in a trace line.
    /// </summary>
    internal static ulong HashMatrices(
        Matrix4x4 matrix0,
        Matrix4x4 matrix1,
        Matrix4x4 matrix2,
        Matrix4x4 matrix3)
    {
        var hash = FnvOffsetBasis;
        hash = Mix(hash, matrix0);
        hash = Mix(hash, matrix1);
        hash = Mix(hash, matrix2);
        hash = Mix(hash, matrix3);
        return hash;
    }

    /// <summary>
    ///     The event fields for one snapshot. A non-finite float becomes null (the trace writer refuses non-finite
    ///     numbers), a bindless index of <see cref="NoBindlessIndex" /> becomes null, and 64-bit masks and hashes are
    ///     written as hexadecimal strings.
    /// </summary>
    internal static Dictionary<string, object?> ToFields(
        InheritedStateTracePass pass,
        InheritedStateTracePhase phase,
        long frame,
        in InheritedStateSnapshot state)
    {
        var visibility = state.Visibility;
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["pass"] = PassName(pass),
            ["phase"] = phase == InheritedStateTracePhase.Enter ? "enter" : "exit",
            ["frame"] = frame,
            ["hasReferences"] = state.HasReferences,
            ["leafBillboardRight"] = Components(state.LeafBillboardRight),
            ["leafBillboardUp"] = Components(state.LeafBillboardUp),
            ["hiddenCategoryMask"] = Hex(visibility.HiddenCategoryMask),
            ["hiddenCategoryCount"] = BitOperations.PopCount(visibility.HiddenCategoryMask),
            ["showInitiallyDisabled"] = visibility.ShowInitiallyDisabled,
            ["showGrass"] = visibility.ShowGrass,
            ["showMarkers"] = visibility.ShowMarkers,
            ["showImposters"] = visibility.ShowImposters,
            ["enabledOverrideVersion"] = visibility.EnabledOverrideVersion,
            ["dayNightVersion"] = visibility.DayNightVersion,
            ["transparencyStreamActive"] = state.TransparencyStreamActive,
            ["shadowCaptureArmed"] = state.ShadowCaptureArmed,
            ["captureWindActive"] = state.CaptureWindActive,
            ["animationClockSeconds"] = Finite(state.AnimationClockSeconds),
            ["referenceSceneDepthIndex"] = Index(state.ReferenceSceneDepthIndex),
            ["referenceSceneDepthSampleCount"] = state.ReferenceSceneDepthSampleCount,
            ["shadowParams"] = new[]
            {
                Components(state.ShadowParams0),
                Components(state.ShadowParams1),
                Components(state.ShadowParams2),
                Components(state.ShadowParams3)
            },
            ["shadowMatricesHash"] = Hex(state.ShadowMatricesHash),
            ["hasWater"] = state.HasWater,
            ["waterSceneDepthIndex"] = Index(state.WaterSceneDepthIndex),
            ["waterSceneDepthSampleCount"] = state.WaterSceneDepthSampleCount,
            ["waterReflectionIndex"] = Index(state.WaterReflectionIndex),
            ["waterReflectionSceneWidth"] = state.WaterReflectionSceneWidth,
            ["waterReflectionSceneHeight"] = state.WaterReflectionSceneHeight,
            ["waterReflectionIsScene"] = state.WaterReflectionIsScene,
            ["showLighting"] = state.ShowLighting,
            ["showFog"] = state.ShowFog,
            ["showSky"] = state.ShowSky,
            ["depthSrvIndex"] = state.DepthSrvIndex,
            ["captureDepthSrvIndex"] = state.CaptureDepthSrvIndex,
            ["captureWaterOpaqueSnapshotSrvIndex"] = state.CaptureWaterOpaqueSnapshotSrvIndex,
            ["opaqueDepthSnapshotSrvIndex"] = state.OpaqueDepthSnapshotSrvIndex,
            ["waterOpaqueSnapshotSrvIndex"] = state.WaterOpaqueSnapshotSrvIndex,
            ["waterReflectionSrvIndex"] = state.WaterReflectionSrvIndex
        };
    }

    private static ulong Mix(ulong hash, Matrix4x4 matrix)
    {
        ReadOnlySpan<float> values =
        [
            matrix.M11, matrix.M12, matrix.M13, matrix.M14,
            matrix.M21, matrix.M22, matrix.M23, matrix.M24,
            matrix.M31, matrix.M32, matrix.M33, matrix.M34,
            matrix.M41, matrix.M42, matrix.M43, matrix.M44
        ];
        foreach (var value in values)
        {
            var bits = BitConverter.SingleToUInt32Bits(value);
            for (var shift = 0; shift < 32; shift += 8)
            {
                hash ^= (bits >> shift) & 0xFFu;
                hash *= FnvPrime;
            }
        }

        return hash;
    }

    private static float?[] Components(Vector4 value)
    {
        return [Finite(value.X), Finite(value.Y), Finite(value.Z), Finite(value.W)];
    }

    private static float? Finite(float value)
    {
        return float.IsFinite(value) ? value : null;
    }

    private static double? Finite(double value)
    {
        return double.IsFinite(value) ? value : null;
    }

    private static uint? Index(uint value)
    {
        return value == NoBindlessIndex ? null : value;
    }

    private static string Hex(ulong value)
    {
        return "0x" + value.ToString("X16", CultureInfo.InvariantCulture);
    }
}
