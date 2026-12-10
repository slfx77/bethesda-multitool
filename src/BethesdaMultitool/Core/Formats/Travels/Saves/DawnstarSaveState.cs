using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Travels.Saves;

/// <summary>The Dawnstar-specific character fields, including the packed byte exactly as the game loads it.</summary>
internal sealed record DawnstarSaveProgress(
    byte EligibleAttributes,
    int Gold,
    short RumorStage,
    short SanctuaryArmorBonus,
    bool BlizzardRune,
    bool GuardianRune,
    bool CampWard,
    byte TraitorState,
    ImmutableArray<byte> ClueFlags)
{
    public int TraitorIndex => (TraitorState >> 2) & 3;
    public int TraitorAnswerCount => TraitorState & 3;
    public bool AmbushesOver => (TraitorState & 16) != 0;
    public bool GehenothRoaming => (TraitorState & 32) != 0;
}

/// <summary>Dawnstar's record 111, including the counters and the nine town residents.</summary>
internal sealed record DawnstarSaveTown(
    short ItemSerialCounter,
    short MonsterSerialCounter,
    ImmutableArray<bool> FirstGreetingPending,
    ImmutableArray<DawnstarSaveChampion> Champions,
    bool DeathResponsePending)
{
    private const int PersonCount = 9;
    public const int FirstChampion = 5;
    public const int ChampionCount = PersonCount - FirstChampion;

    public static DawnstarSaveTown Read(ref TravelsDataReader reader)
    {
        var itemSerial = reader.ReadInt16();
        var monsterSerial = reader.ReadInt16();
        var greetings = ImmutableArray.CreateBuilder<bool>(PersonCount);
        for (var person = 0; person < PersonCount; person++)
        {
            greetings.Add(reader.ReadUInt8() != 0);
        }

        var attempts = TravelsSaveCharacter.ReadShorts(ref reader, ChampionCount);
        var points = TravelsSaveCharacter.ReadShorts(ref reader, ChampionCount);
        var befriended = reader.ReadBytes(ChampionCount);
        var threatened = reader.ReadBytes(ChampionCount);
        var champions = ImmutableArray.CreateBuilder<DawnstarSaveChampion>(ChampionCount);
        for (var index = 0; index < ChampionCount; index++)
        {
            champions.Add(new(attempts[index], points[index], befriended[index] != 0, threatened[index]));
        }

        return new(itemSerial, monsterSerial, greetings.MoveToImmutable(), champions.MoveToImmutable(),
            reader.ReadUInt8() != 0);
    }
}

internal readonly record struct DawnstarSaveChampion(short Attempts, short Points, bool BefriendUsed, byte ThreatenResult);
