using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Which synthesized record types of a classic game take their FormID from the record's POSITION (an archive's
///     listing, a file name order) rather than from an identity the game keeps (its own number, a name, a key). Two
///     builds whose archives differ by one entry then pair those records by position: every later id moves, and a
///     comparison reads them as changed. Each record source declares its own set beside its domains
///     (<see cref="DaggerfallRecordSource.PositionNumberedTypes" />,
///     <see cref="BattlespireRecordSource.PositionNumberedTypes" />,
///     <see cref="BosRecordSource.PositionNumberedTypes" />);
///     every other classic source keys every type by an identity, so its set is empty. The set is chosen by GAME,
///     never by a signature alone (a plugin may hold any four letters).
/// </summary>
internal static class ClassicPositionalIds
{
    private static readonly IReadOnlySet<string> None = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>The position-numbered types of <paramref name="game" />'s record source, or an empty set.</summary>
    /// <param name="game">The game a record set was loaded as.</param>
    /// <returns>The declared set.</returns>
    public static IReadOnlySet<string> For(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Daggerfall => DaggerfallRecordSource.PositionNumberedTypes,
            BethesdaGame.Battlespire => BattlespireRecordSource.PositionNumberedTypes,
            BethesdaGame.FalloutBrotherhoodOfSteel => BosRecordSource.PositionNumberedTypes,
            _ => None
        };
    }

    /// <summary>
    ///     The position-numbered types among <paramref name="recordTypes" /> for <paramref name="game" />, each once,
    ///     in ordinal order; empty when there is none.
    /// </summary>
    /// <param name="game">The game the records were loaded as.</param>
    /// <param name="recordTypes">The signatures of the records at hand.</param>
    /// <returns>The types found.</returns>
    public static IReadOnlyList<string> TypesAmong(BethesdaGame game, IEnumerable<string> recordTypes)
    {
        ArgumentNullException.ThrowIfNull(recordTypes);
        var positional = For(game);
        if (positional.Count == 0)
        {
            return [];
        }

        return recordTypes
            .Where(positional.Contains)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
    }
}
