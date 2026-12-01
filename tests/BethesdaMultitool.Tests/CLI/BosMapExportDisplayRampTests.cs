using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Rendering.TopDown;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     The Xbox display gamma ramp in a Brotherhood of Steel level's textured top view and its <c>classic map export</c>
///     picture (rule <c>bmt.bos.level.xbox-display-gamma/1</c>, BOS-XBOX-LIGHT): the Xbox's table at the default Brightness
///     on the Xbox only, applied to the straight rows after the render and its reductions, never to the lighting or height
///     picture. Literal values from BOS-XBOX-LIGHT tools/m01_gamma_ramp.out.txt (128 shows as 95, 95 as 62).
/// </summary>
public sealed class BosMapExportDisplayRampTests : IDisposable
{
    private readonly string _work = Directory.CreateTempSubdirectory("bmt-bos-map-ramp-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_work, true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    /// <summary>
    ///     ⚑ The ramp a level's top view is shown through: the Xbox's (128 shows as 95), stating its rule; none on the PS2,
    ///     whose brightness copy is the identity at its default. The map's textured layer says so on the Xbox only.
    ///     ⛔ Near miss: one ramp for both consoles would darken the PS2 picture too, and one label for both would leave
    ///     the Xbox pane silent about the ramp its export report states.
    /// </summary>
    [Fact]
    public void DisplayRamp_IsTheXboxsAlone()
    {
        var xbox = BosLevelWorldTopView.DisplayRamp(BosPlatform.Xbox);

        Assert.NotNull(xbox);
        Assert.Equal(95, xbox[128]);
        Assert.Equal(BosLevelSceneFormat.XboxDisplayGammaRuleId, xbox.RuleId);
        Assert.Null(BosLevelWorldTopView.DisplayRamp(BosPlatform.Ps2));
        Assert.Equal("Top view (textures and baked lighting, through the Xbox display gamma ramp)",
            BosLevelWorldTopView.TopLayerLabelFor(BosPlatform.Xbox));
        Assert.Equal("Top view (textures and baked lighting)", BosLevelWorldTopView.TopLayerLabelFor(BosPlatform.Ps2));
    }

    /// <summary>
    ///     ⚑ The textured picture of a black and white checker at level 1 (one 2 x 2 reduction: 128) is written as 95 with
    ///     the Xbox's ramp and 128 without one; the Xbox's report names the display transform. The lighting picture
    ///     refuses a ramp and writes nothing.
    ///     ⛔ Near misses: ramping before the reduction writes 128 (0 and 255 are fixed points); ramping twice writes 62.
    /// </summary>
    [Fact]
    public void WriteTopView_RampsTheXboxTexturedPictureAfterTheReduction()
    {
        var token = TestContext.Current.CancellationToken;
        var set = Checker();
        var xboxPath = Path.Combine(_work, "xbox_top.png");
        var ps2Path = Path.Combine(_work, "ps2_top.png");
        var xbox = BosLevelWorldTopView.DisplayRamp(BosPlatform.Xbox);
        Assert.NotNull(xbox);

        var xboxLayer = BosMapCommandSupport.WriteTopView(xboxPath, BosLevelWorldTopViewPaint.Textured, set, 1, 32, false,
            null, token, xbox);
        var ps2Layer = BosMapCommandSupport.WriteTopView(ps2Path, BosLevelWorldTopViewPaint.Textured, set, 1, 32, false,
            null, token);

        byte[] shown = [95, 95, 95, 255];
        byte[] stored = [128, 128, 128, 255];
        Assert.Equal(shown, PngImageDecoder.Decode(File.ReadAllBytes(xboxPath)).Pixels[..4]);
        Assert.Equal(stored, PngImageDecoder.Decode(File.ReadAllBytes(ps2Path)).Pixels[..4]);
        Assert.EndsWith(BosLevelWorldTopView.XboxDisplayNote, xboxLayer.Report, StringComparison.Ordinal);
        Assert.DoesNotContain(BosLevelSceneFormat.XboxDisplayGammaRuleId, ps2Layer.Report!, StringComparison.Ordinal);
        var lightingPath = Path.Combine(_work, "xbox_lighting.png");
        Assert.Throws<ArgumentException>(() => BosMapCommandSupport.WriteTopView(lightingPath,
            BosLevelWorldTopViewPaint.Lighting, set, 1, 32, false, null, token, xbox));
        Assert.False(File.Exists(lightingPath));

        // ⛔ Near miss: the ramp applied twice.
        Assert.Equal(62, xbox[xbox[128]]);
    }

    /// <summary>A black and white 2 x 2 checker over (0, 0) to (2, 2) at one pixel a unit, two levels, a 4-unit extent.</summary>
    private static TopDownSurfaceSet Checker()
    {
        var scene = new TopDownTestScene();
        var board = scene.AddImage(2, 2,
            static (x, y) => (x + y) % 2 == 0 ? ((byte)0, (byte)0, (byte)0, (byte)255) : ((byte)255, (byte)255, (byte)255, (byte)255));
        scene.AddQuad((0, 0, 2, 2), 0, scene.AddTextured("checker", board));
        return scene.Set(TopDownTestScene.Options(1, 2, 4));
    }
}
