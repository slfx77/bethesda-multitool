namespace BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;

/// <summary>Restores only the fixed named-array counts lost from the generated Skyrim NPC_ DNAM.</summary>
/// <remarks>The retained xEdit wbDefinitionsTES5.pas (SHA-256 621697e36e806c6308b11e3fe125c0bbb8ce783bcc7704dbd05a7b1bf9e40390)
/// lists eighteen entries in each array at lines 8708–8747. The following typed fields establish a 52-byte layout.
/// No generated file, global array rule, source bytes or actor calculation is changed.</remarks>
internal static class SkyrimNpcSchema
{
    /// <summary>Original source order of both authored skill arrays; independent of Fallout's actor-value indices.</summary>
    internal static IReadOnlyList<string> SkillNames { get; } = Array.AsReadOnly(new[]
    {
        "OneHanded", "TwoHanded", "Marksman", "Block", "Smithing", "HeavyArmor", "LightArmor", "Pickpocket",
        "Lockpicking", "Sneak", "Alchemy", "Speechcraft", "Alteration", "Conjuration", "Destruction", "Illusion",
        "Restoration", "Enchanting"
    });

    /// <summary>Corrects the exact known DNAM shape; regenerated or unrelated schemas retain their own definitions.</summary>
    internal static IReadOnlyList<RecordDef> CompleteKnownSkillCounts(IReadOnlyList<RecordDef> records) =>
        records.Select(CompleteRecord).ToArray();

    private static RecordDef CompleteRecord(RecordDef record)
    {
        if (record.Signature != "NPC_") return record;
        var candidates = record.Members.Where(member => member.Signature == "DNAM").ToArray();
        if (candidates.Length != 1 || candidates[0] is not StructDef dnam || !HasKnownFraming(dnam)) return record;
        var members = dnam.Members.ToArray();
        members[0] = ((ArrayDef)members[0]) with { Count = 18 };
        members[1] = ((ArrayDef)members[1]) with { Count = 18 };
        var completed = dnam with { Members = members };
        return record with { Members = record.Members.Select(member => ReferenceEquals(member, dnam) ? completed : member).ToArray() };
    }

    private static bool HasKnownFraming(StructDef dnam)
    {
        if (dnam.Name != "Player Skills" || dnam.MinFormVersion is not null || dnam.MaxFormVersionExclusive is not null ||
            dnam.Required || dnam.DefaultValue is not null || dnam.Members.Count != 9) return false;
        var members = dnam.Members;
        return IsSkillArray(members[0], "Skill Values") && IsSkillArray(members[1], "Skill Offsets") &&
            IsField(members[2], "Health", PrimType.U16) && IsField(members[3], "Magicka", PrimType.U16) &&
            IsField(members[4], "Stamina", PrimType.U16) && IsPadding(members[5], 2) &&
            IsField(members[6], "Far away model distance", PrimType.Float) &&
            IsField(members[7], "Geared up weapons", PrimType.U8) && IsPadding(members[8], 3);
    }

    private static bool IsSkillArray(MemberDef member, string name) => member is ArrayDef
    {
        Count: -1, CountRef: null, Element: FieldDef element
    } array && array.Name == name && IsPlainInline(array) && IsField(element, "Skill", PrimType.U8);

    private static bool IsField(MemberDef member, string name, PrimType type) => member is FieldDef
    {
        FixedSize: null, InlineEnum: null, InlineFlags: null, EnumRefName: null
    } field && field.Name == name && field.Type == type && IsPlainInline(field);

    private static bool IsPadding(MemberDef member, int size) => member is UnusedDef padding &&
        padding.Size == size && padding.Name is null && IsPlainInline(padding);

    private static bool IsPlainInline(MemberDef member) => member.Signature is null && member.MinFormVersion is null &&
        member.MaxFormVersionExclusive is null && !member.Required && member.DefaultValue is null;
}
