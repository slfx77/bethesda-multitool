using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     FO4-MATERIALS: the shipped fo4_lighting.hlsli against the verifier's independent pixel model of Shaders011.fxp
///     (DFPrePass PS 0x2, DFLight PS 0x201 dry, DFComposite PS 0x8 / 0x28), run on WARP. The 32 retail rows are the
///     design's vectors_d.json (TestOutput/re-wave-20261029-newgen/FO4-MATERIALS/design/vectors_d.py: the
///     investigator's recorded texels of meshes A and B, each output the verifier's model, verify/pixel_v.py, which
///     equals the investigator's to 1.4e-6); light (0.40038, 0.10010, 0.91087), view (-0.34850, -0.04979, 0.93598),
///     light color 1, no ambient, the decoded normal used in the light's frame. The four synthetic rows (design review
///     FM-6) exercise the three terms the retail rows leave at zero (the back light, the rolloff wrap and the
///     backscatter), each output from the verifier's own light_pass (FO4-MATERIALS/package/vectors/synth.py), with the
///     near misses the review names. The environment rows are C28's weight and lod. Tolerance: 2e-4 plus 1e-4 of the
///     value (float32 pow and exp2 on WARP against the model's float64).
/// </summary>
[Trait("Category", GpuTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Fallout4LightingWarpTests
{
    private static readonly Vector3 RetailLight = new(0.4003805423588028f, 0.1000951355897007f, 0.9108657338662763f);
    private static readonly Vector3 RetailView = new(-0.34850463820085864f, -0.04978637688583695f, 0.9359838854537347f);

    private static readonly LightRow[] RetailRows =
    [
        new("A_building_specMult 312,365", new(0.2980392156862745f, 0.23529411764705882f, 0.2f), 150, 121, 36, 40, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(0.225840306f, 0.18333711f, 0.159429062f), new(0.286391747f, 0.226098748f, 0.192183936f)),
        new("A_building_specMult 312,837", new(0.32941176470588235f, 0.30196078431372547f, 0.2784313725490196f), 120, 128, 87, 51, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(0.264202225f, 0.246883111f, 0.232038157f), new(0.291899075f, 0.267574152f, 0.246724218f)),
        new("A_building_specMult 861,719", new(0.3411764705882353f, 0.27450980392156865f, 0.19215686274509805f), 127, 128, 103, 95, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(0.352792101f, 0.307733751f, 0.252073437f), new(0.310359411f, 0.249714469f, 0.174800128f)),
        new("A_building_specMult 251,837", new(0.2235294117647059f, 0.20392156862745098f, 0.1607843137254902f), 129, 129, 112, 194, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(0.749492371f, 0.734586958f, 0.701795052f), new(0.204893229f, 0.186920139f, 0.14737934f)),
        new("A_building_specMult 556,11", new(0.2901960784313726f, 0.2196078431372549f, 0.1607843137254902f), 128, 128, 118, 156, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(0.546828494f, 0.495691876f, 0.453078028f), new(0.264895152f, 0.200461196f, 0.146766233f)),
        new("A_building_specMult 556,188", new(0.3843137254901961f, 0.2823529411764706f, 0.2549019607843137f), 127, 128, 124, 167, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(0.692527858f, 0.617986639f, 0.597917849f), new(0.349600256f, 0.256849168f, 0.231877721f)),
        new("A_building_specMult 800,601", new(0.2901960784313726f, 0.27058823529411763f, 0.2549019607843137f), 127, 126, 130, 175, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(0.69062314f, 0.676181112f, 0.664627489f), new(0.263511963f, 0.245707101f, 0.231463211f)),
        new("A_building_specMult 373,483", new(0.32941176470588235f, 0.27450980392156865f, 0.2549019607843137f), 129, 152, 134, 152, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(0.510302368f, 0.470494192f, 0.456276987f), new(0.302324609f, 0.251937174f, 0.233941662f)),
        new("A_building_specMult 190,247", new(0.2901960784313726f, 0.2823529411764706f, 0.2549019607843137f), 125, 133, 138, 168, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(0.666767788f, 0.661048476f, 0.641030887f), new(0.263007553f, 0.255899241f, 0.231020148f)),
        new("A_building_specMult 922,424", new(0.2901960784313726f, 0.27450980392156865f, 0.2549019607843137f), 128, 128, 142, 204, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(1.059020675f, 1.047005543f, 1.031986628f), new(0.264895152f, 0.250576495f, 0.232678174f)),
        new("A_building_specMult 678,424", new(0.35294117647058826f, 0.2980392156862745f, 0.2549019607843137f), 235, 127, 149, 117, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(0.261842863f, 0.221127713f, 0.189137238f), new(0.291861615f, 0.24646092f, 0.210788944f)),
        new("A_building_specMult 800,306", new(0.3843137254901961f, 0.3254901960784314f, 0.2549019607843137f), 141, 148, 155, 137, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(0.584500818f, 0.540979371f, 0.488753636f), new(0.365987253f, 0.309968796f, 0.242746647f)),
        new("A_building_specMult 495,188", new(0.3215686274509804f, 0.2980392156862745f, 0.2549019607843137f), 129, 128, 162, 160, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(0.730597426f, 0.713416246f, 0.681917417f), new(0.29452425f, 0.272973695f, 0.233464344f)),
        new("A_building_specMult 495,129", new(0.2901960784313726f, 0.2980392156862745f, 0.2901960784313726f), 130, 128, 169, 164, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(0.767925057f, 0.7736974f, 0.767925057f), new(0.266668937f, 0.273876205f, 0.266668937f)),
        new("A_building_specMult 68,247", new(0.2901960784313726f, 0.28627450980392155f, 0.26666666666666666f), 131, 129, 179, 216, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(1.559615273f, 1.55653602f, 1.541139756f), new(0.267742981f, 0.264124833f, 0.246034091f)),
        new("A_building_specMult 739,778", new(0.30980392156862746f, 0.3058823529411765f, 0.2901960784313726f), 113, 127, 222, 204, 0.6000000238418579f, 1.100000023841858f, 0.0f, 0.0f, RetailLight, RetailView, new(0.9010578f, 0.898231027f, 0.886923934f), new(0.266128749f, 0.26276003f, 0.249285157f)),
        new("B_texset_differs 800,542", new(0.3215686274509804f, 0.3137254901960784f, 0.2901960784313726f), 129, 128, 15, 22, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(0.21323358f, 0.208216841f, 0.193166626f), new(0.351396879f, 0.344213361f, 0.322662806f)),
        new("B_texset_differs 251,483", new(0.35294117647058826f, 0.30980392156862746f, 0.24313725490196078f), 129, 128, 22, 30, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(0.24024392f, 0.212392035f, 0.169348212f), new(0.406671512f, 0.367162162f, 0.306102256f)),
        new("B_texset_differs 739,247", new(0.37254901960784315f, 0.3254901960784314f, 0.27450980392156865f), 129, 128, 26, 38, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(0.25930308f, 0.228624877f, 0.195390156f), new(0.439796343f, 0.396695233f, 0.350002364f)),
        new("B_texset_differs 556,778", new(0.35294117647058826f, 0.3176470588235294f, 0.27450980392156865f), 129, 128, 33, 48, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(0.257335652f, 0.234039279f, 0.205565934f), new(0.448378107f, 0.416052275f, 0.376542924f)),
        new("B_texset_differs 678,778", new(0.41568627450980394f, 0.3803921568627451f, 0.3215686274509804f), 129, 128, 40, 58, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(0.312755812f, 0.2891583f, 0.249829115f), new(0.532386814f, 0.500060982f, 0.446184595f)),
        new("B_texset_differs 129,11", new(0.35294117647058826f, 0.3333333333333333f, 0.2980392156862745f), 129, 128, 46, 64, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(0.282233816f, 0.269020064f, 0.245235312f), new(0.497667719f, 0.479708924f, 0.447383091f)),
        new("B_texset_differs 251,719", new(0.3411764705882353f, 0.30980392156862746f, 0.2549019607843137f), 129, 128, 52, 71, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(0.288844155f, 0.267502384f, 0.230154285f), new(0.509641494f, 0.480907421f, 0.430622793f)),
        new("B_texset_differs 312,188", new(0.3215686274509804f, 0.2980392156862745f, 0.2235294117647059f), 129, 128, 57, 75, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(0.286796118f, 0.270702135f, 0.219737857f), new(0.510640241f, 0.489089686f, 0.420846263f)),
        new("B_texset_differs 434,306", new(0.4392156862745098f, 0.403921568627451f, 0.37254901960784315f), 129, 128, 63, 84, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(0.391364323f, 0.366919356f, 0.345190496f), new(0.641142067f, 0.608816235f, 0.580082162f)),
        new("B_texset_differs 678,188", new(0.4823529411764706f, 0.42745098039215684f, 0.35294117647058826f), 129, 128, 68, 94, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(0.452501439f, 0.413929953f, 0.361582936f), new(0.699608961f, 0.649324333f, 0.581080909f)),
        new("B_texset_differs 861,365", new(0.5450980392156862f, 0.4745098039215686f, 0.396078431372549f), 129, 128, 72, 94, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(0.503266866f, 0.453674955f, 0.398572832f), new(0.772243142f, 0.707591477f, 0.635756294f)),
        new("B_texset_differs 922,660", new(0.5450980392156862f, 0.4588235294117647f, 0.3843137254901961f), 129, 128, 79, 101, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(0.537944501f, 0.476711566f, 0.423828576f), new(0.798783702f, 0.719765001f, 0.651521577f)),
        new("B_texset_differs 739,70", new(0.5803921568627451f, 0.5058823529411764f, 0.41568627450980394f), 129, 128, 89, 109, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(0.615846916f, 0.562334304f, 0.497555878f), new(0.86902462f, 0.800781197f, 0.718170737f)),
        new("B_texset_differs 678,306", new(0.43529411764705883f, 0.3803921568627451f, 0.3215686274509804f), 129, 128, 95, 117, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(0.56534126f, 0.525433951f, 0.48267612f), new(0.758878584f, 0.708593956f, 0.654717569f)),
        new("B_texset_differs 68,247", new(0.41568627450980394f, 0.36470588235294116f, 0.2901960784313726f), 129, 128, 107, 129, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(0.664538025f, 0.626795413f, 0.571633134f), new(0.786417892f, 0.739725023f, 0.671481599f)),
        new("B_texset_differs 312,601", new(0.42745098039215684f, 0.37254901960784315f, 0.30980392156862746f), 129, 128, 164, 180, 0.800000011920929f, 1.0f, 0.0f, 0.0f, RetailLight, RetailView, new(1.894311821f, 1.850299885f, 1.800000529f), new(1.0f, 0.963024533f, 0.905556387f)),
    ];

    private static readonly SyntheticRow[] SyntheticRows =
    [
        new("S1 backscatter", new(0.6f, 0.5f, 0.4f), 128, 128, 200, 128, 1.0f, 1.0f, 0.0f, 0.0f, new(0.8999568031101512f, 0.0f, 0.43597907350669546f), new(-0.8988340695760808f, 0.04993522608756004f, 0.43543517148352356f), new(1.797024487f, 1.746263169f, 1.69550185f), new(1.797024487f, 1.746263169f, 1.69550185f), new(1.797024487f, 1.746263169f, 1.69550185f), new(1.878507081f, 1.81416533f, 1.749823579f)),
        new("S2 backlight and wrap", new(0.7f, 0.3f, 0.2f), 140, 120, 255, 180, 0.8f, 1.2f, 0.75f, 0.5f, new(0.9798040587804069f, 0.0f, -0.19996001199600144f), new(0.10045812911315202f, 0.20091625822630405f, 0.9744438523975746f), new(0.167522407f, 0.030769422f, 0.013675299f), new(0.037701664f, 0.006924796f, 0.003077687f), new(0.206762915f, 0.100786799f, 0.087539784f), new(0.167522407f, 0.030769422f, 0.013675299f)),
        new("S3 rolloff wrap lit", new(0.4f, 0.6f, 0.5f), 110, 150, 90, 220, 0.9f, 0.6f, 0.3f, 0.8f, new(0.9372403389139512f, 0.11026356928399426f, 0.3307907078519828f), new(-0.3007679386167829f, -0.2005119590778553f, 0.9323806097120271f), new(0.137804838f, 0.248668024f, 0.1897397f), new(0.082856213f, 0.12503362f, 0.103882475f), new(0.137804838f, 0.248668024f, 0.1897397f), new(0.137804838f, 0.248668024f, 0.1897397f)),
        new("S4 back light only", new(0.9f, 0.8f, 0.1f), 128, 128, 255, 255, 0.5f, 1.0f, 2.5f, 0.0f, new(0.6f, 0.0f, -0.8f), new(0.0f, 0.0f, 1.0f), new(1.61521038f, 1.276215609f, 0.019940869f), new(1.61521038f, 1.276215609f, 0.019940869f), new(1.994086889f, 1.994086889f, 1.994086889f), new(1.61521038f, 1.276215609f, 0.019940869f)),
    ];

    private static readonly SkinTintRow[] SkinTintRows =
    [
        new(new(148, 101, 76), new(247, 238, 237), 255, new(0.752356875f, 0.603509534f, 0.519686968f)),
        new(new(148, 101, 76), new(128, 128, 128), 255, new(0.581120293f, 0.397034853f, 0.299076339f)),
        new(new(148, 101, 76), new(90, 60, 50), 255, new(0.507213298f, 0.261802735f, 0.158016986f)),
        new(new(210, 170, 150), new(127, 128, 40), 255, new(0.822957997f, 0.667264055f, 0.417191113f)),
        new(new(20, 8, 3), new(247, 60, 128), 255, new(0.305573894f, 0.00697561356f, 0.0121653587f)),
        new(new(148, 101, 76), new(247, 238, 237), 0, new(0.580392157f, 0.396078431f, 0.298039216f)),
        new(new(148, 101, 76), new(247, 238, 237), 128, new(0.673830006f, 0.513526117f, 0.427297414f)),
        new(new(255, 0, 128), new(255, 0, 0), 255, new(1f, 0f, 0.23903385f))
    ];

    private static readonly HairRow[] HairRows =
    [
        new(1.0f, 0.0f, 0.03f, 0.41f, 0.962778826f, 0f, 0f),
        new(0.6f, 0.1f, 0.03f, 0.41f, 0.6f, 0f, 0f),
        new(0.3f, 0.5f, -0.17f, -0.13f, 0.3f, 0.00805554372f, 0f),
        new(0.6f, 0.1f, 0.77f, -0.84f, 0.1f, 5.02989862e-05f, 0.721298153f),
        new(0.6f, 0.1f, 0.3f, 0.9f, 0.1f, 0f, 0f)
    ];

    private static readonly EnvironmentRow[] EnvironmentRows =
    [
        new(0.0f, 1.0f, 1.0f, 0.0f, 0.0f, 6.0f, 1.0f),
        new(0.3f, 1.0f, 1.0f, 0.0f, 0.0f, 4.2f, 1.0f),
        new(0.31f, 0.5f, 2.0f, 512.0f, 0.3f, 5.139936f, 0.807721821f),
        new(0.6f, 0.15529412f, 0.5f, 1000.0f, 0.127587139f, 4.353f, 0.075073124f),
        new(0.9f, 1.0f, 1.0f, 4096.0f, 2.323790008f, 8.599488f, 0.980392157f),
        new(1.0f, 1.0f, 8.0f, 0.0f, 20.079840637f, 0.0f, 8.0f)
    ];

    /// <summary>
    ///     Every retail row is within tolerance of the verifier's deferred model. Near miss: BMT HEAD's Fallout 4 branch
    ///     (Lambert sun, Blinn of power 4 + 124 s^2) differs from the kernel by more than 0.1 on at least 12 of the 32
    ///     rows (the design review measured 28, the largest difference 1.295).
    /// </summary>
    [Fact]
    public void RetailRowsMatchTheVerifiersDeferredModel()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var rows = RetailRows.Select(row => new SyntheticRow(row.Label, row.Albedo, row.NormalR, row.NormalG,
            row.SmoothSpecR, row.SmoothSpecG, row.Smoothness, row.SpecScale, row.Backlight, row.Rolloff, row.L, row.V,
            row.Expected, row.NearMiss, row.NearMiss, row.NearMiss)).ToArray();
        var actual = RunLightRows(rows);

        var farFromHead = 0;
        for (var i = 0; i < rows.Length; i++)
        {
            AssertClose(rows[i].Label, rows[i].Expected, actual[i]);
            if (MaxDifference(actual[i], RetailRows[i].NearMiss) > 0.1f)
            {
                farFromHead++;
            }
        }

        Assert.Equal(32, rows.Length);
        Assert.True(farFromHead >= 12, $"Only {farFromHead} of 32 rows differ from BMT HEAD by more than 0.1.");
    }

    /// <summary>
    ///     The synthetic rows match the verifier's light_pass, and each near miss is rejected by at least one row: the
    ///     rolloff left at its G-buffer x 0.01 (S2, S3), the back light with one albedo factor instead of two (S2, S4)
    ///     and the backscatter without the (1 - s) factor (S1).
    /// </summary>
    [Fact]
    public void SyntheticRowsExerciseBacklightRolloffAndBackscatter()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var actual = RunLightRows(SyntheticRows);

        for (var i = 0; i < SyntheticRows.Length; i++)
        {
            AssertClose(SyntheticRows[i].Label, SyntheticRows[i].Expected, actual[i]);
        }

        Assert.Contains(Enumerable.Range(0, SyntheticRows.Length),
            i => MaxDifference(actual[i], SyntheticRows[i].NearMissRolloff) > 0.01f);
        Assert.Contains(Enumerable.Range(0, SyntheticRows.Length),
            i => MaxDifference(actual[i], SyntheticRows[i].NearMissBacklight) > 0.01f);
        Assert.Contains(Enumerable.Range(0, SyntheticRows.Length),
            i => MaxDifference(actual[i], SyntheticRows[i].NearMissBackscatter) > 0.01f);
    }

    /// <summary>
    ///     C28: weight 3 x mask x min(1, sqrt(sat(s - 0.3))) x envScale and lod 6 (1 - s) + depth x 0.001953. Near miss:
    ///     at s = 0.3 the weight is 0 where HEAD's geometry term gave 1.
    /// </summary>
    [Fact]
    public void EnvironmentWeightAndLodFollowTheComposite()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var source = new StringBuilder();
        source.AppendLine("#include \"fo4_lighting.hlsli\"");
        source.AppendLine("RWStructuredBuffer<float4> Output : register(u0);");
        source.AppendLine("[numthreads(1, 1, 1)]");
        source.AppendLine("void main(uint3 id : SV_DispatchThreadID)");
        source.AppendLine("{");
        for (var i = 0; i < EnvironmentRows.Length; i++)
        {
            var row = EnvironmentRows[i];
            source.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"    Output[{i}] = float4(Fo4EnvironmentWeight({F(row.Mask)}, {F(row.S)}, {F(row.EnvScale)}), " +
                $"Fo4EnvironmentLod({F(row.S)}, {F(row.ViewDepth)}), 0.0, 0.0);"));
        }

        source.AppendLine("}");
        using var probe = new Fallout4LightingWarpProbe(source.ToString(), EnvironmentRows.Length);
        var values = probe.Capture();

        for (var i = 0; i < EnvironmentRows.Length; i++)
        {
            var row = EnvironmentRows[i];
            Assert.True(Close(row.Weight, values[i * 4]),
                $"Environment row {i}: weight {values[i * 4]} expected {row.Weight}.");
            Assert.True(Close(row.Lod, values[i * 4 + 1]),
                $"Environment row {i}: lod {values[i * 4 + 1]} expected {row.Lod}.");
        }

        Assert.Equal(0f, values[1 * 4]);
        Assert.NotEqual(EnvironmentRows[1].NearMissHeadWeight, values[1 * 4]);
    }

    /// <summary>
    ///     R10: the cube is read opposite to the mirrored direction. An eye above a floor (the first row) sees the sky,
    ///     which the cube files hold on their -Z face. Near miss: the mirrored direction itself, the same row negated.
    /// </summary>
    [Fact]
    public void EnvironmentIsReadOppositeToTheMirroredDirection()
    {
        GpuTestGuard.SkipUnlessEnabled();
        (Vector3 View, Vector3 Normal, Vector3 Expected)[] rows =
        [
            (Vector3.UnitZ, Vector3.UnitZ, -Vector3.UnitZ),
            (new Vector3(0.6f, 0f, 0.8f), Vector3.UnitZ, new Vector3(0.6f, 0f, -0.8f)),
            (new Vector3(0f, -1f, 0f), new Vector3(0f, -0.8f, 0.6f), new Vector3(0f, 0.28f, -0.96f))
        ];
        var source = new StringBuilder();
        source.AppendLine("#include \"fo4_lighting.hlsli\"");
        source.AppendLine("RWStructuredBuffer<float4> Output : register(u0);");
        source.AppendLine("[numthreads(1, 1, 1)]");
        source.AppendLine("void main(uint3 id : SV_DispatchThreadID)");
        source.AppendLine("{");
        for (var i = 0; i < rows.Length; i++)
        {
            source.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"    Output[{i}] = float4(Fo4EnvironmentDirection({V3(rows[i].View)}, {V3(rows[i].Normal)}), 0.0);"));
        }

        source.AppendLine("}");
        using var probe = new Fallout4LightingWarpProbe(source.ToString(), rows.Length);
        var values = probe.Capture();

        for (var i = 0; i < rows.Length; i++)
        {
            var actual = new Vector3(values[i * 4], values[i * 4 + 1], values[i * 4 + 2]);
            Assert.True(MaxDifference(rows[i].Expected, actual) <= 1e-5f,
                $"Direction {i}: expected {rows[i].Expected}, WARP {actual}.");
        }
    }

    /// <summary>
    ///     R19: the body color of Shaders011.fxp group 8 PS 0x1040002. The expected values come from a float64 model
    ///     written from the disassembly, with sRGB decoding and encoding around it. Near miss: multiplying the texture by
    ///     the color, which darkens the first row where the game lightens it.
    /// </summary>
    [Fact]
    public void SkinTintFollowsTheBodyColorProgram()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var source = new StringBuilder();
        source.AppendLine("#include \"fo4_lighting.hlsli\"");
        source.AppendLine("RWStructuredBuffer<float4> Output : register(u0);");
        source.AppendLine("[numthreads(1, 1, 1)]");
        source.AppendLine("void main(uint3 id : SV_DispatchThreadID)");
        source.AppendLine("{");
        for (var i = 0; i < SkinTintRows.Length; i++)
        {
            var row = SkinTintRows[i];
            source.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"    Output[{i}] = float4(Fo4SkinTint({V3(row.Texel / 255f)}, float4({V3(row.Color / 255f)}, " +
                $"{F(row.Weight / 255f)})), 0.0);"));
        }

        source.AppendLine("}");
        using var probe = new Fallout4LightingWarpProbe(source.ToString(), SkinTintRows.Length);
        var values = probe.Capture();

        for (var i = 0; i < SkinTintRows.Length; i++)
        {
            var actual = new Vector3(values[i * 4], values[i * 4 + 1], values[i * 4 + 2]);
            Assert.True(MaxDifference(SkinTintRows[i].Expected, actual) <= 1e-3f,
                $"Skin row {i}: expected {SkinTintRows[i].Expected}, WARP {actual}.");
        }

        Assert.True(values[0] > SkinTintRows[0].Texel.X / 255f);
    }

    /// <summary>
    ///     R20: the strand light of both games, against the closed form max(-cos(|acos TL - shift| + acos TV), 0)^power,
    ///     which the programs' square roots spell out. The first row is lit by the strand alone, the second is cut at the
    ///     gray texel. Near miss: an unsigned shift, which moves the first highlight away (its light would be 0).
    /// </summary>
    [Fact]
    public void HairLightFollowsTheStrands()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var source = new StringBuilder();
        source.AppendLine("#include \"fo4_lighting.hlsli\"");
        source.AppendLine("RWStructuredBuffer<float4> Output : register(u0);");
        source.AppendLine("[numthreads(1, 1, 1)]");
        source.AppendLine("void main(uint3 id : SV_DispatchThreadID)");
        source.AppendLine("{");
        for (var i = 0; i < HairRows.Length; i++)
        {
            var row = HairRows[i];
            source.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"    Output[{i}] = float4(Fo4HairDiffuse({F(row.Source)}, {F(row.Lit)}, {F(row.TL)}, {F(row.TV)}), " +
                $"Fo4HairHighlight({F(row.Lit)}, {F(row.TL)}, {F(row.TV)}), Fo76HairDiffuse({F(row.TL)}, {F(row.TV)}), 0.0);"));
        }

        source.AppendLine("}");
        using var probe = new Fallout4LightingWarpProbe(source.ToString(), HairRows.Length);
        var values = probe.Capture();

        for (var i = 0; i < HairRows.Length; i++)
        {
            var row = HairRows[i];
            var actual = new Vector3(values[i * 4], values[i * 4 + 1], values[i * 4 + 2]);
            AssertClose($"Hair row {i}", new Vector3(row.Diffuse, row.Highlight, row.Fallout76), actual);
        }
    }

    private static Vector3[] RunLightRows(IReadOnlyList<SyntheticRow> rows)
    {
        var source = new StringBuilder();
        source.AppendLine("#include \"fo4_lighting.hlsli\"");
        source.AppendLine("RWStructuredBuffer<float4> Output : register(u0);");
        source.AppendLine("float3 EvaluateRow(float3 albedo, float2 normalRg, float2 smoothSpecRg, float smoothness,");
        source.AppendLine("    float scale, float backlight, float rolloff, float3 L, float3 V)");
        source.AppendLine("{");
        source.AppendLine("    float3 N = Fo4DecodeNormal(normalRg / 255.0, true);");
        source.AppendLine("    float s = smoothness * (smoothSpecRg.y / 255.0);");
        source.AppendLine("    float mask = scale * (smoothSpecRg.x / 255.0);");
        source.AppendLine("    float3 acc = float3(0.0, 0.0, 0.0);");
        source.AppendLine("    float3 spec = float3(0.0, 0.0, 0.0);");
        source.AppendLine("    Fo4DirectionalLight(N, L, V, float3(1.0, 1.0, 1.0), albedo, s, mask, backlight, rolloff,");
        source.AppendLine("        acc, spec);");
        source.AppendLine("    return albedo * acc + spec;");
        source.AppendLine("}");
        source.AppendLine("[numthreads(1, 1, 1)]");
        source.AppendLine("void main(uint3 id : SV_DispatchThreadID)");
        source.AppendLine("{");
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            source.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"    Output[{i}] = float4(EvaluateRow({V3(row.Albedo)}, float2({row.NormalR}.0, {row.NormalG}.0), " +
                $"float2({row.SmoothSpecR}.0, {row.SmoothSpecG}.0), {F(row.Smoothness)}, {F(row.SpecScale)}, " +
                $"{F(row.Backlight)}, {F(row.Rolloff)}, {V3(row.L)}, {V3(row.V)}), 0.0);"));
        }

        source.AppendLine("}");
        using var probe = new Fallout4LightingWarpProbe(source.ToString(), rows.Count);
        var values = probe.Capture();
        return Enumerable.Range(0, rows.Count)
            .Select(i => new Vector3(values[i * 4], values[i * 4 + 1], values[i * 4 + 2]))
            .ToArray();
    }

    private static void AssertClose(string label, Vector3 expected, Vector3 actual)
    {
        Assert.True(Close(expected.X, actual.X) && Close(expected.Y, actual.Y) && Close(expected.Z, actual.Z),
            $"{label}: expected {expected}, WARP {actual}.");
    }

    private static bool Close(float expected, float actual) =>
        float.IsFinite(actual) && MathF.Abs(actual - expected) <= 2e-4f + 1e-4f * MathF.Abs(expected);

    private static float MaxDifference(Vector3 a, Vector3 b) =>
        MathF.Max(MathF.Abs(a.X - b.X), MathF.Max(MathF.Abs(a.Y - b.Y), MathF.Abs(a.Z - b.Z)));

    private static string F(float value) => value.ToString("0.0#################", CultureInfo.InvariantCulture);

    private static string V3(Vector3 value) => "float3(" + F(value.X) + ", " + F(value.Y) + ", " + F(value.Z) + ")";

    private sealed record LightRow(string Label, Vector3 Albedo, int NormalR, int NormalG, int SmoothSpecR,
        int SmoothSpecG, float Smoothness, float SpecScale, float Backlight, float Rolloff, Vector3 L, Vector3 V,
        Vector3 Expected, Vector3 NearMiss);

    private sealed record SyntheticRow(string Label, Vector3 Albedo, int NormalR, int NormalG, int SmoothSpecR,
        int SmoothSpecG, float Smoothness, float SpecScale, float Backlight, float Rolloff, Vector3 L, Vector3 V,
        Vector3 Expected, Vector3 NearMissRolloff, Vector3 NearMissBacklight, Vector3 NearMissBackscatter);

    private sealed record SkinTintRow(Vector3 Texel, Vector3 Color, float Weight, Vector3 Expected);

    private sealed record HairRow(float Source, float Lit, float TL, float TV, float Diffuse, float Highlight,
        float Fallout76);

    private sealed record EnvironmentRow(float S, float Mask, float EnvScale, float ViewDepth, float Weight, float Lod,
        float NearMissHeadWeight);
}
