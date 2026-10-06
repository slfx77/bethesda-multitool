using Slfx77.Multitool.Core.Models.Catalog;

namespace BethesdaMultitool.Core.Modeling.Scene;

/// <summary>
///     The dimension a scene reader produces (design section 3.8: "the dimension is a property of what the reader
///     produces"), declared in the reader's static format metadata as one admission rule, <see cref="RuleId" />, whose
///     handling is <see cref="ThreeD" /> or <see cref="ThreeDWithTwoD" />. <c>scene info</c> prints it as the
///     <c>dimension:</c> line from the metadata of the reader that read the input, so the line can never disagree with
///     the registration (cut-2 SCENE-3D plan, slice S0).
/// </summary>
/// <remarks>
///     Shared's <see cref="ModelSourceFormatMetadata" /> has no dimension field; a static admission rule is the
///     vocabulary it offers for a reader's implemented behavior, and <c>mesh formats</c>-style catalogs list it with the
///     reader's other rules. A typed Shared field is an ask recorded in the S0 report (with the SceneInfo question, Q1).
/// </remarks>
internal static class SceneDimension
{
    /// <summary>The admission-rule identity that declares a scene reader's dimension.</summary>
    public const string RuleId = "bmt.scene.dimension";

    /// <summary>The handling of a reader that produces only a 3D ModelDocument.</summary>
    public const string ThreeD = "3D";

    /// <summary>The handling of a reader that produces a 3D ModelDocument and, from the same source, a 2D map.</summary>
    public const string ThreeDWithTwoD = "3D (2D also available)";

    /// <summary>What <c>scene info</c> prints when the reader declares no dimension.</summary>
    public const string NotDeclared = "not declared by the reader";

    /// <summary>The condition text of every dimension rule.</summary>
    public const string Condition = "every input the reader reads";

    /// <summary>The dimension rule of a 3D-only reader.</summary>
    public static ModelStaticAdmissionRule ThreeDRule { get; } = new(RuleId, Condition, ThreeD);

    /// <summary>The dimension rule of a reader that also offers a 2D reading.</summary>
    public static ModelStaticAdmissionRule ThreeDWithTwoDRule { get; } = new(RuleId, Condition, ThreeDWithTwoD);

    /// <summary>The dimension a reader's metadata declares, or <see cref="NotDeclared" />.</summary>
    /// <param name="metadata">The reader's format metadata, or null when it provides none.</param>
    /// <returns>The <c>dimension:</c> value <c>scene info</c> prints.</returns>
    public static string Describe(ModelSourceFormatMetadata? metadata)
    {
        if (metadata is null)
        {
            return NotDeclared;
        }

        foreach (var rule in metadata.AdmissionRules)
        {
            if (string.Equals(rule.Id, RuleId, StringComparison.Ordinal))
            {
                return rule.Handling;
            }
        }

        return NotDeclared;
    }
}
