using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Fallout;

/// <summary>
///     What a Fallout or Fallout 2 critter prototype stores from +32 on, as both games' loaders read it (FALLOUTW.EXE
///     0x4286dc, fallout2.exe 0x42df70): big-endian integers throughout, the last one, a damage type, only in Fallout
///     2's 416-byte records. What the game makes of a statistic or a skill: <see cref="Statistic" />,
///     <see cref="Skill" />.
/// </summary>
internal sealed record FalloutCritterStats
{
    /// <summary>The statistics a prototype holds (<c>STAT.MSG</c> 100 to 134).</summary>
    public const int StatisticCount = 35;

    /// <summary>The skills (<c>SKILL.MSG</c> 100 to 117).</summary>
    public const int SkillCount = 18;

    /// <summary>The first of the seven damage thresholds, by damage type.</summary>
    public const int FirstThreshold = 17;

    /// <summary>The first of the seven damage resistances, by damage type.</summary>
    public const int FirstResistance = 24;

    // A skill's start, what its statistics are multiplied with, and those statistics (-1: only one), in skill order:
    // FALLOUTW.EXE's table at 0x507aa4 and fallout2.exe's at 0x51d118, 44 bytes a skill.
    private static readonly (int Start, int Factor, int First, int Second)[] Fallout1Skills =
    [
        (35, 1, 5, -1), (10, 1, 5, -1), (10, 1, 5, -1), (65, 1, 5, 0), (55, 1, 5, 0), (40, 1, 5, -1),
        (30, 1, 1, 4), (15, 1, 1, 4), (25, 1, 5, -1), (20, 1, 1, 5), (20, 1, 5, -1), (20, 1, 1, 5),
        (25, 2, 4, -1), (20, 1, 4, -1), (25, 2, 3, -1), (20, 2, 3, -1), (20, 3, 6, -1), (5, 1, 2, 4)
    ];

    private static readonly (int Start, int Factor, int First, int Second)[] Fallout2Skills =
    [
        (5, 4, 5, -1), (0, 2, 5, -1), (0, 2, 5, -1), (30, 2, 5, 0), (20, 2, 5, 0), (0, 4, 5, -1),
        (0, 2, 1, 4), (5, 1, 1, 4), (5, 3, 5, -1), (10, 1, 1, 5), (0, 3, 5, -1), (10, 1, 1, 5),
        (0, 4, 4, -1), (0, 3, 4, -1), (0, 5, 3, -1), (0, 4, 3, -1), (0, 5, 6, -1), (0, 2, 2, 4)
    ];

    /// <summary>The art of its talking head, -1 on every critter both games ship.</summary>
    public required int HeadArt { get; init; }

    /// <summary>The number of its packet in <c>DATA\AI.TXT</c> (<see cref="FalloutAiPackets" />).</summary>
    public required int AiPacket { get; init; }

    /// <summary>The team it fights for.</summary>
    public required int Team { get; init; }

    /// <summary>Its critter flags, a word of its own beside the prototype's two.</summary>
    public required uint Flags { get; init; }

    /// <summary>The 35 base statistics.</summary>
    public required IReadOnlyList<int> Base { get; init; }

    /// <summary>What is added to each.</summary>
    public required IReadOnlyList<int> Bonus { get; init; }

    /// <summary>The points put into each of the 18 skills.</summary>
    public required IReadOnlyList<int> SkillPoints { get; init; }

    /// <summary>The body type (<c>PROTO.MSG</c> 400 and up).</summary>
    public required int BodyType { get; init; }

    /// <summary>The experience for killing it.</summary>
    public required int Experience { get; init; }

    /// <summary>The line of the kill list it counts for (<c>PROTO.MSG</c> 450 and up, Fallout 2's 1450).</summary>
    public required int KillType { get; init; }

    /// <summary>The damage type of its blows, or null in a 412-byte record; the game then takes 0.</summary>
    public required int? DamageType { get; init; }

