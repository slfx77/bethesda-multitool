// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     NPC-FACE-2 test (c) and the D3/D4 wiring: where the live frame and the windowless capture take the scene's
///     display transform. Source contracts, because the live frame and the background pass are App code and the
///     capture owner is Windows GUI code (<c>#if WINDOWS_GUI</c>), none of which the net10.0 test project compiles. The
///     values are tested by behavior in BethesdaViewerDisplayTransformPolicyTests, ViewerBackdropClearColorTests,
///     StatedBackdropTests, NativeActorTilePersistencePolicyTests, BethesdaViewerDisplayTransformOverrideTests and,
///     on a device, BethesdaViewerDisplayTransformGpuTests.
/// </summary>
public sealed class BethesdaViewerDisplayTransformSourceContractTests
{
    /// <summary>The statement every capture scene runs after installing the scene.</summary>
    private const string CaptureSceneStatement =
        "target.TonemapSettings = BethesdaViewerDisplayTransformPolicy.Resolve();";

    /// <summary>
    ///     Test (c): the live frame sets the surface's transform from Resolve() before the tonemap resolve. The frame
    ///     clear and the background picture take no transform: every standalone scene ends with the plain clamp, so
    ///     their scene values are their display values (owner ruling of December 17, 2026). Near miss: keying the
    ///     backdrop on the resolved settings would change it under a FALLOUT_VIEWER_TONEMAP override.
    /// </summary>
    [Fact]
    public void LiveFrameResolvesTheTransformAndKeepsTheBackdropOffIt()
    {
        var render = SourceContract.Extract(SourceContract.ReadAppSource("BethesdaSceneViewerControl.Lifecycle.cs"),
            "private void RenderNativeFrame(", "private void ReleasePanelSurface()");

        SourceContract.AssertOrder(render,
            "surface.TonemapSettings = BethesdaViewerDisplayTransformPolicy.Resolve();",
            "BethesdaViewerPresentationPolicy.ResolveSceneClearColor(scene.Purpose, backdrop);",
            "commandList.ClearRenderTargetView(",
            "graphics.Backdrop.Draw(",
            "session.Render(frame);",
            "surface.ResolveTo(graphics.Recorder, backBuffer);");
        Assert.Equal(1, SourceContract.CountOccurrences(render, "surface.TonemapSettings = "));
        Assert.Equal(1, SourceContract.CountOccurrences(render, "BethesdaViewerDisplayTransformPolicy.Resolve("));
        Assert.DoesNotContain("Canonical", render, StringComparison.Ordinal);
        Assert.DoesNotContain("canonical", render, StringComparison.Ordinal);
        Assert.DoesNotContain("GammaAces", render, StringComparison.Ordinal);
        Assert.DoesNotContain("surface.TonemapSettings)", render, StringComparison.Ordinal);
    }

