using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Actors;

/// <summary>Indexes concrete item identities and snapshot global values once per actor inspector.</summary>
internal sealed class ActorInventoryIndex
{
    private readonly Dictionary<uint, float> _globals = [];
    private readonly HashSet<uint> _items = [];
    private readonly HashSet<uint> _armor = [];

    /// <summary>Indexes known inventory record families and preserves final global overrides.</summary>
    /// <param name="records">The inspector's parsed source snapshot, which must remain unchanged.</param>
    /// <param name="cancellationToken">Cancellation checked for each indexed record.</param>
    /// <param name="capturedGlobals">Optional validated, source-bound Skyrim global values for this exact preview.</param>
    internal ActorInventoryIndex(RecordCollection records, CancellationToken cancellationToken,
        IReadOnlyDictionary<uint, float>? capturedGlobals = null)
    {
        foreach (var global in records.Globals)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _globals[global.FormId] = global.Value;
        }
        if (capturedGlobals is not null)
        {
            foreach (var (id, value) in capturedGlobals)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _globals[id] = value;
            }
        }
        var ids = records.Weapons.Select(item => item.FormId)
            .Concat(records.Armor.Select(item => item.FormId)).Concat(records.Ammo.Select(item => item.FormId))
            .Concat(records.Books.Select(item => item.FormId)).Concat(records.Consumables.Select(item => item.FormId))
            .Concat(records.MiscItems.Select(item => item.FormId)).Concat(records.Keys.Select(item => item.FormId))
            .Concat(records.Notes.Select(item => item.FormId)).Concat(records.WeaponMods.Select(item => item.FormId))
            .Concat(records.Ingredients.Select(item => item.FormId)).Concat(records.Lights.Select(item => item.FormId))
            .Concat(records.CaravanCards.Select(item => item.FormId)).Concat(records.CaravanMoney.Select(item => item.FormId))
            .Concat(records.GenericRecords.Where(item => item.RecordType is "SLGM" or "CLOT" or "APPA" or "CHIP"
                or "WEAP" or "ARMO" or "AMMO" or "BOOK" or "ALCH" or "MISC" or "KEYM" or "NOTE"
                or "IMOD" or "INGR" or "LIGH" or "CCRD" or "CMNY" ||
                records.Game == BethesdaGame.Skyrim && item.RecordType == "SCRL").Select(item => item.FormId));
        foreach (var id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _items.Add(id);
        }
        foreach (var id in records.Armor.Select(item => item.FormId)
            .Concat(records.GenericRecords.Where(item => item.RecordType == "ARMO").Select(item => item.FormId)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            _armor.Add(id);
        }
    }

    /// <summary>Checks whether the parsed snapshot contains a supported concrete inventory record.</summary>
    /// <param name="formId">Resolved item identity.</param>
    /// <returns>True for a known concrete item; list and missing identities return false.</returns>
    internal bool Contains(uint formId) => _items.Contains(formId);

    /// <summary>Only concrete ARMO records may become a Skyrim generated default-outfit leaf.</summary>
    internal bool ContainsArmor(uint formId) => _armor.Contains(formId);

    /// <summary>Reads an authored global value without substituting a script or live runtime value.</summary>
    /// <param name="formId">Global record identity.</param>
    /// <param name="value">The raw parsed value, which the generator must validate.</param>
    /// <returns>Whether the final source snapshot contains the global.</returns>
    internal bool TryGetGlobal(uint formId, out float value) => _globals.TryGetValue(formId, out value);
}
