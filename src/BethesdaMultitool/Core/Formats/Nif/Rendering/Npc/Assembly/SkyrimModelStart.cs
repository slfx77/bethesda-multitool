using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>
///     Puts a Skyrim model into the state that its behavior starts in. A model that changes its look by itself, such as a
///     spriggan with its glow and its leaves, names a behavior project in "BGED", and the project plays the model's sequences.
/// </summary>
internal static class SkyrimModelStart
{
    private static readonly Logger Log = Logger.Instance;

    /// <summary>Applies the start state, if the model names one.</summary>
    /// <param name="path">The model, for the log.</param>
    /// <param name="model">The model as it was read.</param>
    /// <param name="selection">The open archives.</param>
    /// <returns>The same model, or an owned copy in its start state.</returns>
    internal static (byte[] Data, NifInfo Info) Apply(string path, (byte[] Data, NifInfo Info) model, AssetSelectionSession selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (Project(model.Data, model.Info) is not { } project)
        {
            return model;
        }

        try
        {
            if (Havok2010StartSequence.Read(selection, Havok2010CharacterProjectResolver.ReferencePath("meshes/", project)) is { } sequence)
            {
                var data = (byte[])model.Data.Clone();
                return SkyrimSequenceValues.Apply(data, model.Info, sequence) ? (data, model.Info) : model;
            }
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or IOException)
        {
            Log.Warn("The start state of {0} cannot be read: {1}", path, error.Message);
        }

        return model;
    }

    private static string? Project(byte[] data, NifInfo nif)
    {
        var behavior = nif.Blocks.FirstOrDefault(static block => block.TypeName == "BSBehaviorGraphExtraData" && block.Size >= 8);
        var text = behavior is null ? -1 : BinaryUtils.ReadInt32(data, behavior.DataOffset + 4, nif.IsBigEndian);
        return (uint)text < (uint)nif.Strings.Count ? nif.Strings[text] : null;
    }
}
