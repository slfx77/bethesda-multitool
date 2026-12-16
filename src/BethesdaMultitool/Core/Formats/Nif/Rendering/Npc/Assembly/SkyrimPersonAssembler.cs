using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>
///     Puts a Skyrim person together on the skeleton: body, clothes, weapon, arrows and head. Every piece stands alone; one
///     that cannot be prepared is left out with a note, as a person without gloves says more than no person.
/// </summary>
internal static class SkyrimPersonAssembler
{
    /// <summary>Adds the planned pieces to the context's scene.</summary>
    /// <param name="context">The scene with the skeleton's nodes.</param>
    /// <param name="plan">The chosen body, clothes, weapon and head.</param>
    /// <param name="archives">The open model archives.</param>
    /// <exception cref="NotSupportedException">The plan asks for a head without hair.</exception>
    internal static void Add(NpcExportSceneBuilder.SkeletonContext context, NpcCompositionPlan plan, MeshArchiveSet archives)
    {
        if (!plan.Options.IncludeHair)
        {
            throw new NotSupportedException("A Skyrim head file holds face and hair as one model; the hair cannot be left out.");
        }
        var person = plan.Appearance;
        var scene = context.Scene;
        scene.SourceNotes.AddRange(person.SourcePreparationIssues);
        foreach (var part in plan.BodyParts)
        {
            AddModel(context, plan, archives, part.MeshPath, part.SkyrimSource);
        }
        foreach (var piece in plan.BodyEquipment)
        {
            AddModel(context, plan, archives, piece.MeshPath, piece);
        }
        if (plan.Options is { IncludeWeapon: true, HeadOnly: false })
        {
            AddWeapon(context, plan, archives);
        }
        AddHead(context, plan, archives);
        scene.GhostLook = plan.GhostLook;
        foreach (var effect in plan.WornEffects)
        {
            scene.TryAdd(effect, () => SkyrimWornEffect.Add(context, effect, archives));
        }
    }

    private static void AddWeapon(NpcExportSceneBuilder.SkeletonContext context, NpcCompositionPlan plan, MeshArchiveSet archives)
    {
        var scene = context.Scene;
        scene.SourceNotes.AddRange(plan.Appearance.AmmunitionIssues);
        if (plan.Appearance.WeaponVisual is not { IsVisible: true } || plan.Weapon is not { } weapon)
        {
            return;
        }
        scene.TryAdd("weapon " + weapon.WeaponVisual.MeshPath, () =>
            OriginalSkyrimWeaponAttachment.Add(scene, weapon, archives, context.NodeIndicesByBoneName, context.SourceProfile));
        if (plan.Appearance.Ammunition is { } arrows)
        {
            scene.TryAdd("arrows " + arrows.MeshPath, () =>
                OriginalSkyrimAmmunitionAttachment.Add(scene, arrows, archives, context.NodeIndicesByBoneName));
        }
    }

    /// <summary>
    ///     Adds the finished head of the person, or without one the plain models of the head parts, less what the headwear covers.
    /// </summary>
    private static void AddHead(NpcExportSceneBuilder.SkeletonContext context, NpcCompositionPlan plan, MeshArchiveSet archives)
    {
        var headwear = SkyrimActorHeadwear.Create(plan);
        if (headwear?.HidesHead == true ||
            plan.Head.FaceGenNifPath is { } head && AddModel(context, plan, archives, head, null, headwear))
        {
            return;
        }
        var parts = (plan.Appearance.HeadPartNifPaths ?? []).Prepend(plan.Head.BaseHeadNifPath).OfType<string>();
        foreach (var part in parts.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            AddModel(context, plan, archives, part, null, headwear);
        }
    }

    private static bool AddModel(NpcExportSceneBuilder.SkeletonContext context, NpcCompositionPlan plan,
        MeshArchiveSet archives, string path, EquippedItem? source, SkyrimActorHeadwear? headwear = null) =>
        context.Scene.TryAdd(path, () => NpcExportSceneBuilder.AddOriginalSkyrimSkinnedNif(context.Scene, path, archives,
            context.NodeIndicesByBoneName, source, source is null ? null : plan.OriginalSkyrimBiped,
            plan.Appearance.BodyTint, context.SourceProfile, headwear));
}
