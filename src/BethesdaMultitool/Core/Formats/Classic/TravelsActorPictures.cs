using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The pictures of a Stormhold or Dawnstar actor for the Actors tab and <c>classic actors export</c>: the near figure
///     the game composes for the cell straight ahead, drawn alone, and the whole middle and far pictures.
/// </summary>
/// <remarks>
///     <para>
///         <b>Keys.</b> A monster is <c>monster/</c> and its type; a person is <c>person/</c> and the row of the game's
///         people table (<see cref="TravelsObjectRules.HubPeople" />, <see cref="TravelsObjectRules.Champions" />).
///     </para>
///     <para>
///         <b>What is drawn</b> (docs/formats/reference/travels-mobile.md, "Stormhold and Dawnstar: the actors'
///         pictures"). Near: the parts of <see cref="TravelsObjectArt.NearMonster" /> (for a person, the type and head
///         frame of <see cref="TravelsObjectArt.PersonAhead" />), drawn by <see cref="TravelsFigures.Compose" /> on the
///         game's 176 x 156 view area and cropped to its opaque pixels. Middle and far: the whole pictures of
///         <see cref="TravelsObjectArt.MonsterWhole" /> or, for a Dawnstar person,
///         <see cref="TravelsObjectArt.PersonWhole" />; a Stormhold person has the near figure only, as the game draws
///         its people only straight ahead. Dawnstar's types 11 to 40 are drawn with the loader caveat
///         (<see cref="TravelsObjectArt.CrosswiseBandsReason" />), Stormhold's types 36, 37 and 40 end after their body
///         (<see cref="TravelsObjectArt.MissingPartReason" />), Dawnstar's champions have no picture
///         (<see cref="TravelsObjectArt.ChampionReason" />). Drawn by the games' written rules from the install's own
///         pictures, on a transparent background; not compared with the running game's pixels.
///     </para>
///     <para>
///         <b>Never throws for the install.</b> A picture that is missing or does not read costs only its own frame (a
///         near figure needs every part); an install that cannot be opened gives a set with no picture whose caption
///         says why. The frames are bottom-aligned: each starts the tallest drawn frame's height less its own below
///         the row's top (a presentation choice, not the game's). Bounded: the near figure is at most 176 x 156; a
///         middle or far picture is the size its reader decoded.
///     </para>
/// </remarks>
internal static class TravelsActorPictures
{
    /// <summary>The key prefix of a monster: <c>monster/</c> and its type.</summary>
    public const string MonsterKeyPrefix = "monster/";

    /// <summary>The key prefix of a person: <c>person/</c> and the people-table row.</summary>
    public const string PersonKeyPrefix = "person/";

    /// <summary>The near frame's key.</summary>
    public const string NearKey = "near";

    /// <summary>The middle frame's key.</summary>
    public const string MidKey = "mid";

    /// <summary>The far frame's key.</summary>
    public const string FarKey = "far";

    /// <summary>The near frame's accessible name.</summary>
    public const string NearName = "Near: the cell straight ahead";

    /// <summary>The middle frame's accessible name.</summary>
    public const string MidName = "Middle slots";

    /// <summary>The far frame's accessible name.</summary>
    public const string FarName = "Far slots";

    /// <summary>What was and was not compared, said in every caption with a picture.</summary>
    public const string StatedComparison =
        "Drawn by the games' written rules from the install's own pictures, alone on a transparent background (the " +
        "game draws it over the walls of its cell); not compared with the running game's pixels.";

    /// <summary>
    ///     Said when a part's rectangle reaches past the view area (<see cref="TravelsFigure.ReachesPastView" />, which
    ///     does not look at the pixels outside, so the sentence claims no visible cut).
    /// </summary>
    public const string CutByViewSentence =
        "A part's picture reaches past the game's 176 x 156 view area; whatever of it lies outside is cut there, as on " +
        "the game's screen.";

