// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using BethesdaMultitool.Core.Assets;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Resolves the original Skyrim project's authored character references without evaluating a behavior graph.</summary>
internal static class Havok2010CharacterProjectResolver
{
    private const int MaximumSourceBytes = 64 * 1024 * 1024;

    /// <summary>Reads the project and its one authored character through the caller's retained source selection.</summary>
    /// <param name="selection">Borrowed selection; the caller owns its lifetime and exclusion against retirement.</param>
    /// <param name="projectPath">Explicit mesh-root-relative project selected from the actor's RACE record.</param>
    /// <param name="cancellationToken">Cancels source reads and bounded reference traversal.</param>
    /// <returns>Exact project/character provenance and resolved references; referenced clips/rig/graph are not loaded.</returns>
    /// <exception cref="InvalidDataException">A source or relationship is missing, malformed, ambiguous or escapes its virtual root.</exception>
    /// <exception cref="NotSupportedException">The authored profile requires unqualified project path overrides or layouts.</exception>
    internal static Havok2010CharacterProject Resolve(AssetSelectionSession selection, string projectPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        cancellationToken.ThrowIfCancellationRequested();
        projectPath = RelativePath(projectPath);
        if (!projectPath.StartsWith("meshes/", StringComparison.OrdinalIgnoreCase) ||
            !projectPath.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("The authored behavior project must be a meshes-relative HKX path.");
        }
        var projectRead = Read(selection, projectPath, cancellationToken);
        var project = projectRead.File;
        var projectAddress = RootVariant(project, "hkbProjectData");
        var projectData = project.Projects.SingleOrDefault(item => item.Address == projectAddress)
            ?? throw new InvalidDataException("The root does not identify a supported project object.");
        var projectStrings = project.ProjectStrings.SingleOrDefault(item => item.Address == projectData.StringData)
            ?? throw new InvalidDataException("The project has no typed string-data relationship.");
        // Original Skyrim's BSA profile uses project-relative paths and empty override fields.
        // Retain other authored fields in structural storage but do not invent their resolution rules.
        if (!string.IsNullOrEmpty(projectStrings.AnimationPath) ||
            !string.IsNullOrEmpty(projectStrings.BehaviorPath) ||
            !string.IsNullOrEmpty(projectStrings.CharacterPath) || !string.IsNullOrEmpty(projectStrings.RootPath))
        {
            throw new NotSupportedException("Authored project path overrides are not qualified for this profile.");
        }
        if (projectStrings.CharacterFilenames.Length != 1)
        {
            throw new InvalidDataException("The authored project must identify exactly one character.");
        }
        var directory = projectPath[..(projectPath.LastIndexOf('/') + 1)];
        var characterPath = ReferencePath(directory, projectStrings.CharacterFilenames[0]);
        var characterRead = Read(selection, characterPath, cancellationToken);
        var character = characterRead.File;
        var characterAddress = RootVariant(character, "hkbCharacterData");
        var characterData = character.Characters.SingleOrDefault(item => item.Address == characterAddress)
            ?? throw new InvalidDataException("The root does not identify a supported character object.");
        var strings = character.CharacterStrings.SingleOrDefault(item => item.Address == characterData.StringData)
            ?? throw new InvalidDataException("The character has no typed string-data relationship.");
        if (strings.AnimationFilenames.Length != 0 &&
            strings.AnimationFilenames.Length != strings.AnimationNames.Length)
        {
            throw new InvalidDataException("The authored animation filename table does not match its binding-name table.");
        }
        var animations = ImmutableArray.CreateBuilder<Havok2010CharacterAnimationReference>(strings.AnimationNames.Length);
        for (var index = 0; index < strings.AnimationNames.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bindingName = strings.AnimationNames[index];
            _ = BindingKey(bindingName);
            var path = strings.AnimationFilenames.Length == 0 ? bindingName : strings.AnimationFilenames[index];
            animations.Add(new(index, bindingName!, ReferencePath(directory, path)));
        }
        return new(projectPath, characterPath, ReferencePath(directory, strings.RigName),
            ReferencePath(directory, strings.BehaviorFilename), project, character, animations.MoveToImmutable(),
            [projectRead.Receipt, characterRead.Receipt]);
    }

