using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Native actor capture admits supported composition options and refuses unsupported sprite behavior explicitly.</summary>
public sealed class NpcNativeCapturePolicyTests
{
    /// <summary>An explicit pair preserves the requested time and portrait without changing legacy defaults.</summary>
    [Fact]
    public void ExplicitHavokPairAcceptsFixedSampleAndKeepsLegacyDefaults()
    {
        NpcNativeCapturePolicy.ValidateHavokOptions(Settings());
        var request = HavokSettings();
        NpcNativeCapturePolicy.Validate(request);
        Assert.Equal(1.25f, request.AnimationTime);
        Assert.True(request.Portrait);
        Assert.False(request.NoEquip);
        Assert.False(request.NoWeapon);
        Assert.Null(request.AnimOverride);
        Assert.Throws<NotSupportedException>(() => NpcNativeCapturePolicy.ValidateCreatureOptions(request));
    }

    /// <summary>Partial sources, invalid clocks and competing rendering/pose choices are refused before any archive opens.</summary>
    /// <param name="change">One unsupported request on an otherwise valid original-clip capture.</param>
    [Theory]
    [InlineData("missing-animation")]
    [InlineData("missing-skeleton")]
    [InlineData("time-only")]
    [InlineData("negative-time")]
    [InlineData("nan-time")]
    [InlineData("infinite-time")]
    [InlineData("no-gpu")]
    [InlineData("cpu")]
    [InlineData("head-only")]
    [InlineData("bind-pose")]
    [InlineData("legacy-animation")]
    public void ExplicitHavokRefusesIncompleteOrCompetingRequests(string change)
    {
        var failure = Record.Exception(() => NpcNativeCapturePolicy.ValidateHavokOptions(HavokSettings(change)));
        Assert.True(failure is ArgumentException or NotSupportedException, failure?.ToString());
    }

    /// <summary>Only qualified game families enter the native path when GPU rendering is requested.</summary>
    [Theory]
    [InlineData(BethesdaGame.Skyrim, true)]
    [InlineData(BethesdaGame.Oblivion, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, true)]
    [InlineData(BethesdaGame.Fallout3, true)]
    [InlineData(BethesdaGame.Fallout4, true)]
    [InlineData(BethesdaGame.Fallout76, true)]
    [InlineData(BethesdaGame.Morrowind, false)]
    [InlineData(BethesdaGame.Unknown, false)]
    public void NativeAdmissionRequiresQualifiedGameAndExplicitGpu(BethesdaGame game, bool admitted)
    {
        Assert.Equal(admitted, NpcNativeCapturePolicy.ShouldUseNativeCapture(game, true));
        Assert.False(NpcNativeCapturePolicy.ShouldUseNativeCapture(game, false));
    }

    /// <summary>Each original-source-qualified record-kind profile is admitted without widening another game.</summary>
    [Theory]
    [InlineData(BethesdaGame.Morrowind, true, false)]
    [InlineData(BethesdaGame.Morrowind, false, true)]
    [InlineData(BethesdaGame.Morrowind, true, true)]
    [InlineData(BethesdaGame.Skyrim, true, false)]
    [InlineData(BethesdaGame.Fallout4, true, false)]
    [InlineData(BethesdaGame.Fallout76, true, false)]
    [InlineData(BethesdaGame.Fallout3, true, false)]
    [InlineData(BethesdaGame.Fallout3, false, true)]
    [InlineData(BethesdaGame.Fallout3, true, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, true, true)]
    [InlineData(BethesdaGame.Oblivion, true, false)]
    [InlineData(BethesdaGame.Oblivion, false, true)]
    [InlineData(BethesdaGame.Oblivion, true, true)]
    public void QualifiedRecordKindsAreAccepted(BethesdaGame game, bool hasNpcs, bool hasCreatures)
    {
        NpcNativeCapturePolicy.ValidateSelection(game, hasNpcs, hasCreatures);
    }