    /// <summary>Said of Stormhold's type 41.</summary>
    public const string WardenSentence = "The game gives map 37's last room this type (its boss).";

    /// <summary>A person's stats' source.</summary>
    public const string PeopleSource = "from the game's code (no data file holds the people)";

    /// <summary>Said of every person.</summary>
    public const string PeopleSentence = "From the game's code (no data file holds the people).";

    /// <summary>Said of a Stormhold person.</summary>
    public const string StormholdPersonSentence =
        "Stormhold draws its people only straight ahead, so there is no middle or far picture.";

    /// <summary>A near figure whose pictures hold no opaque pixel in the view area.</summary>
    private const string NoOpaquePixel = "no pixel of the near figure inside the game's view area is opaque";

    /// <summary>The key of a monster type.</summary>
    /// <param name="type">The type, the record's <c>Id</c>.</param>
    /// <returns><c>monster/</c> and the type.</returns>
    public static string MonsterKey(int type)
    {
        return MonsterKeyPrefix + type.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The key of a person.</summary>
    /// <param name="row">The people-table row.</param>
    /// <returns><c>person/</c> and the row.</returns>
    public static string PersonKey(int row)
    {
        return PersonKeyPrefix + row.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Every picture an actor's set needs, each once, in the order of first use.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="key">The actor's key.</param>
    /// <returns>The names.</returns>
    /// <exception cref="ArgumentException">The key is blank, malformed, or names no person of the game.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    public static ImmutableArray<string> PictureNames(BethesdaGame game, string key)
    {
        return PlanFor(game, key).PictureNames();
    }

    /// <summary>Reads the pictures an actor needs from its install, each on its own, and draws them (see the type remarks).</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="installRoot">The JAR, or the folder it was unpacked into.</param>
    /// <param name="key">The actor's key.</param>
    /// <param name="cancellationToken">Checked before and after the read.</param>
    /// <returns>The pictures; a set with no picture and a caption "No picture: ..." when the install cannot be read.</returns>
    /// <exception cref="ArgumentException">The root or the key is blank, or the key is malformed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static ClassicActorPictureSet DrawFromInstall(BethesdaGame game, string installRoot, string key,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        var plan = PlanFor(game, key);
        cancellationToken.ThrowIfCancellationRequested();
        TravelsObjectPictures pictures;
        IReadOnlyDictionary<string, string> unread;
        try
        {
            (pictures, unread) = ReadPictures(TravelsViewGame.For(game), installRoot, plan.PictureNames());
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidDataException
                                            or NotSupportedException)
        {
            return Unreadable(plan, failure.Message);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Draw(game, key, pictures, unread);
    }

    /// <summary>Draws an actor's set from pictures already read (see the type remarks).</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="key">The actor's key.</param>
    /// <param name="pictures">The pictures read.</param>
    /// <param name="unread">Why each picture that was not read was not, by name; a name in neither is "not read".</param>
    /// <returns>The pictures, the caption and the status line.</returns>
    /// <exception cref="ArgumentNullException">The pictures or the unread names are null.</exception>
    /// <exception cref="ArgumentException">The key is blank, malformed, or names no person of the game.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    public static ClassicActorPictureSet Draw(BethesdaGame game, string key, TravelsObjectPictures pictures,
        IReadOnlyDictionary<string, string> unread)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(unread);
        var plan = PlanFor(game, key);
        var available = new HashSet<string>(pictures.Names, StringComparer.Ordinal);

        var near = DrawNear(plan, pictures, available, unread, out var reachesPastView);
        var drawn = new List<Drawn> { near };
        if (plan.HasWhole)
        {
            drawn.Add(DrawWhole(MidKey, MidName, plan.Mid, plan.WholeNotDrawn, pictures, available, unread));
            drawn.Add(DrawWhole(FarKey, FarName, plan.Far, plan.WholeNotDrawn, pictures, available, unread));
        }

        var tallest = drawn.Where(static frame => frame.Rgba is not null)
            .Select(static frame => frame.Height)
            .DefaultIfEmpty(0)
            .Max();
        var frames = drawn.Select(frame => new ClassicActorFrame(frame.Key, frame.AccessibleName, frame.Rgba,
            frame.Width, frame.Height, frame.Rgba is null ? 0 : tallest - frame.Height, frame.Missing)).ToList();

        var reasons = new List<string>();
        var caveats = new List<string>();
        if (plan.Partial is { } partial)
        {
            reasons.Add(partial);
        }

        if (plan.Caveat is { } caveat)
        {
            caveats.Add(caveat);
        }

        var status = ClassicActorPictureSource.StatusOf(frames, reasons, caveats);
        return new ClassicActorPictureSet(frames, Caption(plan, frames, reachesPastView), status);
    }

