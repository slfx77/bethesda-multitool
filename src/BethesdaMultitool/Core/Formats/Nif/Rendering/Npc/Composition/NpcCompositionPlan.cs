using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>
///     A resolved plan for composing an NPC: its appearance, options, and the head/body/skeleton/weapon sub-plans to
///     assemble.
/// </summary>
internal sealed class NpcCompositionPlan
{
    private OriginalSkyrimBipedState? _originalSkyrimBiped;

    /// <summary>The same occupied slots used by geometry assembly and composed-preview pose preparation.</summary>
    internal OriginalSkyrimBipedState? OriginalSkyrimBiped => Appearance.Game == BethesdaGame.Skyrim
        ? LazyInitializer.EnsureInitialized(ref _originalSkyrimBiped,
            () => new OriginalSkyrimBipedState(BodyParts.Select(part => part.SkyrimSource)
                .OfType<EquippedItem>().Concat(BodyEquipment)))
        : null;

    public required NpcAppearance Appearance { get; init; }

    public required NpcCompositionOptions Options { get; init; }

    public NpcSkeletonComposition? Skeleton { get; init; }

    public required NpcHeadCompositionPlan Head { get; init; }

    public IReadOnlyList<NpcBodyMeshPlan> BodyParts { get; init; } = [];

    public IReadOnlyList<EquippedItem> BodyEquipment { get; init; } = [];

    /// <summary>The effect models that a Skyrim person's abilities keep on it, such as smoke or flying leaves.</summary>
    internal IReadOnlyList<string> WornEffects { get; init; } = [];

    /// <summary>The glow over a Skyrim ghost and the opacity of its body; null for everybody else.</summary>
    internal BethesdaGhostLook? GhostLook { get; init; }

    public uint CoveredSlots { get; init; }

    public string? EffectiveBodyTexturePath { get; init; }

    public string? EffectiveHandTexturePath { get; init; }

    public string? EffectiveLowerBodyTexturePath { get; init; }

    public string? EffectiveFootTexturePath { get; init; }

    public string? EffectiveTailTexturePath { get; init; }

    public NpcBodyTextureSet EffectiveBodyTextures => new(
        EffectiveBodyTexturePath,
        EffectiveLowerBodyTexturePath ?? Appearance.LowerBodyTexturePath,
        EffectiveHandTexturePath,
        EffectiveFootTexturePath ?? Appearance.FootTexturePath,
        EffectiveTailTexturePath ?? Appearance.TailTexturePath);

    public NpcWeaponCompositionPlan? Weapon { get; init; }
}
