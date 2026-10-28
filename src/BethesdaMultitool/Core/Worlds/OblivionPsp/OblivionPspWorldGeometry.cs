using BethesdaMultitool.Core.Formats.RenderWare;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     A zone's render world loaded for a view: the decoded <see cref="RwWorld" />, each material's decoded texture
///     (<see cref="OblivionPspWorldTextures" />) bound through the zone's texture chain (<see cref="Chain" />), the zone's
///     world lights (<see cref="OblivionPspWorldLights" />) and which of them light each sector, and the zone's placed
///     objects (<see cref="Objects" />). Both the 2D map and the scene's model are built from it, so the source keeps the
///     last one loaded.
/// </summary>
/// <param name="Zone">The zone.</param>
/// <param name="World">The decoded render world.</param>
/// <param name="Materials">One texture resolution per world material, index-aligned.</param>
/// <param name="Lights">The zone's lights, read from its entry's light entities with its pack's layout.</param>
/// <param name="SectorLighting">
///     Each sector's lighting, index-aligned with the world's sectors (all unlit when the world lacks flag 0x20).
/// </param>
/// <param name="Chain">The zone's texture chain, which the world's and the placed objects' names bind through.</param>
internal sealed record OblivionPspWorldGeometry(
    OblivionPspWorldZone Zone,
    RwWorld World,
    IReadOnlyList<OblivionPspMaterialTexture> Materials,
    OblivionPspWorldLights Lights,
    IReadOnlyList<OblivionPspSectorLighting> SectorLighting,
    OblivionPspTextureChain Chain)
{
    /// <summary>
    ///     The zone's placed objects (<see cref="OblivionPspPlacedObjectSet" />), their textures resolved through the same
    ///     zone resolver as the world's; empty for a zone without any.
    /// </summary>
    public OblivionPspPlacedObjectSet Objects { get; init; } = OblivionPspPlacedObjectSet.Empty;

    /// <summary>
    ///     The distinct problems of the materials' textures that the game may draw otherwise (Unresolved and Undecodable),
    ///     in material order.
    /// </summary>
    public IReadOnlyList<string> GetTextureProblems() => Materials
        .Where(static material => material.Outcome is OblivionPspTextureOutcome.Unresolved or
            OblivionPspTextureOutcome.Undecodable)
        .Select(static material => material.Problem).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>
    ///     The distinct texts of the materials' names that no dictionary live when the zone loads holds (Unbound): drawn
    ///     untextured, as the game draws them; in material order.
    /// </summary>
    public IReadOnlyList<string> GetUnboundTextures() => Materials
        .Where(static material => material.Outcome == OblivionPspTextureOutcome.Unbound)
        .Select(static material => material.Problem).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>
    ///     The distinct warnings of bindings found after a part of the chain that does not read, in material order.
    /// </summary>
    public IReadOnlyList<string> GetBindingWarnings() => Materials
        .Select(static material => material.Warning).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>Reads the zone's entry again and decodes its render world, textures, lights and placed objects.</summary>
    /// <param name="install">The install.</param>
    /// <param name="zone">The zone, which offers a view.</param>
    /// <param name="persistent">The pack's persistent dictionaries, read once with the catalog: the chain's tail.</param>
    /// <param name="elsewhere">For a missing texture name, the other zone entries that hold it.</param>
    /// <param name="cancellationToken">Observed between steps.</param>
    /// <returns>The geometry.</returns>
    /// <exception cref="ArgumentException">The zone offers no view.</exception>
    /// <exception cref="InvalidDataException">The entry changed since the catalog read it and no longer reads.</exception>
    public static OblivionPspWorldGeometry Load(OblivionPspWorldInstall install, OblivionPspWorldZone zone,
        OblivionPspPersistentDictionaries persistent, Func<string, IReadOnlyList<string>> elsewhere,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(persistent);
        ArgumentNullException.ThrowIfNull(elsewhere);
        if (!zone.HasView)
        {
            throw new ArgumentException("The zone offers no view: " + zone.Refusal, nameof(zone));
        }

        var bytes = install.Read(zone.Entry);
        zone.ContentReceipt.RequireSameContent(bytes);
        cancellationToken.ThrowIfCancellationRequested();
        var world = RwWorldReader.TryRead(zone.WorldPayload(bytes), out var error, cancellationToken) ??
                    throw new InvalidDataException("The world of " + zone.EntryName + " no longer reads: " + error);
        var own = new List<OblivionPspLiveDictionary>(zone.Dictionaries.Count);
        for (var index = 0; index < zone.Dictionaries.Count; index++)
        {
            var resource = zone.Dictionaries[index];
            var dictionary = OblivionPspWorldTextures.ReadDictionary(install, zone.Entry, bytes, resource,
                out var dictionaryError);
            own.Add(OblivionPspLiveDictionary.Own(zone.EntryName, index, resource, dictionary, dictionaryError));
        }

        OblivionPspLiveDictionary? loose = null;
        if (zone.LooseDictionary is { } looseEntry)
        {
            var looseBytes = install.Read(looseEntry);
            zone.LooseDictionaryReceipt.RequireSameContent(looseBytes);
            var dictionary = OblivionPspWorldTextures.ReadLooseDictionary(install, looseEntry, looseBytes,
                out var looseError);
            loose = OblivionPspLiveDictionary.Loose(looseEntry.Name, dictionary, looseError);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var chain = OblivionPspTextureChain.For(zone.EntryName, own, persistent, loose);
        var textures = new OblivionPspZoneTextures(chain, elsewhere);
        var materials = OblivionPspWorldTextures.Resolve(world, textures, cancellationToken);
        var lights = OblivionPspWorldLights.Read(zone.Entities, zone.LightLayout);
        var sectors = world.Sectors.Select(sector => lights.Gather(world.Flags, sector.Inf, sector.Sup)).ToArray();
        var objects = OblivionPspPlacedObjectSet.Read(zone, bytes, textures, lights, cancellationToken);
        return new OblivionPspWorldGeometry(zone, world, materials, lights, sectors, chain) { Objects = objects };
    }
}