    /// <summary>The statistics of a critter prototype, or null for another family.</summary>
    /// <param name="prototype">The prototype; its length is one of a critter's two.</param>
    /// <returns>The statistics.</returns>
    public static FalloutCritterStats? Read(FalloutProFile prototype)
    {
        ArgumentNullException.ThrowIfNull(prototype);
        if (prototype.Type != FalloutProType.Critter)
        {
            return null;
        }

        var v = FalloutItemStats.Integers(prototype.Payload.Span);
        return new FalloutCritterStats
        {
            HeadArt = v[0],
            AiPacket = v[1],
            Team = v[2],
            Flags = unchecked((uint)v[3]),
            Base = v[4..39],
            Bonus = v[39..74],
            SkillPoints = v[74..92],
            BodyType = v[92],
            Experience = v[93],
            KillType = v[94],
            DamageType = v.Length > 95 ? v[95] : null
        };
    }

    /// <summary>What a statistic adds up to as stored, its bonus included.</summary>
    /// <param name="statistic">The statistic's number, 0 to 34.</param>
    /// <returns>The sum.</returns>
    public int Stored(int statistic)
    {
        return Base[statistic] + Bonus[statistic];
    }

    /// <summary>
    ///     The statistic the game uses (FALLOUTW.EXE 0x49c4c8, fallout2.exe 0x4aef48): the stored sum held within the
    ///     game's limits, so a resistance of 500 counts as 90 or 100. The years played, which the game adds to an age,
    ///     and injuries are no part of a prototype.
    /// </summary>
    /// <param name="game">Fallout 1 or Fallout 2.</param>
    /// <param name="statistic">The statistic's number, 0 to 34.</param>
    /// <returns>The value.</returns>
    public int Statistic(BethesdaGame game, int statistic)
    {
        var (least, most) = Limits(game == BethesdaGame.Fallout2, statistic);
        return Math.Clamp(Stored(statistic), least, most);
    }

    /// <summary>
    ///     The skill level the game finds for a critter that is not the player (FALLOUTW.EXE 0x498388, fallout2.exe
    ///     0x4aa558): the skill's start, its statistics by its factor, and the points. Two statistics are halved in
    ///     Fallout and not in Fallout 2; the most is 200 and 300.
    /// </summary>
    /// <param name="game">Fallout 1 or Fallout 2.</param>
    /// <param name="skill">The skill's number, 0 to 17.</param>
    /// <returns>The level in percent.</returns>
    public int Skill(BethesdaGame game, int skill)
    {
        var second = game == BethesdaGame.Fallout2;
        var row = (second ? Fallout2Skills : Fallout1Skills)[skill];
        var sum = Statistic(game, row.First);
        if (row.Second >= 0)
        {
            sum += Statistic(game, row.Second);
        }

        var share = sum * row.Factor;
        if (row.Second >= 0 && !second)
        {
            share /= 2;
        }

        return Math.Min(row.Start + share + SkillPoints[skill], second ? 300 : 200);
    }

    // FALLOUTW.EXE's limits at 0x507ed4 and fallout2.exe's at 0x51d548, 24 bytes a statistic.
    private static (int Least, int Most) Limits(bool fallout2, int statistic)
    {
        return statistic switch
        {
            < 7 => (1, 10),
            10 => (0, int.MaxValue),
            15 or (>= FirstThreshold and < FirstResistance) or 29 => (0, 100),
            16 => (fallout2 ? -60 : 0, 100),
            >= FirstResistance and <= 30 => (0, 90),
            31 or 32 => (0, fallout2 ? 95 : 100),
            33 => (16, fallout2 ? 101 : 35),
            34 => (0, 1),
            _ when !fallout2 => (0, int.MaxValue),
            8 => (1, 99),
            11 => (0, 500),
            13 => (0, 60),
            14 => (0, 30),
            _ => (0, 999)
        };
    }
}
