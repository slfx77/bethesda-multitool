using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.Formats.Esm.Planner.Catalog;

/// <summary>
///     One record signature's row of <see cref="DmpRecordSource" />: it enumerates that signature's models out of a
///     <see cref="RecordCollection" /> and runs <see cref="RecordModelUnion" /> over the model type of their list.
///     <para>
///         The catalog holds captured models as <see cref="object" />. Merging two captures of one record through the
///         row binds the union to the list's own model type, so the type the union reflects over is a type argument
///         the trimmer can see rather than <c>GetType()</c> of an untyped value.
///     </para>
/// </summary>
internal interface IDmpRecordRow
{
    /// <summary>The model type of the row's list; every model the row yields is exactly this type.</summary>
    Type ModelType { get; }

    /// <summary>Yields the row's models out of <paramref name="collection" /> in list order, each with its FormID.</summary>
    /// <param name="collection">The DMP records.</param>
    /// <returns>The row's <c>(FormId, Model)</c> pairs, evaluated lazily.</returns>
    IEnumerable<(uint FormId, object Model)> Enumerate(RecordCollection collection);

    /// <summary>Scores a capture of the row's model type (see <see cref="RecordModelUnion.Score{T}(T)" />).</summary>
    /// <param name="model">A capture of the row's model type.</param>
    /// <returns>The union's score of <paramref name="model" />.</returns>
    /// <exception cref="ArgumentException"><paramref name="model" /> is not of the row's model type.</exception>
    int Score(object model);

    /// <summary>
    ///     Fills <paramref name="primary" /> from <paramref name="secondary" /> (see
    ///     <see cref="RecordModelUnion.Fill{T}(T, T)" />). Returns <paramref name="primary" /> unchanged unless both
    ///     captures are of the row's model type.
    /// </summary>
    /// <param name="primary">The capture that leads.</param>
    /// <param name="secondary">The capture that fills what <paramref name="primary" /> left unset.</param>
    /// <returns>The merged copy, or <paramref name="primary" /> itself when nothing was merged.</returns>
    object Fill(object primary, object secondary);
}
