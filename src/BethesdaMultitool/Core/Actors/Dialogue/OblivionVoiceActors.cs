using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>
///     The stored Oblivion facts that name a voice file's race/sex folder: each NPC_'s race (RNAM) and sex (ACBS
///     flags bit 0, Female), and each RACE's name (FULL) and voice races (VNAM: the male RACE, then the female RACE;
///     0 keeps the race's own). Read from each record's own stored subrecords: the schema bridge leaves the typed
///     NPC and race lists empty for Oblivion.
/// </summary>
/// <remarks>
///     <para>
///         OUR rule, not read from Oblivion.exe: a voice file stands under the voice race's FULL, lower-cased, then
///         "m" or "f" (sound/voice/oblivion.esm/high elf/f/...). Measured on the Steam Oblivion.esm (SHA-256
///         a26e21ea...) and the paths of Oblivion - Voices1.bsa, Voices2.bsa and DLCShiveringIsles - Voices.bsa
///         (TestOutput/foundation-actors-20261130/oblivion-voice-speaker/evidence/records): of the 13,874 voiced
///         INFOs whose conditions name one mandatory NPC_ speaker, 13,872 have a voice file under that actor's folder;
///         the two others are DASheogorathSpeech lines of DASheogorathVoice (a Dark Elf man by his record, so High
///         Elf voiced, whose files stand under breton/m). Dark Elf and Wood Elf take High Elf voices, Khajiit
///         Argonian, Orc Nord, a Breton woman an Imperial's; a Breton man keeps his own (VNAM male 0).
///     </para>
///     <para>
///         A record without its own stored bytes (a rebased clone, whose origin holds unmapped FormIDs) is left out,
///         as is an NPC_ without exactly one 4-byte RNAM and one 16-byte ACBS: a missing fact never becomes a guess.
///     </para>
/// </remarks>
internal sealed class OblivionVoiceActors
{
    /// <summary>Retains already-read facts; tests and <see cref="Read" /> build it.</summary>
    /// <param name="actors">The NPC_ records whose race and sex were read.</param>
    /// <param name="races">Every RACE read, by FormID.</param>
    internal OblivionVoiceActors(IReadOnlyList<Actor> actors, IReadOnlyDictionary<uint, Race> races)
    {
        ArgumentNullException.ThrowIfNull(actors);
        ArgumentNullException.ThrowIfNull(races);
        Actors = actors;
        Races = races;
    }

    /// <summary>The NPC_ records whose race and sex were read, in stored order.</summary>
    internal IReadOnlyList<Actor> Actors { get; }

    /// <summary>The RACE records read, by FormID.</summary>
    internal IReadOnlyDictionary<uint, Race> Races { get; }

    /// <summary>Reads the NPC_ and RACE facts of an Oblivion record collection; empty for another game.</summary>
    /// <param name="records">The session's records; their stored bytes are re-read, never the decoded trees.</param>
    /// <param name="cancellationToken">Cancels the walk between records.</param>
    internal static OblivionVoiceActors Read(RecordCollection records, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);
        var actors = new Dictionary<uint, Actor>();
        var races = new Dictionary<uint, Race>();
        if (records.Game == BethesdaGame.Oblivion)
        {
            foreach (var record in records.GenericRecords)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (record.RecordType is not ("NPC_" or "RACE") || record.ReadSubrecords() is not { } subrecords)
                {
                    continue;
                }

                if (record.RecordType == "RACE")
                {
                    races[record.FormId] = ReadRace(record, subrecords);
                }
                else if (ReadActor(record, subrecords) is { } actor)
                {
                    actors[record.FormId] = actor;
                }
            }
        }

        return new OblivionVoiceActors(actors.Values.ToArray(), races);
    }

    /// <summary>The race/sex folder name this actor's voice files stand under, or null when a stored fact is missing.</summary>
    /// <param name="actor">An actor of this collection.</param>
    /// <returns>The voice race's FULL as stored (the folder is its lower-case form), or null.</returns>
    internal string? VoiceFolder(Actor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (!Races.TryGetValue(actor.RaceFormId, out var race))
        {
            return null;
        }

        var voice = actor.IsFemale ? race.FemaleVoice : race.MaleVoice;
        var voiceRace = voice is > 0 ? voice.Value : actor.RaceFormId;
        return Races.TryGetValue(voiceRace, out var named) && !string.IsNullOrWhiteSpace(named.Name) ? named.Name : null;
    }

    /// <summary>RNAM and ACBS must each be stored once at their Oblivion widths; FULL is optional.</summary>
    private static Actor? ReadActor(GenericEsmRecord record, IReadOnlyList<RawSubrecord> subrecords)
    {
        uint? race = null;
        uint? flags = null;
        string? name = null;
        var raceCount = 0;
        var baseCount = 0;
        foreach (var subrecord in subrecords)
        {
            switch (subrecord.Signature)
            {
                case "RNAM":
                    raceCount++;
                    race = subrecord.Data.Length == 4 ? ReadUInt32(subrecord.Data, record.IsBigEndian) : null;
                    break;
                case "ACBS":
                    baseCount++;
                    flags = subrecord.Data.Length == 16 ? ReadUInt32(subrecord.Data, record.IsBigEndian) : null;
                    break;
                case "FULL":
                    name = ReadText(subrecord.Data);
                    break;
            }
        }

        return raceCount == 1 && baseCount == 1 && race is > 0 && flags is { } stored
            ? new Actor(record.FormId, record.EditorId, name, race.Value, (stored & 1) != 0)
            : null;
    }

    /// <summary>FULL and an 8-byte VNAM; a VNAM of another width is treated as absent.</summary>
    private static Race ReadRace(GenericEsmRecord record, IReadOnlyList<RawSubrecord> subrecords)
    {
        string? name = null;
        uint? male = null;
        uint? female = null;
        foreach (var subrecord in subrecords)
        {
            switch (subrecord.Signature)
            {
                case "FULL":
                    name = ReadText(subrecord.Data);
                    break;
                case "VNAM" when subrecord.Data.Length == 8:
                    male = ReadUInt32(subrecord.Data, record.IsBigEndian);
                    female = ReadUInt32(subrecord.Data.AsSpan(4), record.IsBigEndian);
                    break;
            }
        }

        return new Race(record.FormId, name, male, female);
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> data, bool bigEndian) =>
        bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(data) : BinaryPrimitives.ReadUInt32LittleEndian(data);

    private static string? ReadText(byte[] data) => data.Length == 0 ? null : EsmStringUtils.ReadNullTermString(data);

    /// <summary>One NPC_: its identity, its FULL as stored, its race and its sex.</summary>
    /// <param name="FormId">The record's FormID as the session stores it.</param>
    /// <param name="EditorId">EDID, for a nameless actor's label.</param>
    /// <param name="Name">FULL as stored, or null.</param>
    /// <param name="RaceFormId">RNAM.</param>
    /// <param name="IsFemale">ACBS flags bit 0.</param>
    internal sealed record Actor(uint FormId, string? EditorId, string? Name, uint RaceFormId, bool IsFemale);

    /// <summary>One RACE: its FULL and the races whose voices its men and women use.</summary>
    /// <param name="FormId">The record's FormID as the session stores it.</param>
    /// <param name="Name">FULL as stored, or null.</param>
    /// <param name="MaleVoice">VNAM's first FormID; 0 or null keeps this race's own voice.</param>
    /// <param name="FemaleVoice">VNAM's second FormID; 0 or null keeps this race's own voice.</param>
    internal sealed record Race(uint FormId, string? Name, uint? MaleVoice, uint? FemaleVoice);
}
