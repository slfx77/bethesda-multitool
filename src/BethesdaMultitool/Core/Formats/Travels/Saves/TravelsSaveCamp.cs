using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Travels.Saves;

/// <summary>
///     Stormhold's record 111 (57 bytes): the two serial counters and the camp's people. Person 0 to 6 is the camp
///     person order of the game's code; values whose meaning is Open are kept by record offset.
/// </summary>
/// <param name="ItemSerialCounter">The next item serial.</param>
/// <param name="MonsterSerialCounter">The next monster serial.</param>
/// <param name="Present">Whether each of the seven camp people is in the camp.</param>
/// <param name="ShownNumbers">The number shown in the text of people 0 to 3.</param>
/// <param name="WardenVisits">The Warden's visit count.</param>
/// <param name="WardenInCamp">Whether the Warden is in the camp.</param>
/// <param name="Person4Number">The number in person 4's text.</param>
/// <param name="Person5Number">The number in person 5's text (a service cost).</param>
/// <param name="Person5Notice">Person 5's notice flag.</param>
/// <param name="Open">The per-person values whose meaning is Open, by record offset.</param>
internal sealed record TravelsSaveCamp(
    short ItemSerialCounter,
    short MonsterSerialCounter,
    ImmutableArray<bool> Present,
    ImmutableArray<short> ShownNumbers,
    sbyte WardenVisits,
    bool WardenInCamp,
    short Person4Number,
    short Person5Number,
    bool Person5Notice,
    ImmutableArray<TravelsSaveOpenValue> Open)
{
    /// <summary>The record's length as Stormhold writes it.</summary>
    public const int StormholdLength = 57;

    /// <summary>People in the camp.</summary>
    public const int CampPeople = 7;

    /// <summary>People with a full per-person row (0 to 3).</summary>
    public const int RowPeople = 4;

    /// <summary>The camp row of the Warden, who stands in the camp only while he visits.</summary>
    public const int WardenRow = 6;

    /// <summary>The Warden's name as the camp's code gives it (rows 0 to 5 are named by the object rules).</summary>
    public const string WardenName = "Varus";

    /// <summary>Reads Stormhold's record 111.</summary>
    /// <exception cref="InvalidDataException">The record ends before its last field.</exception>
    public static TravelsSaveCamp ReadStormhold(ref TravelsDataReader reader, int record)
    {
        var open = ImmutableArray.CreateBuilder<TravelsSaveOpenValue>();
        var itemSerial = reader.ReadInt16();
        var monsterSerial = reader.ReadInt16();
        var present = ImmutableArray.CreateBuilder<bool>(CampPeople);
        for (var person = 0; person < CampPeople; person++)
        {
            present.Add(reader.ReadUInt8() != 0);
        }

        for (var person = 0; person < CampPeople; person++)
        {
            open.Add(new TravelsSaveOpenValue(record, reader.Position, reader.ReadInt8()));
        }

        for (var person = 0; person < RowPeople; person++)
        {
            open.Add(new TravelsSaveOpenValue(record, reader.Position, reader.ReadInt16()));
        }

        var shown = ImmutableArray.CreateBuilder<short>(RowPeople);
        for (var person = 0; person < RowPeople; person++)
        {
            shown.Add(reader.ReadInt16());
        }

        for (var person = 0; person < RowPeople; person++)
        {
            open.Add(new TravelsSaveOpenValue(record, reader.Position, reader.ReadInt16()));
        }

        for (var person = 0; person < 2 * RowPeople; person++)
        {
            open.Add(new TravelsSaveOpenValue(record, reader.Position, reader.ReadInt8()));
        }

        var visits = reader.ReadInt8();
        var inCamp = reader.ReadUInt8() != 0;
        var person4 = reader.ReadInt16();
        var person5 = reader.ReadInt16();
        var notice = reader.ReadUInt8() != 0;
        return new TravelsSaveCamp(itemSerial, monsterSerial, present.MoveToImmutable(), shown.MoveToImmutable(),
            visits, inCamp, person4, person5, notice, open.ToImmutable());
    }
}