    /// <summary>The near frame: every part's picture read, then the figure composed and cropped.</summary>
    private static Drawn DrawNear(Plan plan, TravelsObjectPictures pictures, HashSet<string> available,
        IReadOnlyDictionary<string, string> unread, out bool reachesPastView)
    {
        reachesPastView = false;
        if (plan.NearNotDrawn is { } notDrawn)
        {
            return new Drawn(NearKey, NearName, null, 0, 0, notDrawn);
        }

        if (MissingText(plan.Near.Select(static part => part.Picture), available, unread) is { } missing)
        {
            return new Drawn(NearKey, NearName, null, 0, 0, missing);
        }

        if (TravelsFigures.Compose(plan.Near, pictures) is not { } figure)
        {
            return new Drawn(NearKey, NearName, null, 0, 0, NoOpaquePixel);
        }

        reachesPastView = figure.ReachesPastView;
        return new Drawn(NearKey, NearName, figure.Rgba, figure.Width, figure.Height, null);
    }

    /// <summary>A middle or far frame: the whole picture as it is read.</summary>
    private static Drawn DrawWhole(string key, string accessibleName, string? name, string notDrawn,
        TravelsObjectPictures pictures, HashSet<string> available, IReadOnlyDictionary<string, string> unread)
    {
        if (name is null)
        {
            return new Drawn(key, accessibleName, null, 0, 0, notDrawn);
        }

        if (MissingText([name], available, unread) is { } missing)
        {
            return new Drawn(key, accessibleName, null, 0, 0, missing);
        }

        var picture = pictures[name];
        return new Drawn(key, accessibleName, picture.Rgba.ToArray(), picture.Width, picture.Height, null);
    }

    /// <summary>Why some of the named pictures were not read (each once, joined with "; "), or null when all were.</summary>
    private static string? MissingText(IEnumerable<string> names, HashSet<string> available,
        IReadOnlyDictionary<string, string> unread)
    {
        var missing = new List<string>();
        foreach (var name in names.Distinct(StringComparer.Ordinal))
        {
            if (available.Contains(name))
            {
                continue;
            }

            var text = unread.TryGetValue(name, out var why) ? why : name + " was not read";
            if (!missing.Contains(text, StringComparer.Ordinal))
            {
                missing.Add(text);
            }
        }

        return missing.Count == 0 ? null : string.Join("; ", missing);
    }

    /// <summary>A set with no picture: every frame of the plan missing for the same reason.</summary>
    private static ClassicActorPictureSet Unreadable(Plan plan, string message)
    {
        var frames = new List<ClassicActorFrame> { new(NearKey, NearName, null, 0, 0, 0, message) };
        if (plan.HasWhole)
        {
            frames.Add(new ClassicActorFrame(MidKey, MidName, null, 0, 0, 0, message));
            frames.Add(new ClassicActorFrame(FarKey, FarName, null, 0, 0, 0, message));
        }

        return new ClassicActorPictureSet(frames, "No picture: " + message, "not drawn: " + message);
    }

