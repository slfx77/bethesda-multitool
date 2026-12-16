using BethesdaMultitool.Core.Assets;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Finds the model sequence that a behavior project of an effect plays before any event reaches it.</summary>
internal static class Havok2010StartSequence
{
    private const int DeepestGenerator = 16;

    /// <summary>Reads a project with its character and graph.</summary>
    /// <param name="selection">The open archives.</param>
    /// <param name="projectPath">The project, from the meshes folder.</param>
    /// <returns>The name of the sequence; null when the graph starts with something else.</returns>
    /// <exception cref="InvalidDataException">A file is missing or malformed.</exception>
    /// <exception cref="NotSupportedException">The project uses a layout that is not read.</exception>
    internal static string? Read(AssetSelectionSession selection, string projectPath)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(projectPath);
        var project = Havok2010CharacterProjectResolver.Resolve(selection, projectPath);
        return Find(Havok2010CharacterProjectResolver.Read(selection, project.BehaviorPath, CancellationToken.None).File);
    }

    /// <summary>Follows the start states of a graph down to a generator that plays a sequence.</summary>
    internal static string? Find(Havok2010Packfile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var root = Havok2010CharacterProjectResolver.RootVariant(file, "hkbBehaviorGraph");
        var at = file.BehaviorGraphs.FirstOrDefault(graph => graph.Address == root)?.RootGenerator;
        for (var depth = 0; depth < DeepestGenerator && at is { } generator; depth++)
        {
            if (file.GamebryoSequences.FirstOrDefault(candidate => candidate.Address == generator) is { } sequence)
            {
                return sequence.SequenceName;
            }

            at = Below(file, generator);
        }

        return null;
    }

    private static Havok2010Address? Below(Havok2010Packfile file, Havok2010Address generator)
    {
        if (file.StateMachines.FirstOrDefault(candidate => candidate.Address == generator) is { } machine)
        {
            return file.StateMachineStates.FirstOrDefault(state =>
                state.StateId == machine.StartStateId && machine.States.Contains(state.Address))?.Generator;
        }

        return file.ModifierGenerators.FirstOrDefault(candidate => candidate.Address == generator)?.Generator;
    }
}
