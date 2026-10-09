using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Dds;

namespace BethesdaMultitool.Core.Rendering.Level2D;

/// <summary>The voxel plane of an Arena level a 2D map raster draws.</summary>
internal enum ArenaMapPlane
{
    /// <summary>FLOR: the floors and chasms.</summary>
    Floor,

    /// <summary>MAP1: the walls, raised platforms, doors, edges, diagonals, transparent walls and flats.</summary>
    Map1,

    /// <summary>MAP2: the upper storeys.</summary>
    Map2
}

/// <summary>How the voxels of one plane were colored (<see cref="ArenaMapTextureColors" />).</summary>
internal sealed class ArenaMapColorCensus
{
    /// <summary>How many unresolved names <see cref="Describe" /> lists.</summary>
    public const int DescribedNames = 8;

    private readonly SortedSet<string> _unresolved = new(StringComparer.Ordinal);

    /// <summary>Voxels drawn in the average color of the texture they draw with in the 3D view.</summary>
    public int Textured { get; private set; }

    /// <summary>Voxels that are empty in their plane (a zero MAP1 or MAP2 word), drawn black as before.</summary>
    public int Empty { get; private set; }

    /// <summary>
    ///     Voxels whose texture does not resolve, drawn in their diagnostic hue (<see cref="VoxelLayerRasterizer.ColorFor" />).
    /// </summary>
    public int Unresolved { get; private set; }

    /// <summary>
    ///     Voxels that draw no voxel texture in the 3D view (a MAP1 flat, which is a sprite; a MAP1 word with the undocumented
    ///     high nibble 0xC, 0xE or 0xF; a MAP2 word whose texture byte is 0), drawn in their diagnostic hue as before.
    /// </summary>
    public int Untextured { get; private set; }

    /// <summary>
    ///     What did not resolve, each once, in ordinal order: a slot's label, a chasm surface file, or the directive an .INF
    ///     never declares.
    /// </summary>
    public IReadOnlyCollection<string> UnresolvedNames => _unresolved;

    /// <summary>A one-line account of the counts and the first <see cref="DescribedNames" /> unresolved names.</summary>
    /// <returns>The text.</returns>
    public string Describe()
    {
        var text = string.Create(CultureInfo.InvariantCulture,
            $"texture averages: {Textured} textured, {Empty} empty, {Unresolved} unresolved and {Untextured} without a " +
            $"voxel texture in diagnostic hues");
        if (_unresolved.Count == 0)
        {
            return text;
        }

        return text + "; unresolved: " + string.Join(", ", _unresolved.Take(DescribedNames)) +
               (_unresolved.Count > DescribedNames ? ", ..." : string.Empty);
    }

    /// <summary>Counts a voxel drawn in its texture's average color.</summary>
    internal void CountTextured()
    {
        Textured++;
    }

    /// <summary>Counts an empty voxel.</summary>
    internal void CountEmpty()
    {
        Empty++;
    }

    /// <summary>Counts a voxel whose texture does not resolve.</summary>
    /// <param name="name">What did not resolve.</param>
    internal void CountUnresolved(string name)
    {
        Unresolved++;
        _unresolved.Add(name);
    }

    /// <summary>Counts a voxel that draws no voxel texture.</summary>
    internal void CountUntextured()
    {
        Untextured++;
    }
}

