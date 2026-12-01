namespace BethesdaMultitool.Core.Formats.Ddx;

/// <summary>
///     Which texture of an Oblivion Xbox 360 container a rebuild returns (<see cref="OblivionXboxTextureContainer" />).
/// </summary>
internal enum OblivionXboxTextureRole
{
    /// <summary>
    ///     The first texture stored: an XDDO's one texture, an XDDC's first diffuse name (the Assets tile's).
    /// </summary>
    FirstStored,

    /// <summary>
    ///     The diffuse texture named by <see cref="OblivionXboxTextureMember.Suffix" />: <c>""</c> the base (an XDDO's
    ///     one texture), else a variant such as <c>_black.dds</c>, matched ignoring case.
    /// </summary>
    Diffuse,

    /// <summary>
    ///     The PC <c>_n.dds</c>: companion kind 1 (X and Y), with companion kind 6 as its alpha when stored.
    /// </summary>
    Normal,

    /// <summary>The PC <c>_g.dds</c>: companion kind 5.</summary>
    Glow
}

/// <summary>
///     One texture of an Oblivion Xbox 360 container, addressed by role and, for a diffuse one, its suffix.
/// </summary>
/// <param name="Role">Which texture.</param>
/// <param name="Suffix">A diffuse texture's stored suffix (<c>""</c> for the base); empty for the other roles.</param>
internal readonly record struct OblivionXboxTextureMember(OblivionXboxTextureRole Role, string Suffix)
{
    /// <summary>The first texture the container stores.</summary>
    public static OblivionXboxTextureMember First { get; } = new(OblivionXboxTextureRole.FirstStored, string.Empty);

    /// <summary>The base diffuse texture: what a request for <c>x.dds</c> reads from <c>x.ddx</c>.</summary>
    public static OblivionXboxTextureMember Base { get; } = new(OblivionXboxTextureRole.Diffuse, string.Empty);

    /// <summary>The PC <c>_n.dds</c> of a set.</summary>
    public static OblivionXboxTextureMember NormalMap { get; } = new(OblivionXboxTextureRole.Normal, string.Empty);

    /// <summary>The PC <c>_g.dds</c> of a set.</summary>
    public static OblivionXboxTextureMember GlowMap { get; } = new(OblivionXboxTextureRole.Glow, string.Empty);

    /// <summary>A variant diffuse texture by its suffix, extension included (<c>_black.dds</c>).</summary>
    /// <param name="suffix">The suffix.</param>
    /// <returns>The member.</returns>
    public static OblivionXboxTextureMember Variant(string suffix)
    {
        ArgumentException.ThrowIfNullOrEmpty(suffix);
        return new OblivionXboxTextureMember(OblivionXboxTextureRole.Diffuse, suffix);
    }
}

/// <summary>A container path and the member of it that may stand for a requested PC texture name.</summary>
/// <param name="ContainerPath">The <c>.ddx</c> entry to read.</param>
/// <param name="Member">The texture of it to rebuild.</param>
internal readonly record struct OblivionXboxTextureCandidate(string ContainerPath, OblivionXboxTextureMember Member);

/// <summary>
///     The PC names an Oblivion Xbox 360 texture set (XDDC) answers to. The console archive names each set after its
///     base (<c>textures\creatures\horse\horse.ddx</c>) and holds inside it what the PC ships as separate files: the
///     variants (<c>horse_black.dds</c> is the set's <c>_Black.dds</c>), the normal map (<c>horse_n.dds</c>: kind 1
///     with kind 6) and the glow map (<c>x_g.dds</c>: kind 5). Measured by name over the whole archive (OB-X360-MEASURE
///     out/pc_names.txt): a PC file exists beside every kind 1 (<c>_n</c>, 3,378), every kind 6 (<c>_n</c>, 1,748) and
///     398 of the 399 kind 5 (<c>_g</c>); every XDDC diffuse name but 2 has its PC file, among them the 14 sets whose
///     first name is a variant (<c>brumawoodpost</c> holds only <c>_Dark.dds</c> and <c>_Grey.dds</c>, and the PC no
///     <c>brumawoodpost.dds</c>). No XDDO is named <c>_n</c>. How the console's own loader finds a member is not read
///     in its executable: this mapping is Inferred from the PC names the members stand for.
///     <para>
///         The candidates for a request the sources hold under neither its name nor its <c>.ddx</c> spelling, in order:
///         for a stem ending <c>_n</c> or <c>_g</c>, the stem without it as the set, its normal or glow map; then, from
///         the last underscore of the stem back, the part before it as the set and the rest as a variant's suffix
///         (<c>secunda_half_wan.dds</c> tries <c>secunda_half.ddx</c>, then <c>secunda.ddx</c>'s <c>_half_wan.dds</c>),
///         at most <see cref="MaximumVariantSplits" /> of them. A candidate container is read only when the sources
///         hold it, and counts only when it is a set that holds the member
///         (<see cref="OblivionXboxTextureSetLookup" />). Companion kinds 8 and 9 (4 textures each, beside which the PC
///         has <c>_hh.dds</c> and <c>_n.dds</c>) were not compared with those PC files (Unknown), and no name reaches
///         them.
///     </para>
/// </summary>
internal static class OblivionXboxTextureNames
{
    /// <summary>The most underscores of one stem tried as a set's variant split.</summary>
    public const int MaximumVariantSplits = 8;

