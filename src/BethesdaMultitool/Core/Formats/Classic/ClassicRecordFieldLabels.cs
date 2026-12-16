using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>Named codes in Redguard and Van Buren's otherwise generic record fields lists.</summary>
internal static class ClassicRecordFieldLabels
{
    internal static RecordDetailEntry? Describe(BethesdaGame game, string signature, string field, object? value)
    {
        if (game == BethesdaGame.Redguard && field == RedguardMapRecordSource.ScriptField && value is string listing)
        {
            return new RecordDetailEntry
            {
                Kind = RecordDetailEntryKind.CodeBlock,
                Label = ClassicRecordWords.Get(ClassicRecordWords.Listing),
                Value = listing
            };
        }

        if (game == BethesdaGame.Redguard && signature == RedguardMapRecordSource.ObjectRecordType &&
            field == "PlacementType" && value is ushort placement)
        {
            var label = ClassicRecordWords.Get("Records_Redguard_FirstPlacementType");
            var code = placement.ToString(CultureInfo.InvariantCulture);
            // MPOB +4 is a whole u16. Only 257 is corroborated as an object with the additional 0x0100 bit.
            var key = placement switch
            {
                1 => "Records_Redguard_Object",
                2 => "Records_Redguard_PointMarker",
                3 => "Records_Redguard_ParticleEmitter",
                4 => "Records_Redguard_Light",
                6 => "Records_Redguard_WorldEntryMarker",
                257 => "Records_Redguard_ObjectUnresolvedFlag",
                _ => null
            };
            return key is null ? RecordDetailHelpers.Scalar(label, code)
                : RecordDetailHelpers.CodedScalar(label, code, ClassicRecordWords.Get(key));
        }

        if (game != BethesdaGame.VanBuren || field != "ResourceType" || value is not uint type)
        {
            return null;
        }

        // The index's type and the producing EEN2 archive agree on all 285 original templates; the scripts' type
        // is the one F3.exe loads them by (300 NAME.dlg, 1200 NAME.amx), 119 of 119.
        var family = (signature, type) switch
        {
            ("VAMO", 3500) => "Records_VanBuren_AmmunitionTemplate",
            ("VARM", 2500) => "Records_VanBuren_ArmorTemplate",
            ("VCON", 3600) => "Records_VanBuren_ContainerTemplate",
            ("VCRT", 1400) => "Records_VanBuren_CritterTemplate",
            ("VDOR", 2600) => "Records_VanBuren_DoorTemplate",
            ("VITM", 1800) => "Records_VanBuren_ItemTemplate",
            ("VUSE", 2700) => "Records_VanBuren_UseTemplate",
            ("VWEA", 2400) => "Records_VanBuren_WeaponTemplate",
            ("VSCR", 300) => "Records_VanBuren_DialogueScript",
            ("VSCR", 1200) => "Records_VanBuren_EntityScript",
            _ => null
        };
        return family is null ? null : RecordDetailHelpers.CodedScalar(ClassicRecordViewBuilder.SpacedWords(field),
            ClassicRecordViewBuilder.Hex(type), ClassicRecordWords.Get(family));
    }
}