    /// <summary>
    ///     D3: the background pass writes the picture's texel as it is, since the plain clamp shows it unchanged; the
    ///     constant buffer keeps its 32 bytes and layout, the y lane (which chose the inverse of GammaAces until the
    ///     owner ruling of December 17, 2026) now unused. Near miss: a shader that still inverts GammaAces would show
    ///     the picture brighter under the clamp.
    /// </summary>
    [Fact]
    public void BackgroundPassWritesThePictureAsItIs()
    {
        var pass = SourceContract.ReadAppSource("BethesdaViewerBackdropPass12.cs");
        Assert.DoesNotContain("inverseGammaAces", pass, StringComparison.Ordinal);
        Assert.Contains("uint targetHeight)", pass, StringComparison.Ordinal);
        var layout = SourceContract.Extract(pass, "private struct BackdropConstants", "}");
        SourceContract.AssertOrder(layout, "public const uint ByteSize = 32;", "public System.Numerics.Vector4 Crop;",
            "public uint TexIndex;", "public uint Pad0;", "public uint Pad1;", "public uint Pad2;");
        Assert.DoesNotContain("InverseGammaAces", layout, StringComparison.Ordinal);

        var shader = SourceContract.ReadShaderSource("viewer_backdrop.frag.hlsl");
        var main = SourceContract.Extract(shader, "float4 main(PSInput input) : SV_Target", "\n}");
        Assert.Contains("return float4(display, 1.0);", main, StringComparison.Ordinal);
        Assert.DoesNotContain("InverseGammaAces", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("uTexIndex.y", main, StringComparison.Ordinal);
    }

    /// <summary>
    ///     D4: every capture scene (render npc --gpu, the Actors tab's native tiles, dialogue speak, model tiles) sets
    ///     the target's transform from Resolve right after installing the scene, and the one-time initialization never
    ///     does, so an owner that captures one actor after another reads the overrides afresh for each (catches setting
    ///     it once). The stated backdrop is admitted against the canonical transform; the tile persistence compares the
    ///     target with the canonical. Straight alpha is admitted under the plain clamp alone.
    /// </summary>
    [Fact]
    public void CaptureTakesEachScenesTransformAndComparesTilesWithTheCanonical()
    {
        var capture = SourceContract.ReadSource("src", "BethesdaMultitool", "CLI", "Rendering", "Npc",
            "NpcNativeCapture12.cs");
        var setScene = SourceContract.Extract(capture, "private void SetCaptureScene(",
            "private BethesdaSceneViewerCameraFrame CreateCaptureCamera(");
        SourceContract.AssertOrder(setScene,
            "session.SetScene(scene);",
            CaptureSceneStatement,
            "var canonical = BethesdaViewerDisplayTransformPolicy.Canonical;",
            "RequireReady(session);",
            "var tonemapAdmitted = target.TonemapSettings.Mode is GpuTonemapMode.LegacyClamp;",
            "BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop(target.TonemapSettings, canonical,");
        Assert.Equal(1, SourceContract.CountOccurrences(capture, "TonemapSettings = "));
        Assert.Equal(1, SourceContract.CountOccurrences(capture, CaptureSceneStatement));
        foreach (var initialization in new[]
                 {
                     SourceContract.Extract(capture, "private void InitializeIndependent(",
                         "private void Initialize(NpcRenderSettings settings"),
                     SourceContract.Extract(capture, "private void Initialize(NpcRenderSettings settings",
                         "internal SpriteResult? Capture(uint formId")
                 })
        {
            Assert.DoesNotContain("TonemapSettings", initialization, StringComparison.Ordinal);
        }

        var core = SourceContract.Extract(capture, "CapturePreparedCore(BethesdaViewerScene scene",
            "private static void RunOwned(");
        Assert.Contains(
            "NativeActorTilePersistencePolicy.HasCanonicalDisplayTransform(target.TonemapSettings),", core,
            StringComparison.Ordinal);
        Assert.DoesNotContain("GammaAces", capture, StringComparison.Ordinal);
        Assert.DoesNotContain("StatedBackdropSceneGray", capture, StringComparison.Ordinal);

        // Every capture route installs its scene through SetCaptureScene.
        Assert.Equal(2, SourceContract.CountOccurrences(capture, "SetCaptureScene(scene, token);"));
        Assert.Equal(1, SourceContract.CountOccurrences(capture, "session.SetScene(scene);"));
        // The only other one takes a failed actor out.
        Assert.Equal(1, SourceContract.CountOccurrences(capture, "session.SetScene(null);"));
        Assert.Equal(2, SourceContract.CountOccurrences(capture, "session.SetScene("));
    }

    /// <summary>
    ///     Test (b)'s device test runs the capture's statement word for word. SetCaptureScene needs the Windows GUI
    ///     owner and a session, so BethesdaViewerDisplayTransformGpuTests repeats the statement in its helper; this
    ///     pins the helper to the text the contract above pins in SetCaptureScene, and the device test to the helper
    ///     before it compares the settings and draws.
    /// </summary>
    [Fact]
    public void TheDeviceTestRunsTheCapturesStatement()
    {
        var device = SourceContract.ReadSource("tests", "BethesdaMultitool.Tests", "Core", "Formats", "Nif",
            "Rendering", "Viewer", "BethesdaViewerDisplayTransformGpuTests.cs");
        var helper = SourceContract.Extract(device, "private static void SetCaptureSceneTransform(", "\n    }");
        Assert.Contains(CaptureSceneStatement, helper, StringComparison.Ordinal);
        Assert.Equal(1, SourceContract.CountOccurrences(device, "TonemapSettings = "));
        SourceContract.AssertOrder(device,
            "SetCaptureSceneTransform(target);",
            "Assert.Equal(clamp, target.TonemapSettings);",
            "target.Bind(recorder.CommandList,",
            "private static void SetCaptureSceneTransform(");
    }
}
