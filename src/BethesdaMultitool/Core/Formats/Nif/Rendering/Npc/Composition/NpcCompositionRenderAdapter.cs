using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>Turns an <see cref="NpcCompositionPlan" /> into a renderable model for the sprite/PNG render path.</summary>
internal static class NpcCompositionRenderAdapter
{
    internal static NifRenderableModel? BuildNpc(
        NpcCompositionPlan plan,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        NpcCompositionCaches compositionCaches,
        NpcRenderModelCache renderModelCache)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(meshArchives);
        ArgumentNullException.ThrowIfNull(textureResolver);
        ArgumentNullException.ThrowIfNull(compositionCaches);
        ArgumentNullException.ThrowIfNull(renderModelCache);

        if (plan.Appearance.Game == BethesdaGame.Skyrim)
        {
            throw new NotSupportedException("Original Skyrim actors require source-bound full scene composition; the sprite renderer is not prepared for this profile.");
        }

        return plan.Options.HeadOnly
            ? NpcHeadBuilder.BuildFromPlan(plan, meshArchives, textureResolver, compositionCaches, renderModelCache)
            : NpcBodyBuilder.BuildFromPlan(plan, meshArchives, textureResolver, compositionCaches, renderModelCache);
    }

    internal static NifRenderableModel? BuildCreature(
        CreatureCompositionPlan plan,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(meshArchives);
        ArgumentNullException.ThrowIfNull(textureResolver);

        var model = new NifRenderableModel();
        var attachments = new CreaturePieceAttachments(plan);
        foreach (var bodyPath in plan.BodyModelPaths)
        {
            var raw = NpcMeshHelpers.LoadNifRawFromBsa(bodyPath, meshArchives);
            if (raw == null)
            {
                continue;
            }

            var partModel = NifGeometryExtractor.Extract(
                raw.Value.Data,
                raw.Value.Info,
                textureResolver,
                externalBoneTransforms: plan.BoneTransforms,
                useDualQuaternionSkinning: true);
            if (partModel == null || !partModel.HasGeometry)
            {
                continue;
            }

            var place = partModel.WasSkinned ? null : attachments.Find(raw.Value.Data, raw.Value.Info);
            if (place is { Found: false })
            {
                continue;
            }

            var attachment = partModel.WasSkinned ? null : place?.World ?? plan.HeadAttachmentTransform;
            foreach (var submesh in partModel.Submeshes)
            {
                if (attachment is { } node)
                {
                    NpcRenderHelpers.TransformSubmesh(submesh, node);
                }

                model.Submeshes.Add(submesh);
                model.ExpandBounds(submesh.Positions);
            }

            if (partModel.WasSkinned)
            {
                model.WasSkinned = true;
            }
        }

        if (plan.Options.IncludeWeapon &&
            plan.WeaponMeshPath != null &&
            plan.WeaponAttachmentTransform.HasValue)
        {
            var weaponRaw = NpcMeshHelpers.LoadNifRawFromBsa(plan.WeaponMeshPath, meshArchives);
            if (weaponRaw != null)
            {
                var weaponModel = NifGeometryExtractor.Extract(
                    weaponRaw.Value.Data,
                    weaponRaw.Value.Info,
                    textureResolver);
                if (weaponModel is { HasGeometry: true })
                {
                    foreach (var submesh in weaponModel.Submeshes)
                    {
                        NpcRenderHelpers.TransformSubmesh(submesh, plan.WeaponAttachmentTransform.Value);
                        model.Submeshes.Add(submesh);
                        model.ExpandBounds(submesh.Positions);
                    }
                }
            }
        }

        return model.HasGeometry ? model : null;
    }
}
