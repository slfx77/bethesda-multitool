using System.Diagnostics.CodeAnalysis;

namespace BethesdaMultitool.Core.Formats.Esm;

/// <summary>
///     Marks an ESM model type whose public members are reached through reflection.
///     <para>
///         <c>RecordCollectionFormIdRebaser</c> creates a copy of each model through its public parameterless
///         constructor and copies its public properties, <c>AssetPathCollector</c> reads every public property while it
///         walks a record graph for asset paths, and <c>RecordModelUnion</c> scores and fills models property by
///         property. The attribute tells the trimmer to keep exactly those members on every type that implements this
///         interface, so a <see cref="System.Type" /> obtained from <c>GetType()</c> on a value typed as this interface
///         carries the annotation those reflection calls require.
///     </para>
///     <para>
///         Every non-static, non-enum type of the <c>BethesdaMultitool.Core.Formats.Esm.Models</c> namespace implements
///         it, as does the decoded-tree node <c>DecodedNode</c>; <c>EsmModelTrimmingMarkerTests</c> lists any type that
///         does not. It is public so that public generic members can constrain a type parameter to it.
///     </para>
/// </summary>
[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor |
                            DynamicallyAccessedMemberTypes.PublicProperties)]
public interface IReflectedEsmModel
{
}
