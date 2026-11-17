using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>One object of a map as an upright card.</summary>
/// <param name="Kind">The object's kind.</param>
/// <param name="X">The column of its cell.</param>
/// <param name="Y">The row of its cell.</param>
/// <param name="Name">The card node's name, such as <c>Bandit (monster type 2) at (5, 1)</c>.</param>
/// <param name="Picture">The index of its picture in <see cref="TravelsSceneCardSet.Pictures" />.</param>
/// <param name="Unsettled">
///     Whether the game's own view may not draw this object (Dawnstar's monster types 11 to 40 and its champions:
///     <see cref="TravelsObjectArt.CrosswiseBandsReason" />, <see cref="TravelsObjectArt.ChampionReason" />).
/// </param>
internal sealed record TravelsSceneCard(TravelsSlotKind Kind, int X, int Y, string Name, int Picture, bool Unsettled);

/// <summary>The cards of one map, the pictures they show, and every object that stands without a card.</summary>
/// <param name="State">The label of the objects' state (<see cref="TravelsObjectStates.Label" />).</param>
/// <param name="RuleId">The rule set that placed the objects, or the hub rule's id.</param>
/// <param name="Refusal">Why the map has no monsters and chests, or null.</param>
/// <param name="Monsters">The map's monster records.</param>
/// <param name="Chests">The map's chest records.</param>
/// <param name="People">The map's people.</param>
/// <param name="Pictures">The distinct pictures the cards show, in first-use order.</param>
/// <param name="Cards">The cards: the monsters in record order, then the chests in position order, then the people.</param>
/// <param name="NotCarded">Each object without a card, named with its cell and why.</param>
internal sealed record TravelsSceneCardSet(
    string State,
    string RuleId,
    string? Refusal,
    int Monsters,
    int Chests,
    int People,
    ImmutableArray<TravelsPicture> Pictures,
    ImmutableArray<TravelsSceneCard> Cards,
    ImmutableArray<string> NotCarded)
{
    /// <summary>The cards of one kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The count.</returns>
    public int CountOf(TravelsSlotKind kind)
    {
        var count = 0;
        foreach (var card in Cards)
        {
            if (card.Kind == kind)
            {
                count++;
            }
        }

        return count;
    }
}

/// <summary>
///     The monsters, chests and people of a Stormhold or Dawnstar map model as upright cards: one camera-facing quad per
///     object, standing on the middle of its cell, showing the whole picture the game draws for that object two cells
///     ahead.
/// </summary>
/// <remarks>
///     <para>
///         <b>Which picture.</b> The middle-distance picture of the games' view slots 4 to 6, as
///         <see cref="TravelsObjectArt.CardPicture" /> names it from the games' picture tables (TRAVELS-3D
///         S6-slots-dawnstar 5.3 and 7.1, S6-slots-stormhold 5.1 and 5.2): Dawnstar's bandit, thief, troll and ice mid
///         pictures by type, the bandit mid pictures for its people by the name the game offers, <c>chestmidclosed</c>;
///         Stormhold's families' mid <c>.cus</c> pictures and <c>chestmidclosed.cus</c>. Dawnstar's types 11 to 40 and
///         its champions get the pictures its drawing code names although whether its view draws them is not settled
///         (the picture loader, S6-slots-dawnstar 11.1 and 11.2); the diagnostic counts them. Stormhold's camp people get
///         no card: the game draws them only when straight ahead, composed of parts (S6-slots-stormhold 7.3). Read from
///         the games' classes with <c>javap</c> as a behavior oracle and written down as a specification; clean room:
///         nothing is transliterated.
///     </para>
///     <para>
///         <b>Size, place and facing (DERIVED).</b> One unit a pixel, the scale of the face two cells ahead that fixes the
///         cell's 144 units (<see cref="TravelsSceneUnits" />); the card's bottom middle on the floor at the middle of the
///         cell, (144 x + 72, 0, 144 y + 72). The quad is built as <c>ArenaSceneFlats</c> builds a flat: about its
///         bottom-centre anchor, top-left, top-right, bottom-right, bottom-left, readable side +Z, normals zero (flat
///         shading derives them), UVs (0, 0) top-left to (1, 1) bottom-right, and the node carries the same camera-plane
///         billboard locked about document +Y. The games draw their object pictures flat to the screen; the cards are this
///         app's presentation and were not compared with the running games.
///     </para>
///     <para>
///         <b>Material.</b> The whole picture as a derived cut image
///         (<see cref="TravelsSceneImages.Cut(string, TravelsSceneCut, string, string)" />), unlit,
///         double-sided, masked at 0.5 when a pixel is transparent, else opaque, through the cards' sampler (nearest,
///         clamped to the edge), which the document holds as sampler <see cref="SamplerIndex" />.
///     </para>
///     <para>
///         <b>Pictures the install lacks.</b> <see cref="ReadPictures" /> reads each picture on its own; a picture that
///         is missing or does not read leaves its objects without a card, each named with the reason, and the rest of
///         the map's cards stand.
///     </para>
/// </remarks>
internal static class TravelsSceneCards
{
    /// <summary>The code of the diagnostic that says what the cards are.</summary>
    public const string Diagnostic = "bmt.travels.object-cards";

