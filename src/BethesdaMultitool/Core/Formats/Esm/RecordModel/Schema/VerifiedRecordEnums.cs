using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;

/// <summary>Supplies the original editor's sparse codes for specific empty enumerations on the record route.</summary>
internal static class VerifiedRecordEnums
{
    private static readonly EnumDef Projectile = new(null,
    [
        new(0x01, "Missile"), new(0x02, "Lobber"), new(0x04, "Beam"), new(0x08, "Flame"),
        new(0x10, "Cone"), new(0x20, "Barrier"), new(0x40, "Arrow")
    ]);

    private static readonly EnumDef Music = new(null,
    [
        new(0x23F678C3, "Palette track"), new(0x6ED7E048, "Single track"), new(0xA1A9C4D5, "Silent track")
    ]);

    private static readonly EnumDef Effects = new(null,
    [
        new(0x18837B4F, "Delay effect"), new(0x864804BE, "Overdrive"), new(0xEF575F7F, "State-variable filter")
    ]);

    internal static IReadOnlyList<RecordDef> Apply(BethesdaGame game, IReadOnlyList<RecordDef> records) =>
        records.Select(record => (game, record.Signature) switch
        {
            (BethesdaGame.Skyrim, "PROJ") => record with { Members = record.Members.Select(ProjectileMember).ToArray() },
            (BethesdaGame.Fallout4, "AECH") => record with { Members = record.Members.Select(EffectMember).ToArray() },
            (BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Starfield, "MUST") => record with
            {
                Members = record.Members.Select(m => Label(m, "CNAM", "Track Type", PrimType.U32, Music)).ToArray()
            },
            _ => record
        }).ToArray();

    private static MemberDef ProjectileMember(MemberDef member) =>
        member is StructDef { Signature: "DATA" } data
            ? data with { Members = data.Members.Select(m => Label(m, null, "Type", PrimType.U16, Projectile)).ToArray() }
            : member;

    private static MemberDef EffectMember(MemberDef member) =>
        member is ArrayDef { Name: "Effects", Element: StructDef { Name: "Effect" } effect } array
            ? array with
            {
                Element = effect with
                {
                    Members = effect.Members.Select(m => Label(m, "KNAM", "Type", PrimType.U32, Effects)).ToArray()
                }
            }
            : member;

    private static MemberDef Label(MemberDef member, string? signature, string name, PrimType type, EnumDef values) =>
        member is FieldDef { InlineEnum.Members.Count: 0 } field &&
        field.Signature == signature && field.Name == name && field.Type == type
            ? field with { InlineEnum = values }
            : member;
}