    /// <summary>The caption: what is drawn and from which pictures, the notes, what was compared, every reason.</summary>
    private static string Caption(Plan plan, List<ClassicActorFrame> frames, bool reachesPastView)
    {
        var culture = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        if (plan.Near.IsEmpty)
        {
            text.Append("Near: no picture.");
        }
        else
        {
            text.Append(plan.Lead).Append(": ").AppendJoin(", ", plan.Near.Select(PartText)).Append('.');
        }

        if (plan.HasWhole)
        {
            text.Append(" Middle: ").Append(plan.Mid ?? "no picture").Append('.');
            text.Append(" Far: ").Append(plan.Far ?? "no picture").Append('.');
        }

        foreach (var note in plan.Notes)
        {
            text.Append(' ').Append(note);
        }

        if (frames.Exists(static frame => frame.Rgba is not null))
        {
            text.Append(' ').Append(StatedComparison);
        }

        if (reachesPastView)
        {
            text.Append(' ').Append(CutByViewSentence);
        }

        if (plan.Partial is { } partial)
        {
            text.Append(culture, $" The near figure ends after its body: {partial.TrimEnd('.')}.");
        }

        if (plan.Caveat is { } caveat)
        {
            text.Append(culture, $" Not settled: {caveat.TrimEnd('.')}.");
        }

        foreach (var frame in frames)
        {
            if (frame.Missing is { } missing)
            {
                text.Append(culture, $" {frame.AccessibleName}: not drawn, {missing.TrimEnd('.')}.");
            }
        }

        return text.ToString();
    }

    /// <summary>One part: the picture, its frame of the frame count when cut, its point, "mirrored" when mirrored.</summary>
    private static string PartText(TravelsObjectPart part)
    {
        var culture = CultureInfo.InvariantCulture;
        var x = part.X.ToString(culture);
        if (part.OffsetByWidth)
        {
            x += " + its width";
        }

        var text = part.FrameCount == 1
            ? part.Picture + string.Create(culture, $" at ({x}, {part.Y})")
            : part.Picture + string.Create(culture, $" frame {part.Frame} of {part.FrameCount} at ({x}, {part.Y})");
        return part.Mirrored ? text + " mirrored" : text;
    }

    /// <summary>What a key draws (see the type remarks).</summary>
    private static Plan PlanFor(BethesdaGame game, string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var art = TravelsObjectArt.For(game);
        var title = TravelsViewGame.For(game).Title;
        if (TryNumber(key, MonsterKeyPrefix, out var type))
        {
            return MonsterPlan(art, title, type);
        }

        if (TryNumber(key, PersonKeyPrefix, out var row))
        {
            return PersonPlan(art, title, game, row);
        }

        throw new ArgumentException(
            "A Stormhold or Dawnstar actor's picture key is monster/<type> or person/<row>; " + key + " is neither.",
            nameof(key));
    }

    /// <summary>A monster type's plan: its near parts, middle and far pictures, and the reasons that apply.</summary>
    private static Plan MonsterPlan(TravelsObjectArt art, string title, int type)
    {
        var near = art.NearMonster(type, -1);
        var reason = art.NotDrawnReason(type, 1);
        var dawnstar = art.Game == BethesdaGame.Dawnstar;
        var notes = ImmutableArray<string>.Empty;
        if (!dawnstar && type == TravelsObjectRules.FixedLastType)
        {
            notes = [WardenSentence];
        }

        return new Plan(
            string.Create(CultureInfo.InvariantCulture,
                $"Near: as {title} draws monster type {type} in the cell straight ahead"),
            near,
            near.IsEmpty ? TravelsViewObjectPass.NoPictureReason : null,
            dawnstar ? null : reason,
            dawnstar ? reason : null,
            true,
            art.MonsterWhole(type, false),
            art.MonsterWhole(type, true),
            TravelsViewObjectPass.NoPictureReason,
            notes);
    }

