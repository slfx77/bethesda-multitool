using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>One race skin BODY: its id as stored and its model as stored.</summary>
/// <param name="BodyPartId">The BODY's NAME id.</param>
/// <param name="Model">The BODY's MODL.</param>
internal readonly record struct MorrowindRaceSkin(string BodyPartId, string Model);

/// <summary>
///     The per-collection lookups <see cref="MorrowindActorComposer" /> needs, built once per
///     <see cref="RecordCollection" /> instance and cached with it (as <see cref="Tes3IdIndex.For" /> is): the race
///     skin BODY of each (race, sex, part), and every TES3 record by FormID.
///     <para>
///         A skin candidate is a BODY with BYDT part type 0 (skin), not the vampire variant, whose id does not end
///         ".1st" (the first-person hands), whose FNAM names the race and whose female flag gives the sex; deleted
///         definitions and definitions their id's later definition replaces are left out. Of several candidates for
///         one key the highest FormID (the last loaded) wins, as <see cref="Tes3IdIndex" /> picks. Measured to give
///         exactly one candidate per key on Morrowind.esm (the design's census_mw.json skinPartsByRaceSexPart); the
///         selection rule itself is ours until Morrowind.exe is read (read R5).
///     </para>
/// </summary>
internal sealed class MorrowindRaceSkinIndex
{
    private const string BodyType = "BODY";
    private const string FirstPersonSuffix = ".1st";
    private const int SkinPartType = 0;

    private static readonly ConditionalWeakTable<RecordCollection, MorrowindRaceSkinIndex> Cache = new();

    private readonly Dictionary<string, Dictionary<(bool Female, int Part), (uint FormId, MorrowindRaceSkin Skin)>>
        _skins = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<uint, GenericEsmRecord> _records = [];

    private MorrowindRaceSkinIndex(RecordCollection records)
    {
        var ids = Tes3IdIndex.For(records);
        foreach (var record in records.GenericRecords)
        {
            if (record.Tes3 is null)
            {
                continue;
            }

            _records.TryAdd(record.FormId, record);
            if (record.RecordType != BodyType || record.Tes3 is not { Deleted: false, BodyPart: { } body } ||
                body.PartType != SkinPartType || body.Vampire || body.Part is not { } part ||
                string.IsNullOrEmpty(body.SkinRace) || string.IsNullOrEmpty(body.Model) ||
                string.IsNullOrEmpty(record.EditorId) ||
                record.EditorId.EndsWith(FirstPersonSuffix, StringComparison.OrdinalIgnoreCase) ||
                ids.Resolve(record.EditorId, Tes3ReferenceFields.BodyParts).FormId != record.FormId)
            {
                continue;
            }

            if (!_skins.TryGetValue(body.SkinRace, out var byKey))
            {
                byKey = [];
                _skins.Add(body.SkinRace, byKey);
            }

            var key = (body.IsFemale, part);
            if (!byKey.TryGetValue(key, out var held) || record.FormId > held.FormId)
            {
                byKey[key] = (record.FormId, new MorrowindRaceSkin(record.EditorId, body.Model));
            }
        }
    }

    /// <summary>The index of <paramref name="records" />, built on first use and kept with the instance.</summary>
    internal static MorrowindRaceSkinIndex For(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        return Cache.GetValue(records, static r => new MorrowindRaceSkinIndex(r));
    }

    /// <summary>The skin BODY of <paramref name="race" /> (compared ordinal-ignore-case) for a sex and part.</summary>
    internal MorrowindRaceSkin? Find(string race, bool female, int part)
    {
        return _skins.TryGetValue(race, out var byKey) && byKey.TryGetValue((female, part), out var held)
            ? held.Skin
            : null;
    }

    /// <summary>The TES3 record of <paramref name="formId" /> (the first in collection order), or null.</summary>
    internal GenericEsmRecord? Record(uint formId)
    {
        return _records.GetValueOrDefault(formId);
    }
}