    /// <summary>Reads bytes first so a malformed winning source cannot silently fall through to a lower-priority decoder.</summary>
    internal static (Havok2010Packfile File, AssetSelectionReceipt Receipt) Read(AssetSelectionSession selection,
        string path, CancellationToken cancellationToken)
    {
        var read = selection.Read(path, MaximumSourceBytes, cancellationToken);
        if (read.Value is null || read.Receipt.Status != AssetSelectionStatus.Selected || read.Receipt.Selected is null)
        {
            throw new InvalidDataException($"Authored HKX source is unavailable: {path} ({read.Receipt.Status}).");
        }
        var selectedMount = read.Receipt.Selected.MountIndex;
        if (read.Receipt.Candidates.Any(candidate => candidate.MountIndex < selectedMount) ||
            read.Receipt.Attempts.Any(attempt => attempt.MountIndex <= selectedMount && attempt.Status != "read"))
        {
            // Generic asset reads may recover through a lower mount after I/O or size-admission
            // failure. An authored project relationship must retain its winning source instead.
            throw new InvalidDataException($"The winning authored HKX source could not be read: {path}.");
        }
        return (Havok2010PackfileReader.Read(read.Value, cancellationToken), read.Receipt);
    }

    /// <summary>Follows the root variant relationship rather than choosing an incidental matching object.</summary>
    internal static Havok2010Address RootVariant(Havok2010Packfile file, string className)
    {
        var matches = file.NamedVariants.Where(variant => variant.ClassName == className).Take(2).ToArray();
        if (matches.Length != 1 || matches[0].Object is not { } address ||
            !file.Objects.Any(item => item.Address == address && item.ClassName == className))
        {
            throw new InvalidDataException($"The authored root must identify one {className} object.");
        }
        return address;
    }

    /// <summary>Uses the proven Skyrim binding key only inside the selected character's authored table.</summary>
    internal static string BindingKey(string? name)
    {
        // TESV LoadClipsHelper 00D5DA50 / linkClipBindings 00D96EF0 lower-case the
        // final backslash suffix. Refuse alternate separators instead of guessing an engine alias.
        if (name is null || name.Contains('/'))
        {
            throw new InvalidDataException("The authored clip binding name is not a supported relative path.");
        }
        _ = RelativePath(name, allowParent: true);
        return name[(name.LastIndexOf('\\') + 1)..];
    }

    /// <summary>Combines a validated relative authored reference with the selected project's virtual directory.</summary>
    internal static string ReferencePath(string directory, string? reference)
    {
        var parts = directory.TrimEnd('/').Split('/').ToList();
        foreach (var component in RelativePath(reference, allowParent: true).Split('/'))
        {
            if (component == "..")
            {
                // Original Skyrim characters reference ../SharedKillMoves. Resolve those authored
                // parents lexically, never against the filesystem, and never above the meshes root.
                if (parts.Count <= 1)
                {
                    throw new InvalidDataException("An authored asset reference escapes the virtual meshes root.");
                }
                parts.RemoveAt(parts.Count - 1);
            }
            else
            {
                parts.Add(component);
            }
        }
        return string.Join('/', parts);
    }

    /// <summary>Rejects filesystem/URI roots, traversal, empty components and control characters on every platform.</summary>
    private static string RelativePath(string? path, bool allowParent = false)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Any(character => char.IsControl(character) ||
            character is ':' or '*' or '?' or '"' or '<' or '>' or '|'))
        {
            throw new InvalidDataException("An authored asset reference is not a relative virtual path.");
        }
        var normalized = path.Replace('\\', '/');
        if (normalized.Split('/').Any(component => component.Length == 0 || component == "." ||
            (component == ".." ? !allowParent : component.EndsWith(' ') || component.EndsWith('.'))))
        {
            throw new InvalidDataException("An authored asset reference contains an invalid or escaping path component.");
        }
        return normalized;
    }
}
