namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>An effect that works on an actor when the game saves: the spell, enchantment or potion and which of its effects.</summary>
/// <param name="Source">The record the effect comes from.</param>
/// <param name="Index">The effect's place in that record, from 0.</param>
internal readonly record struct OblivionActiveEffect(uint Source, byte Index)
{
    /// <summary>Each entry states the length of its own data, which is not read further.</summary>
    public static List<OblivionActiveEffect> ReadList(OblivionSaveReader reader) => reader.ShortList(item =>
    {
        var length = item.UInt16();
        var effect = new OblivionActiveEffect(item.Id(), item.Byte());
        item.Take(length);
        return effect;
    });
}
