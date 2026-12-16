using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>A stage of a quest and whether the game has run it.</summary>
internal readonly record struct PluginSavedStage(ushort Index, bool IsDone);

/// <summary>An objective of a quest.</summary>
/// <param name="Index">Its number in the quest.</param>
/// <param name="State">0 untouched, 1 shown, 2 completed, 3 completed and shown, 4 failed, 5 failed and shown.</param>
internal readonly record struct PluginSavedObjective(uint Index, uint State)
{
    /// <summary>Whether the journal lists it (<c>BGSQuestObjective::GetDisplayed</c>).</summary>
    public bool IsShown => State is 1 or 3 or 5;

    public bool IsCompleted => State is 2 or 3;

    public bool IsFailed => State is 4 or 5;
}

/// <summary>Who, what or which place stands for a role of the quest.</summary>
/// <param name="Id">The alias' number in the quest.</param>
/// <param name="Filled">The placed reference, or the location.</param>
/// <param name="IsLocation">Whether it is a location.</param>
internal readonly record struct PluginSavedAlias(uint Id, SaveRefId Filled, bool IsLocation);

/// <summary>The record whose name the quest's texts show for an alias.</summary>
internal readonly record struct PluginSavedAliasName(uint Alias, SaveRefId Record);

/// <summary>One run of a quest: what its texts name and how far its journal is.</summary>
/// <param name="Id">The run's number; a quest that repeats has several.</param>
/// <param name="Names">The names the texts show for aliases.</param>
/// <param name="Values">The global variables the texts show, with their values in this run.</param>
/// <param name="JournalStage">The stage whose journal text is shown; 0 before the first one.</param>
/// <param name="JournalEntry">Which of the stage's texts, from 0.</param>
internal sealed record PluginSavedQuestRun(uint Id, IReadOnlyList<PluginSavedAliasName> Names,
    IReadOnlyList<GlobalVariable> Values, ushort JournalStage, byte JournalEntry)
{
    internal static PluginSavedQuestRun Read(PluginSaveReader reader) => new(reader.UInt32(),
        reader.List(item => new PluginSavedAliasName(item.UInt32(), item.Record())),
        reader.List(item => new GlobalVariable(item.Record(), item.Single())), reader.UInt16(), reader.Byte());
}

/// <summary>
///     What a Skyrim or Fallout 4 save states about a quest. A part the save does not state is empty or null and
///     stays as the plugins have it.
///     <para>
///         The order and the sizes come from the games' own writers (<c>TESQuest::SaveGame</c> in TESV.exe and the
///         Fallout 4 beta of the symbol files), the same in both games, and so do the flags. Measured December 16,
///         2026: the 209,477 quests of 218 saves end exactly at their last byte.
///     </para>
/// </summary>
internal sealed record PluginSavedQuest
{
    private const uint FormPart = 0x1;
    private const uint FlagsPart = 0x2;
    private const uint DelayPart = 0x4;
    private const uint AlreadyRunPart = 0x4000000;
    private const uint RunsPart = 0x8000000;
    private const uint AliasesPart = 0x10000000;
    private const uint ObjectivesPart = 0x20000000;
    private const uint StagesPart = 0x80000000;

    private const ushort Enabled = 0x1;
    private const ushort Completed = 0x2;
    private const ushort Failed = 0x40;
    private const ushort WaitsForStage = 0x80;
    private const ushort Active = 0x800;

    /// <summary>The quest's flags, or null when the save leaves them as the plugins have them.</summary>
    public ushort? Flags { get; private init; }

    public bool IsCompleted => (Flags & Completed) != 0;

    /// <summary>Whether it failed; the games set <see cref="IsCompleted" /> with it.</summary>
    public bool IsFailed => (Flags & Failed) != 0;

    /// <summary>Whether the player follows it: its targets are marked on the map.</summary>
    public bool IsTracked => (Flags & Active) != 0;

