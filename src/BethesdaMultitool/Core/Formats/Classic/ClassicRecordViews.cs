using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The record panel's view of a record a classic install's records analysis synthesized (ClassicGameAnalyzer): a
///     <see cref="RecordDetailModel" />, so the panel shows it through RecordDetailPropertyAdapter and its rules, as it
///     shows a typed plugin record, instead of the reflection route's raw list (the record type twice, a "Subrecords"
///     list of stored keys, and the file offset and byte order, which a synthesized record does not have).
///     <list type="bullet">
///         <item>
///             Arena and Daggerfall: labeled, formatted fields per record type, a place linked to the record it
///             belongs to (<see cref="ArenaRecordViews" />, <see cref="DaggerfallRecordViews" />); a type those do not
///             know (Daggerfall's creatures, <c>DCRT</c>) takes the fields list.
///         </item>
///         <item>
///             Fallout Tactics: its missions, triggers and templates (<see cref="TacticsRecordViews" />); a type that
///             view does not know takes the fields list.
///         </item>
///         <item>
///             Battlespire: labeled, formatted fields per record type, each record it names linked by the form ID its
///             source stored (<see cref="BattlespireRecordViews" />); a type those do not know, the fields list.
///         </item>
///         <item>
///             Redguard, Fallout and Fallout 2, Brotherhood of Steel and Van Buren: the fields list
///             (<see cref="Generic" />), every stored field under its spaced name and a numbered run as one list, for
///             any record no view the presenter asks before this one builds, until views of their own.
///         </item>
///     </list>
///     Every view keeps the record's form ID, editor ID and signature, once each, for the Advanced area, and nothing
///     else there unless a view puts a raw id there. The Travels games (Stormhold, Dawnstar, Shadowkey, Oblivion
///     mobile, Oblivion PSP) are another session's and keep the reflection route, as does every plugin game. Read by
///     the GUI's record panel only (RecordDetailPresenter.TryBuildForRecord); CLI <c>show</c> is unchanged.
/// </summary>
internal static class ClassicRecordViews
{
    /// <summary>
    ///     The view of <paramref name="record" />, a record of <paramref name="records" />, when its game is one these
    ///     views cover; else false. A Morrowind record (<see cref="GenericEsmRecord.Tes3" />) never takes one.
    /// </summary>
    /// <param name="record">The selected record.</param>
    /// <param name="records">The loaded collection the record belongs to, or null.</param>
    /// <param name="model">The view, or null.</param>
    /// <returns>Whether a view was built.</returns>
    internal static bool TryBuild(GenericEsmRecord record, RecordCollection? records, out RecordDetailModel? model)
    {
        ArgumentNullException.ThrowIfNull(record);
        model = null;
        if (records is null || record.Tes3 is not null)
        {
            return false;
        }

        model = records.Game switch
        {
            BethesdaGame.Arena => ArenaRecordViews.Build(record, ClassicRecordLinks.For(records)) ?? Generic(record),
            BethesdaGame.Daggerfall => DaggerfallRecordViews.Build(record, ClassicRecordLinks.For(records)) ??
                                       Generic(record),
            BethesdaGame.FalloutTactics => TacticsRecordViews.Build(record, records) ?? Generic(record),
            BethesdaGame.Battlespire => BattlespireRecordViews.Build(record, ClassicRecordLinks.For(records)) ??
                                        Generic(record),
            BethesdaGame.Redguard or BethesdaGame.VanBuren => new ClassicRecordViewBuilder(record).Build(records.Game),
            BethesdaGame.Fallout1 or BethesdaGame.Fallout2 or BethesdaGame.FalloutBrotherhoodOfSteel => Generic(record),
            _ => null
        };
        return model is not null;
    }

    /// <summary>
    ///     The fields list: the identity rows for the Advanced area, then every stored field under
    ///     <see cref="ClassicRecordWords.Fields" />, in stored order, labeled by its spaced name ("SecondDescriptionId"
    ///     is "Second Description Id") with its value as text (<see cref="ClassicRecordViewBuilder.ValueText" />).
    /// </summary>
    /// <param name="record">The record.</param>
    /// <returns>The view.</returns>
    internal static RecordDetailModel Generic(GenericEsmRecord record)
    {
        return new ClassicRecordViewBuilder(record).Build();
    }

    /// <summary>
    ///     The resource key of the kind of a record of <paramref name="signature" /> in <paramref name="game" /> (the
    ///     panel's kind line, RecordKindNames.For): Arena's, Daggerfall's, Battlespire's and Fallout Tactics'
    ///     synthesized types. Daggerfall's follow the record tree's labels (DaggerfallRecordCategories) in the singular
    ///     but for DMUS, a "Song" under the label "Music"; Arena's and Battlespire's are named after what the source
    ///     reads (a BIMG is an "Image"); Tactics' follow its tree's labels in the singular
    ///     (<see cref="TacticsRecordViews.KindKey" />). Null for any other.
    /// </summary>
    /// <param name="signature">The record's signature.</param>
    /// <param name="game">The game of its collection.</param>
    /// <returns>The key, or null.</returns>
    internal static string? KindKey(string signature, BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Arena => signature switch
            {
                ArenaRecordSource.ProvinceRecordType => ClassicRecordWords.Province,
                ArenaRecordSource.LocationRecordType => ClassicRecordWords.Location,
                ArenaRecordSource.InfRecordType => ClassicRecordWords.Level,
                ArenaRecordSource.TemplateRecordType => ClassicRecordWords.TemplateEntry,
                _ => null
            },
            BethesdaGame.Daggerfall => signature switch
            {
                DaggerfallRecordSource.RegionRecordType => ClassicRecordWords.Region,
                DaggerfallRecordSource.LocationRecordType => ClassicRecordWords.Location,
                DaggerfallRecordSource.TextRecordType => ClassicRecordWords.Text,
                DaggerfallRecordSource.BookRecordType => ClassicRecordWords.Book,
                DaggerfallRecordSource.MeshRecordType => ClassicRecordWords.Mesh,
                DaggerfallRecordSource.BlockRecordType => ClassicRecordWords.Block,
                DaggerfallRecordSource.QuestRecordType => ClassicRecordWords.Quest,
                DaggerfallRecordSource.SoundRecordType => ClassicRecordWords.Sound,
                DaggerfallRecordSource.MusicRecordType => ClassicRecordWords.Song,
                DaggerfallRecordSource.VideoRecordType => ClassicRecordWords.Movie,
                DaggerfallRecordSource.CreatureRecordType => ClassicRecordWords.Creature,
                _ => null
            },
            BethesdaGame.Battlespire => signature switch
            {
                BattlespireRecordSource.MeshRecordType => ClassicRecordWords.Mesh,
                BattlespireRecordSource.TextRecordType => ClassicRecordWords.Text,
                BattlespireTalkRowRecords.RecordType => ClassicRecordWords.TalkRow,
                BattlespireRecordSource.LevelRecordType => ClassicRecordWords.Level,
                BattlespireRecordSource.ImageRecordType => ClassicRecordWords.Image,
                _ => null
            },
            BethesdaGame.FalloutTactics => TacticsRecordViews.KindKey(signature),
            _ => null
        };
    }
}
