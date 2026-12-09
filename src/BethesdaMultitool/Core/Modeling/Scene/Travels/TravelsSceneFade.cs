using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.View;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>One faded material's parts: its palettized image, its row table's id and its program.</summary>
/// <param name="Image">The palettized picture.</param>
/// <param name="TableId">The environment id of the picture's row table.</param>
/// <param name="Program">The program the faded material carries.</param>
internal sealed record TravelsSceneFadeMaterial(TravelsSceneFadeImage Image, string TableId,
    ScenePaletteLightProgram Program);

/// <summary>Everything the models of one wall sheet fade with (see <see cref="TravelsSceneFade" />).</summary>
/// <remarks>
///     Each member is null when its picture holds more colors than a palette (the faded copy then draws that picture
///     with its plain material, unshaded); <see cref="Gate" /> is also null when the art has no gate.
/// </remarks>
internal sealed class TravelsSceneFadeSheet
{
    private readonly IReadOnlyDictionary<string, TravelsSceneFadeMaterial?> _cards;

    internal TravelsSceneFadeSheet(string environmentId, TravelsSceneShade shade, TravelsSceneFadeMaterial? wallFace,
        TravelsSceneFadeMaterial? closing, TravelsSceneFadeMaterial? floor, TravelsSceneFadeMaterial? ceiling,
        TravelsSceneFadeMaterial? gate, IReadOnlyDictionary<string, TravelsSceneFadeMaterial?> cards,
        IReadOnlyList<string> unfaded)
    {
        EnvironmentId = environmentId;
        Shade = shade;
        WallFace = wallFace;
        Closing = closing;
        Floor = floor;
        Ceiling = ceiling;
        Gate = gate;
        _cards = cards;
        Unfaded = unfaded;
        TravelsSceneFadeMaterial?[] fixedParts = [wallFace, closing, floor, ceiling, gate];
        All = [.. fixedParts.Concat(cards.Values).OfType<TravelsSceneFadeMaterial>()];
    }

    /// <summary>The id of the source's one environment.</summary>
    public string EnvironmentId { get; }

    /// <summary>The wall sheet's name.</summary>
    public string Sheet => Shade.Sheet;

    /// <summary>The sheet's shade.</summary>
    public TravelsSceneShade Shade { get; }

    /// <summary>The wall face's faded material, or null.</summary>
    public TravelsSceneFadeMaterial? WallFace { get; }

    /// <summary>The closing face's faded material, or null.</summary>
    public TravelsSceneFadeMaterial? Closing { get; }

    /// <summary>The floor tile's faded material, or null.</summary>
    public TravelsSceneFadeMaterial? Floor { get; }

    /// <summary>The ceiling tile's faded material, or null.</summary>
    public TravelsSceneFadeMaterial? Ceiling { get; }

    /// <summary>The gate's faded material, or null (no gate, or it did not palettize).</summary>
    public TravelsSceneFadeMaterial? Gate { get; }

    /// <summary>
    ///     The names of the pictures left unfaded, in ordinal order (expected empty for retail pictures, which the
    ///     opt-in retail test checks).
    /// </summary>
    public IReadOnlyList<string> Unfaded { get; }

    /// <summary>
    ///     Whether the environment's art map reads this sheet's wall face's side art
    ///     (<see cref="TravelsSceneLensArt" />): under the game lens at full strength, for the sheet the art map names,
    ///     when its atlas palettized.
    /// </summary>
    public bool ReadsSideArt { get; init; }

    /// <summary>Every faded material of the sheet.</summary>
    public IReadOnlyList<TravelsSceneFadeMaterial> All { get; }

    /// <summary>A card picture's faded material, or null when it did not palettize.</summary>
    /// <param name="picture">The card picture's name.</param>
    /// <returns>The material, or null.</returns>
    /// <exception cref="KeyNotFoundException">No card picture of that name was offered to this sheet.</exception>
    public TravelsSceneFadeMaterial? Card(string picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (!_cards.TryGetValue(picture, out var material))
        {
            throw new KeyNotFoundException("No card picture " + picture + " was offered to the fade of " + Sheet +
                                           ".");
        }

        return material;
    }
}

