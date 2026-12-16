using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Esm.Subrecords.Vmad;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>
///     Reads the Skyrim records between a person and the glow, smoke or leaves around them: the ability (SPEL), its magic
///     effect's scripts and glow (MGEF), the visual effect that a script plays (RFCT) and its model (ARTO).
/// </summary>
internal static class SkyrimAbilityRecordScanner
{
    private const int SpellTypeOffset = 8;
    private const uint AbilityType = 4;
    private const int HitShaderOffset = 32;

    /// <summary>The magic effects of a permanent ability that no condition guards; null for any other spell.</summary>
    internal static IReadOnlyList<uint>? Spell(byte[] esmData, bool bigEndian, AnalyzerRecordInfo record)
    {
        var effects = new List<uint>();
        var isAbility = false;
        foreach (var field in Fields(esmData, bigEndian, record))
        {
            switch (field.Signature)
            {
                case "SPIT" when field.Data.Length >= SpellTypeOffset + 4:
                    isAbility = BinaryUtils.ReadUInt32(field.Data, SpellTypeOffset, bigEndian) == AbilityType;
                    break;
                case "EFID" when field.Data.Length == 4:
                    effects.Add(BinaryUtils.ReadUInt32(field.Data, 0, bigEndian));
                    break;
                case "CTDA" when effects.Count > 0:
                    effects[^1] = 0;
                    break;
            }
        }

        effects.RemoveAll(static effect => effect == 0);
        return isAbility && effects.Count > 0 ? effects : null;
    }

    /// <summary>The scripts of a magic effect; null without one.</summary>
    internal static IReadOnlyList<SkyrimEffectScript>? MagicEffect(byte[] esmData, bool bigEndian, AnalyzerRecordInfo record)
    {
        var data = Fields(esmData, bigEndian, record).FirstOrDefault(static field => field.Signature == "VMAD")?.Data;
        return data is null ? null : Scripts(data, "MGEF", bigEndian);
    }

    /// <summary>The effect shader (EFSH) that a magic effect keeps on the person while it lasts; null without one.</summary>
    internal static uint? MagicEffectGlow(byte[] esmData, bool bigEndian, AnalyzerRecordInfo record) =>
        Fields(esmData, bigEndian, record).FirstOrDefault(static field =>
            field.Signature == "DATA" && field.Data.Length >= HitShaderOffset + 4) is { } data &&
        BinaryUtils.ReadUInt32(data.Data, HitShaderOffset, bigEndian) is > 0 and var shader
            ? shader
            : null;

    /// <summary>The scripts of a script field (VMAD) with the values of their properties; null without one.</summary>
    /// <param name="data">The field.</param>
    /// <param name="signature">The type of the record that holds it.</param>
    /// <param name="bigEndian">The byte order of the file.</param>
    internal static IReadOnlyList<SkyrimEffectScript>? Scripts(byte[] data, string signature, bool bigEndian)
    {
        if (VmadLayout.For(BethesdaGame.Skyrim) is not { } layout)
        {
            return null;
        }

        var scripts = VmadReader.Read(data, signature, layout, bigEndian).Scripts;
        return scripts.Count == 0 ? null : [.. scripts.Select(static script => new SkyrimEffectScript(script.Name,
            script.Properties.DistinctBy(static property => property.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(
                static property => property.Name, static property => Value(property.Value), StringComparer.OrdinalIgnoreCase)))];
    }

    /// <summary>The art object that a visual effect shows; null for one without a model.</summary>
    internal static uint? VisualEffect(byte[] esmData, bool bigEndian, AnalyzerRecordInfo record) =>
        Fields(esmData, bigEndian, record).FirstOrDefault(static field => field.Signature == "DATA" && field.Data.Length >= 4) is { } data &&
        BinaryUtils.ReadUInt32(data.Data, 0, bigEndian) is > 0 and var art
            ? art
            : null;

    /// <summary>The model of an art object.</summary>
    internal static string? ArtObject(byte[] esmData, bool bigEndian, AnalyzerRecordInfo record) =>
        Fields(esmData, bigEndian, record).FirstOrDefault(static field => field.Signature == "MODL") is { } model &&
        EsmRecordParser.GetSubrecordString(model) is { Length: > 0 } path
            ? path
            : null;

    private static object? Value(VmadValue value) => value switch
    {
        VmadObjectValue { FormId: > 0 } form => new ScriptForm(form.FormId),
        VmadStringValue text => text.Text,
        VmadIntValue number => (double)number.Value,
        VmadFloatValue number => (double)number.Value,
        VmadBoolValue flag => flag.Stored != 0,
        _ => null
    };

    private static List<AnalyzerSubrecordInfo> Fields(byte[] esmData, bool bigEndian, AnalyzerRecordInfo record) =>
        NpcRecordDataReader.ReadRecordData(esmData, bigEndian, record) is { } data
            ? EsmRecordParser.ParseSubrecords(data, bigEndian)
            : [];
}
