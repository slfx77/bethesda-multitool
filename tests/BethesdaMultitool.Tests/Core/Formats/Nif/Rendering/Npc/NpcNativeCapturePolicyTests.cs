using BethesdaMultitool.CLI.Rendering.Nif;
using BethesdaMultitool.CLI.Rendering.Npc;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Native actor capture admits supported composition options and refuses unsupported sprite behavior explicitly.</summary>
public sealed class NpcNativeCapturePolicyTests
{
    /// <summary>A missing request fails before any capture options are inspected.</summary>
    [Fact]
    public void NullRequestIsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => NpcNativeCapturePolicy.Validate(null!));
    }

    /// <summary>Native rendering requires an explicit GPU request without a conflicting CPU request.</summary>
    /// <param name="forceGpu">Whether the user selected GPU rendering.</param>
    /// <param name="forceCpu">Whether the user selected CPU rendering.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void MissingOrConflictingGpuSelectionIsRejected(bool forceGpu, bool forceCpu)
    {
        var settings = Settings(forceGpu: forceGpu, forceCpu: forceCpu);

        Assert.Throws<NotSupportedException>(() => NpcNativeCapturePolicy.Validate(settings));
    }

    /// <summary>The complete bounded image-size interval includes both endpoints and the ordinary default.</summary>
    /// <param name="size">The requested square image dimension.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(512)]
    [InlineData(4096)]
    public void SupportedImageSizesAreAccepted(int size)
    {
        NpcNativeCapturePolicy.Validate(Settings(size: size));
    }

    /// <summary>Invalid dimensions are refused rather than clamped or allowed to overflow allocation arithmetic.</summary>
    /// <param name="size">The invalid square image dimension.</param>
    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(4097)]
    [InlineData(int.MaxValue)]
    public void InvalidImageSizesAreRejected(int size)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => NpcNativeCapturePolicy.Validate(Settings(size: size)));
    }

    /// <summary>Existing composition choices remain accepted together without requiring source files during admission.</summary>
    [Fact]
    public void SupportedCompositionOptionsAreAcceptedTogether()
    {
        var settings = new NpcRenderSettings
        {
            EsmPath = "Skyrim.esm",
            MeshesBsaPath = "Skyrim - Meshes.bsa",
            OutputDir = "captures",
            ForceGpu = true,
            HeadOnly = true,
            NoEquip = true,
            NoWeapon = true,
            BindPose = true,
            NoEgm = true,
            NoEgt = true,
            AnimOverride = @"actors\character\animations\authored-idle.kf"
        };

        NpcNativeCapturePolicy.Validate(settings);
    }

    /// <summary>Each unsupported request fails independently; explicit zero-valued overrides cannot disappear silently.</summary>
    /// <param name="option">The single unsupported option to enable on an otherwise admitted request.</param>
    [Theory]
    [InlineData("dump")]
    [InlineData("dump-equipment")]
    [InlineData("compare-race-texture")]
    [InlineData("export-egt")]
    [InlineData("no-bilinear")]
    [InlineData("no-bump")]
    [InlineData("no-textures")]
    [InlineData("bump-strength")]
    [InlineData("skeleton")]
    [InlineData("wireframe")]
    [InlineData("isometric")]
    [InlineData("side-profile")]
    [InlineData("trimetric")]
    [InlineData("explicit-elevation")]
    public void UnsupportedOptionsAreRejectedIndividually(string option)
    {
        var settings = Settings(unsupportedOption: option);

        Assert.Throws<NotSupportedException>(() => NpcNativeCapturePolicy.Validate(settings));
    }

    /// <summary>Creates valid source descriptors with at most one unsupported option, leaving all other defaults intact.</summary>
    private static NpcRenderSettings Settings(
        int size = 512, bool forceGpu = true, bool forceCpu = false, string? unsupportedOption = null) => new()
    {
        EsmPath = "Skyrim.esm",
        MeshesBsaPath = "Skyrim - Meshes.bsa",
        OutputDir = "captures",
        SpriteSize = size,
        ForceGpu = forceGpu,
        ForceCpu = forceCpu,
        DmpPath = unsupportedOption == "dump" ? "actor.dmp" : null,
        DmpEquip = unsupportedOption == "dump-equipment",
        CompareRaceTextureFgts = unsupportedOption == "compare-race-texture",
        ExportEgt = unsupportedOption == "export-egt",
        NoBilinear = unsupportedOption == "no-bilinear",
        NoBump = unsupportedOption == "no-bump",
        NoTex = unsupportedOption == "no-textures",
        BumpStrength = unsupportedOption == "bump-strength" ? 0f : null,
        Skeleton = unsupportedOption == "skeleton",
        Wireframe = unsupportedOption == "wireframe",
        Camera = unsupportedOption switch
        {
            "isometric" => new CameraConfig { Isometric = true },
            "side-profile" => new CameraConfig { SideProfile = true },
            "trimetric" => new CameraConfig { Trimetric = true },
            "explicit-elevation" => new CameraConfig { ElevationOverridden = true, ElevationDeg = 0f },
            _ => new CameraConfig()
        }
    };
}
