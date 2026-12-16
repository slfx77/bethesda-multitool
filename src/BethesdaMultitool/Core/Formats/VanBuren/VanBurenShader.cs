namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>Where the alpha that a B3D group is tested and blended by comes from.</summary>
internal enum VanBurenAlphaSource
{
    /// <summary>The vertex color's alpha; the texture's is not read.</summary>
    Vertex,

    /// <summary>The texture's alpha; the vertex color's is not read.</summary>
    Texture,

    /// <summary>The product of the two.</summary>
    Product
}

/// <summary>
///     What a B3D group's shader name makes <c>F3.exe</c> draw. The game has 33 such names and one row of texture-stage
///     operations for each, written by a constructor per row (<c>0x53b9f0</c> takes the color operation, the alpha
///     operation and the alpha test; <c>0x53bef0</c> and <c>0x540bf0</c> add the level's lightmap). Read December 15,
///     2026. Every row of the names the retail models use says what its name says, which is what <see cref="Of" />
///     reads:
///     <list type="bullet">
///         <item><c>NO_TEXTURE…</c>: the lit vertex color alone; any other name: texture x lit vertex color.</item>
///         <item>
///             <c>…_2X</c>: that product doubled (D3DTOP_MODULATE2X); a <c>BASE_LM…_2X</c> row doubles in both of
///             its stages, texture x vertex color and then the light map.
///         </item>
///         <item>
///             <c>…IMAGE_ALPHA…</c>: the texture's alpha; <c>…IMAGE_VERTEX_ALPHA…</c>: texture x vertex alpha; any
///             other name: the vertex alpha, with the texture's left out.
///         </item>
///         <item><c>…ALPHA…</c>: the alpha test is on (<see cref="OpaqueAlphaReference" />).</item>
///         <item><c>INVISIBLE</c>: the group has no render script and is never drawn.</item>
///     </list>
///     The vertex color is the light's diffuse and ambient source (the material's COLOR1 setting), so it scales the
///     light. <c>LM</c> multiplies by a level's light map, which no model holds (<see cref="LightMapped" />). Every
///     surface of a level itself carries a light of its own whose ambient color is white less the map's (filled at
///     <c>0x4bfcc8</c>, handed to Direct3D at <c>0x5062d0</c>): the two make white, so its vertex color counts in full,
///     and only placed objects darken with the map's color. Measured in the running game on December 16, 2026.
/// </summary>
/// <param name="Drawn">Whether the game draws the group.</param>
/// <param name="Textured">Whether the group's texture is sampled.</param>
/// <param name="Scale">What the color product is multiplied by: 1, 2 or 4.</param>
/// <param name="Alpha">Where the alpha comes from.</param>
/// <param name="AlphaTested">Whether the alpha test is on.</param>
internal readonly record struct VanBurenShader(
    bool Drawn,
    bool Textured,
    int Scale,
    VanBurenAlphaSource Alpha,
    bool AlphaTested)
{
    /// <summary>
    ///     The alpha test's reference in the pass that draws opaque groups: the engine sets ALPHAFUNC GREATER once at
    ///     start-up (<c>0x5bdb09</c>), so an alpha of 127 or less is not drawn.
    /// </summary>
    public const byte OpaqueAlphaReference = 127;

    /// <summary>
    ///     Whether the row reads a level's light map (<c>BASE_LM</c>, <c>SK_BASE_LM</c>): texture x light map, doubled.
    /// </summary>
    public bool LightMapped { get; init; }

    /// <summary>
    ///     Whether a light-mapped row leaves the vertex color out (<c>SK_</c>): it sets the ambient light to zero and
    ///     adds only the lights that reach the surface, where <c>BASE_LM</c> multiplies by the lit vertex color.
    /// </summary>
    public bool BakedAlone { get; init; }

    /// <summary>The reference in the later passes, which draw the blended groups: only alpha 0 is dropped.</summary>
    public const byte BlendedAlphaReference = 0;

    /// <summary>The rule of one shader name; a name the game does not know reads as a plain textured one.</summary>
    /// <param name="name">The group's shader name.</param>
    /// <returns>The rule.</returns>
    public static VanBurenShader Of(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var alpha = VanBurenAlphaSource.Vertex;
        if (Has(name, "IMAGE_VERTEX_ALPHA")) alpha = VanBurenAlphaSource.Product;
        else if (Has(name, "IMAGE_ALPHA")) alpha = VanBurenAlphaSource.Texture;

        return new VanBurenShader(
            !name.Equals("INVISIBLE", StringComparison.OrdinalIgnoreCase),
            !name.StartsWith("NO_TEXTURE", StringComparison.OrdinalIgnoreCase),
            ScaleOf(name),
            alpha,
            Has(name, "_ALPHA"))
        {
            LightMapped = Has(name, "_LM"),
            BakedAlone = IsBakedAlone(name)
        };
    }

    private static int ScaleOf(string name)
    {
        if (!Has(name, "_2X")) return 1;
        return Has(name, "_LM") && !IsBakedAlone(name) ? 4 : 2;
    }

    private static bool IsBakedAlone(string name)
    {
        return name.StartsWith("SK_", StringComparison.OrdinalIgnoreCase);
    }

    private static bool Has(string name, string part)
    {
        return name.Contains(part, StringComparison.OrdinalIgnoreCase);
    }
}
