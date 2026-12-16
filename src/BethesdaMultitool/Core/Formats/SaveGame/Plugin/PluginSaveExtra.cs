namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>An extra of a reference or of a carried item.</summary>
/// <param name="Type">The game's number for it.</param>
/// <param name="Name">The game's name for it, without its "Extra".</param>
/// <param name="Values">Its values in stored order; a list stands in it as one value.</param>
internal sealed record PluginSaveExtra(byte Type, string Name, IReadOnlyList<object?> Values)
{
    public const byte Worn = 0x16;
    public const byte WornLeft = 0x17;
    public const byte Ownership = 0x21;
    public const byte Count = 0x24;
    public const byte Health = 0x25;
    public const byte Charge = 0x28;
    public const byte ObjectInstance = 0x35;
    public const byte Poison = 0x3E;
    public const byte Favorite = 0x49;
    public const byte DisplayName = 0x99;
    public const byte Enchantment = 0x9B;
    public const byte Soul = 0x9C;

    /// <summary>The first value as <typeparamref name="T" />, or null when it is none.</summary>
    public T? First<T>() where T : struct => Values.Count > 0 && Values[0] is T value ? value : null;
}
