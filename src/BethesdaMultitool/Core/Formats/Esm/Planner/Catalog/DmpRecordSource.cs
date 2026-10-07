using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Esm.Planner.Catalog;

/// <summary>
///     DMP-side input to <see cref="RecordCatalog" />. Walks the typed <see cref="RecordCollection" />
///     lists and yields <see cref="CatalogEntry" /> values keyed by signature.
/// </summary>
/// <remarks>
///     This table is intentionally broader than current production output coverage: a type
///     can be enumerable before it has both a registered planned encoder and a current
///     <c>PluginConversionPipeline.EnumerateModelsByType</c> dispatch row. Routing-consistency
///     tests guard the required agreement; the tier labels below are migration history only.
/// </remarks>
public sealed class DmpRecordSource
{
    /// <summary>
    ///     Per-record-type rows. Each yields <c>(FormId, Model)</c> pairs in the same
    ///     order as the current pipeline dispatch. Catalog insertion order, and therefore
    ///     deterministic allocation order, depends on this sequence. A row is typed by the
    ///     model type of the list it reads, so the catalog merges two captures of one record
    ///     through the record union of that type (see <see cref="RowFor" />).
    /// </summary>
    private static readonly Dictionary<string, IDmpRecordRow>
        Rows = new(StringComparer.Ordinal)
        {
            // Historical migration group: Tier 1 trivial static-data encoders.
            ["GMST"] = Row(static c => c.GameSettings, static r => r.FormId),
            ["GLOB"] = Row(static c => c.Globals, static r => r.FormId),
            ["WEAP"] = Row(static c => c.Weapons, static r => r.FormId),
            ["ARMO"] = Row(static c => c.Armor, static r => r.FormId),
            ["AMMO"] = Row(static c => c.Ammo, static r => r.FormId),
            ["ALCH"] = Row(static c => c.Consumables, static r => r.FormId),
            ["BOOK"] = Row(static c => c.Books, static r => r.FormId),
            ["STAT"] = Row(static c => c.Statics, static r => r.FormId),
            // Historical migration group: Tier 2 simple FormID-ref encoders (FormIDs emitted verbatim or via WEAP's
            // transitional validFormIds/remapTable pass-through).
            ["DOOR"] = Row(static c => c.Doors, static r => r.FormId),
            ["MISC"] = Row(static c => c.MiscItems, static r => r.FormId),
            ["KEYM"] = Row(static c => c.Keys, static r => r.FormId),
            ["NOTE"] = Row(static c => c.Notes, static r => r.FormId),
            ["RCPE"] = Row(static c => c.Recipes, static r => r.FormId),
            ["COBJ"] = Row(static c => c.ConstructibleObjects, static r => r.FormId),
            ["ARMA"] = Row(static c => c.ArmorAddons, static r => r.FormId),
            ["IMOD"] = Row(static c => c.WeaponMods, static r => r.FormId),
            ["ENCH"] = Row(static c => c.Enchantments, static r => r.FormId),
            ["SPEL"] = Row(static c => c.Spells, static r => r.FormId),
            ["EXPL"] = Row(static c => c.Explosions, static r => r.FormId),
            ["MGEF"] = Row(static c => c.BaseEffects, static r => r.FormId),
            ["PROJ"] = Row(static c => c.Projectiles, static r => r.FormId),
            // Historical migration group: Tier 2 character/misc/world/AI expansion.
            ["SOUN"] = Row(static c => c.Sounds, static r => r.FormId),
            ["FACT"] = Row(static c => c.Factions, static r => r.FormId),
            ["HAIR"] = Row(static c => c.Hair, static r => r.FormId),
            ["EYES"] = Row(static c => c.Eyes, static r => r.FormId),
            ["HDPT"] = Row(static c => c.HeadParts, static r => r.FormId),
            ["BPTD"] = Row(static c => c.BodyPartData, static r => r.FormId),
            ["AVIF"] = Row(static c => c.ActorValueInfos, static r => r.FormId),
            ["CLAS"] = Row(static c => c.Classes, static r => r.FormId),
            ["RACE"] = Row(static c => c.Races, static r => r.FormId),
            ["REPU"] = Row(static c => c.Reputations, static r => r.FormId),
            ["VTYP"] = Row(static c => c.VoiceTypes, static r => r.FormId),
            ["CHAL"] = Row(static c => c.Challenges, static r => r.FormId),
            ["INGR"] = Row(static c => c.Ingredients, static r => r.FormId),
            ["IPCT"] = Row(static c => c.ImpactData, static r => r.FormId),
            ["LTEX"] = Row(static c => c.LandTextures, static r => r.FormId),
            ["MICN"] = Row(static c => c.MenuIcons, static r => r.FormId),
            ["MUSC"] = Row(static c => c.MusicTypes, static r => r.FormId),
            ["RCCT"] = Row(static c => c.RecipeCategories, static r => r.FormId),
            ["TXST"] = Row(static c => c.TextureSets, static r => r.FormId),
            ["ACTI"] = Row(static c => c.Activators, static r => r.FormId),
            ["DEBR"] = Row(static c => c.Debris, static r => r.FormId),
            ["CSTY"] = Row(static c => c.CombatStyles, static r => r.FormId),
            ["IMAD"] = Row(static c => c.ImageSpaceModifiers, static r => r.FormId),
            // Historical migration group: Tier 3 complex-ref encoders.
            ["SCPT"] = Row(static c => c.Scripts, static r => r.FormId),
            ["PERK"] = Row(static c => c.Perks, static r => r.FormId),
            ["CONT"] = Row(static c => c.Containers, static r => r.FormId),
            ["IDLE"] = Row(static c => c.IdleAnimations, static r => r.FormId),
            ["TERM"] = Row(static c => c.Terminals, static r => r.FormId),
            // LeveledList: one model serves LVLI/LVLN/LVLC — partition by ListType so each
            // signature's GRUP gets only its own records (matches EnumerateModelsByType).
            ["LVLI"] = Row(
                static c => c.LeveledLists.Where(static r => r.ListType == "LVLI"),
                static r => r.FormId),
            ["LVLN"] = Row(
                static c => c.LeveledLists.Where(static r => r.ListType == "LVLN"),
                static r => r.FormId),
            ["LVLC"] = Row(
                static c => c.LeveledLists.Where(static r => r.ListType == "LVLC"),
                static r => r.FormId),
            ["NPC_"] = Row(static c => c.Npcs, static r => r.FormId),
            ["CREA"] = Row(static c => c.Creatures, static r => r.FormId),
            ["QUST"] = Row(static c => c.Quests, static r => r.FormId),
            ["INFO"] = Row(static c => c.Dialogues, static r => r.FormId),
            // Historical migration group: Tier 4 cross-record coordination.
            ["PACK"] = Row(static c => c.Packages, static r => r.FormId),
            ["CPTH"] = Row(static c => c.CameraPaths, static r => r.FormId),
            ["DIAL"] = Row(static c => c.DialogTopics, static r => r.FormId),
            ["MESG"] = Row(static c => c.Messages, static r => r.FormId),
            // Historical migration group: Tier 5a top-level world/misc encoders. The cell-children
            // record types (REFR/ACHR/ACRE/LAND/NAVM/PGRE) ship in Tier 5b along with
            // the cell-pipeline integration that nests them under CELL Children GRUPs.
            ["WRLD"] = Row(static c => c.Worldspaces, static r => r.FormId),
            ["LIGH"] = Row(static c => c.Lights, static r => r.FormId),
            ["FURN"] = Row(static c => c.Furniture, static r => r.FormId),
            ["WATR"] = Row(static c => c.Water, static r => r.FormId),
            ["WTHR"] = Row(static c => c.Weather, static r => r.FormId),
            ["LGTM"] = Row(static c => c.LightingTemplates, static r => r.FormId),
            ["ECZN"] = Row(static c => c.EncounterZones, static r => r.FormId),
            ["LSCT"] = Row(static c => c.LoadScreenTypes, static r => r.FormId),
            ["REGN"] = Row(static c => c.Regions, static r => r.FormId),
            ["SCOL"] = Row(static c => c.StaticCollections, static r => r.FormId),
            // Historical migration group: Tier 5a cleanup.
            ["ALOC"] = Row(static c => c.AudioLocationControllers, static r => r.FormId),
            ["CCRD"] = Row(static c => c.CaravanCards, static r => r.FormId),
            ["CMNY"] = Row(static c => c.CaravanMoney, static r => r.FormId),
            ["CDCK"] = Row(static c => c.CaravanDecks, static r => r.FormId),
            ["FLST"] = Row(static c => c.FormLists, static r => r.FormId),
            ["PWAT"] = Row(static c => c.PlaceableWaters, static r => r.FormId),
            ["TREE"] = Row(static c => c.Trees, static r => r.FormId),
            // Historical migration group: Tier 5d final ordinary top-level types.
            ["CLMT"] = Row(static c => c.Climate, static r => r.FormId),
            ["GRAS"] = Row(static c => c.Grasses, static r => r.FormId),
            ["IMGS"] = Row(static c => c.ImageSpaces, static r => r.FormId),
            ["RADS"] = Row(static c => c.RadiationStages, static r => r.FormId),
            ["DEHY"] = Row(static c => c.DehydrationStages, static r => r.FormId),
            ["HUNG"] = Row(static c => c.HungerStages, static r => r.FormId),
            ["SLPD"] = Row(static c => c.SleepDeprivationStages, static r => r.FormId),
            // Historical migration group: Tier 5c generic-record types. These share one
            // untyped RecordCollection list and are partitioned by GenericEsmRecord.RecordType,
            // matching PluginConversionPipeline's FLOR/MSTT/ANIO/TACT/ASPC/ADDN filters.
            // Without a row, the DMP contributes no catalog candidate and no plugin GRUP bytes.
            ["FLOR"] = Row(static c => GenericsOfType(c, "FLOR"), static r => r.FormId),
            ["MSTT"] = Row(static c => GenericsOfType(c, "MSTT"), static r => r.FormId),
            ["ANIO"] = Row(static c => GenericsOfType(c, "ANIO"), static r => r.FormId),
            ["TACT"] = Row(static c => GenericsOfType(c, "TACT"), static r => r.FormId),
            ["ASPC"] = Row(static c => GenericsOfType(c, "ASPC"), static r => r.FormId),
            ["ADDN"] = Row(static c => GenericsOfType(c, "ADDN"), static r => r.FormId),
            // Generic-record types wired 2026-08-26 (adversarial recovery audit M1). All five are
            // read out of every dump by RecordParser's generic sweep and were dropped at the writer
            // boundary until they gained an encoder, this row, and a pipeline yield.
            ["LSCR"] = Row(static c => GenericsOfType(c, "LSCR"), static r => r.FormId),
            ["CHIP"] = Row(static c => GenericsOfType(c, "CHIP"), static r => r.FormId),
            ["IDLM"] = Row(static c => GenericsOfType(c, "IDLM"), static r => r.FormId),
            ["CAMS"] = Row(static c => GenericsOfType(c, "CAMS"), static r => r.FormId),
            ["MSET"] = Row(static c => GenericsOfType(c, "MSET"), static r => r.FormId),
            // Round 3 of the same audit. EFSH/RGDL/CSNO became emittable once ReadEmbeddedStruct
            // handed back raw bytes for >8 B structs: all three carry their payload in a single
            // block whose runtime size matches the file schema exactly, so the existing BE→LE
            // registry converts it. CSNO's model/texture arrays became readable with the
            // 2026-08-31 layout regeneration and now emit too — see CsnoEncoder.
            ["EFSH"] = Row(static c => GenericsOfType(c, "EFSH"), static r => r.FormId),
            ["RGDL"] = Row(static c => GenericsOfType(c, "RGDL"), static r => r.FormId),
            ["CSNO"] = Row(static c => GenericsOfType(c, "CSNO"), static r => r.FormId),
            // Reachable only after pdb_layouts.json gained LF_ARRAY resolution: both types' whole
            // payload is an inline pointer array that used to export as size:0 / kind:"unknown".
            ["IPDS"] = Row(static c => GenericsOfType(c, "IPDS"), static r => r.FormId),
            ["DOBJ"] = Row(static c => GenericsOfType(c, "DOBJ"), static r => r.FormId)
        };