/// <summary>
///     The colors of every Arena 2D map (owner decision 2026-10-09): Explore &gt; Maps (<c>ArenaWorldMapBuilder</c>) and
///     <c>classic map export</c> (<c>ArenaMapRenderer</c>) draw each voxel of a plane in the AVERAGE color of the texture
///     it draws with in the 3D view, where the diagnostic hues of <see cref="VoxelLayerRasterizer.ColorFor" /> stood.
/// </summary>
/// <remarks>
///     <para>
///         <b>Which texture.</b> The 3D scene's own rules, never a second copy: <see cref="ArenaSceneAssembler" />'s
///         texture ids through the level's <see cref="ArenaInfVoxelTextures" />, wrapping at 64 and falling back to slot 0
///         as <see cref="ArenaInfVoxelTextures.ResolveIndex" /> resolves them for the mesher. FLOR: the floor's texture, the
///         word's high byte (<see cref="ArenaSceneAssembler.FloorTextureId" />); every FLOR word draws a floor or a chasm
///         surface, so none is empty, and a floor under a solid wall shows its own texture, the plane's content, though the
///         3D view hides that face. MAP1: a solid wall's, a transparent wall's, an edge's, a door's or a diagonal's texture
///         (<see cref="ArenaSceneAssembler.Map1TextureId" />), and a raised platform's <c>*BOXCAP</c> texture
///         (<see cref="ArenaSceneAssembler.RaisedPlatformCapSlot" />), its top, the face a view from above shows; air (0) is
///         empty. MAP2: the storey's texture (<see cref="ArenaSceneAssembler.Map2TextureId" />); 0 is empty.
///     </para>
///     <para>
///         <b>Chasms, the 2D presentation rule</b> (2026-10-09, while the 3D chasm surfaces are re-investigated): a dry
///         chasm (FLOR 0xC) takes the average of its <c>*DRYCHASM</c> texture; a wet chasm (0xD) the average of frame 0 of
///         <see cref="WaterSurfaceName" /> and a lava chasm (0xE) frame 0 of <see cref="LavaSurfaceName" />, the animated
///         surfaces the game draws, five raw 8-bit 320 x 100 frames each, decoded through PAL.COL. The .INF's
///         <c>*WETCHASM</c> and <c>*LAVACHASM</c> textures are the pits' wall textures (dark images), not the surfaces, so
///         neither colors a 2D map.
///     </para>
///     <para>
///         <b>The average</b> (<see cref="Average(ReadOnlySpan{byte})" />): the mean of each 8-bit channel over the image's
///         opaque texels (alpha 255) after its palette is applied, rounded half up. A slot's image is the one the 3D pane
///         and the scene readers draw (<see cref="ArenaLevelLibrary.ResolveDecoded" />: PAL.COL, every index opaque, or the
///         file's own embedded palette, index 0 transparent); every Arena palette here carries alpha 0 or 255 only. One
///         average per slot of the level, and one per surface file, each computed on first use.
///     </para>
///     <para>
///         <b>Fallback.</b> A voxel whose texture does not resolve (no .INF, an image that is missing, does not decode or
///         has no opaque texel, a chasm or platform whose .INF declares no texture for it, a surface file that is missing
///         or short, or no texture source at all) keeps its diagnostic hue and is counted
///         (<see cref="ArenaMapColorCensus.Unresolved" />). A voxel that draws no voxel texture (a MAP1 flat, which is a
///         sprite, the undocumented MAP1 nibbles, a MAP2 word without a texture byte) keeps its diagnostic hue too, counted
///         apart (<see cref="ArenaMapColorCensus.Untextured" />). Empty voxels stay black. Without a texture source every
///         color is exactly the diagnostic raster's: a FLOR word 0 then falls back to the hue of 0, which is black.
///     </para>
/// </remarks>
internal sealed class ArenaMapTextureColors
{
    /// <summary>The surface of a wet chasm.</summary>
    public const string WaterSurfaceName = "WATERANI.RCI";

    /// <summary>The surface of a lava chasm.</summary>
    public const string LavaSurfaceName = "LAVAANI.RCI";

    /// <summary>The width of one frame of a chasm surface.</summary>
    public const int SurfaceFrameWidth = 320;

    /// <summary>The height of one frame of a chasm surface.</summary>
    public const int SurfaceFrameHeight = 100;

    /// <summary>The name a voxel's texture is counted under when its level has no .INF.</summary>
    public const string NoInfName = "(no .INF)";

    private readonly ArenaMapColorCensus[] _census = [new(), new(), new()];
    private readonly Dictionary<int, (byte R, byte G, byte B)?> _slots = [];
    private readonly IArenaMapTextureSource? _source;
    private readonly Dictionary<string, (byte R, byte G, byte B)?> _surfaces = new(StringComparer.OrdinalIgnoreCase);
    private readonly ArenaInfVoxelTextures? _textures;

    /// <summary>Creates the colors of one level.</summary>
    /// <param name="textures">The level's voxel-texture index, or null when its .INF is unavailable.</param>
    /// <param name="source">Where the images come from, or null to draw every voxel in its diagnostic hue.</param>
    public ArenaMapTextureColors(ArenaInfVoxelTextures? textures, IArenaMapTextureSource? source)
    {
        _textures = textures;
        _source = source;
    }

    /// <summary>What has been colored in one plane so far.</summary>
    /// <param name="plane">The plane.</param>
    /// <returns>The plane's census.</returns>
    public ArenaMapColorCensus CensusOf(ArenaMapPlane plane)
    {
        if (!Enum.IsDefined(plane))
        {
            throw new ArgumentOutOfRangeException(nameof(plane), plane, "Not an Arena voxel plane.");
        }

        return _census[(int)plane];
    }