    /// <summary>The quest as the games tell it: running, or on its way there or back while a stage is due.</summary>
    public string? State => Flags is not { } flags
        ? null
        : ((flags & Enabled) != 0, (flags & WaitsForStage) != 0) switch
        {
            (true, false) => "running",
            (true, true) => "starting",
            (false, true) => "stopping",
            _ => "stopped"
        };

    public IReadOnlyList<PluginSavedStage> Stages { get; private init; } = [];

    /// <summary>The highest stage that is done (<c>TESQuest::FindCurrentStage</c>); null when none is.</summary>
    public ushort? CurrentStage => Stages.Where(stage => stage.IsDone).Max(stage => (ushort?)stage.Index);

    public IReadOnlyList<PluginSavedObjective> Objectives { get; private init; } = [];

    public IReadOnlyList<PluginSavedAlias> Aliases { get; private init; } = [];

    /// <summary>The runs so far, oldest first.</summary>
    public IReadOnlyList<PluginSavedQuestRun> Runs { get; private init; } = [];

    /// <summary>The run the stages and objectives belong to, or null when the save keeps none for it.</summary>
    public PluginSavedQuestRun? CurrentRun { get; private init; }

    /// <summary>How many bytes follow the last part; 0 for a whole record.</summary>
    public int BytesLeft { get; private init; }

    internal static PluginSavedQuest Read(PluginSaveReader reader, uint flags)
    {
        if ((flags & FormPart) != 0)
        {
            // The record's own flags and a number beside them.
            reader.Take(6);
        }

        var quest = new PluginSavedQuest();
        if ((flags & FlagsPart) != 0)
        {
            quest = quest with { Flags = reader.UInt16() };
        }

        if ((flags & DelayPart) != 0)
        {
            // The seconds between two runs of its script.
            reader.Take(4);
        }

        if ((flags & StagesPart) != 0)
        {
            quest = quest with { Stages = reader.List(item => new PluginSavedStage(item.UInt16(), item.Byte() != 0)) };
        }

        if ((flags & ObjectivesPart) != 0)
        {
            quest = quest with
            {
                Objectives = reader.List(item => new PluginSavedObjective(item.UInt32(), item.UInt32()))
            };
        }

        if ((flags & AliasesPart) != 0)
        {
            quest = quest with { Aliases = ReadAliases(reader) };
        }

        if ((flags & RunsPart) != 0)
        {
            var current = reader.UInt32();
            var runs = reader.List(PluginSavedQuestRun.Read);
            quest = quest with { Runs = runs, CurrentRun = runs.Find(run => run.Id == current) };
        }

        if ((flags & AlreadyRunPart) != 0)
        {
            reader.Take(1);
        }

        return quest with { BytesLeft = reader.Left };
    }

    private static List<PluginSavedAlias> ReadAliases(PluginSaveReader reader)
    {
        // Whether the quest still waits for the references it needs.
        reader.Take(1);
        var aliases = reader.LongList(ReadReference);
        aliases.AddRange(reader.LongList(item => new PluginSavedAlias(item.UInt32(), item.Record(), IsLocation: true)));
        if (reader.Byte() != 0)
        {
            SkipStartingEvent(reader);
        }

        return aliases;
    }

    private static PluginSavedAlias ReadReference(PluginSaveReader reader)
    {
        var id = reader.UInt32();
        var isTemporary = reader.Byte() != 0;
        var reference = reader.Record();
        if (isTemporary && !reference.IsNull)
        {
            // The base, the location, the editor's location and its kind. No save measured holds one.
            reader.Take(12);
        }

        return new PluginSavedAlias(id, reference, IsLocation: false);
    }

    /// <summary>The story event that started the quest: its number, its type and its values.</summary>
    private static void SkipStartingEvent(PluginSaveReader reader)
    {
        const uint number = 3;
        reader.Take(8);
        reader.LongList(item => item.Take(item.UInt32() == number ? 4 : 3).Length);
    }
}
