namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Binds the selected actor's hair color to the palette materials of its baked head. The game gives it to
///     every head part, so a beard follows the hair (BSFaceGenUtils::PrepareHeadPartForShaders, 1.10.155).
/// </summary>
internal static class Fallout4ActorHair
{
    internal static bool Apply(RenderableSubmesh mesh, NpcAppearance appearance)
    {
        if (appearance.Fallout4HairColor is not { } color ||
            mesh.ShapeName is null || !appearance.HeadParts.Any(part =>
                string.Equals(part.Definition.EditorId, mesh.ShapeName, StringComparison.Ordinal)))
        {
            return false;
        }
        if (color.UsesExtendedLookup || color.RemappingIndex is not { } remap ||
            color.PackedColor is not null || !float.IsFinite(remap) || remap is < 0 or > 1)
        {
            // Keep the stored material for an unimplemented color mode. Static actor composition
            // remains available; this does not claim that its actor-specific color was applied.
            return false;
        }
        // Baked FaceGen can have an inline texture set and no BGSM name. The ordinary extractor
        // retains its engine slot3 even when it has not promoted that path to the gradient binding.
        var palette = mesh.GradientMapTexturePath ?? mesh.Fallout4Material?.Slot(3);
        if (string.IsNullOrWhiteSpace(palette))
        {
            return false;
        }
        // CNAM is Float32 when CLFM.FNAM selects a remapping index. It replaces the material's
        // palette row, not the texture's RGB, vertex colors, coverage alpha or shader lighting.
        mesh.GradientMapTexturePath = palette;
        mesh.GradientMapV = remap;
        return true;
    }

    /// <summary>The shapes of the hair, or of another kind of head part, with the extra parts they bring.</summary>
    /// <param name="appearance">The person.</param>
    /// <param name="type">The kind of head part.</param>
    /// <param name="ownOnly">Leaves out the race's standard parts, which a head holds only where the person's record
    ///     names none of that kind.</param>
    internal static HashSet<string> PartNames(NpcAppearance appearance,
        SkyrimHeadPartType type = SkyrimHeadPartType.Hair, bool ownOnly = false)
    {
        var active = appearance.HeadParts.Where(part => !ownOnly || !part.IsRaceDefaultOnly)
            .ToDictionary(static part => part.FormId);
        var pending = new Stack<uint>(active.Values.Where(part =>
            part.Definition.PartType == type).Select(static part => part.FormId));
        var visited = new HashSet<uint>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        while (pending.TryPop(out var id))
        {
            if (!visited.Add(id) || !active.TryGetValue(id, out var part))
            {
                continue;
            }
            if (!string.IsNullOrWhiteSpace(part.Definition.EditorId))
            {
                names.Add(part.Definition.EditorId);
            }
            foreach (var extra in part.Definition.ExtraPartFormIds)
            {
                pending.Push(extra);
            }
        }
        return names;
    }
}
