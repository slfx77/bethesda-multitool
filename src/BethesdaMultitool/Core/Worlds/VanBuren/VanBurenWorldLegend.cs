using System.Numerics;
using BethesdaMultitool.Core.Rendering.Level2D;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>The marker categories of a Van Buren map and the ids of its elements.</summary>
internal static class VanBurenWorldLegend
{
    /// <summary>A creature or person (<c>.CRT</c>).</summary>
    public const int Critter = 0;

    /// <summary>A door (<c>.DOR</c>).</summary>
    public const int Door = 1;

    /// <summary>A container (<c>.CON</c>).</summary>
    public const int Container = 2;

    /// <summary>A usable object (<c>.USE</c>).</summary>
    public const int Usable = 3;

    /// <summary>An item, weapon, armor or ammunition.</summary>
    public const int Item = 4;

    /// <summary>Any other template.</summary>
    public const int OtherEntity = 5;

    /// <summary>An entry point.</summary>
    public const int EntryPoint = 6;

    /// <summary>An area map note.</summary>
    public const int Note = 7;

    /// <summary>A trigger area.</summary>
    public const int Trigger = 8;

    /// <summary>A map effect.</summary>
    public const int Effect = 9;

    /// <summary>A placed sound.</summary>
    public const int Sound = 10;

    /// <summary>A way-point path.</summary>
    public const int Path = 11;

    /// <summary>A navigation point.</summary>
    public const int NavPoint = 12;

    /// <summary>The element family of entities.</summary>
    public const int EntityFamily = 1;

    /// <summary>The element family of entry points.</summary>
    public const int EntryPointFamily = 2;

    /// <summary>The element family of notes.</summary>
    public const int NoteFamily = 3;

    /// <summary>The element family of triggers.</summary>
    public const int TriggerFamily = 4;

    /// <summary>The element family of effects.</summary>
    public const int EffectFamily = 5;

    /// <summary>The element family of sounds.</summary>
    public const int SoundFamily = 6;

    /// <summary>The element family of paths.</summary>
    public const int PathFamily = 7;

    /// <summary>The element family of navigation points.</summary>
    public const int NavPointFamily = 8;

    /// <summary>A level's own geometry in the 3D view; <see cref="TryDecode" /> does not take it.</summary>
    public const ulong SceneElement = 9UL << 56;

    private const ulong OrdinalMask = 0x00FF_FFFF_FFFF_FFFFUL;

    /// <summary>The categories, by the constants above.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("van-buren.critter", "Creatures and people", Template(".CRT")),
        new MapCategory("van-buren.door", "Doors", Template(".DOR")),
        new MapCategory("van-buren.container", "Containers", Template(".CON")),
        new MapCategory("van-buren.usable", "Usable objects", Template(".USE")),
        new MapCategory("van-buren.item", "Items", Template(".ITM")),
        new MapCategory("van-buren.entity", "Other objects", Template(string.Empty)),
        new MapCategory("van-buren.entry", "Entry points", Swatch(90, 255, 90)),
        new MapCategory("van-buren.note", "Area map notes", Swatch(255, 255, 255)),
        new MapCategory("van-buren.trigger", "Triggers", Swatch(255, 200, 40)),
        new MapCategory("van-buren.effect", "Effects", Swatch(255, 150, 60)),
        new MapCategory("van-buren.sound", "Sounds", Swatch(255, 230, 90)),
        new MapCategory("van-buren.path", "Paths", Swatch(220, 120, 255)),
        new MapCategory("van-buren.nav", "Navigation points", Swatch(80, 220, 220))
    ]);

    /// <summary>The category of an entity, by its template's extension.</summary>
    /// <param name="template">The template, for example <c>CrittersCow.CRT</c>.</param>
    /// <returns>The category.</returns>
    public static int Category(string template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return System.IO.Path.GetExtension(template).ToUpperInvariant() switch
        {
            ".CRT" => Critter,
            ".DOR" => Door,
            ".CON" => Container,
            ".USE" => Usable,
            ".ITM" or ".WEA" or ".ARM" or ".AMO" => Item,
            _ => OtherEntity
        };
    }

    /// <summary>The color of a category.</summary>
    /// <param name="category">The category.</param>
    /// <returns>Its color.</returns>
    public static Vector4 Color(int category)
    {
        return Legend.Categories[category].Color;
    }

    /// <summary>An element's id.</summary>
    /// <param name="family">The element family.</param>
    /// <param name="ordinal">The position in the map's list of that kind.</param>
    /// <returns>The id.</returns>
    public static ulong Element(int family, int ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(family, EntityFamily);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(family, NavPointFamily);
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        return ((ulong)(uint)family << 56) | (uint)ordinal;
    }

    /// <summary>Takes an element's id apart.</summary>
    /// <param name="elementId">The id.</param>
    /// <param name="family">The element family.</param>
    /// <param name="ordinal">The position in the map's list.</param>
    /// <returns>Whether the id is one of <see cref="Element" />'s.</returns>
    public static bool TryDecode(ulong elementId, out int family, out int ordinal)
    {
        family = (int)(elementId >> 56);
        var position = elementId & OrdinalMask;
        ordinal = position <= int.MaxValue ? (int)position : -1;
        return family is >= EntityFamily and <= NavPointFamily && ordinal >= 0;
    }

    private static Vector4 Template(string extension)
    {
        var (red, green, blue) = VanBurenMapLevel2DSource.EntityColour(extension);
        return Swatch(red, green, blue);
    }

    private static Vector4 Swatch(byte red, byte green, byte blue)
    {
        return new Vector4(red / 255f, green / 255f, blue / 255f, 1f);
    }
}