/// <summary>
///     A Stormhold or Dawnstar source's one palette light environment for its fade (D9 ruling 14), and each wall
///     sheet's faded materials.
/// </summary>
/// <remarks>
///     <para>
///         <b>One environment a source.</b> A composed scene draws one palette light environment, and each neighbor map
///         is its own model with its own art (Dawnstar's town brick beside its dungeons' ice), so the environment holds
///         every picture any scene of the install composes: per distinct wall sheet its wall face, closing face, floor
///         and ceiling tiles, the gate, and the card pictures its maps name. One table per sheet, image and table
///         content, id <c>fade/&lt;sheet&gt;/&lt;16 hex of the image digest&gt;/&lt;16 hex of the table digest&gt;</c>;
///         one decoded image per digest; the environment id is <see cref="IdPrefix" /> and 16 hex of a SHA-256 over the
///         rule, every table's id and digest and every image digest, so one id names one content.
///     </para>
///     <para>
///         <b>Bounds.</b> Before the environment is built the tables are counted and their bytes summed; above Shared's
///         bounds (<see cref="ScenePaletteLightEnvironment.MaximumEntries" /> tables,
///         <see cref="ScenePaletteLightEnvironment.MaximumTableBytes" /> bytes) the fade is refused with
///         <see cref="NotSupportedException" />, which the source turns into a scene without its fog. A picture that
///         holds more colors than a palette is left unfaded (<see cref="TravelsSceneFadeSheet.Unfaded" />).
///     </para>
///     <para>
///         <b>Frame.</b> The engine frame is the document's own (the identity), so the view depth is in Travels units,
///         144 a cell. One state, <see cref="StateId" />. DERIVED, a presentation choice: the games have no fog or light;
///         they draw darker pictures for far walls and nothing past four cells (TRAVELS-3D S6 5.4).
///     </para>
/// </remarks>
internal sealed class TravelsSceneFade
{
    /// <summary>The prefix of every fade environment id.</summary>
    public const string IdPrefix = "bmt.travels.distance-fade/";

    /// <summary>The environment's one state.</summary>
    public const string StateId = "fog";

    private readonly Dictionary<string, TravelsSceneFadeSheet> _sheets;

    private TravelsSceneFade(string id, ScenePaletteLightEnvironment environment,
        IReadOnlyList<TravelsSceneFadeSheet> sheets)
    {
        Id = id;
        Environment = environment;
        Sheets = sheets;
        _sheets = sheets.ToDictionary(static sheet => sheet.Sheet, StringComparer.Ordinal);
    }

    /// <summary>The environment id every faded material names.</summary>
    public string Id { get; }

    /// <summary>The environment.</summary>
    public ScenePaletteLightEnvironment Environment { get; }

    /// <summary>The wall sheets, in the order their first art was given.</summary>
    public IReadOnlyList<TravelsSceneFadeSheet> Sheets { get; }

    /// <summary>The faded materials of an art's wall sheet.</summary>
    /// <param name="art">The art.</param>
    /// <returns>The sheet's materials.</returns>
    /// <exception cref="ArgumentNullException">The art is null.</exception>
    /// <exception cref="ArgumentException">The art's sheet was not built.</exception>
    public TravelsSceneFadeSheet Sheet(TravelsSceneArt art)
    {
        ArgumentNullException.ThrowIfNull(art);
        if (!_sheets.TryGetValue(art.Wall.Picture, out var sheet))
        {
            throw new ArgumentException("The fade was not built for " + art.Wall.Picture + ".", nameof(art));
        }

        return sheet;
    }