    private const string RequestExtension = ".dds";
    private const string ContainerExtension = ".ddx";

    /// <summary>
    ///     The containers and members that may stand for a requested <c>.dds</c> name, in the order to try.
    /// </summary>
    /// <param name="requestPath">The requested path (any case, either separator).</param>
    /// <returns>The candidates; empty for a name that is not a <c>.dds</c> or has no underscore.</returns>
    public static IReadOnlyList<OblivionXboxTextureCandidate> SetCandidates(string requestPath)
    {
        ArgumentNullException.ThrowIfNull(requestPath);
        if (!requestPath.EndsWith(RequestExtension, StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var nameStart = requestPath.LastIndexOfAny(['\\', '/']) + 1;
        var folder = requestPath[..nameStart];
        var stem = requestPath[nameStart..^RequestExtension.Length];
        var candidates = new List<OblivionXboxTextureCandidate>();
        if (stem.Length > 2 && stem.EndsWith("_n", StringComparison.OrdinalIgnoreCase))
        {
            candidates.Add(new OblivionXboxTextureCandidate(folder + stem[..^2] + ContainerExtension,
                OblivionXboxTextureMember.NormalMap));
        }
        else if (stem.Length > 2 && stem.EndsWith("_g", StringComparison.OrdinalIgnoreCase))
        {
            candidates.Add(new OblivionXboxTextureCandidate(folder + stem[..^2] + ContainerExtension,
                OblivionXboxTextureMember.GlowMap));
        }

        var splits = 0;
        for (var split = stem.LastIndexOf('_'); split > 0 && splits < MaximumVariantSplits;
             split = stem.LastIndexOf('_', split - 1))
        {
            splits++;
            var suffix = stem[split..] + RequestExtension;
            if (suffix.Equals("_n.dds", StringComparison.OrdinalIgnoreCase) ||
                suffix.Equals("_g.dds", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            candidates.Add(new OblivionXboxTextureCandidate(folder + stem[..split] + ContainerExtension,
                OblivionXboxTextureMember.Variant(suffix)));
        }

        return candidates;
    }
}

/// <summary>
///     One resolver's lookup of set members over its sources (<see cref="OblivionXboxTextureNames.SetCandidates" />).
///     A candidate container is read only when the sources hold it, which the caller asks first with a probe that
///     states no read and reads nothing, so a game whose sources hold no <c>.ddx</c> (every PC game) pays no read and
///     no receipt for a name it does not hold. The lookup closes for good once a candidate read through those sources
///     is another console's texture: a Fallout Xbox 360 DDX (<c>3XDO</c>, <c>3XDR</c>) or a PlayStation 3
///     <c>3PZO</c>. Oblivion's Xbox 360 textures archive holds none (7,734 XDDO, 4,607 XDDC and 3 plain DDS), so
///     such a read proves the sources are another build's, and a Fallout console build pays that one read, then none.
/// </summary>
internal sealed class OblivionXboxTextureSetLookup
{
    private volatile bool _closed;

    /// <summary>Whether a candidate read proved the sources hold no texture set.</summary>
    public bool IsClosed => _closed;

    /// <summary>Closes the lookup when <paramref name="container" /> is another console's texture.</summary>
    /// <param name="container">The bytes a candidate read returned.</param>
    public void Observe(ReadOnlySpan<byte> container)
    {
        if (container.StartsWith("3XDO"u8) || container.StartsWith("3XDR"u8) ||
            Ps3TextureContainer.IsContainer(container))
        {
            _closed = true;
        }
    }
}
