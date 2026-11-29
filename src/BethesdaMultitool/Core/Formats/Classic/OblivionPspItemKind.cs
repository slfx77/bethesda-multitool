using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The <c>InGame</c> lines of an Oblivion PSP item record: what the game does with the item, one line per part, each
///     only for the builds its rule was read for (docs/formats/reference/oblivion-psp.md, "Oblivion PSP: items, rules and
///     icons", the rule table). Every test compares the item's STORED class, category or name hash with the fold of the
///     program's name (<see cref="OblivionPspItemRules.HashOf" />), never the text.
/// </summary>
internal static class OblivionPspItemKind
{
    private const string Weapons = "WEAPONS";
    private const string Apparel = "APPAREL";
    private const string Ingredients = "INGREDIENTS";
    private const string Potions = "POTIONS";
    private const string Ammo = "AMMO";
    private const string Shield = "SHIELD";
    private const string Armour = "ARMOUR";
    private const string Misc = "MISC";
    private const string Torch = "TORCH";
    private const string GoldCoin = "GOLDCOIN";
    private const string BowHanded = "BOW_HANDED_WEAPON";
    private const string TouchMagic = "TOUCHMAGIC";

    /// <summary>The armor weight from which the heavy armor rule runs (item rule 4, 2007-1-31).</summary>
    private const int HeavyArmourWeight = 126;

    private static readonly string[] MagicClasses = ["TARGETMAGIC", "TOUCHMAGIC", "SELFMAGIC"];
    private static readonly string[] BooksGroup = ["BOOKS", "KEYS", "STONES", Misc];

    private static readonly string[] Schools =
        ["ALTERATION", "CONJURATION", "DESTRUCTION", "ILLUSION", "MYSTICISM", "RESTORATION"];

    private static readonly string[] TwoHandedOrBow = ["TWO_HANDED_BLADE", "TWO_HANDED_BLUNT", BowHanded];

    /// <summary>
    ///     The lines, in order: the inventory group, what using it does, the level test, the strike or shot, the cast, the
    ///     armor rule, the shield rule; one not-read line when the reading may not be used. At most 7 lines.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="reading">The record's reading.</param>
    /// <param name="rules">The record's citations.</param>
    /// <returns>The lines.</returns>
    public static string[] InGameLines(OblivionPspItem item, OblivionPspItemReading reading,
        OblivionPspItemCitations rules)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(rules);
        if (!reading.Read)
        {
            return ["What the game does with this item: " + reading.NotRead + "."];
        }

