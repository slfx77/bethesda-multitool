using BethesdaMultitool.Core.Formats.RenderWare;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     A zone's render world loaded for a view: the decoded <see cref="RwWorld" /> and each material's decoded texture
///     (<see cref="OblivionPspWorldTextures" />). Both the 2D map and the scene's model are built from it, so the source
///     keeps the last one loaded.
/// </summary>
/// <param name="Zone">The zone.</param>
/// <param name="World">The decoded render world.</param>
/// <param name="Materials">One texture resolution per world material, index-aligned.</param>
internal sealed record OblivionPspWorldGeometry(
    OblivionPspWorldZone Zone,
    RwWorld World,
    IReadOnlyList<OblivionPspMaterialTexture> Materials)
{
    /// <summary>The distinct problems of the materials' textures, in material order.</summary>
    public IReadOnlyList<string> GetTextureProblems() => Materials.Select(static material => material.Problem)
        .OfType<string>().Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>Reads the zone's entry again and decodes its render world and textures.</summary>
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
        var materials = OblivionPspWorldTextures.Resolve(world, dictionaries, loose, elsewhere, cancellationToken);
        return new OblivionPspWorldGeometry(zone, world, materials);
    }
}
