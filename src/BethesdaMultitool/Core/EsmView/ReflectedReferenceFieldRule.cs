using BethesdaMultitool.Core.Semantic;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     Which properties of a reflected record model the record panel shows as references (a name and a link).
///     The names are EsmFormIdPropertyRegistry's, the list the FormID rebaser applies to every reflected model,
///     plus the panel's legacy names and every name ending in "FormId". Three registry names hold something other
///     than a FormID on some model and are never shown as references.
/// </summary>
internal static class ReflectedReferenceFieldRule
{
    /// <summary>Names the panel linked before the registry was consulted (also used to categorize rows).</summary>
    internal static readonly HashSet<string> LegacyNames = new(StringComparer.Ordinal)
    {
        "Race", "Class", "VoiceType", "DefaultHair", "Script",
        "CombatStyle", "DeathItem", "Template", "BaseSpell",
        "Hair", "Eyes", "HeadPart", "AttackRace"
    };

    // HairColor: NPC_ HCLR is a packed color. FormIdOrType: PACK targets store a FormID or a type code.
    // Reference: CTDA's offset-24 word is a FormID only for some functions (DialogueConditionReferencePolicy).
    private static readonly HashSet<string> NotReferences = new(StringComparer.Ordinal)
    {
        "HairColor", "FormIdOrType", "Reference"
    };

    /// <summary>True when a property of this name and type is shown as a reference; never the own FormId.</summary>
    internal static bool IsReferenceField(string propertyName, Type propertyType) =>
        (propertyType == typeof(uint) || propertyType == typeof(uint?)) && IsReferenceName(propertyName);

    /// <summary>The name half of <see cref="IsReferenceField" />.</summary>
    internal static bool IsReferenceName(string propertyName) =>
        propertyName != "FormId" && !NotReferences.Contains(propertyName) &&
        (propertyName.EndsWith("FormId", StringComparison.Ordinal) || LegacyNames.Contains(propertyName) ||
         EsmFormIdPropertyRegistry.IsFormIdProperty(propertyName));
}
