// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     Poses a Skyrim person whose own start pose cannot be worked out: with the plain standing clip of the same behavior
///     project, and without one in the pose of the skeleton. The scene's notes say which.
/// </summary>
internal static class SkyrimActorPoseFallback
{
    private const int MaximumFileBytes = 64 * 1024 * 1024;

    /// <summary>
    ///     The standing clips by preference; a name counts wherever the project keeps the file. The last ones are the troll's,
    ///     the werewolf's and the dragon's, which have none of the usual names.
    /// </summary>
    private static readonly string[] StandingClips =
    [
        "mt_idle.hkx", "mtidle.hkx", "idle.hkx", "mainidle.hkx", "mtidle_standing.hkx", "ww_idlebase.hkx", "ground_combatidle.hkx"
    ];

    /// <summary>Runs one step of the preparation and turns its refusal into a note.</summary>
    /// <param name="scene">The scene that takes the note.</param>
    /// <param name="step">The step, as the note names it.</param>
    /// <param name="prepare">The step itself; it changes the scene only when it succeeds.</param>
    /// <returns>Whether the step succeeded.</returns>
    internal static bool Try(BethesdaViewerScene scene, string step, Action prepare)
    {
        try
        {
            prepare();
            return true;
        }
        catch (Exception error) when (error is NotSupportedException or InvalidDataException)
        {
            scene.SourceNotes.Add($"Left out: {step}. {error.Message}");
            return false;
        }
    }

    /// <summary>Binds the standing clip of the person's behavior project, if it has one that fits the skeleton.</summary>
    /// <param name="scene">The assembled person without a pose.</param>
    /// <param name="appearance">Names the behavior project.</param>
    /// <param name="archives">The open model archives.</param>
    /// <param name="cancellationToken">Cancels reading and binding.</param>
    internal static void Attach(BethesdaViewerScene scene, NpcAppearance appearance, MeshArchiveSet archives,
        CancellationToken cancellationToken) =>
        Try(scene, "standing clip", () => AttachStandingClip(scene, appearance, archives, cancellationToken));

    private static void AttachStandingClip(BethesdaViewerScene scene, NpcAppearance appearance, MeshArchiveSet archives,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(appearance.BehaviorProjectPath))
        {
            throw new InvalidDataException("The person has no behavior project.");
        }
        var project = Havok2010CharacterProjectResolver.Resolve(archives.Selection, appearance.BehaviorProjectPath,
            cancellationToken);
        var path = StandingClip(project.Animations.Select(static animation => animation.AssetPath).ToArray())
            ?? throw new InvalidDataException("The behavior project names no standing clip.");
        Havok2010Packfile Read(string file) => archives.Selection.Read(file,
            bytes => Havok2010PackfileReader.Read(bytes, cancellationToken), MaximumFileBytes, cancellationToken).Value
            ?? throw new InvalidDataException($"The file is missing: {file}");
        var binding = BethesdaViewerHavokAnimation.Create(Read(path), Read(project.RigPath), scene.Nodes, cancellationToken);
        scene.AnimationClips.Add(new BethesdaViewerAnimationClip(path, 0, binding.Duration, true, [], [], [],
            HavokAnimation: binding));
        scene.SourceNotes.Add($"Posed with the standing clip {path}.");
    }

    /// <summary>Picks the plain standing clip out of a project's clips.</summary>
    /// <param name="paths">The project's clip paths in their own order.</param>
    /// <returns>A clip named like the game's standing ones, else the first other idle that is not of a wounded one, else null.</returns>
    internal static string? StandingClip(IReadOnlyList<string> paths)
    {
        foreach (var name in StandingClips)
        {
            if (paths.FirstOrDefault(path => string.Equals(Path.GetFileName(path), name, StringComparison.OrdinalIgnoreCase))
                is { } exact)
            {
                return exact;
            }
        }
        return paths.FirstOrDefault(static path => Path.GetFileName(path) is var file &&
            file.Contains("idle", StringComparison.OrdinalIgnoreCase) && !file.Contains("bleedout", StringComparison.OrdinalIgnoreCase));
    }
}