    /// <summary>Builds the fade of every given art's wall sheet (see the type remarks).</summary>
    /// <param name="pictures">The game's view pictures.</param>
    /// <param name="arts">The arts; the first art of a sheet gives that sheet's pictures.</param>
    /// <param name="cards">Per art, in the order of <paramref name="arts" />: the card pictures its maps name.</param>
    /// <param name="cancellationToken">Checked between sheets and between cards.</param>
    /// <param name="depthScale">
    ///     The game's depth scale the environment carries (Stormhold and Dawnstar's game lens), or null for none.
    /// </param>
    /// <param name="artMapSheet">
    ///     With a depth scale: the sheet whose side walls the art map reads (its face's side art where it holds one,
    ///     <see cref="TravelsSceneLensArt" />, else its flattened brick tile), the compositor's mapping of the
    ///     right wall (a, b) and the column the left wall mirrors it about (TravelsGameLens.SideWallSheet); null for no
    ///     art map.
    /// </param>
    /// <returns>The fade.</returns>
    /// <exception cref="ArgumentNullException">An argument or an element is null.</exception>
    /// <exception cref="ArgumentException">No art, or not one card list an art.</exception>
    /// <exception cref="InvalidDataException">A piece has no opaque pixel.</exception>
    /// <exception cref="NotSupportedException">The tables exceed the environment's bounds (32 MiB or 4,096 tables).</exception>
    /// <exception cref="OperationCanceledException">The token is canceled.</exception>
    public static TravelsSceneFade Build(TravelsViewPictures pictures, IReadOnlyList<TravelsSceneArt> arts,
        IReadOnlyList<IReadOnlyList<TravelsPicture>> cards, CancellationToken cancellationToken,
        ScenePaletteLightDepthScale? depthScale = null,
        (string Sheet, float A, float B, float MirrorX)? artMapSheet = null)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(arts);
        ArgumentNullException.ThrowIfNull(cards);
        if (arts.Count == 0 || cards.Count != arts.Count)
        {
            throw new ArgumentException("A fade takes at least one art and one card list an art.", nameof(cards));
        }

        // (1) Per distinct sheet: the shade, every surface palettized, its table bytes and id.
        var order = new List<string>();
        var firstArt = new Dictionary<string, TravelsSceneArt>(StringComparer.Ordinal);
        var sheetCards = new Dictionary<string, List<TravelsPicture>>(StringComparer.Ordinal);
        for (var index = 0; index < arts.Count; index++)
        {
            var art = arts[index];
            ArgumentNullException.ThrowIfNull(art, nameof(arts));
            ArgumentNullException.ThrowIfNull(cards[index], nameof(cards));
            var name = art.Wall.Picture;
            if (!firstArt.ContainsKey(name))
            {
                order.Add(name);
                firstArt[name] = art;
                sheetCards[name] = [];
            }

            var list = sheetCards[name];
            foreach (var card in cards[index])
            {
                ArgumentNullException.ThrowIfNull(card, nameof(cards));
                if (!list.Exists(known => string.Equals(known.Name, card.Name, StringComparison.Ordinal)))
                {
                    list.Add(card);
                }
            }
        }

        var drafts = new List<SheetDraft>(order.Count);
        foreach (var name in order)
        {
            cancellationToken.ThrowIfCancellationRequested();
            drafts.Add(Draft(pictures, firstArt[name], sheetCards[name], cancellationToken));
        }

        // (1b) The art map, when the depth scale is on: the named sheet's side art where its face holds one (the
        // game's own screen, TravelsSceneLensArt), else its flattened brick face.
        string? sideArtSheet = null;
        if (depthScale is not null && artMapSheet is { } artSheet)
        {
            var at = order.IndexOf(artSheet.Sheet);
            if (at >= 0 && drafts[at].WallFace is { } wall)
            {
                var artFace = firstArt[artSheet.Sheet].WallFace;
                if (artFace.LensArt is { } sideArt)
                {
                    depthScale = depthScale.WithArtMap(sideArt.ArtMap(wall.Image.Sha256, TravelsViewTable.Width / 2f,
                        TravelsViewTable.Height / 2f));
                    sideArtSheet = artSheet.Sheet;
                }
                else if (artFace.Flat is { } flat)
                {
                    depthScale = depthScale.WithArtMap(ArtMap(wall.Image.Sha256, flat, artSheet.A, artSheet.B,
                        artSheet.MirrorX));
                }
            }
        }

