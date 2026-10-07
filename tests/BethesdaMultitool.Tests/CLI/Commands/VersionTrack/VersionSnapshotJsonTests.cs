using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using BethesdaMultitool.CLI.Commands.Version;
using BethesdaMultitool.Core.VersionTracking.Models;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.VersionTrack;

/// <summary>
///     Pins the <c>version-track extract</c> snapshot document after its move from reflection JSON to
///     source-generated metadata (Phase F P76, the IL2026 pair in <see cref="VersionExtractCommand" />).
///     <para>
///         The oracle is the reflection serializer with the options the command used before: indented, camelCase,
///         nulls written. The fixture fills every record category with values that exercise a different converter
///         (nullable scalars, floats, byte arrays as base64, lists, positional records, escapes), so byte equality
///         fails on a renamed or reordered property, a changed number format and, in particular, on reusing the
///         snapshot cache's source-generated context, which omits nulls (<c>WhenWritingNull</c>).
///     </para>
/// </summary>
public sealed class VersionSnapshotJsonTests
{
    private static readonly JsonSerializerOptions LegacyOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };

    [Fact]
    public void Snapshot_IsByteIdenticalToTheLegacyReflectionDocument()
    {
        var snapshot = PopulatedSnapshot();

        Assert.Equal(JsonSerializer.Serialize(snapshot, LegacyOptions), VersionExtractCommand.FormatSnapshotJson(snapshot));
    }

    [Fact]
    public void Snapshot_KeepsNullsAndComputedTotals()
    {
        using var document = JsonDocument.Parse(VersionExtractCommand.FormatSnapshotJson(PopulatedSnapshot()));
        var root = document.RootElement;
        var build = root.GetProperty("build");

        Assert.Equal(JsonValueKind.Null, build.GetProperty("buildType").ValueKind);
        Assert.Equal(JsonValueKind.Null, build.GetProperty("peTimestamp").ValueKind);
        Assert.Equal(JsonValueKind.Null, build.GetProperty("buildDate").ValueKind);
        Assert.Equal(15, root.GetProperty("totalRecordCount").GetInt32());
        Assert.Equal("BgcICQoLAQ==", root.GetProperty("npcs").GetProperty("2").GetProperty("specialStats").GetString());
    }

    private static VersionSnapshot PopulatedSnapshot()
    {
        return new VersionSnapshot
        {
            Build = new BuildInfo
            {
                Label = "Release Beta DMP #1 <\"x\"> & caf\u00e9",
                SourcePath = "C:\\dumps\\xex1.dmp",
                SourceType = BuildSourceType.Dmp,
                BuildDate = null,
                BuildType = null,
                PeTimestamp = null
            },
            Quests = new Dictionary<uint, TrackedQuest>
            {
                [1] = new()
                {
                    FormId = 1, EditorId = "VMS01", FullName = null, Flags = 3, Priority = 60, QuestDelay = 0.25f,
                    ScriptFormId = null,
                    Stages = [new TrackedQuestStage(10, "Log <one> & \"two\"", 1), new TrackedQuestStage(20, null, 0)],
                    Objectives = [new TrackedQuestObjective(1, "Find Benny")]
                }
            },
            Npcs = new Dictionary<uint, TrackedNpc>
            {
                [2] = new()
                {
                    FormId = 2, EditorId = "Benny", RaceFormId = 0x19, ClassFormId = null,
                    SpecialStats = [6, 7, 8, 9, 10, 11, 1], Skills = null, FactionFormIds = [0x1, 0x2], Level = 12
                }
            },
            Dialogues = new Dictionary<uint, TrackedDialogue>
            {
                [3] = new() { FormId = 3, ResponseTexts = ["Line\none", "\u00a1Hola!"], PromptText = null, InfoFlags = 2 }
            },
            Weapons = new Dictionary<uint, TrackedWeapon>
            {
                [4] = new()
                {
                    FormId = 4, Value = 1500, Damage = -3, ClipSize = 7, Weight = 3.5f, Speed = 1.25f,
                    MinSpread = 0.0125f, MaxRange = 8192.5f, AmmoFormId = null, WeaponType = 2
                }
            },
            Armor = new Dictionary<uint, TrackedArmor> { [5] = new() { FormId = 5 } },
            Items = new Dictionary<uint, TrackedItem>
            {
                [6] = new() { FormId = 6, RecordType = "ALCH", Weight = 0.1f, EffectFormIds = [7, 8] }
            },
            Scripts = new Dictionary<uint, TrackedScript>
            {
                [7] = new() { FormId = 7, SourceText = "scn Test\r\nbegin GameMode\r\nend", CompiledSize = 64 }
            },
            Locations = new Dictionary<uint, TrackedLocation>
            {
                [8] = new() { FormId = 8, RecordType = "CELL", GridX = -3, GridY = null, IsInterior = true }
            },
            Placements = new Dictionary<uint, TrackedPlacement>
            {
                [9] = new() { FormId = 9, BaseFormId = 0x10, X = -1024.75f, Y = 3.1415927f, Z = 1e-7f, IsMapMarker = true }
            },
            Creatures = new Dictionary<uint, TrackedCreature> { [10] = new() { FormId = 10 } },
            Perks = new Dictionary<uint, TrackedPerk> { [11] = new() { FormId = 11 } },
            Ammo = new Dictionary<uint, TrackedAmmo> { [12] = new() { FormId = 12 } },
            LeveledLists = new Dictionary<uint, TrackedLeveledList>
            {
                [13] = new()
                {
                    FormId = 13, ListType = "LVLN", ChanceNone = 25, GlobalFormId = null,
                    Entries = [new TrackedLeveledEntry(1, 0x20, 2), new TrackedLeveledEntry(5, 0x21, 1)]
                }
            },
            Notes = new Dictionary<uint, TrackedNote> { [14] = new() { FormId = 14, Text = "Tab\tand\u0001control" } },
            Terminals = new Dictionary<uint, TrackedTerminal> { [15] = new() { FormId = 15 } },
            ExtractedAt = new DateTimeOffset(2026, 10, 5, 8, 0, 0, TimeSpan.FromHours(-5))
        };
    }
}
