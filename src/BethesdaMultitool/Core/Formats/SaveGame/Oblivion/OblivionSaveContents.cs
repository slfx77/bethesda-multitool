using System.Numerics;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;

namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>
///     Everything behind the header of an Oblivion save: where the player stands, the global variables, whom the player
///     or others killed, the records the game made, and what the save changes about the plugins' records.
/// </summary>
internal sealed class OblivionSaveContents
{
    private readonly uint[] _ids;

    private OblivionSaveContents(OblivionSaveFile file)
    {
        File = file;
        var list = new PluginSaveReader(file.Bytes, file.Start, file.End);
        list.Take(file.IdsOffset);
        var idsStart = list.Position;
        _ids = [.. list.LongList(item => item.UInt32())];
        VisitedWorldspaces = [.. list.LongList(item => item.UInt32()).Where(world => world != 0)];
        var reader = new OblivionSaveReader(file.Bytes, file.ContentsStart, idsStart, _ids);
        var changeCount = reader.UInt32();
        reader.UInt32();
        (World, GridX, GridY, Cell) = (reader.UInt32(), reader.Int32(), reader.Int32(), reader.UInt32());
        Position = reader.Vector();
        Variables = reader.ShortList(item => (item.Id(), item.Single()));
        reader.UInt16();
        Deaths = reader.LongList(_ => (reader.Id(), reader.UInt16()));
        reader.Single();

        // The processes, the watched crimes and the weather, then how often the player entered combat.
        reader.SkipShortBlock();
        reader.SkipShortBlock();
        reader.SkipShortBlock();
        reader.UInt32();
        MadeRecords = reader.LongList(_ => OblivionMadeRecord.Read(reader, _ids, file.Bytes));

        // The quick keys, the crosshair, the interface and the regions' weather.
        reader.SkipShortBlock();
        reader.SkipShortBlock();
        reader.SkipShortBlock();
        reader.SkipShortBlock();
        Changes = reader.List(changeCount, _ => ReadChange(reader));
        reader.Take(reader.UInt32());
        if (reader.Left != 0)
        {
            throw new InvalidDataException($"The save's records end {reader.Left} bytes before the list of IDs.");
        }
    }

    public OblivionSaveFile File { get; }

    public uint World { get; }

    public int GridX { get; }

    public int GridY { get; }

    public uint Cell { get; }

    public Vector3 Position { get; }

    public List<(uint Record, float Value)> Variables { get; }

    /// <summary>How many of each person or kind of creature have died.</summary>
    public List<(uint Record, ushort Count)> Deaths { get; }

    public List<OblivionMadeRecord> MadeRecords { get; }

    public List<OblivionChange> Changes { get; }

    public List<uint> VisitedWorldspaces { get; }

    /// <summary>Reads the save to its end.</summary>
    /// <exception cref="InvalidDataException">The save is damaged.</exception>
    public static OblivionSaveContents Read(OblivionSaveFile file) => new(file);

    /// <summary>The plugin a record comes from and its ID inside it; null for a record the game made.</summary>
    public (string Plugin, uint LocalId)? Origin(uint formId) =>
        (int)(formId >> 24) is var index && index < File.Plugins.Count ? (File.Plugins[index], formId & 0xFFFFFF) : null;

    public OblivionSaveReader Open(OblivionChange change) =>
        new(File.Bytes, change.Start, change.Start + change.Length, _ids);

    /// <summary>What the save changes about a placed object, person or creature.</summary>
    public OblivionSavedReference ReadReference(OblivionChange change)
    {
        var isActor = change.Type != OblivionChange.PlacedObject;
        var reference = OblivionSavedReference.Read(Open(change), change.Flags, isActor);
        if (change.Type != OblivionChange.PlacedCreature || reference.Unread is null)
        {
            return reference;
        }

        // The save does not tell a horse from another creature: the reading that ends with the record is the right one.
        var horse = OblivionSavedReference.Read(Open(change), change.Flags, isActor, isHorse: true);
        return horse.Unread is null ? horse : reference;
    }

    /// <summary>The player's reference, or null when the save does not hold it.</summary>
    /// <exception cref="InvalidDataException">The record holds a part that is not known.</exception>
    public OblivionSavedPlayer? ReadPlayer() => Find(OblivionSavedPlayer.Reference, OblivionChange.PlacedPerson) is { } change
        ? OblivionSavedPlayer.Read(Open(change), change.Flags, File.MinorVersion)
        : null;

    /// <summary>The player's base record as far as the save changes it.</summary>
    public OblivionSavedActorBase? ReadPlayerBase() => Find(OblivionSavedPlayer.Base, OblivionChange.Person) is { } change
        ? OblivionSavedActorBase.Read(Open(change), change.Flags, isPerson: true)
        : null;

    private OblivionChange? Find(uint formId, byte type)
    {
        foreach (var change in Changes)
        {
            if (change.FormId == formId && change.Type == type)
            {
                return change;
            }
        }

        return null;
    }

    private static OblivionChange ReadChange(OblivionSaveReader reader)
    {
        var (formId, type, flags, _, length) =
            (reader.UInt32(), reader.Byte(), reader.UInt32(), reader.Byte(), reader.UInt16());
        var change = new OblivionChange(formId, type, flags, reader.Position, length);
        reader.Take(length);
        return change;
    }
}