        // (2) The bound, checked before any table object exists.
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var part in drafts.SelectMany(static draft => draft.Parts()))
        {
            tables.TryAdd(part.TableId, part.Codes);
        }

        var bytes = tables.Values.Sum(static table => (long)table.Length);
        if (tables.Count > ScenePaletteLightEnvironment.MaximumEntries ||
            bytes > ScenePaletteLightEnvironment.MaximumTableBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The fog's {tables.Count} tables of {bytes} bytes exceed one palette light environment's bounds " +
                $"({ScenePaletteLightEnvironment.MaximumEntries} tables, " +
                $"{ScenePaletteLightEnvironment.MaximumTableBytes} bytes); the scene is drawn without its fog."));
        }

        // (3) The id from the content.
        var images = new SortedDictionary<string, ScenePaletteIndexImage>(StringComparer.Ordinal);
        foreach (var part in drafts.SelectMany(static draft => draft.Parts()))
        {
            images.TryAdd(part.Image.Sha256, part.Image.Decoded);
        }

        var text = new StringBuilder();
        text.Append(TravelsSceneShade.Rule).Append('\n');
        foreach (var (tableId, table) in tables)
        {
            text.Append(tableId).Append('=').Append(Digest(table)).Append('\n');
        }

        foreach (var digest in images.Keys)
        {
            text.Append(digest).Append('\n');
        }

        if (depthScale is not null)
        {
            text.Append(depthScale.Rule).Append('=');
            text.Append(string.Join(',', depthScale.Words().Select(static value => value.ToString("R",
                CultureInfo.InvariantCulture)))).Append('\n');
            if (depthScale.ArtMap is { } artMap)
            {
                text.Append("art-map=").Append(artMap.ImageDigest).Append(',');
                text.Append(string.Join(',', artMap.Words().Select(static value => value.ToString("R",
                    CultureInfo.InvariantCulture)))).Append('\n');
            }
        }

        var id = IdPrefix + Digest(Encoding.UTF8.GetBytes(text.ToString()))[..16];

        // (4) and (5): the tables and the programs; (6) the environment.
        var tableObjects = tables.Select(static pair => new ScenePaletteLightTable(pair.Key,
            ScenePaletteLightTableLayout.ColorCodes,
            new ScenePaletteTable(pair.Key, TravelsSceneFadeTable.Encoding, TravelsSceneFadeTable.Container, pair.Value),
            TravelsSceneFadeTable.Columns, 0, ScenePaletteLightCodeFormat.X555)).ToArray();
        var environment = new ScenePaletteLightEnvironment(id, Matrix4x4.Identity,
            [new ScenePaletteLightState(StateId)], tableObjects, images: images.Values,
            revision: TravelsSceneShade.Rule, depthScale: depthScale);
        var sheets = new List<TravelsSceneFadeSheet>(drafts.Count);
        for (var index = 0; index < drafts.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            sheets.Add(drafts[index].Finish(id, string.Equals(order[index], sideArtSheet, StringComparison.Ordinal),
                depthScale is not null));
        }

        return new TravelsSceneFade(id, environment, sheets);
    }

    /// <summary>
    ///     The art map of a flattened brick side wall (<see cref="ScenePaletteLightArtMap" />): the tile's own numbers
    ///     and the right wall's sheet mapping (sheet column = a + b screen column, as the game's compositor reads it),
    ///     about the game view's middle column and row.
    /// </summary>
    /// <param name="imageDigest">The digest of the wall face's palette light image.</param>
    /// <param name="tile">The flattened tile.</param>
    /// <param name="a">The right wall's sheet column at screen column 0.</param>
    /// <param name="b">The right wall's sheet columns a screen column, 1 or -1.</param>
    /// <param name="mirrorX">The screen column the left wall mirrors the right about.</param>
    /// <returns>The art map.</returns>
    /// <exception cref="ArgumentNullException">The tile is null.</exception>
    internal static ScenePaletteLightArtMap ArtMap(string imageDigest, TravelsSceneSideWallTile tile, float a, float b,
        float mirrorX)
    {
        ArgumentNullException.ThrowIfNull(tile);
        var direction = tile.NearColumn >= tile.PointX ? 1f : -1f;
        return new ScenePaletteLightArtMap(imageDigest, TravelsViewTable.Width / 2f, TravelsViewTable.Height / 2f, a,
            b, tile.PointX, tile.PointY, direction, tile.DNear, (float)tile.PeriodLog, (float)tile.S0, (float)tile.S1,
            mirrorX, TravelsViewTable.Width, TravelsViewTable.Height);
    }

    /// <summary>One sheet's surfaces before the environment id is known.</summary>
    private static SheetDraft Draft(TravelsViewPictures pictures, TravelsSceneArt art,
        List<TravelsPicture> cards, CancellationToken cancellationToken)
    {
        var shade = TravelsSceneShade.Measure(pictures, art);
        var unfaded = new List<string>();
        var sheet = shade.Sheet;
        // The wall face: a cut or a flattened side wall, at its own size; its factor's divisor is the shade's (P, or 1
        // for a flattened ice wall, its own brightness reference).
        var face = art.WallFace;
        var wallFace = face.LensArt is { } lensArt
            ? AtlasPart(sheet, shade, face, lensArt, unfaded)
            : Part(sheet, shade, face.Picture + " wall face", face.Width, face.Height, face.Rgba,
                face.HasTransparency, shade.WallFaceDivisor, ScenePaletteLightEvaluation.Pixel, unfaded);
        var closing = Part(sheet, shade, art.Closing.Picture + " closing face", art.Closing, 1,
            ScenePaletteLightEvaluation.Pixel, unfaded);
        var floor = Part(sheet, shade, art.FloorTile.Picture + " floor tile", art.FloorTile.Width,
            art.FloorTile.Height, art.FloorTile.Rgba, art.FloorTile.HasTransparency, 1,
            ScenePaletteLightEvaluation.Pixel, unfaded);
        var ceiling = Part(sheet, shade, art.CeilingTile.Picture + " ceiling tile", art.CeilingTile.Width,
            art.CeilingTile.Height, art.CeilingTile.Rgba, art.CeilingTile.HasTransparency, 1,
            ScenePaletteLightEvaluation.Pixel, unfaded);
        DraftPart? gate = null;
        if (art.Gate is { } gateCut)
        {
            gate = Part(sheet, shade, gateCut.Picture + " gate", gateCut, 1, ScenePaletteLightEvaluation.Pixel,
                unfaded);
        }

        var cardParts = new Dictionary<string, DraftPart?>(StringComparer.Ordinal);
        foreach (var card in cards)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var whole = TravelsSceneCards.Whole(card);
            cardParts[card.Name] = Part(sheet, shade, card.Name, whole, 1, ScenePaletteLightEvaluation.Instance,
                unfaded);
        }

        unfaded.Sort(StringComparer.Ordinal);
        return new SheetDraft(shade, wallFace, closing, floor, ceiling, gate, cardParts, unfaded);
    }

    /// <summary>A cut surface's draft, or null when it does not palettize (its name then joins the unfaded).</summary>
    private static DraftPart? Part(string sheet, TravelsSceneShade shade, string name, TravelsSceneCut cut,
        double picture, ScenePaletteLightEvaluation evaluation, List<string> unfaded)
    {
        return Part(sheet, shade, name, cut.Width, cut.Height, cut.Rgba, cut.HasTransparency, picture, evaluation,
            unfaded);
    }

    /// <summary>A surface's draft, or null when it does not palettize (its name then joins the unfaded).</summary>
    private static DraftPart? Part(string sheet, TravelsSceneShade shade, string name, int width, int height,
        byte[] rgba, bool masked, double picture, ScenePaletteLightEvaluation evaluation, List<string> unfaded)
    {
        if (TravelsSceneFadeTable.TryIndex(name, width, height, rgba, masked) is not { } image)
        {
            unfaded.Add(name);
            return null;
        }

        var codes = TravelsSceneFadeTable.Codes(image.Palette, image.TransparentIndex, shade, picture);
        var tableId = "fade/" + sheet + "/" + image.Sha256[..16] + "/" + Digest(codes)[..16];
        return new DraftPart(image, codes, tableId, evaluation);
    }

    /// <summary>
    ///     A wall face's draft under the game lens: the atlas of its picture and its side art
    ///     (<see cref="TravelsSceneLensArt" />), the art's palette entries unfaded; null when the atlas does not
    ///     palettize (its name then joins the unfaded, and no art map is made for it).
    /// </summary>
    private static DraftPart? AtlasPart(string sheet, TravelsSceneShade shade, TravelsSceneWallFace face,
        TravelsSceneLensArt lensArt, List<string> unfaded)
    {
        var name = face.Picture + " wall face";
        if (TravelsSceneFadeTable.TryIndexAtlas(name, face.ImageWidth, face.ImageHeight, face.ImageRgba(),
                lensArt.AtlasArtFirst, lensArt.AtlasArtLast) is not { } atlas)
        {
            unfaded.Add(name);
            return null;
        }

        var codes = TravelsSceneFadeTable.Codes(atlas.Image.Palette, null, shade, shade.WallFaceDivisor,
            atlas.ArtEntry);
        var tableId = "fade/" + sheet + "/" + atlas.Image.Sha256[..16] + "/" + Digest(codes)[..16];
        return new DraftPart(atlas.Image, codes, tableId, ScenePaletteLightEvaluation.Pixel);
    }

    /// <summary>The lowercase hexadecimal SHA-256 of bytes.</summary>
    private static string Digest(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>One surface: its image, its table bytes and id, and where its row is evaluated.</summary>
    private sealed record DraftPart(TravelsSceneFadeImage Image, byte[] Codes, string TableId,
        ScenePaletteLightEvaluation Evaluation)
    {
        /// <summary>The faded material's parts under an environment id.</summary>
        /// <param name="environmentId">The environment id.</param>
        /// <param name="lensDoor">Whether the surface is a lens door (design d20 3.7: the floor and ceiling under the lens).</param>
        public TravelsSceneFadeMaterial Finish(string environmentId, bool lensDoor = false)
        {
            return new TravelsSceneFadeMaterial(Image, TableId,
                TravelsSceneFadeTable.Program(environmentId, Image, TableId, Evaluation, lensDoor));
        }
    }

    /// <summary>One sheet's drafts.</summary>
    private sealed record SheetDraft(TravelsSceneShade Shade, DraftPart? WallFace, DraftPart? Closing,
        DraftPart? Floor, DraftPart? Ceiling, DraftPart? Gate, Dictionary<string, DraftPart?> Cards,
        List<string> Unfaded)
    {
        /// <summary>Every draft that palettized.</summary>
        public IEnumerable<DraftPart> Parts()
        {
            DraftPart?[] fixedParts = [WallFace, Closing, Floor, Ceiling, Gate];
            return fixedParts.Concat(Cards.Values).OfType<DraftPart>();
        }

        /// <summary>
        ///     The sheet's faded materials under an environment id, whether the art map reads its side art, and whether
        ///     the environment carries the game's depth scale, under which the floor and ceiling are lens doors: shut at
        ///     the game's spots, where its own background shows, and opening as the lens eases (design d20 3.7).
        /// </summary>
        public TravelsSceneFadeSheet Finish(string environmentId, bool readsSideArt, bool lensDoors)
        {
            var cards = new Dictionary<string, TravelsSceneFadeMaterial?>(StringComparer.Ordinal);
            foreach (var (name, part) in Cards)
            {
                cards[name] = part?.Finish(environmentId);
            }

            return new TravelsSceneFadeSheet(environmentId, Shade, WallFace?.Finish(environmentId),
                Closing?.Finish(environmentId), Floor?.Finish(environmentId, lensDoors),
                Ceiling?.Finish(environmentId, lensDoors),
                Gate?.Finish(environmentId), cards, [.. Unfaded])
            {
                ReadsSideArt = readsSideArt
            };
        }
    }
}