    /// <summary>The label of the <c>scene.markers</c> layer set when it holds cards.</summary>
    public const string MarkersLayerLabel = "Object cards";

    /// <summary>The evidence of the cards' facing.</summary>
    public const string FacingRule =
        "the game draws every object picture flat to the screen, never turned (S6-slots-dawnstar 5, " +
        "S6-slots-stormhold 5)";

    /// <summary>Why a card image is taken.</summary>
    public const string ImageReason = "the whole picture the game draws for this object two cells ahead";

    /// <summary>The document index of the cards' sampler: the map's own sampler is index 0.</summary>
    public const int SamplerIndex = 1;

    /// <summary>
    ///     The most characters the cards diagnostic's text holds: Shared's export keeps a source diagnostic only up to
    ///     2,048 characters and omits a longer one whole (<c>ModelSourceDiagnosticSnapshot.MaximumMessageCharacters</c>,
    ///     internal to Shared). The fixed parts take at most 1,421 (the first sentence 242, a quoted refusal 438, the
    ///     derivation 517, the Dawnstar sentence 224), so at least 627 remain for the uncarded objects.
    /// </summary>
    public const int MaximumTextCharacters = 2048;

    /// <summary>The tail of the hub's generated text when a person stands as a card.</summary>
    public const string HubTail =
        "The people whose picture the install holds stand as cards (diagnostic " + Diagnostic +
        ", which names any other); anything the game writes while it runs is not drawn.";

    /// <summary>What the geometry text says is not modeled when a card stands.</summary>
    public const string NotModeled =
        "the objects as the game draws them (they stand as cards: diagnostic " + Diagnostic + ")";

    /// <summary>Why a Stormhold camp person has no card.</summary>
    public const string CampReason =
        "the game draws the camp's people only when straight ahead, composed of parts (S6-slots-stormhold 7.3), and " +
        "has no single picture for them";

    /// <summary>Why a monster of a type outside the picture tables has no card.</summary>
    public const string NoPictureReason = "the game's picture table has no picture for this type";

    /// <summary>Why the color space of a Stormhold card image is sRGB (Assumed).</summary>
    public const string CusColorSpaceEvidence =
        "the .cus pictures' 4-bit channels widened by 17, this port's choice (how the phone widens them is not " +
        "written); a phone screen's response is not known";

    /// <summary>The view slot whose picture a card shows: slot 5, two cells straight ahead.</summary>
    private const int MiddleSlot = 5;

    private const string Derivation =
        "Each card is the whole picture the game draws for that object two cells ahead (its middle slots 4 to 6), " +
        "one unit a pixel, standing on the floor at the middle of its cell and turned to the camera, as the game " +
        "draws its object pictures flat to the screen; the size and the standing point are DERIVED from the scale " +
        "of the face two cells ahead. No card was compared with the running games: the cards are this app's " +
        "presentation. The 3D view's walk passes through the monster and chest cards; a person's cell blocks it. ";

