using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>One effect of a <see cref="PluginMadeItem" />.</summary>
/// <param name="Effect">The magic effect's record.</param>
/// <param name="Magnitude">Its strength.</param>
/// <param name="Duration">Its length in seconds.</param>
/// <param name="Area">Its radius in feet.</param>
internal readonly record struct PluginMadeEffect(SaveRefId Effect, float Magnitude, uint Duration, uint Area);

/// <summary>
///     A potion, a poison or an enchantment that someone made in play, so that no plugin holds it.
///     <para>
///         Skyrim's global block 4 (<c>BGSCreatedObjectManager::SaveGame</c> in TESV.exe) is four lists: weapon
///         enchantments, armor enchantments, potions and poisons. Fallout 4 writes none.
///     </para>
/// </summary>
/// <param name="Record">Its ID, which the game gave it.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Uses">How many things refer to it.</param>
/// <param name="Effects">What it does.</param>
internal sealed record PluginMadeItem(SaveRefId Record, string Kind, uint Uses, IReadOnlyList<PluginMadeEffect> Effects)
{
    private static readonly string[] Kinds = ["weapon enchantment", "armor enchantment", "potion", "poison"];

    internal static List<PluginMadeItem> ReadAll(PluginSaveReader reader) =>
        [.. Kinds.SelectMany(kind => reader.List(item => Read(item, kind)))];

    private static PluginMadeItem Read(PluginSaveReader reader, string kind) =>
        new(reader.Record(), kind, reader.UInt32(), reader.List(ReadEffect));

    private static PluginMadeEffect ReadEffect(PluginSaveReader reader)
    {
        var effect = new PluginMadeEffect(reader.Record(), reader.Single(), reader.UInt32(), reader.UInt32());

        // What the effect adds to the price.
        reader.Single();
        return effect;
    }
}