    /// <summary>A person's plan: composed straight ahead as a type with its own head frame; Dawnstar's whole pictures.</summary>
    private static Plan PersonPlan(TravelsObjectArt art, string title, BethesdaGame game, int row)
    {
        var rules = TravelsObjectRules.For(game);
        TravelsPersonSpec? found = null;
        foreach (var person in rules.HubPeople.Concat(rules.Champions))
        {
            if (person.Row == row)
            {
                found = person;
                break;
            }
        }

        if (found is not { } spec)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"{title}'s people table has no row {row}."), nameof(row));
        }

        var dawnstar = game == BethesdaGame.Dawnstar;
        var champion = art.PersonNotDrawnReason(row);
        var composed = champion is null ? art.PersonAhead(row) : null;
        var near = ImmutableArray<TravelsObjectPart>.Empty;
        var lead = string.Empty;
        string? partial = null;
        if (composed is { } ahead)
        {
            near = art.NearMonster(ahead.Type, ahead.Head);
            lead = string.Create(CultureInfo.InvariantCulture,
                $"Near: as {title} draws {spec.Name} straight ahead, composed as monster type {ahead.Type} with " +
                $"head frame {ahead.Head}");
            if (!dawnstar)
            {
                partial = art.NotDrawnReason(ahead.Type, 1);
            }
        }

        ImmutableArray<string> notes = [PeopleSentence];
        if (!dawnstar)
        {
            notes = [PeopleSentence, StormholdPersonSentence];
        }

        return new Plan(
            lead,
            near,
            champion ?? (near.IsEmpty ? TravelsViewObjectPass.NoPictureReason : null),
            partial,
            null,
            dawnstar,
            dawnstar && champion is null ? art.PersonWhole(spec.SlotName, false) : null,
            dawnstar && champion is null ? art.PersonWhole(spec.SlotName, true) : null,
            champion ?? TravelsViewObjectPass.NoPictureReason,
            notes);
    }

    /// <summary>The whole number after a key's prefix (digits only).</summary>
    private static bool TryNumber(string key, string prefix, out int value)
    {
        value = 0;
        return key.StartsWith(prefix, StringComparison.Ordinal)
               && int.TryParse(key.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    ///     Reads each named picture on its own, so that a picture which is missing or does not read costs only its own
    ///     frame. The same per-name read as the 3D view's object cards (TravelsSceneCards.ReadPictures), repeated here so
    ///     that this file depends on no modeling namespace.
    /// </summary>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    private static (TravelsObjectPictures Pictures, IReadOnlyDictionary<string, string> Unread) ReadPictures(
        TravelsViewGame game, string root, ImmutableArray<string> names)
    {
        var read = new List<TravelsPicture>(names.Length);
        var unread = new Dictionary<string, string>(StringComparer.Ordinal);
        if (names.IsEmpty)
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

    /// <summary>A frame as drawn, before the bottom alignment.</summary>
    private sealed record Drawn(string Key, string AccessibleName, byte[]? Rgba, int Width, int Height, string? Missing);

    /// <summary>
    ///     What a key draws: the caption's lead, the near parts and why there are none, a partial reason and a caveat,
    ///     whether there are middle and far frames, their pictures and why one is missing, and the notes.
    /// </summary>
    private sealed record Plan(
        string Lead,
        ImmutableArray<TravelsObjectPart> Near,
        string? NearNotDrawn,
        string? Partial,
        string? Caveat,
        bool HasWhole,
        string? Mid,
        string? Far,
        string WholeNotDrawn,
        ImmutableArray<string> Notes)
    {
        /// <summary>Every picture the plan needs, each once, in the order of first use.</summary>
        public ImmutableArray<string> PictureNames()
        {
            var names = ImmutableArray.CreateBuilder<string>();
            var all = new List<string?>();
            if (NearNotDrawn is null)
            {
                all.AddRange(Near.Select(static part => part.Picture));
            }

            if (HasWhole)
            {
                all.Add(Mid);
                all.Add(Far);
            }

            foreach (var name in all)
            {
                if (name is not null && !names.Contains(name))
                {
                    names.Add(name);
                }
            }

            return names.ToImmutable();
        }
    }
}
