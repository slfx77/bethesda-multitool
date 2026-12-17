namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>
///     A change of what a container or an actor carries: the item, how many more or fewer than the plugins give, and the
///     extra data of each stack that has any.
/// </summary>
internal sealed record OblivionSavedItem(uint Record, int Count, List<List<OblivionExtra>> Stacks)
{
    public static List<OblivionSavedItem> ReadList(OblivionSaveReader reader) => reader.ShortList(Read);

    public static OblivionSavedItem Read(OblivionSaveReader reader) =>
        new(reader.Id(), reader.Int32(), reader.LongList(_ => OblivionExtra.ReadList(reader)));
}
