namespace BethesdaMultitool.Core.Formats.Tactics;

/// <summary>
///     The <c>Display Name</c> keys of a mission's units as the speech window's portrait takes them
///     (TAC-SPEAKER-PICTURE, TestOutput/matrix-plan-20261116/TAC-SPEAKER-PICTURE read section 2: <c>FUN_004bc020</c>
///     builds <c>gui/char/</c> and the string at entity +0x152 at <c>0x4bc0c5</c>, which the base entity's
///     registration <c>FUN_005e3450</c> names <c>Display Name</c>; never <c>customName</c>, the <c>Tag Name</c> or the
///     text <c>name_KEY</c> resolves to). A unit property's reach names its entity by slot; a trigger action's selector
///     names every entity whose <c>Tag Name</c> equals it (ordinal, in slot order), as the view's speakers do
///     (<see cref="TacticsSpeechPlay.Speakers" />). A unit whose bag holds no <c>Display Name</c> gives an empty key,
///     which opens no picture. Every value is a copy; the world goes once the mission is read.
/// </summary>
internal sealed class TacticsUnitDisplayNames
{
    /// <summary>Entity slot to its Display Name (empty for none).</summary>
    private readonly Dictionary<int, string> _bySlot;

    /// <summary>Tag Name (ordinal) to the Display Names of the entities that carry it, in slot order.</summary>
    private readonly Dictionary<string, List<string>> _byTag;

    private TacticsUnitDisplayNames(Dictionary<int, string> bySlot, Dictionary<string, List<string>> byTag)
    {
        _bySlot = bySlot;
        _byTag = byTag;
    }

    /// <summary>
    ///     The keys of every entity of a mission (all of them, as the read's census walked every bag with a
    ///     <c>Tag Name</c>): its first <c>Display Name</c> property by its slot, and under its first <c>Tag Name</c>
    ///     property's text when that is not empty.
    /// </summary>
    /// <param name="entities">The mission's entities (TacticsMissionWorld.Entities).</param>
    /// <returns>The keys.</returns>
    public static TacticsUnitDisplayNames Of(IReadOnlyList<TacticsWorldEntity> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);
        var bySlot = new Dictionary<int, string>();
        var byTag = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var entity in entities)
        {
            var name = entity.DisplayName ?? string.Empty;
            bySlot.TryAdd(entity.Slot, name);
            var tag = TagOf(entity);
            if (tag.Length == 0)
            {
                continue;
            }

            if (!byTag.TryGetValue(tag, out var names))
            {
                names = [];
                byTag[tag] = names;
            }

            names.Add(name);
        }

        return new TacticsUnitDisplayNames(bySlot, byTag);
    }

    /// <summary>
    ///     The Display Name keys of the units <paramref name="reaches" /> name: a unit property's (no trigger) by its
    ///     slot, an action's by its unit selector through the Tag Names (a selector no entity carries adds nothing);
    ///     distinct (ordinal), in reach order.
    /// </summary>
    /// <param name="reaches">The reaches whose units say the node.</param>
    /// <returns>The keys; an empty key for a unit with no Display Name.</returns>
    public List<string> NamesOf(List<TacticsSpeechReach> reaches)
    {
        ArgumentNullException.ThrowIfNull(reaches);
        var names = new List<string>();
        foreach (var reach in reaches)
        {
            if (reach.Trigger is null)
            {
                if (_bySlot.TryGetValue(reach.Slot, out var name))
                {
                    AddDistinct(names, name);
                }

                continue;
            }

            if (_byTag.TryGetValue(reach.Unit, out var tagged))
            {
                foreach (var name in tagged)
                {
                    AddDistinct(names, name);
                }
            }
        }

        return names;
    }

    /// <summary>Adds a key unless the list holds it (List.Contains compares strings ordinally).</summary>
    private static void AddDistinct(List<string> names, string name)
    {
        if (!names.Contains(name))
        {
            names.Add(name);
        }
    }

    /// <summary>The text of an entity's first <c>Tag Name</c> (TacticsCursor.PropertyText); empty for none.</summary>
    private static string TagOf(TacticsWorldEntity entity)
    {
        foreach (var property in entity.Properties)
        {
            if (string.Equals(property.Name, TacticsMissionSpeech.TagNameProperty, StringComparison.Ordinal))
            {
                return TacticsCursor.PropertyText(property);
            }
        }

        return string.Empty;
    }
}