    private readonly RecordCollection _collection;

    public DmpRecordSource(RecordCollection collection)
    {
        _collection = collection ?? throw new ArgumentNullException(nameof(collection));
    }

    /// <summary>
    ///     Yields the generic records of one signature out of the shared
    ///     <see cref="RecordCollection.GenericRecords" /> list, in list order.
    /// </summary>
    private static IEnumerable<GenericEsmRecord> GenericsOfType(
        RecordCollection collection, string recordType)
    {
        return collection.GenericRecords
            .Where(r => string.Equals(r.RecordType, recordType, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Builds one row. <typeparamref name="T" /> is inferred from <paramref name="list" />, so each
    ///     row is typed by the model type of the list it reads.
    /// </summary>
    /// <typeparam name="T">The model type of the row's list.</typeparam>
    /// <param name="list">Reads the row's models, already partitioned to the row's signature.</param>
    /// <param name="formId">Reads a model's FormID.</param>
    /// <returns>The row.</returns>
    private static DmpRecordRow<T> Row<[DynamicallyAccessedMembers(RecordModelUnion.ModelMembers)] T>(
        Func<RecordCollection, IEnumerable<T>> list,
        Func<T, uint> formId)
        where T : class, IReflectedEsmModel
    {
        return new DmpRecordRow<T>(list, formId);
    }

    /// <summary>
    ///     Yield one entry per DMP record whose type appears in <paramref name="enabledTypes" />.
    ///     The combine step in <see cref="RecordCatalog" /> matches these against the master
    ///     side by FormID — entries paired with master become
    ///     <see cref="SourceKind.DmpOverride" />, the rest <see cref="SourceKind.DmpNew" />.
    /// </summary>
    public IEnumerable<(string Type, uint FormId, object Model)> Enumerate(IReadOnlySet<string> enabledTypes)
    {
        if (enabledTypes.Count == 0)
        {
            yield break;
        }

        foreach (var type in enabledTypes)
        {
            if (!Rows.TryGetValue(type, out var row))
            {
                continue; // No mapping yet for this type — caller must ensure the planner has an encoder before enabling.
            }

            foreach (var (formId, model) in row.Enumerate(_collection))
            {
                yield return (type, formId, model);
            }
        }
    }

    /// <summary>
    ///     Enumerates every typed model known to the catalog. Alias validation uses this
    ///     broader view regardless of the requested planner-coverage subset.
    /// </summary>
    internal IEnumerable<(string Type, uint FormId, object Model)> EnumerateAll()
    {
        foreach (var (type, row) in Rows)
        {
            foreach (var (formId, model) in row.Enumerate(_collection))
            {
                yield return (type, formId, model);
            }
        }
    }

    /// <summary>
    ///     True when <see cref="DmpRecordSource" /> knows how to enumerate the given record
    ///     type. Routing-consistency tests use this contract; an enabled unmapped type simply
    ///     contributes no DMP catalog candidates.
    /// </summary>
    public static bool SupportsType(string recordType)
    {
        return Rows.ContainsKey(recordType);
    }

    /// <summary>
    ///     The row of <paramref name="recordType" />: it enumerates that signature's models and runs
    ///     the record union over its own model type. <see cref="RecordCatalog" /> merges two captures
    ///     of one record through it.
    /// </summary>
    /// <param name="recordType">A signature this source enumerates (see <see cref="SupportsType" />).</param>
    /// <returns>The row of <paramref name="recordType" />.</returns>
    /// <exception cref="ArgumentException">No row enumerates <paramref name="recordType" />.</exception>
    internal static IDmpRecordRow RowFor(string recordType)
    {
        ArgumentNullException.ThrowIfNull(recordType);
        return Rows.TryGetValue(recordType, out var row)
            ? row
            : throw new ArgumentException($"DmpRecordSource has no row for record type '{recordType}'.",
                nameof(recordType));
    }
}