    /// <summary>A mixed selection cannot silently lose or reroute an unqualified record kind.</summary>
    [Theory]
    [InlineData(BethesdaGame.Unknown, true, false)]
    [InlineData(BethesdaGame.Fallout4, true, true)]
    [InlineData(BethesdaGame.Fallout4, false, true)]
    [InlineData(BethesdaGame.Fallout76, true, true)]
    [InlineData(BethesdaGame.Skyrim, true, true)]
    public void UnqualifiedRecordKindsAreRejectedBeforeTheBatch(BethesdaGame game, bool hasNpcs, bool hasCreatures)
    {
        Assert.Throws<NotSupportedException>(() => NpcNativeCapturePolicy.ValidateSelection(game, hasNpcs, hasCreatures));
    }

    /// <summary>Creature capture keeps weapon and animation requests instead of replacing them with gallery defaults.</summary>
    [Fact]
    public void CreatureCompositionPreservesWeaponAndAuthoredPoseOptions()
    {
        var settings = new NpcRenderSettings
        {
            EsmPath = "FalloutNV.esm",
            MeshesBsaPath = "Fallout - Meshes.bsa",
            OutputDir = "captures",
            ForceGpu = true,
            NoEquip = true,
            NoWeapon = true,
            BindPose = true,
            AnimOverride = @"creatures\deathclaw\mtidle.kf"
        };
        NpcNativeCapturePolicy.Validate(settings);
        NpcNativeCapturePolicy.ValidateCreatureOptions(settings);
        var options = CreatureCompositionOptions.From(settings);
        Assert.False(options.IncludeWeapon);
        Assert.True(options.BindPose);
        Assert.Equal(settings.AnimOverride, options.AnimOverride);
    }

    /// <summary>Creature captures refuse humanoid-only requests before composing or allocating native resources.</summary>
    [Theory]
    [InlineData("head-only")]
    [InlineData("no-egm")]
    [InlineData("no-egt")]
    public void CreatureHumanoidOptionsAreRejected(string option)
    {
        var settings = new NpcRenderSettings
        {
            EsmPath = "Oblivion.esm",
            MeshesBsaPath = "Oblivion - Meshes.bsa",
            OutputDir = "captures",
            ForceGpu = true,
            HeadOnly = option == "head-only",
            NoEgm = option == "no-egm",
            NoEgt = option == "no-egt"
        };
        Assert.Throws<NotSupportedException>(() => NpcNativeCapturePolicy.ValidateCreatureOptions(settings));
    }

    /// <summary>Portraits alter the camera only and cannot be requested with reduced head-only geometry.</summary>
    [Fact]
    public void PortraitRejectsHeadOnlyComposition()
    {
        var settings = new NpcRenderSettings
        {
            EsmPath = "Skyrim.esm",
            MeshesBsaPath = "meshes.bsa",
            OutputDir = "captures",
            ForceGpu = true,
            Portrait = true,
            HeadOnly = true
        };
        Assert.Throws<NotSupportedException>(() => NpcNativeCapturePolicy.Validate(settings));
    }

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

    /// <summary>Creates explicit source descriptors without reading fixtures or allocating native resources.</summary>
    private static NpcRenderSettings HavokSettings(string? change = null) => new()
    {
        EsmPath = "Skyrim.esm",
        MeshesBsaPath = "Skyrim - Meshes.bsa",
        OutputDir = "captures",
        ForceGpu = change != "no-gpu",
        ForceCpu = change == "cpu",
        HeadOnly = change == "head-only",
        BindPose = change == "bind-pose",
        AnimOverride = change == "legacy-animation" ? "legacy.kf" : null,
        Portrait = true,
        HavokAnimation = change is "missing-animation" or "time-only" ? null : @"actors\character\animations\female\mt_idle.hkx",
        HavokSkeleton = change is "missing-skeleton" or "time-only" ? null : @"actors\character\character assets female\skeleton_female.hkx",
        AnimationTime = change switch
        {
            "negative-time" => -1f,
            "nan-time" => float.NaN,
            "infinite-time" => float.PositiveInfinity,
            _ => 1.25f
        }
    };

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