    private const int MaximumQuotedRefusal = 400;

    private const string NotCardedOpening = "Not carded: ";

    private const string LongRefusalSentence =
        "No monster or chest is placed here; the payload's objects.refusal says why. ";

    private static readonly string[] PlacedNotGenerated = ["bags and items", "neighbor maps past an edge"];

    private static readonly string[] RefusedNotGenerated =
        ["monsters", "chests", "bags and items", "neighbor maps past an edge"];

    /// <summary>
    ///     The billboard every card declares: camera-plane aim locked about document +Y, front +Z, up +Y, as
    ///     <c>ArenaSceneFlats.Billboard</c>.
    /// </summary>
    public static SceneBillboard Billboard { get; } = new(SceneBillboardAim.CameraPlane, Vector3.UnitY, true,
        Vector3.Zero, Vector3.Zero, null, Vector3.UnitZ, Vector3.UnitY, null, SceneBillboardAxisFrame.Document,
        facingProvenance: SceneValueProvenance.ReverseEngineered, facingEvidence: FacingRule);

    /// <summary>The cards' sampler: nearest, clamped to the edge both ways.</summary>
    public static SceneSampler Sampler { get; } = new(SceneTextureWrap.ClampToEdge, SceneTextureWrap.ClampToEdge,
        SceneTextureFilter.Nearest, SceneTextureFilter.Nearest);

    /// <summary>A card quad's triangles, counter-clockwise seen from +Z (as <c>ArenaSceneFlats.QuadIndices</c>).</summary>
    public static IReadOnlyList<int> QuadIndices { get; } = [0, 3, 2, 0, 2, 1];

    /// <summary>The card pictures a map's objects name, each once, in first-use order.</summary>
    /// <param name="objects">The map's objects.</param>
    /// <param name="art">The game's object art.</param>
    /// <returns>The picture names (none for an object the art has no card picture for).</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static ImmutableArray<string> CardPictureNames(TravelsMapObjects objects, TravelsObjectArt art)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(art);
        var names = new List<string>();
        foreach (var monster in objects.Monsters)
        {
            Note(names, art.CardPicture(TravelsSlotKind.Monster, monster.Type, null));
        }

        if (objects.Chests.Length > 0)
        {
            Note(names, art.CardPicture(TravelsSlotKind.Chest, 0, null));
        }

        foreach (var person in objects.People)
        {
            Note(names, art.CardPicture(TravelsSlotKind.Person, 0, person.SlotName));
        }

