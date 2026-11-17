using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>One value on an actor, under the name its record field gives it.</summary>
/// <param name="Name">The column's name, or a neutral label such as <c>Key 12</c> or <c>Column12</c>.</param>
/// <param name="Value">The value as text, formatted invariantly.</param>
/// <param name="IsNamed">False when no code of the game reads the value; a view says so.</param>
internal readonly record struct ClassicActorStat(string Name, string Value, bool IsNamed);

/// <summary>One actor from a pre-plugin-era game.</summary>
/// <param name="FormId">The synthesized FormID, so a row can be joined back to its record.</param>
/// <param name="Name">Display name.</param>
/// <param name="EditorId">The synthesized editor id.</param>
/// <param name="Kind">What the source called it — <c>Monster</c>, <c>Speaker</c>.</param>
/// <param name="Stats">Named and unnamed columns, in source order.</param>
internal sealed record ClassicActor(
    uint FormId,
    string Name,
    string EditorId,
    string Kind,
    IReadOnlyList<ClassicActorStat> Stats)
{
    /// <summary>The picture a view may draw for the actor, or null when the source links no art to it.</summary>
    public ClassicActorPicture? Picture { get; init; }
}

/// <summary>The art of a classic actor that a view draws from the install it was read from.</summary>
/// <param name="Game">The game whose drawing applies: <c>OblivionMobile</c> (<see cref="OblivionMobileActorListBuilder" />).</param>
/// <param name="Atlas">The sprite set, as the record names it.</param>
internal sealed record ClassicActorPicture(string Game, string Atlas);

/// <summary>A game's actors, ready for a list view.</summary>
/// <param name="GameName">Label for the list.</param>
/// <param name="Actors">The actors, in source order.</param>
internal sealed record ClassicActorList(string GameName, IReadOnlyList<ClassicActor> Actors);

/// <summary>
///     Projects the actor-shaped records the Travels synthesizers already produce into a
///     game-neutral list.
///     <para>
///         The Actors tab is bound to raw ESM bytes plus a meshes archive and has no abstraction
///         seam, so a classic game cannot reuse it. Rather than fake an ESM actor — which would mean
///         inventing a race, class, faction and FaceGen head none of these games have — this is a
///         small dedicated model a list view can bind to directly. That is the plan's own
///         conclusion, and it is the same reasoning that kept classic games off the worldspace
///         pipeline.
///     </para>
///     <para>
///         <b>The stats are every column of <see cref="TravelsColumnNames.Monsters" /> in file order</b>, under the
///         record's field names, which the record synthesizer takes from the same table. The four columns no code of
///         either game reads (0, 1, 12 and 13) are marked <see cref="ClassicActorStat.IsNamed" /> false, and the
///         ailment of column 11 shows its name beside its number. A column the record lacks is left out, never shown
///         as 0.
///     </para>
/// </summary>
internal static class TravelsActorListBuilder
{
    /// <summary>
    ///     Builds the actor list from every record of <paramref name="monsterSignature" />.
    /// </summary>
    /// <param name="records">The synthesized records; anything else is ignored.</param>
    /// <param name="monsterSignature">
    ///     The monster record signature — <c>SMON</c> for Stormhold, <c>DMON</c> for Dawnstar.
    /// </param>
    /// <param name="gameName">Label for the resulting list.</param>
    public static ClassicActorList Build(
        IEnumerable<GenericEsmRecord> records, string monsterSignature, string gameName)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentException.ThrowIfNullOrWhiteSpace(monsterSignature);
        ArgumentException.ThrowIfNullOrWhiteSpace(gameName);

        var actors = new List<ClassicActor>();
        foreach (var record in records)
        {
            if (!string.Equals(record.RecordType, monsterSignature, StringComparison.Ordinal))
            {
                continue;
            }

            actors.Add(new ClassicActor(
                record.FormId,
                record.FullName ?? record.EditorId ?? string.Empty,
                record.EditorId ?? string.Empty,
                "Monster",
                ReadStats(record)));
        }

        return new ClassicActorList(gameName, actors);
    }

    /// <summary>
    ///     Every column the record carries, in file order (so a list view's rows do not shuffle between actors), each
    ///     marked read or not read; column 11 with the ailment's name when the record gives one.
    /// </summary>
    private static List<ClassicActorStat> ReadStats(GenericEsmRecord record)
    {
        var stats = new List<ClassicActorStat>();
        foreach (var column in TravelsColumnNames.Monsters)
        {
            if (!record.Fields.TryGetValue(column.Field, out var value) || value is null)
            {
                continue;
            }

            var text = Format(value);
            if (column.Index == 11 && record.Fields.TryGetValue(TravelsColumnNames.AfflictionNameField, out var ailment)
                && ailment is string name)
            {
                text += " (" + name + ")";
            }

            stats.Add(new ClassicActorStat(column.Field, text, column.IsRead));
        }

        return stats;
    }

    private static string Format(object value)
    {
        return value is IFormattable formattable
            ? formattable.ToString(null, CultureInfo.InvariantCulture)
            : value.ToString() ?? string.Empty;
    }
}

/// <summary>
///     Which classic games list actors, and from which records: the one dispatch the Actors tab uses, kept here so that
///     it is tested.
/// </summary>
internal static class ClassicActorLists
{
    /// <summary>The actor list of a classic game's records, or null when the game has no actor table.</summary>
    /// <param name="game">The game.</param>
    /// <param name="records">The game's synthesized records.</param>
    /// <returns>The list, or null.</returns>
    public static ClassicActorList? For(BethesdaGame game, IEnumerable<GenericEsmRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        return game switch
        {
            BethesdaGame.Stormhold => TravelsActorListBuilder.Build(records,
                StormholdRecordSource.SignaturePrefix + TravelsRecordSynthesizer.MonsterCode, game.ToString()),
            BethesdaGame.Dawnstar => TravelsActorListBuilder.Build(records,
                DawnstarRecordSource.SignaturePrefix + TravelsRecordSynthesizer.MonsterCode, game.ToString()),
            BethesdaGame.OblivionMobile => OblivionMobileActorListBuilder.Build(records, game.ToString()),
            _ => null
        };
    }
}
