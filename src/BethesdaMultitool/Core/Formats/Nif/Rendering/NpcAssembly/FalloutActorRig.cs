// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Havok;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Finds the animation rig of a Fallout 4 or 76 person as the game does. The race's behavior project (RACE NAM3, the
///     MODL after MNAM or FNAM by the animation sex) names one character file, and that file names the rig, each written
///     relative to the project's folder. The files call the rig by its authored ".HKT" name; the archives hold it as the
///     ".hkx" of that name, as they do the clips. Fallout 4 keeps every rig beside its skeleton, but Fallout 76's
///     Scorched, among others, borrow the human one (ScorchedCharacter.hkx: ..\Character\CharacterAssets\skeleton.HKT).
/// </summary>
internal static class FalloutActorRig
{
    /// <summary>Reads the project and its character and returns the rig's path in the archives.</summary>
    /// <param name="project">The race's behavior project, from the meshes folder down.</param>
    /// <param name="read">Reads a Havok file of Fallout 4 or 76, or gives null when it is missing.</param>
    /// <exception cref="InvalidDataException">A file is missing, or does not name one character or a rig.</exception>
    /// <exception cref="NotSupportedException">The project moves its characters to another folder.</exception>
    internal static string Find(string project, Func<string, Havok2010Packfile?> read)
    {
        var projectFile = read(project) ?? throw new InvalidDataException($"The file is missing: {project}");
        if (projectFile.ProjectStrings is not [var strings])
        {
            throw new InvalidDataException($"The behavior project {project} has no single table of names.");
        }
        if (!string.IsNullOrEmpty(strings.CharacterPath) || !string.IsNullOrEmpty(strings.RootPath))
        {
            throw new NotSupportedException($"The behavior project {project} moves its characters to another folder.");
        }
        if (strings.CharacterFilenames is not [{ Length: > 0 } name])
        {
            throw new InvalidDataException($"The behavior project {project} does not name one character.");
        }
        var character = Join(project, name);
        var characterFile = read(character) ?? throw new InvalidDataException($"The file is missing: {character}");
        if (characterFile.CharacterStrings is not [{ RigName: { Length: > 0 } rig }])
        {
            throw new InvalidDataException($"The character {character} names no rig.");
        }
        return Path.ChangeExtension(Join(project, rig), ".hkx");
    }

    /// <summary>Joins a path written relative to the project's folder, going up one folder for each "..".</summary>
    /// <param name="project">The project file, from the meshes folder down.</param>
    /// <param name="relative">The path the project or its character wrote.</param>
    /// <exception cref="InvalidDataException">The path leaves the meshes folder or names no file.</exception>
    internal static string Join(string project, string relative)
    {
        var parts = project.Replace('/', '\\').Split('\\').SkipLast(1).ToList();
        foreach (var part in relative.Replace('/', '\\').Split('\\'))
        {
            if (part is "" or ".")
            {
                continue;
            }
            if (part != "..")
            {
                parts.Add(part);
            }
            else if (parts.Count > 1)
            {
                parts.RemoveAt(parts.Count - 1);
            }
            else
            {
                throw new InvalidDataException($"The path {relative} leaves the meshes folder.");
            }
        }
        return parts.Count > 1 ? string.Join('\\', parts) : throw new InvalidDataException($"The path {relative} names no file.");
    }
}