    /// <summary>The colors of one plane's words, for a rasterizer (<see cref="ColorOf" />).</summary>
    /// <param name="plane">The plane.</param>
    /// <returns>The color of a word.</returns>
    public Func<ushort, (byte R, byte G, byte B)> For(ArenaMapPlane plane)
    {
        _ = CensusOf(plane);
        return word => ColorOf(plane, word);
    }

    /// <summary>The color of one voxel word of a plane, counted in the plane's census (see the type remarks).</summary>
    /// <param name="plane">The plane the word belongs to.</param>
    /// <param name="word">The voxel word.</param>
    /// <returns>The color.</returns>
    public (byte R, byte G, byte B) ColorOf(ArenaMapPlane plane, ushort word)
    {
        var census = CensusOf(plane);
        var surface = plane switch
        {
            ArenaMapPlane.Floor => FloorSurface(word),
            ArenaMapPlane.Map1 => Map1Surface(word),
            _ => Map2Surface(word)
        };
        if (surface.Kind == SurfaceKind.Empty)
        {
            census.CountEmpty();
            return (0, 0, 0);
        }

        if (surface.Kind == SurfaceKind.Untextured)
        {
            census.CountUntextured();
            return VoxelLayerRasterizer.ColorFor(word);
        }

        var average = surface.Kind switch
        {
            SurfaceKind.Slot => SlotAverage(surface.Slot),
            SurfaceKind.Frame => FrameAverage(surface.Name!),
            _ => null
        };
        if (average is { } color)
        {
            census.CountTextured();
            return color;
        }

        census.CountUnresolved(surface.Kind == SurfaceKind.Slot ? SlotName(surface.Slot) : surface.Name!);
        return VoxelLayerRasterizer.ColorFor(word);
    }

    /// <summary>The average color of a texture's opaque texels (see the type remarks).</summary>
    /// <param name="texture">The RGBA texture.</param>
    /// <returns>The color, or null when no texel is opaque.</returns>
    public static (byte R, byte G, byte B)? Average(DecodedTexture texture)
    {
        ArgumentNullException.ThrowIfNull(texture);
        return Average(texture.Pixels);
    }

    /// <summary>
    ///     The mean of each channel over the opaque texels (alpha 255) of RGBA pixels, rounded half up; translucent and
    ///     transparent texels are left out.
    /// </summary>
    /// <param name="rgba">The pixels, four bytes each (red, green, blue, alpha).</param>
    /// <returns>The color, or null when no texel is opaque.</returns>
    public static (byte R, byte G, byte B)? Average(ReadOnlySpan<byte> rgba)
    {
        long red = 0;
        long green = 0;
        long blue = 0;
        long count = 0;
        for (var offset = 0; offset + 3 < rgba.Length; offset += 4)
        {
            if (rgba[offset + 3] != byte.MaxValue)
            {
                continue;
            }

            red += rgba[offset];
            green += rgba[offset + 1];
            blue += rgba[offset + 2];
            count++;
        }

        return count == 0 ? null : (Round(red, count), Round(green, count), Round(blue, count));
    }

    /// <summary>A channel's mean, rounded half up.</summary>
    private static byte Round(long sum, long count)
    {
        return (byte)((sum * 2 + count) / (count * 2));
    }

    /// <summary>What a FLOR word draws with: its floor's slot, or a chasm's surface (see the type remarks).</summary>
    private Surface FloorSurface(ushort word)
    {
        var id = ArenaSceneAssembler.FloorTextureId(word);
        switch (id)
        {
            case ArenaSceneAssembler.DryChasmId:
                return _textures is not null && ArenaSceneAssembler.ChasmSlot(id, _textures) is { } dry
                    ? OfSlot(dry)
                    : UnresolvedDirective("*DRYCHASM");
            case ArenaSceneAssembler.WetChasmId:
                return new Surface(SurfaceKind.Frame, -1, WaterSurfaceName);
            case ArenaSceneAssembler.LavaChasmId:
                return new Surface(SurfaceKind.Frame, -1, LavaSurfaceName);
            default:
                return OfId(id);
        }
    }

    /// <summary>An unresolved directive texture, counted under the directive, or under no .INF when the level has none.</summary>
    private Surface UnresolvedDirective(string directive)
    {
        return Unresolved(_textures is null ? NoInfName : directive);
    }

