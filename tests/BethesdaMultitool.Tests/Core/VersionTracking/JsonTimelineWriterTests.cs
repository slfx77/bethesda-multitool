using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using BethesdaMultitool.Core.VersionTracking.Models;
using BethesdaMultitool.Core.VersionTracking.Reporting;
using Xunit;

namespace BethesdaMultitool.Tests.Core.VersionTracking;

/// <summary>
///     Pins <see cref="JsonTimelineWriter" /> after its move from reflection JSON to <see cref="Utf8JsonWriter" />
///     (Phase F P76, the IL2026 pair in the trimmed CLI).
///     <para>
///         The oracle is the previous implementation, kept verbatim below: the same anonymous document serialized by
///         reflection with the same options. A key-presence or count check could not see a renamed, reordered or
///         re-cased property, a dropped null, a different escape, or an enum written by name instead of by number;
///         byte equality with the legacy document fails on each of them. The fixture gives every record category a
///         different count, so writing one category's count under another's name also fails. The literal test pins the
///         format without System.Text.Json's reflection path at all.
///     </para>
/// </summary>
public sealed class JsonTimelineWriterTests
{
    private static readonly DateTimeOffset GeneratedAt = new(2026, 10, 5, 12, 34, 56, 789, TimeSpan.Zero);

    private static readonly JsonSerializerOptions LegacyOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };

    [Fact]
    public void Timeline_IsByteIdenticalToTheLegacyReflectionDocument()
    {
        var (snapshots, diffs) = PopulatedTimeline();

        var actual = JsonTimelineWriter.WriteTimeline(snapshots, diffs, GeneratedAt);

        Assert.Equal(LegacyWriteTimeline(snapshots, diffs, GeneratedAt), actual);
    }

    [Fact]
    public void Timeline_StaysByteIdenticalUnderACultureWithAnotherTimeSeparator()
    {
        // fi-FI formats the build date's "HH:mm:ss" with periods. The earlier writer used the current culture, so
        // the new one must too: this is a byte-for-byte port, not the place to change the date's culture.
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fi-FI");
            var (snapshots, diffs) = PopulatedTimeline();

            Assert.Equal(LegacyWriteTimeline(snapshots, diffs, GeneratedAt),
                JsonTimelineWriter.WriteTimeline(snapshots, diffs, GeneratedAt));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void EmptyTimeline_MatchesTheLiteralDocument()
    {
        var snapshot = new VersionSnapshot
        {
            Build = Build("Esm build", BuildSourceType.Esm, null, null),
            ExtractedAt = GeneratedAt
        };
        var nl = Environment.NewLine;
        var expected =
            "{" + nl +
            "  \"generatedAt\": \"2026-10-05T12:34:56.789+00:00\"," + nl +
            "  \"builds\": [" + nl +
            "    {" + nl +
            "      \"label\": \"Esm build\"," + nl +
            "      \"date\": null," + nl +
            "      \"sourceType\": 0," + nl +
            "      \"buildType\": null," + nl +
            "      \"isAuthoritative\": true," + nl +
            "      \"recordCounts\": {" + nl +
            "        \"quests\": 0," + nl +
            "        \"npcs\": 0," + nl +
            "        \"dialogues\": 0," + nl +
            "        \"weapons\": 0," + nl +
            "        \"armor\": 0," + nl +
            "        \"items\": 0," + nl +
            "        \"scripts\": 0," + nl +
            "        \"locations\": 0," + nl +
            "        \"placements\": 0," + nl +
            "        \"creatures\": 0," + nl +
            "        \"perks\": 0," + nl +
            "        \"ammo\": 0," + nl +
            "        \"leveledLists\": 0," + nl +
            "        \"notes\": 0," + nl +
            "        \"terminals\": 0," + nl +
            "        \"total\": 0" + nl +
            "      }" + nl +
            "    }" + nl +
            "  ]," + nl +
            "  \"diffs\": []" + nl +
            "}";

        Assert.Equal(expected, JsonTimelineWriter.WriteTimeline([snapshot], [], GeneratedAt));
    }

    private static (List<VersionSnapshot> Snapshots, List<VersionDiffResult> Diffs) PopulatedTimeline()
    {
        var july = Build("July 21, 2010 <proto> & \"beta\"", BuildSourceType.Esm,
            new DateTimeOffset(2010, 7, 21, 13, 5, 9, TimeSpan.FromHours(-5)), "Release Beta");
        var dump = Build("Caf\u00e9 DMP #1", BuildSourceType.Dmp, null, null);
        var first = new VersionSnapshot
        {
            Build = july,
            Quests = Many(1, id => new TrackedQuest { FormId = id }),
            Npcs = Many(2, id => new TrackedNpc { FormId = id }),
            Dialogues = Many(3, id => new TrackedDialogue { FormId = id }),
            Weapons = Many(4, id => new TrackedWeapon { FormId = id }),
            Armor = Many(5, id => new TrackedArmor { FormId = id }),
            Items = Many(6, id => new TrackedItem { FormId = id, RecordType = "MISC" }),
            Scripts = Many(7, id => new TrackedScript { FormId = id }),
            Locations = Many(8, id => new TrackedLocation { FormId = id, RecordType = "CELL" }),
            Placements = Many(9, id => new TrackedPlacement { FormId = id }),
            Creatures = Many(10, id => new TrackedCreature { FormId = id }),
            Perks = Many(11, id => new TrackedPerk { FormId = id }),
            Ammo = Many(12, id => new TrackedAmmo { FormId = id }),
            LeveledLists = Many(13, id => new TrackedLeveledList { FormId = id, ListType = "LVLI" }),
            Notes = Many(14, id => new TrackedNote { FormId = id }),
            Terminals = Many(15, id => new TrackedTerminal { FormId = id }),
            ExtractedAt = GeneratedAt
        };
        var second = new VersionSnapshot { Build = dump, ExtractedAt = GeneratedAt };
        var diff = new VersionDiffResult
        {
            FromBuild = july,
            ToBuild = dump,
            QuestChanges =
            [
                new RecordChange
                {
                    FormId = 0x0010_4C1C, EditorId = null, FullName = "Ain't That a Kick in the Head",
                    RecordType = "QUST", ChangeType = ChangeType.Added
                }
            ],
            NpcChanges =
            [
                new RecordChange
                {
                    FormId = 0x0009_6530, EditorId = "Boone", FullName = null, RecordType = "NPC_",
                    ChangeType = ChangeType.Changed,
                    FieldChanges =
                    [
                        new FieldChange("Level", "1", null),
                        new FieldChange("Name", null, "\u00dcn\u00efc\u00f8d\u00e9 <tag> 'q' \\ /")
                    ]
                }
            ],
            LeveledListChanges =
            [
                new RecordChange
                {
                    FormId = 0xFF00_0001, EditorId = "LL\tTab", FullName = "Line\nBreak", RecordType = "LVLI",
                    ChangeType = ChangeType.Removed
                }
            ]
        };

        return ([first, second], [diff]);
    }

    private static BuildInfo Build(string label, BuildSourceType sourceType, DateTimeOffset? date, string? buildType)
    {
        return new BuildInfo
        {
            Label = label,
            SourcePath = "C:\\builds\\" + label,
            SourceType = sourceType,
            BuildDate = date,
            BuildType = buildType
        };
    }

    private static Dictionary<uint, T> Many<T>(int count, Func<uint, T> create)
    {
        var records = new Dictionary<uint, T>();
        for (var i = 1; i <= count; i++)
        {
            var id = (uint)(0x0100_0000 + i);
            records[id] = create(id);
        }

        return records;
    }

    /// <summary>The writer as it was before P76, verbatim but for the injected timestamp.</summary>
    private static string LegacyWriteTimeline(
        List<VersionSnapshot> snapshots,
        List<VersionDiffResult> diffs,
        DateTimeOffset generatedAt)
    {
        var report = new
        {
            GeneratedAt = generatedAt,
            Builds = snapshots.Select(s => new
            {
                s.Build.Label,
                Date = s.Build.BuildDate?.ToString("yyyy-MM-dd HH:mm:ss"),
                s.Build.SourceType,
                s.Build.BuildType,
                s.Build.IsAuthoritative,
                RecordCounts = new
                {
                    Quests = s.Quests.Count,
                    Npcs = s.Npcs.Count,
                    Dialogues = s.Dialogues.Count,
                    Weapons = s.Weapons.Count,
                    Armor = s.Armor.Count,
                    Items = s.Items.Count,
                    Scripts = s.Scripts.Count,
                    Locations = s.Locations.Count,
                    Placements = s.Placements.Count,
                    Creatures = s.Creatures.Count,
                    Perks = s.Perks.Count,
                    Ammo = s.Ammo.Count,
                    LeveledLists = s.LeveledLists.Count,
                    Notes = s.Notes.Count,
                    Terminals = s.Terminals.Count,
                    Total = s.TotalRecordCount
                }
            }).ToList(),
            Diffs = diffs.Select(d => new
            {
                From = d.FromBuild.Label,
                To = d.ToBuild.Label,
                Summary = new
                {
                    d.TotalAdded,
                    d.TotalRemoved,
                    d.TotalChanged
                },
                Quests = LegacyFormatChanges(d.QuestChanges),
                Npcs = LegacyFormatChanges(d.NpcChanges),
                Dialogues = LegacyFormatChanges(d.DialogueChanges),
                Weapons = LegacyFormatChanges(d.WeaponChanges),
                Armor = LegacyFormatChanges(d.ArmorChanges),
                Items = LegacyFormatChanges(d.ItemChanges),
                Scripts = LegacyFormatChanges(d.ScriptChanges),
                Locations = LegacyFormatChanges(d.LocationChanges),
                Placements = LegacyFormatChanges(d.PlacementChanges),
                Creatures = LegacyFormatChanges(d.CreatureChanges),
                Perks = LegacyFormatChanges(d.PerkChanges),
                Ammo = LegacyFormatChanges(d.AmmoChanges),
                LeveledLists = LegacyFormatChanges(d.LeveledListChanges),
                Notes = LegacyFormatChanges(d.NoteChanges),
                Terminals = LegacyFormatChanges(d.TerminalChanges)
            }).ToList()
        };

        return JsonSerializer.Serialize(report, LegacyOptions);
    }

    private static object LegacyFormatChanges(List<RecordChange> changes)
    {
        if (changes.Count == 0)
        {
            return Array.Empty<object>();
        }

        return changes.Select(c => new
        {
            FormId = $"0x{c.FormId:X8}",
            c.EditorId,
            c.FullName,
            c.RecordType,
            ChangeType = c.ChangeType.ToString(),
            Fields = c.FieldChanges.Select(f => new
            {
                f.FieldName,
                f.OldValue,
                f.NewValue
            }).ToList()
        }).ToList();
    }
}
