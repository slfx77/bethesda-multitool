
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;

namespace BethesdaMultitool.CLI.Rendering.Npc;

internal sealed class NpcRenderSettings
{
    public required string MeshesBsaPath { get; init; }
    public string[]? ExtraMeshesBsaPaths { get; init; }
    public required string EsmPath { get; init; }
    public string[]? LoadOrder { get; init; }
    public bool AllowMissingMasters { get; init; }
    public string[]? ExplicitTexturesBsaPaths { get; init; }
    public required string OutputDir { get; init; }
    public string[]? NpcFilters { get; init; }
    public ushort? PreviewPlayerLevel { get; init; }
    public uint? InventorySeed { get; init; }
    public int SpriteSize { get; init; } = 512;
    public string? DmpPath { get; init; }
    public bool DmpEquip { get; init; }
    public bool ExportEgt { get; init; }
    public bool CompareRaceTextureFgts { get; init; }
    public bool NoBilinear { get; init; }
    public bool NoEgm { get; init; }
    public bool NoEgt { get; init; }
    public bool NoBump { get; init; }
    public bool NoTex { get; init; }
    public float? BumpStrength { get; init; }
    public bool HeadOnly { get; init; }
    public bool Portrait { get; init; }
    public bool NoEquip { get; init; }
    public bool NoWeapon { get; init; }
    public bool ForceGpu { get; init; }
    public bool ForceCpu { get; init; }
    public bool Skeleton { get; init; }
    public bool Wireframe { get; init; }
    public bool BindPose { get; init; }
    public string? AnimOverride { get; init; }
    public string? HavokAnimation { get; init; }
    public string? HavokSkeleton { get; init; }
    public float? AnimationTime { get; init; }
    /// <summary>Oblivion, Fallout 3, New Vegas: sample the actor's authored idle at this time (native).</summary>
    public float? IdleAnimationTime { get; init; }
    /// <summary>Explicit elapsed update deltas for the selected authored neutral-idle graph; null retains static capture.</summary>
    public float[]? AnimationSteps { get; init; }
    /// <summary>Writes the initial pose and every ordered update as a PNG sequence instead of one final still.</summary>
    public bool AnimationFrames { get; init; }
    public CameraConfig Camera { get; init; } = new();
}
