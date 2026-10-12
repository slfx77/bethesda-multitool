using System.Runtime.CompilerServices;
using Slfx77.Multitool.Core.Models.Export;

namespace BethesdaMultitool.Core.Modeling.Scene;

/// <summary>
///     Output names for a <c>scene convert</c> directory batch. The model planner names a directory input's output after
///     its relative path with the writer's extension (<c>C1/BAR/BAR.DDF</c> to <c>C1/BAR/BAR.glb</c>) and refuses the
///     WHOLE batch when two inputs map to one output, which every Brotherhood of Steel level folder would do
///     (<c>BAR.DDF</c> beside <c>BAR.CLP</c>). So only the inputs whose output another input of the same batch would also
///     take keep their whole file name (<c>C1/BAR/BAR.DDF.glb</c>, <c>C1/BAR/BAR.CLP.glb</c>); every other input keeps the
///     planner's name, and a batch without such a pair plans exactly as before. A name these produce that still collides
///     is left to the planner, which refuses it as before.
/// </summary>
internal static class SceneDirectoryOutputNames
{
    /// <summary>The inputs in their order, each sharing input given the whole-file-name output.</summary>
    /// <param name="inputs">The directory expansion's inputs; read to the end before the first is returned.</param>
    /// <param name="format">The writer format whose extension the planner gives every output (<c>glb</c>).</param>
    /// <param name="cancellationToken">Cancels the expansion.</param>
    /// <returns>The same inputs, with an output-relative filename only where two would share an output.</returns>
    internal static IAsyncEnumerable<ModelInputItem> DisambiguateAsync(IAsyncEnumerable<ModelInputItem> inputs,
        string format, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentException.ThrowIfNullOrWhiteSpace(format);
        return DisambiguateCoreAsync(inputs, format, cancellationToken);
    }

    /// <summary>The iterator behind <see cref="DisambiguateAsync" />, its arguments already checked.</summary>
    private static async IAsyncEnumerable<ModelInputItem> DisambiguateCoreAsync(IAsyncEnumerable<ModelInputItem> inputs,
        string format, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var items = new List<ModelInputItem>();
        await foreach (var item in inputs.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            items.Add(item);
        }

        var counts = new Dictionary<string, int>(ModelPathPolicy.Comparer);
        foreach (var item in items)
        {
            var output = DefaultOutput(item, format);
            counts[output] = counts.GetValueOrDefault(output) + 1;
        }

        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return item.OutputRelativePath is null && counts[DefaultOutput(item, format)] > 1
                ? item.WithOutputRelativePath(item.RelativePath + "." + format)
                : item;
        }
    }

    /// <summary>The output-relative filename the planner gives an input (its relative path with the format's extension).</summary>
    /// <param name="item">The input.</param>
    /// <param name="format">The writer format.</param>
    /// <returns>The planned output-relative filename.</returns>
    internal static string DefaultOutput(ModelInputItem item, string format)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Path.ChangeExtension(item.OutputRelativePath ?? item.RelativePath, format);
    }
}
