using System.Collections.Immutable;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Travels.Saves;

/// <summary>
///     The game's own names for the numbers a save stores, read from the install's tables: classes and races
///     (<c>charin.dat</c>), items and their types (<c>itemsin.dat</c>, ids 1-based), spells (<c>spellsin.dat</c>),
///     monsters (<c>monstersin.dat</c>, keyed by their id column) and dungeons (<c>dungnamesin.dat</c>, or Dawnstar's
///     class literal). A table the install lacks leaves its numbers unnamed. Nothing here is copied into code: without
///     the install, a save shows numbers.
/// </summary>
/// <param name="ClassNames">Class names by class index.</param>
/// <param name="RaceNames">Race names by race index.</param>
/// <param name="Items">Item names by item number.</param>
/// <param name="ItemTypes">Item type numbers (<c>itemsin.dat</c> column A) by item number.</param>
/// <param name="Spells">Spell names by spell number.</param>
/// <param name="Monsters">Monster names by type.</param>
/// <param name="Maps">Map names by map id, both lines joined.</param>
internal sealed record TravelsSaveNames(
    ImmutableArray<string> ClassNames,
    ImmutableArray<string> RaceNames,
    ImmutableDictionary<int, string> Items,
    ImmutableDictionary<int, sbyte> ItemTypes,
    ImmutableDictionary<int, string> Spells,
    ImmutableDictionary<int, string> Monsters,
    ImmutableDictionary<int, string> Maps)
{
    /// <summary>No names: every number shows as stored.</summary>
    public static TravelsSaveNames None { get; } = new([], [], ImmutableDictionary<int, string>.Empty,
        ImmutableDictionary<int, sbyte>.Empty, ImmutableDictionary<int, string>.Empty,
        ImmutableDictionary<int, string>.Empty, ImmutableDictionary<int, string>.Empty);

    /// <summary>The names of <paramref name="game" />'s install at <paramref name="installRoot" />, or null.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="installRoot">The JAR, or the folder it was unpacked into.</param>
    /// <returns>Null when the install does not mount or its tables do not read.</returns>
    public static TravelsSaveNames? TryLoad(BethesdaGame game, string installRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        var (lumpName, mapNames) = game switch
        {
            BethesdaGame.Stormhold => ((string?)null, StormholdRecordSource.MapNameSource),
            BethesdaGame.Dawnstar => (DawnstarRecordSource.TableLumpName, DawnstarRecordSource.MapNameSource),
            _ => throw new ArgumentOutOfRangeException(nameof(game), game, "Only Stormhold and Dawnstar saves are read.")
        };
        if (!File.Exists(installRoot) && !Directory.Exists(installRoot))
        {
            return null;
        }

        try
        {
            using var install = TravelsSaveInstall.Mount(game, installRoot);
            var characters = TravelsRecordSynthesizer.ReadTableBytes(install, lumpName,
                TravelsRecordSynthesizer.CharacterFile) is { } charin
                ? TravelsCharacterTable.Parse(charin.Span, TravelsRecordSynthesizer.CharacterFile)
                : null;
            var itemTable = TravelsRecordSynthesizer.ReadTableBytes(install, lumpName, TravelsRecordSynthesizer.ItemFile)
                is { } itemsin
                ? TravelsItemTable.Parse(itemsin.Span, TravelsRecordSynthesizer.ItemFile).Items
                : [];
            var spells = TravelsRecordSynthesizer.ReadTableBytes(install, lumpName, TravelsRecordSynthesizer.SpellFile)
                is { } spellsin
                ? TravelsSpellTable.Parse(spellsin.Span, TravelsRecordSynthesizer.SpellFile).Spells
                    .ToImmutableDictionary(spell => spell.Id, spell => spell.Name)
                : ImmutableDictionary<int, string>.Empty;
            var monsters = TravelsRecordSynthesizer.ReadTableBytes(install, lumpName, TravelsRecordSynthesizer.MonsterFile)
                is { } monstersin
                ? TravelsMonsterTable.Parse(monstersin.Span, TravelsRecordSynthesizer.MonsterFile).Monsters
                    .GroupBy(monster => monster.Id).ToImmutableDictionary(group => group.Key, group => group.First().Name)
                : ImmutableDictionary<int, string>.Empty;
            var (_, dungeons, _) = TravelsRecordSynthesizer.ReadDungeonTables(install, lumpName, mapNames,
                CancellationToken.None);
            var maps = dungeons is null
                ? ImmutableDictionary<int, string>.Empty
                : dungeons.Names.ToImmutableDictionary(name => name.Id, name => string.IsNullOrEmpty(name.SecondLine)
                    ? name.FirstLine
                    : name.FirstLine + " " + name.SecondLine);
            return new TravelsSaveNames(characters?.ClassNames ?? [], characters?.RaceNames ?? [],
                itemTable.ToImmutableDictionary(item => item.Id, item => item.Name),
                itemTable.ToImmutableDictionary(item => item.Id, item => item.TypeIndex), spells, monsters, maps);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
