namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>A stage of a quest: its number, whether it is done, and the entries the journal shows for it.</summary>
/// <param name="Index">The stage's number.</param>
/// <param name="IsDone">Whether the quest has reached it.</param>
/// <param name="Entries">
///     Which of the quest's texts were written, counted from 0, with the day of the year and the year in the game.
/// </param>
internal sealed record OblivionQuestStage(byte Index, bool IsDone, List<(byte Entry, ushort Day, ushort Year)> Entries);

/// <summary>What a save changes about a quest: its flags and its stages. The variables of its script are not shown.</summary>
internal sealed record OblivionSavedQuest(byte? Flags, List<OblivionQuestStage> Stages)
{
    private const uint FormFlagsFlag = 1 << 0;
    private const uint FlagsFlag = 1 << 2;
    private const uint ScriptFlag = 1 << 27;
    private const uint StagesFlag = 1 << 28;
    private const byte RunningFlag = 1;
    private const byte CompletedFlag = 2;

    public string? State => Flags switch
    {
        { } flags when (flags & CompletedFlag) != 0 => "completed",
        { } flags when (flags & RunningFlag) != 0 => "running",
        null => null,
        _ => "stopped"
    };

    public static OblivionSavedQuest Read(OblivionSaveReader reader, uint flags)
    {
        if ((flags & FormFlagsFlag) != 0)
        {
            reader.UInt32();
        }

        byte? state = (flags & FlagsFlag) != 0 ? reader.Byte() : null;
        var stages = (flags & StagesFlag) == 0 ? [] : reader.List(reader.Byte(), _ => new OblivionQuestStage(
            reader.Byte(), reader.Byte() != 0,
            reader.List(reader.Byte(), _ => (reader.Byte(), reader.UInt16(), reader.UInt16()))));
        if ((flags & ScriptFlag) != 0)
        {
            reader.SkipScriptVariables();
        }

        return new OblivionSavedQuest(state, stages);
    }
}