        var lines = new List<string>(7);
        AddIfAny(lines, GroupLine(item, reading, rules));
        AddIfAny(lines, UseLine(item, reading, rules));
        if (reading.Reads(OblivionPspItemRule.Numbers))
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture,
                $"It is used from the inventory only at a player level of at least {item.LevelNeeded} ({rules.Cite(OblivionPspItemRule.Numbers)})."));
        }

        AddIfAny(lines, StrikeLine(item, reading, rules));
        AddIfAny(lines, CastLine(item, reading, rules));
        AddIfAny(lines, ArmourLine(item, reading, rules));
        if (reading.Reads(OblivionPspItemRule.Shield) && Is(item.Class, Shield))
        {
            lines.Add("When its wearer takes damage, the armor rating used for the shield is the worn armor's, not this item's (" +
                      rules.Cite(OblivionPspItemRule.Shield) + ").");
        }

        return [.. lines];
    }

    /// <summary>The inventory group line (the tab rule), or null when the reading may not be used.</summary>
    /// <param name="item">The item.</param>
    /// <param name="reading">The record's reading.</param>
    /// <param name="rules">The record's citations.</param>
    /// <returns>The line, or null.</returns>
    internal static string? GroupLine(OblivionPspItem item, OblivionPspItemReading reading,
        OblivionPspItemCitations rules)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(rules);
        if (!reading.Read)
        {
            return null;
        }

        if (!reading.Reads(OblivionPspItemRule.Tabs))
        {
            return "Which inventory group lists it: " + OblivionPspItemRules.NotReadForBuild + ".";
        }

        string? group = null;
        if (Is(item.Category, Weapons))
        {
            group = "the WEAPONS group";
        }
        else if (Is(item.Category, Apparel))
        {
            group = "the APPAREL group";
        }
        else if (Is(item.Category, Ingredients) || Is(item.Category, Potions))
        {
            group = "the INGREDIENTS and POTIONS group";
        }
        else if (IsAny(item.Category, BooksGroup))
        {
            group = "the BOOKS, KEYS, STONES and MISC group";
        }
        else if (IsAny(item.Category, Schools))
        {
            if (reading.ReadsSpellClassFilter && !IsAny(item.Class, MagicClasses))
            {
                return "The inventory never lists it: its category is a school and its class is not TARGETMAGIC, TOUCHMAGIC or SELFMAGIC (" +
                       rules.Cite(OblivionPspItemRule.Tabs) + ").";
            }

            if (reading.Program == OblivionPspItemProgram.January31 && !IsAny(item.Class, MagicClasses))
            {
                // Every 2007-1-31 spell list compares the category only (the tab rule's one-reader part).
                return "The inventory lists it in the spells group; its class is not compared (" +
                       rules.Cite(OblivionPspItemRule.Tabs) + ").";
            }

            group = "the spells group";
        }

        if (group is null)
        {
            return "The inventory never lists it (" + rules.Cite(OblivionPspItemRule.Tabs) + ").";
        }

        if (reading.ReadsCoinRule && Is(item.Name, GoldCoin))
        {
            if (reading.Program == OblivionPspItemProgram.April27)
            {
                return "The inventory lists it in " + group +
                       " only when a flag of the menu is set, which the menu's own data sets; which menus set it is not read (" +
                       rules.Cite(OblivionPspItemRule.Tabs) + ").";
            }

            // The 2007-1-31 coin test was read in the walk of the MISC group only.
            if (IsAny(item.Category, BooksGroup))
            {
                return "The inventory lists it in " + group +
                       " only when two settings of the menu allow it; what they are is not read (" +
                       rules.Cite(OblivionPspItemRule.Tabs) + ").";
            }
        }

        return "The inventory lists it in " + group + " (" + rules.Cite(OblivionPspItemRule.Tabs) + ").";
    }

    /// <summary>The line of what using the item does (item rule 6), or null when the reading may not be used.</summary>
    /// <param name="item">The item.</param>
    /// <param name="reading">The record's reading.</param>
    /// <param name="rules">The record's citations.</param>
    /// <returns>The line, or null.</returns>
    internal static string? UseLine(OblivionPspItem item, OblivionPspItemReading reading,
        OblivionPspItemCitations rules)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(rules);
        if (!reading.Read)
        {
            return null;
        }

        if (!reading.ReadsUseTests)
        {
            return "What using it does: " + OblivionPspItemRules.NotReadForBuild + ".";
        }

        // The first test that holds decides (a POTIONS item of class AMMO is consumed); one line, never two parts.
        // 2007-4-27: the order of the tests and rule text 3 on use were read, not what each other test leads to.
        var tail = reading.ReadsUseTail;
        if (Is(item.Category, Potions) || Is(item.Category, Ingredients))
        {
            return tail
                ? "Using it consumes one and runs its rule text 3 (" + rules.Cite(OblivionPspItemRule.HashOnly) + ", " +
                  rules.Cite(OblivionPspItemRule.RuleTexts) + ")."
                : "Using it runs its rule text 3; whether one is consumed: not read for this build (" +
                  rules.Cite(OblivionPspItemRule.HashOnly) + ", " + rules.Cite(OblivionPspItemRule.RuleTexts) + ").";
        }

        if (Is(item.Class, Ammo))
        {
            return tail
                ? "Using it puts it in the ammo slot (" + rules.Cite(OblivionPspItemRule.HashOnly) + ")."
                : UseTest("class AMMO", rules);
        }

        if (Is(item.Category, Weapons))
        {
            if (!tail)
            {
                return UseTest("category WEAPONS", rules);
            }

            return IsAny(item.Class, TwoHandedOrBow)
                ? "Using it puts it in the weapon slot and empties the shield slot (" +
                  rules.Cite(OblivionPspItemRule.HashOnly) + ")."
                : "Using it puts it in the weapon slot (" + rules.Cite(OblivionPspItemRule.HashOnly) + ").";
        }

        if (Is(item.Class, Misc) && Is(item.Name, Torch))
        {
            return tail
                ? "Using it puts it in the weapon slot (" + rules.Cite(OblivionPspItemRule.HashOnly) + ")."
                : UseTest("class MISC named TORCH", rules);
        }

        if (Is(item.Category, Apparel) && Is(item.Class, Shield))
        {
            return tail
                ? "Using it puts it in the shield slot, only while the weapon held is one-handed (" +
                  rules.Cite(OblivionPspItemRule.HashOnly) + ")."
                : UseTest("class SHIELD", rules);
        }

        if (Is(item.Category, Apparel) && Is(item.Class, Armour))
        {
            return tail
                ? "Using it puts it in the armor slot (" + rules.Cite(OblivionPspItemRule.HashOnly) + ")."
                : UseTest("class ARMOUR", rules);
        }

        if (!tail)
        {
            return "What using it does: " + OblivionPspItemRules.NotReadForBuild + ".";
        }

        if (Is(item.Class, TouchMagic))
        {
            // The spell slot's setter tests SELFMAGIC or TARGETMAGIC; its outcome for TOUCHMAGIC was not read.
            return "Using it hands it to the spell slot, whose setter tests for SELFMAGIC or TARGETMAGIC; what it does with a TOUCHMAGIC item: not read for this build (" +
                   rules.Cite(OblivionPspItemRule.HashOnly) + ").";
        }

        return IsAny(item.Class, MagicClasses)
            ? "Using it puts it in the spell slot (" + rules.Cite(OblivionPspItemRule.HashOnly) + ")."
            : "Using it does nothing (" + rules.Cite(OblivionPspItemRule.HashOnly) + ").";
    }

    /// <summary>A 2007-4-27 use line: the use test that holds is named, what it leads to was not read.</summary>
    private static string UseTest(string test, OblivionPspItemCitations rules)
    {
        return "Using it takes the use test for " + test + ", the first that holds; what that test does: not read for this build (" +
               rules.Cite(OblivionPspItemRule.HashOnly) + ").";
    }

    private static string? StrikeLine(OblivionPspItem item, OblivionPspItemReading reading,
        OblivionPspItemCitations rules)
    {
        if (!reading.Reads(OblivionPspItemRule.Strike))
        {
            return null;
        }

        if (Is(item.Class, "ONE_HANDED_BLADE") || Is(item.Class, "TWO_HANDED_BLADE"))
        {
            return Hit("BLADE_HIT", "blade", rules);
        }

        if (Is(item.Class, "ONE_HANDED_BLUNT") || Is(item.Class, "TWO_HANDED_BLUNT"))
        {
            return Hit("BLUNT_HIT", "blunt", rules);
        }

        if (Is(item.Class, "NO_WEAPON"))
        {
            return Hit("UNARMED_HIT", "hand2hand", rules);
        }

        if (Is(item.Class, BowHanded))
        {
            return reading.ReadsBowHit
                ? "When a projectile it shoots hits, the projectile's rule text 3 runs, then the shooter's RM_UR_<rank>_MARKSMAN_HIT rule on the marksman skill (" +
                  rules.Cite(OblivionPspItemRule.Strike) + ")."
                : "What its shot does: " + OblivionPspItemRules.NotReadForBuild + ".";
        }

        // Only an AMMO item of category WEAPONS: the spell projectiles (a school category) are paired with spells.
        if (Is(item.Class, Ammo) && Is(item.Category, Weapons) && reading.ReadsBowHit)
        {
            return "When it hits as the projectile of a bow, its rule text 3 runs (" +
                   rules.Cite(OblivionPspItemRule.Strike) + ").";
        }

        return null;
    }

    private static string Hit(string action, string skill, OblivionPspItemCitations rules)
    {
        return "A strike with it runs its rule text 3, then the striker's RM_UR_<rank>_" + action + " rule on the " +
               skill + " skill, or STLTH_" + action + " when a test of the striker says so (" +
               rules.Cite(OblivionPspItemRule.Strike) + ").";
    }

    private static string? CastLine(OblivionPspItem item, OblivionPspItemReading reading,
        OblivionPspItemCitations rules)
    {
        if (!reading.ReadsUseTests || !IsAny(item.Class, MagicClasses))
        {
            return null;
        }

        var school = Array.Find(Schools, name => Is(item.Category, name));
        if (school is null)
        {
            return null;
        }

        if (!reading.ReadsUseTail)
        {
            return "What casting it does: " + OblivionPspItemRules.NotReadForBuild + ".";
        }

        if (Is(item.Class, TouchMagic))
        {
            // The 2007-1-31 spell slot's setter tests SELFMAGIC or TARGETMAGIC: no cast is stated for TOUCHMAGIC.
            return null;
        }

        // The data spells the conjuration action CONJOURATION_CAST (the rule table's names).
        var action = string.Equals(school, "CONJURATION", StringComparison.Ordinal) ? "CONJOURATION" : school;
        return "Casting it runs its rule text 3 on the caster and the caster's RM_UR_<rank>_" + action +
               "_CAST rule (" + rules.Cite(OblivionPspItemRule.HashOnly) + ", " +
               rules.Cite(OblivionPspItemRule.RuleTexts) + ").";
    }

    private static string? ArmourLine(OblivionPspItem item, OblivionPspItemReading reading,
        OblivionPspItemCitations rules)
    {
        if (!reading.ReadsNumberMeanings || !Is(item.Category, Apparel) || !Is(item.Class, Armour))
        {
            return null;
        }

        var heavy = item.Weight >= HeavyArmourWeight;
        var band = heavy ? "126 or more" : "under 126";
        var rule = heavy ? "RM_UR_HEAVY_ARMOUR_TAKE_DMG" : "RM_UR_LIGHT_ARMOUR_TAKE_DMG";
        var id = rules.Cite(OblivionPspItemRule.Numbers);
        return string.Create(CultureInfo.InvariantCulture,
            $"Worn, its weight {item.Weight} is {band}, so a hit on its wearer runs {rule} ({id}).");
    }

    private static bool Is(OblivionPspHashedName name, string programName)
    {
        return name.StoredHash == OblivionPspItemRules.HashOf(programName);
    }

    private static bool IsAny(OblivionPspHashedName name, string[] programNames)
    {
        foreach (var programName in programNames)
        {
            if (Is(name, programName))
            {
                return true;
            }
        }

        return false;
    }

    private static void AddIfAny(List<string> lines, string? line)
    {
        if (line is not null)
        {
            lines.Add(line);
        }
    }
}
