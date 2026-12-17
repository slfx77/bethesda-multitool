using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

/// <summary>
///     Registry of per-record-type <see cref="IRecordProfile" />s. The unified display surfaces (GUI
///     <c>EsmBrowserTreeBuilder.BuildProperties</c>, CLI <c>ProfileShowRenderer</c>) look a record's type up
///     here; a hit means the curated, profile-driven model is used instead of the generic flat field tree.
///     Grows one entry at a time alongside <c>SchemaTreeEnricher.ProfiledTypes</c> (the enricher decides
///     which typed-primary records get a tree; this decides which get curated display) as the rollout
///     proceeds. Today: NPC_, ARMO, WEAP, CREA, QUST, PACK and DIAL. The QUST, WEAP, ARMO and NPC_ profiles take
///     a Fallout 4 and Fallout 76 branch of their own (FO4-PROFILES, <see cref="Fallout4ProfileFields" />), and so do
///     PACK and DIAL (VIEWS-FO4-REST, <see cref="Fallout4PackageTopicFields" />); neither game has a CREA record.
///     Skyrim's WEAP and ARMO (<see cref="SkyrimItemProfileFields" />) and PACK and DIAL
///     (<see cref="SkyrimTopicPackageFields" />) take Skyrim branches (SK-VIEWS-2), as its QUST does.
/// </summary>
internal static class RecordProfiles
{
    private static readonly Dictionary<string, IRecordProfile> ByType =
        new IRecordProfile[]
            {
                new NpcProfile(), new ArmorProfile(), new WeaponProfile(), new CreatureProfile(),
                new QuestProfile(), new PackageProfile(), new DialogTopicProfile()
            }
            .ToDictionary(p => p.RecordType, p => p, StringComparer.Ordinal);

    /// <summary>The profile for <paramref name="recordType" />, or null when none is registered.</summary>
    public static IRecordProfile? Get(string recordType)
    {
        return ByType.GetValueOrDefault(recordType);
    }

    /// <summary>
    ///     The profile for a record of <paramref name="recordType" /> in <paramref name="game" />, or null. A Starfield
    ///     record reaches DIAL's alone (SF-SCHEMA SA-2): no profile reads Starfield's own layout, so its NPC_ and PACK,
    ///     decoded since SF-VMAD-WALK, show their decoded fields rather than another game's reading of them.
    /// </summary>
    public static IRecordProfile? Get(string recordType, BethesdaGame game)
    {
        return game == BethesdaGame.Starfield && recordType != "DIAL" ? null : Get(recordType);
    }

    /// <summary>Whether a profile exists for the record type.</summary>
    public static bool Has(string recordType)
    {
        return ByType.ContainsKey(recordType);
    }
}
