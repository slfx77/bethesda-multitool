using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace BethesdaMultitool.Core.Formats.Esm.Plugin.Pipeline;

/// <summary>
///     One record type's models as the conversion pipeline enumerates them, with the identity accessors the EditorID
///     master-alias pass reads: the model's <c>FormId</c>, and its <c>EditorId</c> when it has one.
///     <para>
///         The accessors come from the model type a row is written against (<see cref="Of{TModel}" />'s
///         <typeparamref name="TModel" />), whose public properties the trimmed CLI's analyzer can then prove are kept.
///         The former <c>model.GetType().GetProperty(...)</c> lookups were unprovable (IL2075). Every row lists exactly
///         its declared model type, because no ESM record model has a subclass, so the property found here is the one
///         the runtime-type lookup found.
///     </para>
/// </summary>
internal sealed class PipelineModelGroup
{
    private readonly PropertyInfo? _editorId;
    private readonly PropertyInfo? _formId;

    private PipelineModelGroup(
        string recordType,
        IEnumerable<object> models,
        Type modelType,
        PropertyInfo? formId,
        PropertyInfo? editorId)
    {
        RecordType = recordType;
        Models = models;
        ModelType = modelType;
        _formId = formId;
        _editorId = editorId;
    }

    /// <summary>The wire signature the models are emitted under (e.g. "LVLI" for one partition of the leveled lists).</summary>
    internal string RecordType { get; }

    /// <summary>The models, enumerated lazily in the order the row produces them.</summary>
    internal IEnumerable<object> Models { get; }

    /// <summary>The model type the row was written against, whose properties the accessors read.</summary>
    internal Type ModelType { get; }

    /// <summary>Creates a row over <paramref name="models" />, typed by their declared model type.</summary>
    /// <typeparam name="TModel">The ESM record model; its public properties are kept for the identity accessors.</typeparam>
    /// <param name="recordType">The wire signature the models are emitted under.</param>
    /// <param name="models">The models of that signature.</param>
    /// <returns>The row.</returns>
    internal static PipelineModelGroup Of<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TModel>(
        string recordType,
        IEnumerable<TModel> models)
        where TModel : class
    {
        var modelType = typeof(TModel);
        return new PipelineModelGroup(recordType, models, modelType,
            modelType.GetProperty("FormId"), modelType.GetProperty("EditorId"));
    }

    /// <summary>Deconstructs the row into its signature and models, as the former tuple did.</summary>
    /// <param name="recordType">The wire signature.</param>
    /// <param name="models">The models.</param>
    internal void Deconstruct(out string recordType, out IEnumerable<object> models)
    {
        recordType = RecordType;
        models = Models;
    }

    /// <summary>Reads a model's <c>FormId</c>.</summary>
    /// <param name="model">A model of this row.</param>
    /// <returns>The FormID.</returns>
    /// <exception cref="InvalidOperationException">The model type has no <c>FormId</c> property.</exception>
    internal uint FormIdOf(object model)
    {
        var property = _formId
                       ?? throw new InvalidOperationException($"Model {model.GetType().Name} has no FormId property.");
        return (uint)property.GetValue(model)!;
    }

    /// <summary>Reads a model's <c>EditorId</c>, or null when the model type has none or it is not a string.</summary>
    /// <param name="model">A model of this row.</param>
    /// <returns>The EditorID, or null.</returns>
    internal string? EditorIdOf(object model)
    {
        return _editorId?.GetValue(model) as string;
    }
}
