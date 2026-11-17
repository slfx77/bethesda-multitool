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
///         A skin candidate (read, A R5.1, R5.2) is a BODY, not deleted, with BYDT part type 0 (skin), whose id does
///         NOT contain ".1st" (an ordinal, case-sensitive substring test), whose FNAM names the race ignoring case,
///         keyed by (BYDT female flag, BYDT part); only the vampire byte 0 is asked (A R5.3, with the clamp of
///         R5.2: a non-zero vampire byte is never a candidate). The "playable" flag is not tested (A R5.7). A later
///         object overwrites; which object is later is ours (the highest FormID, the last loaded, as
///         <see cref="Tes3IdIndex" /> picks; A R5.6 not reached; one candidate per key on Morrowind.esm). Ours too,
///         kept from MW-ACTORS-PLAN (A open 4; none on retail): a definition its id's later definition replaces is
///         not a candidate, nor a BODY with an empty id or MODL. Read for the Steam executable only.
///     </para>
/// </summary>
internal sealed class MorrowindRaceSkinIndex
{
    private const string BodyType = "BODY";
    private const string FirstPersonId = ".1st";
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
                record.EditorId.Contains(FirstPersonId, StringComparison.Ordinal) ||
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
