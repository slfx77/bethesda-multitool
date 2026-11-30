namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>What the picture of a wall face is (see <see cref="TravelsSceneWallFace" />).</summary>
internal enum TravelsSceneWallFaceKind
{
    /// <summary>A rectangle cut from the game's front pieces, every pixel as it is.</summary>
    Cut,

    /// <summary>
    ///     A brick sheet's side wall flattened by this app by its brick lines (<see cref="TravelsSceneSideWall" />):
    ///     DERIVED, every texel a sheet pixel scaled in brightness.
    /// </summary>
    Flattened,

    /// <summary>
    ///     A side wall without brick courses flattened by this app between its own top and bottom edges, the tile
    ///     followed by its mirror image (<see cref="TravelsSceneIceWall" />): DERIVED, every texel a sheet pixel, its
    ///     color unchanged.
    /// </summary>
    FlattenedIce
}

/// <summary>
///     The picture every wall face of a Stormhold or Dawnstar map draws, and how many times across a cell (see the
///     remarks of <see cref="TravelsSceneArt" />, "The wall face").
/// </summary>
/// <remarks>
///     A cut face holds its <see cref="Cut" /> and the piece it was cut from; a flattened brick face holds its
///     <see cref="Flat" /> tile with every number that made it, and its picture is that tile evened
///     (<see cref="TravelsSceneSideWallTile.Rgba" />); a flattened ice face holds its <see cref="Ice" /> tile, and its
///     picture is the tile's picture (<see cref="TravelsSceneIceWallTile.Rgba" />, the tile followed by its mirror image
///     when mirrored). Every texel of a flattened picture is opaque. Make one with
///     <see cref="OfCut(TravelsSceneCut, int, int, string)" />, <see cref="OfTile(TravelsSceneSideWallTile, int)" /> or
///     <see cref="OfIceTile(TravelsSceneIceWallTile, int)" />. No multi-byte field of the games is read here: the
///     pictures arrive decoded.
/// </remarks>
/// <param name="Kind">A cut, the flattened brick side wall or the flattened ice side wall.</param>
/// <param name="Picture">The wall sheet's name.</param>
/// <param name="Width">The picture's columns.</param>
/// <param name="Height">The picture's rows.</param>
/// <param name="Rgba">The picture drawn: r, g, b, a per texel, row-major, top row first.</param>
/// <param name="HasTransparency">Whether any texel of the picture has alpha 0.</param>
/// <param name="PictureSha256">The lower-case hex SHA-256 of the whole sheet's decoded RGBA bytes.</param>
/// <param name="Repeat">How many times a face repeats the picture across a cell: a whole number of at least 1.</param>
/// <param name="Cut">The cut of a cut face, else null.</param>
/// <param name="CutPiece">
///     The piece a cut face was cut from (<see cref="TravelsSceneArt.ReferencePiece" /> or
///     <see cref="TravelsSceneArt.FarWallPiece" />), 0 for a flattened face.
/// </param>
/// <param name="Flat">The flattened brick tile of a <see cref="TravelsSceneWallFaceKind.Flattened" /> face, else null.</param>
/// <param name="Refusal">
///     For a cut face of a sheet that was offered to a flattening and refused by it, the refusal in its own words;
///     else null.
/// </param>
/// <param name="Ice">The flattened ice tile of a <see cref="TravelsSceneWallFaceKind.FlattenedIce" /> face, else null.</param>
internal sealed record TravelsSceneWallFace(
    TravelsSceneWallFaceKind Kind,
    string Picture,
    int Width,
    int Height,
    byte[] Rgba,
    bool HasTransparency,
    string PictureSha256,
    int Repeat,
    TravelsSceneCut? Cut,
    int CutPiece,
    TravelsSceneSideWallTile? Flat,
    string? Refusal,
    TravelsSceneIceWallTile? Ice)
{
    /// <summary>A cut face: the cut's own picture.</summary>
    /// <param name="cut">The cut.</param>
    /// <param name="piece">The piece it was cut from.</param>
    /// <param name="repeat">How many times a face repeats it across a cell.</param>
    /// <param name="refusal">The flattening's refusal when the sheet was offered to one, else null.</param>
    /// <returns>The face.</returns>
    /// <exception cref="ArgumentNullException">The cut is null.</exception>
    public static TravelsSceneWallFace OfCut(TravelsSceneCut cut, int piece, int repeat, string? refusal)
    {
        ArgumentNullException.ThrowIfNull(cut);
        return new TravelsSceneWallFace(TravelsSceneWallFaceKind.Cut, cut.Picture, cut.Width, cut.Height, cut.Rgba,
            cut.HasTransparency, cut.PictureSha256, repeat, cut, piece, null, refusal, null);
    }

    /// <summary>A flattened brick face: the tile evened.</summary>
    /// <param name="tile">The flattened brick side wall.</param>
    /// <param name="repeat">How many times a face repeats it across a cell.</param>
    /// <returns>The face.</returns>
    /// <exception cref="ArgumentNullException">The tile is null.</exception>
    public static TravelsSceneWallFace OfTile(TravelsSceneSideWallTile tile, int repeat)
    {
        ArgumentNullException.ThrowIfNull(tile);
        return new TravelsSceneWallFace(TravelsSceneWallFaceKind.Flattened, tile.Picture, tile.Width, tile.Height,
            tile.Rgba, AnyTransparent(tile.Rgba), tile.PictureSha256, repeat, null, 0, tile, null, null);
    }

    /// <summary>A flattened ice face: the tile's picture (the tile followed by its mirror image when mirrored).</summary>
    /// <param name="tile">The flattened ice side wall.</param>
    /// <param name="repeat">How many times a face repeats the picture across a cell.</param>
    /// <returns>The face.</returns>
    /// <exception cref="ArgumentNullException">The tile is null.</exception>
    public static TravelsSceneWallFace OfIceTile(TravelsSceneIceWallTile tile, int repeat)
    {
        ArgumentNullException.ThrowIfNull(tile);
        return new TravelsSceneWallFace(TravelsSceneWallFaceKind.FlattenedIce, tile.Picture, tile.Width,
            tile.Height, tile.Rgba, AnyTransparent(tile.Rgba), tile.PictureSha256, repeat, null, 0, null, null, tile);
    }

    /// <summary>
    ///     For a flattened brick face, the side wall flattened by its own edges (<see cref="TravelsSceneEdgeWall" />)
    ///     whose tile is the face's picture; null when the face draws the brick-lines tile (<see cref="Flat" />).
    /// </summary>
    public TravelsSceneEdgeWallTile? Edges { get; init; }

    /// <summary>For a flattened brick face whose sheet the edge rule refused, the refusal in its own words; else null.</summary>
    public string? EdgesRefusal { get; init; }

    /// <summary>
    ///     This flattened brick face drawing the edge-flattened tile: its picture is the tile's, repeated
    ///     <paramref name="repeat" /> times across a cell; <see cref="Flat" /> keeps the brick-lines tile and its numbers.
    /// </summary>
    /// <param name="edges">The edge-flattened tile of the same sheet.</param>
    /// <param name="repeat">How many times a face repeats it across a cell.</param>
    /// <returns>The face.</returns>
    /// <exception cref="ArgumentNullException">The tile is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The repeat is under 1.</exception>
    /// <exception cref="InvalidOperationException">The face is not a flattened brick face.</exception>
    public TravelsSceneWallFace WithEdges(TravelsSceneEdgeWallTile edges, int repeat)
    {
        ArgumentNullException.ThrowIfNull(edges);
        ArgumentOutOfRangeException.ThrowIfLessThan(repeat, 1);
        if (Kind != TravelsSceneWallFaceKind.Flattened || Flat is null)
        {
            throw new InvalidOperationException("Only a flattened brick face draws an edge-flattened tile.");
        }

        return this with
        {
            Width = edges.Width,
            Height = edges.Height,
            Rgba = edges.Rgba,
            HasTransparency = AnyTransparent(edges.Rgba),
            Repeat = repeat,
            Edges = edges,
            EdgesRefusal = null
        };
    }

    /// <summary>
    ///     This face drawing the brick-lines tile again (<see cref="Flat" />, repeated
    ///     <see cref="TravelsSceneLook.FlatWallRepeat" /> times), the game lens's ordinary picture (below full strength
    ///     its art map reads this tile; at full strength a <see cref="LensArt" /> joins it); the face itself
    ///     when it draws no edge-flattened tile.
    /// </summary>
    /// <returns>The face.</returns>
    public TravelsSceneWallFace WithoutEdges()
    {
        if (Edges is null || Flat is not { } tile)
        {
            return this;
        }

        return this with
        {
            Width = tile.Width,
            Height = tile.Height,
            Rgba = tile.Rgba,
            HasTransparency = AnyTransparent(tile.Rgba),
            Repeat = TravelsSceneLook.FlatWallRepeat,
            Edges = null
        };
    }

    /// <summary>
    ///     Under the game lens at full strength, the side art the lens's art map reads (<see cref="TravelsSceneLensArt" />);
    ///     else null. The face's own picture stays the ordinary one: the image a material draws is then the art's atlas
    ///     of it (<see cref="TravelsSceneLensArt.Atlas" />), and a wall face spans <see cref="Span" /> of its width.
    /// </summary>
    public TravelsSceneLensArt? LensArt { get; init; }

    /// <summary>
    ///     How much of the drawn image's width a wall face spans across a cell: <see cref="Repeat" />, or
    ///     <see cref="TravelsSceneLensArt.Span" /> (the ordinary picture's half of the atlas) with a lens art.
    /// </summary>
    public float Span => LensArt is null ? Repeat : TravelsSceneLensArt.Span;

    /// <summary>The columns of the image a material draws: the picture's, or the atlas's with a lens art.</summary>
    public int ImageWidth => LensArt?.AtlasWidth ?? Width;

    /// <summary>The rows of the image a material draws: the picture's, or the atlas's with a lens art.</summary>
    public int ImageHeight => LensArt?.Height ?? Height;

    /// <summary>The image a material draws: the picture, or the lens art's atlas of it.</summary>
    /// <returns>r, g, b, a per texel, <see cref="ImageWidth" /> x <see cref="ImageHeight" />.</returns>
    public byte[] ImageRgba()
    {
        return LensArt?.Atlas(Width, Height, Rgba) ?? Rgba;
    }

    /// <summary>This face with a lens art made for its picture.</summary>
    /// <param name="art">The side art.</param>
    /// <returns>The face.</returns>
    /// <exception cref="ArgumentNullException">The art is null.</exception>
    /// <exception cref="InvalidOperationException">
    ///     The face repeats its picture across a cell (the atlas holds it once), has a transparent texel, or is not the
    ///     size the art was made for.
    /// </exception>
    public TravelsSceneWallFace WithLensArt(TravelsSceneLensArt art)
    {
        ArgumentNullException.ThrowIfNull(art);
        if (Repeat != 1 || HasTransparency || Width * art.ColumnRepeat != art.Width ||
            Height * art.RowRepeat != art.Height)
        {
            throw new InvalidOperationException(
                "A lens art joins an opaque wall picture drawn once a cell, of the size the art was made for.");
        }

        return this with { LensArt = art };
    }

    /// <summary>The cut of a cut face.</summary>
    /// <returns>The cut.</returns>
    /// <exception cref="InvalidOperationException">The face is flattened, so it holds no cut.</exception>
    public TravelsSceneCut RequireCut()
    {
        return Cut ?? throw new InvalidOperationException("A flattened wall face holds no cut.");
    }

    /// <summary>Whether any texel of RGBA bytes has alpha 0.</summary>
    private static bool AnyTransparent(byte[] rgba)
    {
        for (var at = 3; at < rgba.Length; at += 4)
        {
            if (rgba[at] == 0)
            {
                return true;
            }
        }

        return false;
    }
}