    /// <summary>What a MAP1 word draws with: its wall's slot, or a raised platform's top (see the type remarks).</summary>
    private Surface Map1Surface(ushort word)
    {
        switch (ArenaSceneAssembler.Classify(word))
        {
            case ArenaVoxelKind.Air:
                return new Surface(SurfaceKind.Empty, -1, null);
            case ArenaVoxelKind.Flat or ArenaVoxelKind.Unknown:
                return new Surface(SurfaceKind.Untextured, -1, null);
            case ArenaVoxelKind.RaisedPlatform:
                return _textures is not null && ArenaSceneAssembler.RaisedPlatformCapSlot(word, _textures) is { } cap
                    ? OfSlot(cap)
                    : UnresolvedDirective("*BOXCAP");
            default:
                return ArenaSceneAssembler.Map1TextureId(word) is { } id
                    ? OfId(id)
                    : new Surface(SurfaceKind.Untextured, -1, null);
        }
    }

    /// <summary>What a MAP2 word draws with: its storey's slot.</summary>
    private Surface Map2Surface(ushort word)
    {
        if (word == 0)
        {
            return new Surface(SurfaceKind.Empty, -1, null);
        }

        var id = ArenaSceneAssembler.Map2TextureId(word);
        return id < 0 ? new Surface(SurfaceKind.Untextured, -1, null) : OfId(id);
    }

    /// <summary>The slot a texture id resolves to, as the mesher resolves it.</summary>
    private Surface OfId(int textureId)
    {
        return _textures is null ? Unresolved(NoInfName) : OfSlot(_textures.ResolveIndex(textureId, out _));
    }

    /// <summary>A slot surface.</summary>
    private static Surface OfSlot(int slot)
    {
        return new Surface(SurfaceKind.Slot, slot, null);
    }

    /// <summary>A surface that cannot resolve, counted under a name.</summary>
    private static Surface Unresolved(string name)
    {
        return new Surface(SurfaceKind.Unresolved, -1, name);
    }

    /// <summary>A slot's average, decoded once per slot of the level; null when it does not resolve.</summary>
    private (byte R, byte G, byte B)? SlotAverage(int slot)
    {
        if (_slots.TryGetValue(slot, out var known))
        {
            return known;
        }

        (byte R, byte G, byte B)? average = null;
        if (_source is not null && _textures is not null && slot >= 0 && slot < _textures.Slots.Count &&
            _source.ResolveSlot(_textures.Slots[slot]) is { } texture)
        {
            average = Average(texture);
        }

        _slots.Add(slot, average);
        return average;
    }

    /// <summary>A chasm surface's frame-0 average, decoded once per file; null when it does not resolve.</summary>
    private (byte R, byte G, byte B)? FrameAverage(string fileName)
    {
        if (_surfaces.TryGetValue(fileName, out var known))
        {
            return known;
        }

        (byte R, byte G, byte B)? average = null;
        if (_source?.ResolveSurface(fileName) is { } frame)
        {
            average = Average(frame);
        }

        _surfaces.Add(fileName, average);
        return average;
    }

    /// <summary>The name an unresolved slot is counted under: its label, or its number past the .INF's list.</summary>
    private string SlotName(int slot)
    {
        return _textures is not null && slot >= 0 && slot < _textures.Slots.Count
            ? _textures.Slots[slot].Label
            : string.Create(CultureInfo.InvariantCulture, $"slot {slot}");
    }

    /// <summary>What a voxel word draws with in its plane.</summary>
    private enum SurfaceKind
    {
        /// <summary>Nothing: a zero MAP1 or MAP2 word, drawn black.</summary>
        Empty,

        /// <summary>No voxel texture: a MAP1 flat or undocumented nibble, a MAP2 word without a texture byte.</summary>
        Untextured,

        /// <summary>A voxel-texture slot of the level's .INF.</summary>
        Slot,

        /// <summary>Frame 0 of a chasm surface file.</summary>
        Frame,

        /// <summary>A texture the .INF never declares, or no .INF at all.</summary>
        Unresolved
    }

    /// <summary>
    ///     A voxel word's surface: its kind, the slot of a slot surface, and the name of a frame or of what is unresolved.
    /// </summary>
    /// <param name="Kind">What the word draws with.</param>
    /// <param name="Slot">The slot of a <see cref="SurfaceKind.Slot" /> surface, else -1.</param>
    /// <param name="Name">The file of a <see cref="SurfaceKind.Frame" />, the name of an unresolved texture, else null.</param>
    private readonly record struct Surface(SurfaceKind Kind, int Slot, string? Name);
}
