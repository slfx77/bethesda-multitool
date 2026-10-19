using BethesdaMultitool.Core.Formats.RenderWare;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     A zone's render world loaded for a view: the decoded <see cref="RwWorld" />, each material's decoded texture
///     (<see cref="OblivionPspWorldTextures" />), the zone's world lights (<see cref="OblivionPspWorldLights" />) and which
///     of them light each sector, and the zone's placed objects (<see cref="Objects" />). Both the 2D map and the scene's
///     model are built from it, so the source keeps the last one loaded.
/// </summary>
/// <param name="Zone">The zone.</param>
/// <param name="World">The decoded render world.</param>
/// <param name="Materials">One texture resolution per world material, index-aligned.</param>
/// <param name="Lights">The zone's lights, read from its entry's light entities with its pack's layout.</param>
/// <param name="SectorLighting">
///     Each sector's lighting, index-aligned with the world's sectors (all unlit when the world lacks flag 0x20).
/// </param>
internal sealed record OblivionPspWorldGeometry(
    OblivionPspWorldZone Zone,
    RwWorld World,
    IReadOnlyList<OblivionPspMaterialTexture> Materials,
    OblivionPspWorldLights Lights,
    IReadOnlyList<OblivionPspSectorLighting> SectorLighting)
{
    /// <summary>
    ///     The zone's placed objects (<see cref="OblivionPspPlacedObjectSet" />), their textures resolved through the same
    ///     zone resolver as the world's; empty for a zone without any.
    /// </summary>
    public OblivionPspPlacedObjectSet Objects { get; init; } = OblivionPspPlacedObjectSet.Empty;

    /// <summary>The distinct problems of the materials' textures, in material order.</summary>
    public IReadOnlyList<string> GetTextureProblems() => Materials.Select(static material => material.Problem)
        .OfType<string>().Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>Reads the zone's entry again and decodes its render world, textures, lights and placed objects.</summary>
    /// <param name="install">The install.</param>
    /// <param name="zone">The zone, which offers a view.</param>
    /// <param name="elsewhere">For a missing texture name, the other zone entries that hold it.</param>
    /// <param name="cancellationToken">Observed between steps.</param>
    /// <returns>The geometry.</returns>
    /// <exception cref="ArgumentException">The zone offers no view.</exception>
    /// <exception cref="InvalidDataException">The entry changed since the catalog read it and no longer reads.</exception>
    public static OblivionPspWorldGeometry Load(OblivionPspWorldInstall install, OblivionPspWorldZone zone,
        Func<string, IReadOnlyList<string>> elsewhere, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(elsewhere);
        if (!zone.HasView)
        {
            throw new ArgumentException("The zone offers no view: " + zone.Refusal, nameof(zone));
        }

        var bytes = install.Read(zone.Entry);
        cancellationToken.ThrowIfCancellationRequested();
        var world = RwWorldReader.TryRead(zone.WorldPayload(bytes), out var error, cancellationToken) ??
                    throw new InvalidDataException("The world of " + zone.EntryName + " no longer reads: " + error);
        var dictionaries = new List<RwPspTextureDictionary>(zone.Dictionaries.Count);
        foreach (var resource in zone.Dictionaries)
        {
            if (OblivionPspWorldTextures.ReadDictionary(install, zone.Entry, bytes, resource, out _) is { } dictionary)
            {
                dictionaries.Add(dictionary);
            }
        }

        RwPspTextureDictionary? loose = null;
        if (zone.LooseDictionary is { } looseEntry)
        {
            loose = OblivionPspWorldTextures.ReadLooseDictionary(install, looseEntry, install.Read(looseEntry), out _);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var textures = new OblivionPspZoneTextures(dictionaries, loose, elsewhere);
        var materials = OblivionPspWorldTextures.Resolve(world, textures, cancellationToken);
        var lights = OblivionPspWorldLights.Read(zone.Entities, zone.LightLayout);
        var sectors = world.Sectors.Select(sector => lights.Gather(world.Flags, sector.Inf, sector.Sup)).ToArray();
        var objects = OblivionPspPlacedObjectSet.Read(zone, bytes, textures, lights, cancellationToken);
        return new OblivionPspWorldGeometry(zone, world, materials, lights, sectors) { Objects = objects };
    }
}
