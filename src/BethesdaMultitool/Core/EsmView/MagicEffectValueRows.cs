using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Magic;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     The Records view's rows for three DATA fields of a typed magic effect (MGEF, <see cref="BaseEffectRecord" />),
///     which the reflection route shows (EsmBrowserTreeBuilder.BuildProperties; no presenter, profile or decoded tree
///     covers BaseEffectRecord, which only a Fallout 3, New Vegas or memory-dump load holds): Magic School (+12),
///     Resist Value (+16) and Actor Value (+68). The route printed each as its stored number, so an effect that has
///     none read "Magic School -1", "Resist Value -1" and "Actor Value -1" (MS13RemoveCollarEffect, RECORDS-POLISH-1).
///     <list type="bullet">
///         <item>
///             -1 reads <see cref="FlagRegistry.NoneName" />, xEdit's name for it (wbActorValueEnum, -1 'None':
///             wbDefinitionsFO3.pas line 2684, wbDefinitionsFNV.pas line 3549; New Vegas's Magic School (Unused),
///             wbDefinitionsFNV.pas lines 6854 to 6857), the word the panel's Required Skill row
///             (EsmItemPropertyBuilder.AddRequiredSkill) gives an absent actor value. Fallout 3's xEdit layout names
///             the four Magic School bytes unused and names no value of them (a byte array, wbDefinitionsFO3.pas line
///             6215): there "None" is this app's word for -1, not xEdit's. Both masters store -1 in every MGEF
///             (measured: 163 of 163 and 289 of 289).
///         </item>
///         <item>
///             Resist Value and Actor Value of 0 or more are actor values (xEdit's 'Resistance Type' and 'Actor Value',
///             both wbActorValueEnum): named as `show` names them (<see cref="FormIdResolver.GetActorValueName" />),
///             the number when the resolver has no name. Magic School of another value stays its number (no source
///             names one).
///         </item>
///     </list>
///     A named row carries <see cref="EsmPropertyEntry.CodeMeaning" /> and <see cref="EsmPropertyEntry.CodeText" />, as
///     Oblivion's Teaches row does ("None" beside "-1"): the panel shows the name and keeps the stored number under
///     Advanced (PanelRowRules). Labels are the caller's (the panel's FormatPropertyName), so no text is new.
/// </summary>
internal static class MagicEffectValueRows
{
    private const int NoValue = -1;

    /// <summary>
    ///     The row of <paramref name="propertyName" /> of a <see cref="BaseEffectRecord" />, or null for any other
    ///     record type, property or value shape (the caller's other rules then apply).
    /// </summary>
    internal static EsmPropertyEntry? Row(Type recordType, string propertyName, object? value, string displayName,
        string? category, FormIdResolver? resolver)
    {
        ArgumentNullException.ThrowIfNull(recordType);
        if (recordType != typeof(BaseEffectRecord) || value is not int stored ||
            propertyName is not (nameof(BaseEffectRecord.MagicSchool) or nameof(BaseEffectRecord.ResistValue)
                or nameof(BaseEffectRecord.ActorValue)))
        {
            return null;
        }

        var code = stored.ToString(CultureInfo.InvariantCulture);
        var name = Name(propertyName, stored, resolver);
        if (name is null)
        {
            return new EsmPropertyEntry { Name = displayName, Value = code, Category = category };
        }

        return new EsmPropertyEntry
        {
            Name = displayName,
            Value = name,
            Category = category,
            CodeMeaning = name,
            CodeText = code
        };
    }

    // "None" for -1; an actor value's name for Resist Value and Actor Value of 0 or more; else null (the number).
    private static string? Name(string propertyName, int stored, FormIdResolver? resolver)
    {
        if (stored == NoValue)
        {
            return FlagRegistry.NoneName;
        }

        if (stored < 0 || propertyName == nameof(BaseEffectRecord.MagicSchool))
        {
            return null;
        }

        return resolver?.GetActorValueName(stored);
    }
}