        return [.. names];
    }

    /// <summary>
    ///     Reads the named card pictures of an install, each on its own, so that a picture which is missing or does not
    ///     read costs only its own cards (see the type remarks).
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="root">The JAR's path, or the path of the directory it was unpacked into.</param>
    /// <param name="names">The pictures to read; a name given twice is read once.</param>
    /// <returns>The pictures read, and why each other one was not, by name.</returns>
    /// <exception cref="ArgumentNullException">The game or the names are null.</exception>
    /// <exception cref="ArgumentException">The root is blank.</exception>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    public static (TravelsObjectPictures Pictures, IReadOnlyDictionary<string, string> Unread) ReadPictures(
        TravelsViewGame game, string root, IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(names);
        var read = new List<TravelsPicture>(names.Count);
        var unread = new Dictionary<string, string>(StringComparer.Ordinal);
        if (names.Count == 0)
        {
            return (new TravelsObjectPictures(read), unread);
        }

        using var files = TravelsPictureStore.Mount(game, root);
        foreach (var name in names.Distinct(StringComparer.Ordinal))
        {
            try
            {
                read.Add(TravelsObjectPictures.Read(game, files, [name])[name]);
            }
            catch (InvalidDataException error)
            {
                unread[name] = error.Message;
            }
        }

        return (new TravelsObjectPictures(read), unread);
    }

    /// <summary>
    ///     The cards of a map's objects: each monster (record order), chest (position order) and person (row order)
    ///     whose card picture was read stands as a card; every other object is named in
    ///     <see cref="TravelsSceneCardSet.NotCarded" /> with why.
    /// </summary>
    /// <param name="objects">The map's objects.</param>
    /// <param name="art">The game's object art.</param>
    /// <param name="pictures">The card pictures read.</param>
    /// <param name="unread">Why each card picture that was not read was not, by name.</param>
    /// <returns>The set, which may hold no card.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static TravelsSceneCardSet For(TravelsMapObjects objects, TravelsObjectArt art,
        TravelsObjectPictures pictures, IReadOnlyDictionary<string, string> unread)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(art);
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(unread);
        var culture = CultureInfo.InvariantCulture;
        var names = new List<string>();
        var chosen = new List<TravelsPicture>();
        var cards = ImmutableArray.CreateBuilder<TravelsSceneCard>();
        var notCarded = ImmutableArray.CreateBuilder<string>();

        void Add(TravelsSlotKind kind, int x, int y, string name, string? picture, bool unsettled, string noPicture)
        {
            if (picture is null)
            {
                notCarded.Add(name + " (" + noPicture + ")");
                return;
            }

            if (!pictures.Names.Contains(picture))
            {
                var why = "it was not read";
                if (unread.TryGetValue(picture, out var reason))
                {
                    why = reason.TrimEnd('.');
                }

                notCarded.Add(string.Create(culture, $"{name} (its picture {picture} is not available: {why})"));
                return;
            }

            var index = names.IndexOf(picture);
            if (index < 0)
            {
                index = names.Count;
                names.Add(picture);
                chosen.Add(pictures[picture]);
            }

            cards.Add(new TravelsSceneCard(kind, x, y, name, index, unsettled));
        }

        foreach (var monster in objects.Monsters)
        {
            Add(TravelsSlotKind.Monster, monster.X, monster.Y,
                string.Create(culture,
                    $"{monster.TypeName} (monster type {monster.Type}) at ({monster.X}, {monster.Y})"),
                art.CardPicture(TravelsSlotKind.Monster, monster.Type, null),
                art.NotDrawnReason(monster.Type, MiddleSlot) is not null, NoPictureReason);
        }

        foreach (var chest in objects.Chests)
        {
            Add(TravelsSlotKind.Chest, chest.X, chest.Y,
                string.Create(culture, $"chest {chest.Position} at ({chest.X}, {chest.Y})"),
                art.CardPicture(TravelsSlotKind.Chest, 0, null), false, NoPictureReason);
        }

        foreach (var person in objects.People)
        {
            Add(TravelsSlotKind.Person, person.X, person.Y,
                string.Create(culture, $"{person.Name} at ({person.X}, {person.Y})"),
                art.CardPicture(TravelsSlotKind.Person, 0, person.SlotName),
                art.PersonNotDrawnReason(person.Row) is not null, CampReason);
        }

        return new TravelsSceneCardSet(TravelsObjectStates.Label(objects.State), objects.Provenance.RuleId,
            objects.Provenance.Refusal, objects.Monsters.Length, objects.Chests.Length, objects.People.Length,
            [.. chosen], cards.ToImmutable(), notCarded.ToImmutable());
    }

    /// <summary>The bottom middle of a card on its cell: (144 x + 72, 0, 144 y + 72).</summary>
    /// <param name="x">The column, 0 the west.</param>
    /// <param name="y">The row, 0 the north.</param>
    /// <returns>The point in the map's own frame.</returns>
    public static Vector3 Anchor(int x, int y)
    {
        return new Vector3(TravelsSceneUnits.CellUnits * x + TravelsSceneUnits.HalfCell, 0f,
            TravelsSceneUnits.CellUnits * y + TravelsSceneUnits.HalfCell);
    }

    /// <summary>
    ///     The quad of a card about its bottom-centre anchor (the node origin): top-left, top-right, bottom-right,
    ///     bottom-left, x within +-width / 2 and y from 0 to height; normals zero (flat shading derives them); UVs (0, 0)
    ///     top-left to (1, 1) bottom-right.
    /// </summary>
    /// <param name="width">The picture's width: one unit a pixel.</param>
    /// <param name="height">The picture's height.</param>
    /// <returns>The vertices.</returns>
    public static SceneVertex[] QuadVertices(int width, int height)
    {
        var half = width / 2f;
        var white = Vector4.One;
        return
        [
            new SceneVertex(new Vector3(-half, height, 0f), Vector3.Zero, white, new Vector2(0f, 0f)),
            new SceneVertex(new Vector3(half, height, 0f), Vector3.Zero, white, new Vector2(1f, 0f)),
            new SceneVertex(new Vector3(half, 0f, 0f), Vector3.Zero, white, new Vector2(1f, 1f)),
            new SceneVertex(new Vector3(-half, 0f, 0f), Vector3.Zero, white, new Vector2(0f, 1f))
        ];
    }

    /// <summary>A picture as a cut of itself: every pixel as it is, the digest of its decoded RGBA.</summary>
    /// <param name="picture">The picture.</param>
    /// <returns>The cut, at (0, 0) and the picture's size.</returns>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    public static TravelsSceneCut Whole(TravelsPicture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        var rgba = picture.Rgba.ToArray();
        var transparent = false;
        for (var at = 3; at < rgba.Length; at += 4)
        {
            if (rgba[at] == 0)
            {
                transparent = true;
                break;
            }
        }

        var digest = Convert.ToHexStringLower(SHA256.HashData(rgba));
        return new TravelsSceneCut(picture.Name, 0, 0, picture.Width, picture.Height, rgba, transparent, digest);
    }

    /// <summary>
    ///     The image, material and mesh of one card picture: the image and the material at one document index, the
    ///     mesh's primitive bound to that material.
    /// </summary>
    /// <param name="picture">The picture.</param>
    /// <param name="index">The document index the image and the material take.</param>
    /// <returns>The three elements, each named <c>card &lt;picture&gt;</c>.</returns>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    public static (SceneImage Image, SceneMaterial Material, SceneMesh Mesh) Elements(TravelsPicture picture,
        int index)
    {
        ArgumentNullException.ThrowIfNull(picture);
        var cut = Whole(picture);
        var name = "card " + picture.Name;
        var evidence = TravelsSceneImages.ColorSpaceEvidence;
        if (picture.Name.EndsWith(".cus", StringComparison.Ordinal))
        {
            evidence = CusColorSpaceEvidence;
        }

        var image = TravelsSceneImages.Cut(name, cut, ImageReason, evidence);
        var mode = SceneAlphaMode.Opaque;
        if (cut.HasTransparency)
        {
            mode = SceneAlphaMode.Mask;
        }

        var material = new SceneMaterial(name, Vector4.One, new SceneTextureBinding(index, SamplerIndex),
            alphaMode: mode, alphaCutoff: 0.5f, doubleSided: true, unlit: true);
        return (image, material, Mesh(picture, index));
    }

    /// <summary>The mesh of one card picture: its quad bound to a material (D9: the faded copy's own).</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="material">The document index of the material.</param>
    /// <returns>The mesh, named <c>card &lt;picture&gt;</c>.</returns>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    public static SceneMesh Mesh(TravelsPicture picture, int material)
    {
        ArgumentNullException.ThrowIfNull(picture);
        var name = "card " + picture.Name;
        var primitive = new ScenePrimitive(name, QuadVertices(picture.Width, picture.Height), QuadIndices,
            materialIndex: material, normalMode: SceneNormalMode.Flat)
        {
            NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
        };
        return new SceneMesh(name, [primitive]);
    }

    /// <summary>The node of a card: its name, its anchor, its picture's mesh and the cards' billboard.</summary>
    /// <param name="card">The card.</param>
    /// <param name="mesh">The document index of its picture's mesh.</param>
    /// <returns>The node.</returns>
    /// <exception cref="ArgumentNullException">The card is null.</exception>
    public static SceneNode Node(TravelsSceneCard card, int mesh)
    {
        ArgumentNullException.ThrowIfNull(card);

        // The exact typed billboard and no legacy presentation, as ArenaSceneFlats places its flats.
        return new SceneNode(card.Name, Matrix4x4.CreateTranslation(Anchor(card.X, card.Y)), meshIndex: mesh)
        {
            Role = SceneNodeRole.Transform,
            Billboard = Billboard
        };
    }

    /// <summary>The tail of a dungeon's generated text with a card set.</summary>
    /// <param name="cards">The set.</param>
    /// <returns>
    ///     The kinds that stand as cards (only those with a card; "no object" without one), after the refusal's
    ///     sentence when no monster or chest was placed.
    /// </returns>
    /// <exception cref="ArgumentNullException">The set is null.</exception>
    public static string GeneratedTail(TravelsSceneCardSet cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var kinds = CardedKinds(cards);
        var stand = "no object stands as a card";
        if (kinds.Length > 0)
        {
            stand = "the " + kinds + " stand as cards";
        }

        if (cards.Refusal is not { } refusal)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"Not generated: bags and items; {stand} (diagnostic {Diagnostic}).");
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"Not placed: monsters and chests ({refusal}). Not generated: bags and items; {stand} (diagnostic " +
            $"{Diagnostic}).");
    }

    /// <summary>The payload's <c>notGenerated</c> list with a card set.</summary>
    /// <param name="cards">The set.</param>
    /// <returns>Bags and items and the neighbor maps; the monsters and chests first when they were not placed.</returns>
    /// <exception cref="ArgumentNullException">The set is null.</exception>
    public static IReadOnlyList<string> NotGenerated(TravelsSceneCardSet cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        if (cards.Refusal is null)
        {
            return PlacedNotGenerated;
        }

        return RefusedNotGenerated;
    }

    /// <summary>The payload's <c>objects</c> node: the state, the rule, the counts, the pictures and the uncarded.</summary>
    /// <param name="cards">The set.</param>
    /// <returns>The node.</returns>
    /// <exception cref="ArgumentNullException">The set is null.</exception>
    public static JsonObject PayloadNode(TravelsSceneCardSet cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        return new JsonObject
        {
            ["state"] = cards.State,
            ["rule"] = cards.RuleId,
            ["refusal"] = cards.Refusal,
            ["monsters"] = cards.Monsters,
            ["chests"] = cards.Chests,
            ["people"] = cards.People,
            ["cards"] = cards.Cards.Length,
            ["pictures"] = new JsonArray(cards.Pictures.Select(static picture => (JsonNode?)picture.Name).ToArray()),
            ["notCarded"] = new JsonArray(cards.NotCarded.Select(static item => (JsonNode?)item).ToArray())
        };
    }

    /// <summary>The text of the cards diagnostic.</summary>
    /// <param name="cards">The set.</param>
    /// <returns>
    ///     The state and the card counts, the refusal when no monster or chest was placed (left to the payload's
    ///     <c>objects.refusal</c> past 400 characters), the derivation and its limits, the objects without a card (as
    ///     many as fit <see cref="MaximumTextCharacters" />, then how many more; the payload's <c>objects.notCarded</c>
    ///     names every one), and how many cards stand for objects Dawnstar's view may not draw.
    /// </returns>
    /// <exception cref="ArgumentNullException">The set is null.</exception>
    public static string DiagnosticText(TravelsSceneCardSet cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var culture = CultureInfo.InvariantCulture;
        var monsters = cards.CountOf(TravelsSlotKind.Monster);
        var chests = cards.CountOf(TravelsSlotKind.Chest);
        var people = cards.CountOf(TravelsSlotKind.Person);
        var head = string.Create(culture,
            $"Objects {cards.State}: {monsters} monsters, {chests} chests and {people} people stand as upright " +
            $"cards on their cells; {TravelsObjectStates.AtStartSentence}. ");
        if (cards.Refusal is { } refusal)
        {
            var refused = LongRefusalSentence;
            if (refusal.Length <= MaximumQuotedRefusal)
            {
                refused = string.Create(culture, $"No monster or chest is placed here: {refusal}. ");
            }

            head += refused;
        }

        head += Derivation;
        var unsettled = 0;
        foreach (var card in cards.Cards)
        {
            if (card.Unsettled)
            {
                unsettled++;
            }
        }

        var tail = string.Empty;
        if (unsettled > 0)
        {
            // S6-slots-dawnstar 11.1 and 11.2: the picture loader decides whether the game has these pictures.
            tail = string.Create(culture,
                $"{unsettled} of these cards stand for objects that Dawnstar's view may not draw (trolls, ice " +
                $"warriors and champions: its picture loader is not settled, S6-slots-dawnstar 11.1 and 11.2); they " +
                $"show the pictures its drawing code names. ");
        }

        var text = head + NotCardedText(cards.NotCarded, MaximumTextCharacters - head.Length - tail.Length) + tail;
        return text.TrimEnd();
    }

    /// <summary>The kinds that have a card, in the order monsters, chests, people.</summary>
    /// <param name="cards">The set.</param>
    /// <returns>Such as <c>monsters and chests</c>; empty when no card stands.</returns>
    private static string CardedKinds(TravelsSceneCardSet cards)
    {
        var kinds = new List<string>(3);
        if (cards.CountOf(TravelsSlotKind.Monster) > 0)
        {
            kinds.Add("monsters");
        }

        if (cards.CountOf(TravelsSlotKind.Chest) > 0)
        {
            kinds.Add("chests");
        }

        if (cards.CountOf(TravelsSlotKind.Person) > 0)
        {
            kinds.Add("people");
        }

        return kinds.Count switch
        {
            0 => string.Empty,
            1 => kinds[0],
            2 => kinds[0] + " and " + kinds[1],
            _ => kinds[0] + ", " + kinds[1] + " and " + kinds[2]
        };
    }

    /// <summary>
    ///     The objects without a card: all of them when they fit the room, else as many as fit, in order, and how many
    ///     more there are.
    /// </summary>
    /// <param name="notCarded">The objects without a card.</param>
    /// <param name="room">The characters this part may take.</param>
    /// <returns>The part, ending in a space; empty when every object has a card.</returns>
    private static string NotCardedText(ImmutableArray<string> notCarded, int room)
    {
        if (notCarded.IsEmpty)
        {
            return string.Empty;
        }

        var whole = NotCardedOpening + string.Join("; ", notCarded) + ". ";
        if (whole.Length <= room)
        {
            return whole;
        }

        var named = new List<string>();
        var length = NotCardedOpening.Length + 2;
        foreach (var item in notCarded)
        {
            var added = item.Length;
            if (named.Count > 0)
            {
                added += 2;
            }

            if (length + added + MoreText(notCarded.Length - named.Count - 1).Length > room)
            {
                break;
            }

            named.Add(item);
            length += added;
        }

        if (named.Count == 0)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{notCarded.Length} objects stand without a card; the payload's objects.notCarded names every " +
                $"one. ");
        }

        return NotCardedOpening + string.Join("; ", named) + ". " + MoreText(notCarded.Length - named.Count);
    }

    /// <summary>The sentence that counts the objects without a card that the text does not name.</summary>
    /// <param name="more">How many.</param>
    /// <returns>The sentence, ending in a space.</returns>
    private static string MoreText(int more)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{more} more stand without a card; the payload's objects.notCarded names every one. ");
    }

    /// <summary>Adds a picture name once, keeping the first-use order.</summary>
    private static void Note(List<string> names, string? name)
    {
        if (name is not null && !names.Contains(name, StringComparer.Ordinal))
        {
            names.Add(name);
        }
    }
}
