using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.Formats.Esm.Planner.Catalog;

/// <summary>
///     The <see cref="IDmpRecordRow" /> of one model list. <typeparamref name="T" /> carries the annotation
///     <see cref="RecordModelUnion" /> requires, so every row instantiated over a concrete model type keeps the members
///     the union reads in a trimmed executable. The union is called directly, never through a delegate, so the
///     annotation is never lost on the way.
/// </summary>
/// <typeparam name="T">The model type of the row's list.</typeparam>
internal sealed class DmpRecordRow<[DynamicallyAccessedMembers(RecordModelUnion.ModelMembers)] T> : IDmpRecordRow
    where T : class, IReflectedEsmModel
{
    private readonly Func<T, uint> _formId;
    private readonly Func<RecordCollection, IEnumerable<T>> _list;

    /// <summary>Creates the row.</summary>
    /// <param name="list">Reads the row's models out of a collection, already partitioned to the row's signature.</param>
    /// <param name="formId">Reads a model's FormID.</param>
    internal DmpRecordRow(Func<RecordCollection, IEnumerable<T>> list, Func<T, uint> formId)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(formId);
        _list = list;
        _formId = formId;
    }

    /// <inheritdoc />
    public Type ModelType => typeof(T);

    /// <inheritdoc />
    public IEnumerable<(uint FormId, object Model)> Enumerate(RecordCollection collection)
    {
        return _list(collection).Select(model => (_formId(model), (object)model));
    }

    /// <inheritdoc />
    public int Score(object model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model is not T typed)
        {
            throw new ArgumentException(
                $"The {typeof(T).Name} row cannot score a {model.GetType().FullName}.", nameof(model));
        }

        return RecordModelUnion.Score(typed);
    }

    /// <inheritdoc />
    public object Fill(object primary, object secondary)
    {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(secondary);
        if (primary is not T typedPrimary || secondary is not T typedSecondary)
        {
            return primary;
        }

        return RecordModelUnion.Fill(typedPrimary, typedSecondary);
    }
}
