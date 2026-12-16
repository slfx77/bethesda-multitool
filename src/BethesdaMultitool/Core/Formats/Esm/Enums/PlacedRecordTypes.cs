namespace BethesdaMultitool.Core.Formats.Esm.Enums;

/// <summary>The record types that a cell's child groups place in the world, LAND, NAVM and PGRD aside.</summary>
internal static class PlacedRecordTypes
{
    /// <summary>An object, a person or a creature at a place: what the maps draw.</summary>
    /// <param name="signature">The record's signature.</param>
    internal static bool IsReference(string signature)
    {
        return signature is "REFR" or "ACHR" or "ACRE";
    }

    /// <summary>
    ///     A mine (PGRE), a projectile in flight (PMIS, PARW, PBEA, PFLA, PCBE, PCON, PBAR) or a hazard such as fire
    ///     and gas (PHZD). Their bases are PROJ and HAZD records.
    /// </summary>
    /// <param name="signature">The record's signature.</param>
    internal static bool IsHazard(string signature)
    {
        return signature is "PGRE" or "PHZD" or "PMIS" or "PARW" or "PBEA" or "PFLA" or "PCBE" or "PCON" or "PBAR";
    }

    /// <summary>Any of the above: a record with a base (NAME) and a place (DATA, six floats).</summary>
    /// <param name="signature">The record's signature.</param>
    internal static bool IsPlaced(string signature)
    {
        return IsReference(signature) || IsHazard(signature);
    }
}
