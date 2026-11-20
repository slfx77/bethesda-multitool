using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

internal static class FalloutCritterActors
{
    private static readonly string[] DetailFields = ["Description", "ProtoId", "Art", "File", "Script"];

    internal static ClassicActorList Build(IEnumerable<GenericEsmRecord> records, BethesdaGame game)
    {
        var actors = new List<ClassicActor>();
        foreach (var record in records)
        {
            if (record.RecordType != FalloutRecordSource.PrototypeRecordType ||
                record.Fields.GetValueOrDefault("Family") is not nameof(FalloutProType.Critter)) continue;

            var stats = new List<ClassicActorStat>();
            foreach (var field in DetailFields)
            {
                if (record.Fields.GetValueOrDefault(field) is { } value)
                {
                    var text = Convert.ToString(value, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrEmpty(text)) stats.Add(new ClassicActorStat(field, text, true));
                }
            }

            var editorId = record.EditorId ?? string.Empty;
            var art = record.Fields.GetValueOrDefault("Art") as string;
            var picture = art is not null && TryReadArtId(art, out var fid) && FalloutArtId.Type(fid) == FalloutArtId.CritterType
                ? new ClassicActorPicture(game.ToString(), art)
                : null;
            actors.Add(new ClassicActor(record.FormId, record.FullName ?? editorId, editorId, "Critter", stats)
                { Picture = picture });
        }

        return new ClassicActorList(game == BethesdaGame.Fallout1 ? "Fallout" : "Fallout 2", actors);
    }

    internal static bool TryReadArtId(string? key, out uint fid)
    {
        fid = 0;
        return key is { Length: 10 } && key.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
               uint.TryParse(key.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out fid);
    }
}
