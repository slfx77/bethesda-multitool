using System.Diagnostics;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Worlds.Fallout;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Fallout;

/// <summary>
///     A diagnostic, never a gate: why placed objects of the original Fallout CDs' maps draw no sprite in Explore &gt; Maps.
///     Each CD is opened the way the app opens <c>--asset-source &lt;folder&gt;</c> (Explore's detection,
///     <see cref="AssetBrowseSession.TryOpenGameRoot" />, then the install root it reports, mounted as
///     <see cref="FalloutWorldSource" /> mounts it), and each map is parsed and drawn by the same calls
///     <see cref="FalloutWorldMapBuilder.Build" /> makes (<see cref="FalloutMapFile.TryParse" /> with the install's
///     subtypes, <see cref="FalloutMapArt" /> over the install's reader, <see cref="FalloutMapLevel2DSource" /> per
///     elevation). No picture is rendered.
/// </summary>
/// <remarks>
///     <para>
///         <b>Rows.</b> One per placed, non-hidden object whose <see cref="FalloutMapLevel2DSource.SpriteFor" /> is null:
///         its elevation and index in the elevation's object list, hex, prototype, art id (type, line, animation and weapon
///         codes, rotation bits), rotation and frame, the art ids <see cref="FalloutMapLevel2DSource.ArtIdsAsked" /> names,
///         each file tried with its outcome (<see cref="FalloutMapArt.Trace" />), the missing ones, the parse failures, and
///         one reason key (<see cref="Reasons" />).
///     </para>
///     <para>
///         <b>Critters</b> (HALLDED only). One line per placed critter, drawn or not: the file its frame came from, whether
///         that file is a name the game builds for an art id asked, the floor tile
///         under its anchor, its sprite box, and how many of its opaque pixels the objects drawn AFTER it in
///         <see cref="FalloutMapLevel2DSource.DrawOrder" /> cover. That count is <see cref="FalloutMapCover" />'s, the
///         measure the map's dots follow (<see cref="FalloutMapLevel2DSource.MeasureCover" />), so the diagnostic and the
///         app share one implementation. It is the "Floor and objects (roofs lifted)" picture's only: "Everything" also
///         draws the roofs over the objects, which this measure does not count. The line also names the later object that
///         overlaps most of the critter's opaque pixels (each later object counted on its own; attribution only), the
///         share that shows, and whether the map keeps its dot (<see cref="FalloutWorldMarkers.PictureShows" />: a
///         critter or item showing less than <see cref="FalloutWorldMarkers.LeastVisibleShare" /> keeps it).
///         "Coded name found" is no when the frame came from a file that <see cref="FalloutArtId.FileNamesFor" /> builds
///         for none of the ids <see cref="FalloutMapLevel2DSource.ArtIdsAsked" /> asks (for the b series those are
///         <c>art_id</c>'s own chain, <see cref="FalloutArtId.ArtIdsFacing" />, so its <c>.fr0</c> and <c>.frm</c>
///         fallbacks count as found). "Animation above 0x12 drawn standing" counts drawn critters whose animation code is
///         above 0x12 and whose file is the standing <c>&lt;stem&gt;aa</c>, which every one of them was under the naming
///         rule of <c>1baa99ac9</c> (39 and 75 on the two CDs); the rule read from the games' executables names none so.
///     </para>
///     <para>
///         <b>Cover by family</b> (every elevation, both reports). For every drawn object, by prototype type: how many
///         show less than 10 %, 25 % and 50 % of their opaque pixels, how many have no opaque pixel at all, and how many
///         drawn critters and items keep their dot under the map's rule (showing less than a quarter of their opaque
///         pixels, or having none). These are the counts the threshold and the
///         families the rule covers were chosen from (<see cref="FalloutWorldMarkers" /> remarks). The critters' "covered"
///         count stays at 10 %, as first reported; a critter without an opaque pixel now counts as covered.
///     </para>
///     <para>
///         <b>Output</b> under <c>TestOutput/f1-map-art/</c>: <c>HALLDED.tsv</c>, <c>HALLDED-critters.tsv</c> and
///         <c>HALLDED-summary.txt</c> (counts per reason, per prototype type, hidden objects, the art's
///         <see cref="FalloutMapArt.Missing" /> and <see cref="FalloutMapArt.ParseFailures" />); the sweep writes
///         <c>cd-maps.tsv</c> (one line per map elevation of both CDs), <c>cd-maps-rows.tsv</c> (its rows, at most
///         <see cref="RowBound" />; the summary says when it was cut) and <c>cd-maps-summary.txt</c>. Expected cost:
///         HALLDED a few seconds; the sweep, 72 and 155 maps with one art cache per map as the app keeps one per
///         document, about one to three minutes and a few hundred MB, stopped and reported after
///         <see cref="SweepBudget" />. The cover of every elevation adds an owner buffer of at most 128 rows of the
///         drawn objects' width (under 5 MiB) and about the time of drawing each elevation's objects twice (the sweep
///         before the cover took 4.5 s). Explicit, and needs <c>RUN_BUCKET_B=1</c>.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Tool)]
public sealed class FalloutMapArtDiagnosticTool(ITestOutputHelper output)
{
    private const string Fallout1Cd = @"Builds\Fallout (1997-9-30, PC - Final)";
    private const string Fallout2Cd = @"Builds\Fallout 2 (1998-10-22, PC - Final)";
    private const string ReportFolder = "f1-map-art";
    private const string HallDed = "HALLDED";

    /// <summary>A drawn critter showing less than this share of its opaque pixels counts as covered.</summary>
    private const double CoveredShare = 0.1;

    /// <summary>
    ///     Above this animation code the naming rule of <c>1baa99ac9</c> drew every critter standing
    ///     (<c>&lt;stem&gt;aa</c>); the count of those still drawn so is kept to show none is.
    /// </summary>
    private const int LastStandingFallbackAnimation = 0x12;

    /// <summary>At most this many object rows are written by the sweep (all are counted).</summary>
    private const int RowBound = 50_000;

    private const string NoArtDirectory = "no-art-directory";
    private const string ListMissing = "list-missing";
    private const string LinePastList = "line-past-list";
    private const string LineNamesNoFile = "line-names-no-file";
    private const string ParseFailed = "parse-failed";
    private const string ListedUnreadable = "listed-unreadable";
    private const string FilesMissing = "files-missing";
    private const string NoFrame = "no-frame";

    /// <summary>The sweep stops after this long and says where.</summary>
    private static readonly TimeSpan SweepBudget = TimeSpan.FromMinutes(10);

    /// <summary>The shares the cover by family is counted below (see the type remarks).</summary>
    private static readonly double[] Shares = [0.10, 0.25, 0.50];

    private static readonly UTF8Encoding Utf8 = new(false);

    private static readonly (BethesdaGame Game, string Build)[] Cds =
        [(BethesdaGame.Fallout1, Fallout1Cd), (BethesdaGame.Fallout2, Fallout2Cd)];

    /// <summary>The reason keys, in the order they are decided, with what each means.</summary>
    private static readonly (string Key, string Meaning)[] Reasons =
    [
        (NoFrame, "a sprite resolved but its direction has no frame (FrameOf)"),
        (ParseFailed, "a file was read and did not parse as a sprite (FalloutMapArt.ParseFailures)"),
        (NoArtDirectory, "the art id's type is past the ART directory table (FalloutArtId.DirectoryFor)"),
        (ListMissing, "the type's .LST did not read"),
        (LinePastList, "the art id's line is past the .LST (silent: nothing enters FalloutMapArt.Missing)"),
        (LineNamesNoFile, "the .LST line yields no file name (FalloutArtId.FileNamesFor)"),
        (ListedUnreadable, "a file the mount lists returned nothing (an archive extraction failure, logged by Vfs)"),
        (FilesMissing, "every file name tried is absent from the mount")
    ];

    private static readonly string[] RowHeader =
    [
        "map", "elevation", "ordinal", "hex", "pid", "pid_type", "proto_file", "proto_name", "fid", "fid_type",
        "fid_line", "anim", "weapon", "fid_rotation", "rotation", "frame", "flags", "flat", "art_ids_asked", "list",
        "list_count", "list_entry", "files_tried", "files_missing", "parse_failed", "reason"
    ];

    private static readonly string[] CritterHeader =
    [
        "map", "elevation", "ordinal", "hex", "pid", "proto_name", "fid", "anim", "weapon", "fid_rotation", "rotation",
        "frame", "flags", "hidden", "flat", "drawn", "file", "coded_name_found", "floor_tile", "floor_id", "floor_drawn",
        "left", "top", "width", "height", "opaque_px", "covered_px", "visible_px", "top_cover_ordinal", "top_cover_type",
        "top_cover_pid", "top_cover_name", "top_cover_hex", "top_cover_flat", "top_cover_px", "visible_share", "dot_kept"
    ];

    private static readonly string[] SweepHeader =
    [
        "game", "map", "source", "elevation", "objects_note", "placed", "hidden", "not_placed", "drawn", "not_drawn",
        "not_drawn_by_reason", "not_drawn_by_type", "critters", "critters_not_drawn", "critters_covered",
        "critters_coded_name_missing", "critters_anim_over_0x12_drawn_standing", "drawn_below_10pc_by_type",
        "drawn_below_25pc_by_type", "drawn_below_50pc_by_type", "drawn_without_opaque_px_by_type", "covered_dots_kept"
    ];

    /// <summary>
    ///     HALLDED on the Fallout 1 CD (look 79's map): every placed, non-hidden object without a frame, every critter's
    ///     file and cover, and the counts (see the type remarks).
    /// </summary>
    [Fact(Explicit = true)]
    public void HallDed_ObjectsWithoutAFrame_AndCritterCover()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var root = RealAssetPaths.SampleDirectory(Fallout1Cd);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(Fallout1Cd));
        var clock = Stopwatch.StartNew();
        var installRoot = InstallRoot(BethesdaGame.Fallout1, root, token);
        using (var install = FalloutWorldInstall.Open(BethesdaGame.Fallout1, installRoot))
        {
            var prototypes = new FalloutWorldPrototypes(install);
            var file = install.ListMaps(token).Single(static candidate =>
                string.Equals(candidate.Stem, HallDed, StringComparison.OrdinalIgnoreCase));
            var parsed = ParseMap(install, prototypes, file);
            var map = parsed.Map ?? throw new InvalidDataException(HallDed + " does not parse: " + parsed.Error);
            var art = new FalloutMapArt(install.Read);

            var rows = new StringBuilder(Line(RowHeader));
            var critters = new StringBuilder(Line(CritterHeader));
            var summary = new StringBuilder();
            summary.Append(Text($"{file.Path} from {file.Source}, install root {installRoot}\n"));
            summary.Append(Text($"objects note: {parsed.ObjectsNote ?? "none (the object walk read every object)"}\n"));
            var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var rowCount = 0;
            foreach (var elevation in map.Elevations)
            {
                token.ThrowIfCancellationRequested();
                var report = Analyze(HallDed, map, elevation.Index, art, install, prototypes, rows, critters,
                    int.MaxValue, token);
                rowCount += report.NotDrawn;
                AppendElevation(summary, report);
                Merge(reasons, report.Reasons);
            }

            AppendReasons(summary, reasons);
            summary.Append(Text($"\nFalloutMapArt.Missing ({art.Missing.Count}):\n"));
            foreach (var path in art.Missing)
            {
                summary.Append("  ").Append(path).Append('\n');
            }

            summary.Append(Text($"FalloutMapArt.ParseFailures ({art.ParseFailures.Count}):\n"));
            foreach (var (path, message) in art.ParseFailures)
            {
                summary.Append("  ").Append(path).Append(": ").Append(message).Append('\n');
            }

            summary.Append(Text($"\nelapsed {clock.Elapsed.TotalSeconds:F1} s\n"));
            var folder = ReportDirectory();
            File.WriteAllText(Path.Combine(folder, HallDed + ".tsv"), rows.ToString(), Utf8);
            File.WriteAllText(Path.Combine(folder, HallDed + "-critters.tsv"), critters.ToString(), Utf8);
            File.WriteAllText(Path.Combine(folder, HallDed + "-summary.txt"), summary.ToString(), Utf8);
            output.WriteLine(summary.ToString());
            output.WriteLine(Text($"{rowCount} row(s) written to {folder}"));
        }
    }

    /// <summary>
    ///     Every map elevation of both CDs: placed, hidden, drawn and not-drawn objects with the reasons, and the critters'
    ///     counts (see the type remarks). A CD that is not staged is reported and skipped; a map that throws is reported
    ///     and the sweep goes on.
    /// </summary>
    [Fact(Explicit = true)]
    public void CdMaps_ObjectsWithoutAFrame_PerMap()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var clock = Stopwatch.StartNew();
        var lines = new StringBuilder(Line(SweepHeader));
        var rows = new StringBuilder(Line(RowHeader));
        var summary = new StringBuilder();
        var rowsWritten = 0;
        var rowsCounted = 0;
        string? stoppedAt = null;
        foreach (var (game, build) in Cds)
        {
            var root = RealAssetPaths.SampleDirectory(build);
            if (root is null)
            {
                summary.Append(Text($"{game}: not staged ({build})\n\n"));
                continue;
            }

            var gameClock = Stopwatch.StartNew();
            var installRoot = InstallRoot(game, root, token);
            using (var install = FalloutWorldInstall.Open(game, installRoot))
            {
                var prototypes = new FalloutWorldPrototypes(install);
                var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
                var byType = new SortedDictionary<string, int>(StringComparer.Ordinal);
                var maps = 0;
                var elevations = 0;
                var failed = 0;
                var placed = 0;
                var notDrawn = 0;
                var critters = 0;
                var crittersNotDrawn = 0;
                var crittersCovered = 0;
                var crittersFellBack = 0;
                var crittersStanding = 0;
                var below = Shares.Select(static _ => new SortedDictionary<string, int>(StringComparer.Ordinal)).ToList();
                var withoutOpaque = new SortedDictionary<string, int>(StringComparer.Ordinal);
                var coveredDotsKept = 0;
                foreach (var file in install.ListMaps(token))
                {
                    token.ThrowIfCancellationRequested();
                    if (clock.Elapsed > SweepBudget)
                    {
                        stoppedAt = Text($"{game} {file.Stem}");
                        break;
                    }

                    maps++;
                    var label = Text($"{game}/{file.Stem}");
                    try
                    {
                        var parsed = ParseMap(install, prototypes, file);
                        if (parsed.Map is not { } map)
                        {
                            failed++;
                            lines.Append(Line(game, file.Stem, file.Source, "-", "map does not parse: " + parsed.Error));
                            continue;
                        }

                        var art = new FalloutMapArt(install.Read);
                        foreach (var elevation in map.Elevations)
                        {
                            token.ThrowIfCancellationRequested();
                            var report = Analyze(label, map, elevation.Index, art, install, prototypes, rows, null,
                                RowBound - rowsWritten, token);
                            rowsWritten += Math.Min(report.NotDrawn, Math.Max(0, RowBound - rowsWritten));
                            rowsCounted += report.NotDrawn;
                            elevations++;
                            placed += report.Drawn + report.NotDrawn;
                            notDrawn += report.NotDrawn;
                            critters += report.Critters;
                            crittersNotDrawn += report.CrittersNotDrawn;
                            crittersCovered += report.CrittersCovered;
                            crittersFellBack += report.CrittersFellBack;
                            crittersStanding += report.CrittersAnimatedStanding;
                            Merge(reasons, report.Reasons);
                            Merge(byType, report.NotDrawnByType);
                            for (var share = 0; share < Shares.Length; share++)
                            {
                                Merge(below[share], report.BelowShare[share]);
                            }

                            Merge(withoutOpaque, report.WithoutOpaque);
                            coveredDotsKept += report.CoveredDotsKept;
                            lines.Append(Line(game, file.Stem, file.Source, report.Elevation,
                                parsed.ObjectsNote ?? "-", report.Drawn + report.NotDrawn, report.Hidden,
                                report.NotPlaced, report.Drawn, report.NotDrawn, Counts(report.Reasons),
                                Counts(report.NotDrawnByType), report.Critters, report.CrittersNotDrawn,
                                report.CrittersCovered, report.CrittersFellBack, report.CrittersAnimatedStanding,
                                Counts(report.BelowShare[0]), Counts(report.BelowShare[1]), Counts(report.BelowShare[2]),
                                Counts(report.WithoutOpaque), report.CoveredDotsKept));
                        }
                    }
                    catch (Exception failure) when (failure is InvalidDataException or IOException or
                                                        ArgumentException or OverflowException)
                    {
                        // What a malformed map or sprite raises in these readers: InvalidDataException (a map, palette or
                        // list that does not read; an FRM the art cache does not already catch; an object FalloutMapCover
                        // refuses because its frame lies far past the floor lattice), IOException (an archive
                        // read), ArgumentException (a slice or count out of range in a malformed record) and
                        // OverflowException (a size word past int). Anything else stops the sweep with the test's failure;
                        // this line names the map.
                        failed++;
                        lines.Append(Line(game, file.Stem, file.Source, "-",
                            "threw " + failure.GetType().Name + ": " + failure.Message));
                    }
                }

                summary.Append(Text($"{game}: {build}, install root {installRoot}\n"));
                summary.Append(Text($"  maps {maps}, elevations {elevations}, maps not parsed or failing {failed}, "))
                    .Append(Text($"{gameClock.Elapsed.TotalSeconds:F1} s\n"));
                summary.Append(Text(
                    $"  placed non-hidden objects {placed}, without a frame {notDrawn}; by type: {Counts(byType)}\n"));
                summary.Append(Text($"  critters {critters}: without a frame {crittersNotDrawn}, "))
                    .Append(Text($"drawn and covered (< {CoveredShare:P0} visible) {crittersCovered}, "))
                    .Append(Text($"coded name missing {crittersFellBack}, "))
                    .Append(Text($"animation above 0x12 drawn standing {crittersStanding}\n"));
                AppendCover(summary, below, withoutOpaque, coveredDotsKept);
                AppendReasons(summary, reasons);
                summary.Append('\n');
            }

            if (stoppedAt is not null)
            {
                break;
            }
        }

        if (rowsCounted > rowsWritten)
        {
            summary.Append(Text(
                $"cd-maps-rows.tsv TRUNCATED: it holds the first {rowsWritten} of {rowsCounted} rows (cap {RowBound})\n"));
        }

        summary.Append(stoppedAt is null
            ? Text($"complete in {clock.Elapsed.TotalSeconds:F1} s\n")
            : Text($"STOPPED after {SweepBudget.TotalMinutes:F0} min before {stoppedAt}\n"));
        var folder = ReportDirectory();
        File.WriteAllText(Path.Combine(folder, "cd-maps.tsv"), lines.ToString(), Utf8);
        File.WriteAllText(Path.Combine(folder, "cd-maps-rows.tsv"), rows.ToString(), Utf8);
        File.WriteAllText(Path.Combine(folder, "cd-maps-summary.txt"), summary.ToString(), Utf8);
        output.WriteLine(summary.ToString());
        output.WriteLine("written to " + folder);
    }

    /// <summary>
    ///     Explore's detection over a CD folder (the profile must be the game's) and the root it reports, which
    ///     <c>ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, ...)</c> hands to the world source.
    /// </summary>
    private static string InstallRoot(BethesdaGame game, string root, CancellationToken token)
    {
        using var session = AssetBrowseSession.TryOpenGameRoot(root, false, token);
        Assert.NotNull(session);
        Assert.Equal(game, session.Profile?.Game);
        return session.SourcePath;
    }

    /// <summary>
    ///     The map parsed as <see cref="FalloutWorldMapBuilder.Build" /> parses it: with the subtypes, else without
    ///     objects.
    /// </summary>
    private static ParsedMap ParseMap(FalloutWorldInstall install, FalloutWorldPrototypes prototypes,
        FalloutWorldMapFile file)
    {
        if (install.Read(file.Path) is not { } bytes)
        {
            return new ParsedMap(null, null, "the install does not resolve " + file.Path);
        }

        var name = EnginePath.FileName(file.Path);
        string? objectsNote = null;
        if (!FalloutMapFile.TryParse(bytes, name, out var parsed, out var objectError, prototypes.Subtypes.SubtypeOf))
        {
            objectsNote = objectError;
            if (!FalloutMapFile.TryParse(bytes, name, out parsed, out var error))
            {
                return new ParsedMap(null, objectsNote, error);
            }
        }

        return new ParsedMap(parsed, objectsNote, null);
    }

    /// <summary>
    ///     One elevation: every placed object counted (not placed, hidden, drawn, without a frame), a row per object without
    ///     a frame (at most <paramref name="rowBudget" />), and per critter its file, coded name and cover, with a line in
    ///     <paramref name="critterLines" /> when given.
    /// </summary>
    private static ElevationReport Analyze(string mapLabel, FalloutMapFile map, int elevationIndex, FalloutMapArt art,
        FalloutWorldInstall install, FalloutWorldPrototypes prototypes, StringBuilder rows,
        StringBuilder? critterLines, int rowBudget, CancellationToken token)
    {
        var picture = new FalloutMapLevel2DSource(map, art, elevationIndex);
        var elevation = picture.Elevation;
        var report = new ElevationReport(elevation.Index);

        // The cover the map's dots follow (one implementation with FalloutWorldMapBuilder), and the palette's alpha for
        // the critter lines' top-cover attribution.
        var cover = picture.MeasureCover(token);
        var alpha = Alpha(art.Palette);

        var ordinals = new Dictionary<FalloutMapObject, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < elevation.Objects.Count; i++)
        {
            ordinals[elevation.Objects[i]] = i;
        }

        for (var ordinal = 0; ordinal < elevation.Objects.Count; ordinal++)
        {
            token.ThrowIfCancellationRequested();
            var item = elevation.Objects[ordinal];
            if (!item.IsPlaced)
            {
                report.NotPlaced++;
                continue;
            }

            var critter = item.Type == FalloutProType.Critter;
            if (item.IsHidden)
            {
                report.Hidden++;
                Increment(report.HiddenByType, item.Type.ToString());
                critterLines?.Append(critter
                    ? CritterLine(mapLabel, elevation, ordinal, item, prototypes, true, null, null, null,
                        new TopCover(-1, 0), null, true)
                    : string.Empty);
                continue;
            }

            // Traced as SpriteFor asks: an id is traced only when every id before it resolved no sprite, so Missing and
            // ParseFailures hold nothing the app would not ask for.
            var traces = new List<FalloutMapArtTrace>(2);
            foreach (var fid in FalloutMapLevel2DSource.ArtIdsAsked(item))
            {
                var asked = art.Trace(fid);
                traces.Add(asked);
                if (asked.Sprite is not null)
                {
                    break;
                }
            }

            var sprite = picture.SpriteFor(item);
            if (sprite is null)
            {
                var reason = Reason(traces, install.Files.Exists);
                report.NotDrawn++;
                Increment(report.Reasons, reason);
                Increment(report.NotDrawnByType, item.Type.ToString());
                if (report.NotDrawn <= rowBudget)
                {
                    rows.Append(ObjectLine(mapLabel, elevation.Index, ordinal, item, traces, reason,
                        prototypes.Resolve(item.ProtoId)));
                }
            }
            else
            {
                report.Drawn++;
            }

            var at = cover.IndexOf(item);
            if (at >= 0)
            {
                CountCover(report, item, cover, at);
            }

            if (!critter)
            {
                continue;
            }

            report.Critters++;

            // The file the frame came from: the last file of the first trace whose sprite resolved.
            var file = traces.Find(static trace => trace.Sprite is not null)?.Files[^1].Path;

            // Its game name was found when the file is the one FalloutArtId.FileNamesFor builds for an id
            // FalloutMapLevel2DSource.ArtIdsAsked asks: the stored id, or for the b series one of art_id's own chain
            // (FalloutArtId.ArtIdsFacing: the direction's split file, then .fr0, then .frm). Each traced id names one file.
            var codedFound = file is not null && traces.Exists(trace =>
                trace.Files.Count > 0 && string.Equals(file, trace.Files[0].Path, StringComparison.OrdinalIgnoreCase));
            FalloutMapSpriteCover? measured = at >= 0 ? cover[at] : null;
            if (sprite is null)
            {
                report.CrittersNotDrawn++;
            }
            else
            {
                if (!codedFound)
                {
                    report.CrittersFellBack++;
                }

                if (file is not null && FalloutArtId.AnimationCode(item.FrameId) > LastStandingFallbackAnimation &&
                    Path.GetFileNameWithoutExtension(file).EndsWith("aa", StringComparison.OrdinalIgnoreCase))
                {
                    report.CrittersAnimatedStanding++;
                }

                if (measured is { } shown && !shown.ShowsAtLeast(CoveredShare))
                {
                    report.CrittersCovered++;
                }
            }

            if (critterLines is not null)
            {
                (string Path, bool CodedFound)? resolved = file is { } resolvedFile ? (resolvedFile, codedFound) : null;
                FalloutMapSpritePlacement? drawnAs = at >= 0 ? cover.Placements[at] : null;
                var topCover = at >= 0 ? TopCoverOf(cover.Placements, at, alpha) : new TopCover(-1, 0);
                int? topCoverOrdinal = topCover.Item is { } coverObject ? ordinals.GetValueOrDefault(coverObject, -1) : null;
                critterLines.Append(CritterLine(mapLabel, elevation, ordinal, item, prototypes, false, resolved, drawnAs,
                    measured, topCover, topCoverOrdinal, !FalloutWorldMarkers.PictureShows(item, cover)));
            }
        }

        return report;
    }

    /// <summary>The reason key of an object without a frame (see <see cref="Reasons" />), from its traces.</summary>
    private static string Reason(List<FalloutMapArtTrace> traces, Func<string, bool> listed)
    {
        var stored = traces[^1];
        var files = traces.SelectMany(static trace => trace.Files).ToList();
        if (traces.Exists(static trace => trace.Sprite is not null))
        {
            return NoFrame;
        }

        if (files.Exists(static file => file.Outcome == FalloutMapArtFileOutcome.ParseFailed))
        {
            return ParseFailed;
        }

        if (stored.ListPath is null)
        {
            return NoArtDirectory;
        }

        if (stored.ListCount is not { } count)
        {
            return ListMissing;
        }

        if (stored.Index >= count)
        {
            return LinePastList;
        }

        if (stored.Files.Count == 0)
        {
            return LineNamesNoFile;
        }

        return files.Exists(file => listed(file.Path)) ? ListedUnreadable : FilesMissing;
    }

    /// <summary>
    ///     One drawn object's cover counted by family (see the type remarks): below each of <see cref="Shares" />, without
    ///     an opaque pixel, and, for a critter or item, whether the map keeps its dot although the picture draws it.
    /// </summary>
    private static void CountCover(ElevationReport report, FalloutMapObject item, FalloutMapCover cover, int at)
    {
        var measured = cover[at];
        var family = item.Type.ToString();
        for (var share = 0; share < Shares.Length; share++)
        {
            if (!measured.ShowsAtLeast(Shares[share]))
            {
                Increment(report.BelowShare[share], family);
            }
        }

        if (measured.Opaque == 0)
        {
            Increment(report.WithoutOpaque, family);
        }

        if (FalloutWorldMarkers.FollowsCoverRule(item.Type) && !FalloutWorldMarkers.PictureShows(item, cover))
        {
            report.CoveredDotsKept++;
        }
    }

    /// <summary>
    ///     The later object that overlaps most of a drawn object's opaque pixels, and how many it overlaps (each later
    ///     object counted on its own, so a pixel two of them cover counts for both), or index -1: which object covers it,
    ///     for the critter lines only. How much shows is <see cref="FalloutMapCover" />'s. Opaque is the palette's alpha,
    ///     as <c>Blit</c> tests it.
    /// </summary>
    private static TopCover TopCoverOf(IReadOnlyList<FalloutMapSpritePlacement> placements, int at, byte[] alpha)
    {
        var target = placements[at];
        var width = target.Bitmap.Width;
        var height = target.Bitmap.Height;
        var indices = target.Bitmap.Indices;
        var topIndex = -1;
        var topPixels = 0;
        for (var j = at + 1; j < placements.Count; j++)
        {
            var other = placements[j];
            var otherWidth = other.Bitmap.Width;
            var x0 = Math.Max(target.Left, other.Left);
            var x1 = Math.Min(target.Left + width, other.Left + otherWidth);
            var y0 = Math.Max(target.Top, other.Top);
            var y1 = Math.Min(target.Top + height, other.Top + other.Bitmap.Height);
            if (x0 >= x1 || y0 >= y1)
            {
                continue;
            }

            var pixels = 0;
            for (var y = y0; y < y1; y++)
            {
                for (var x = x0; x < x1; x++)
                {
                    if (alpha[indices[(y - target.Top) * width + (x - target.Left)]] != 0 &&
                        alpha[other.Bitmap.Indices[(y - other.Top) * otherWidth + (x - other.Left)]] != 0)
                    {
                        pixels++;
                    }
                }
            }

            if (pixels > topPixels)
            {
                topPixels = pixels;
                topIndex = j;
            }
        }

        return new TopCover(topIndex, topPixels, topIndex >= 0 ? placements[topIndex].Item : null);
    }

    /// <summary>One row: an object without a frame (see <see cref="RowHeader" />).</summary>
    private static string ObjectLine(string map, int elevation, int ordinal, FalloutMapObject item,
        List<FalloutMapArtTrace> traces, string reason, FalloutWorldPrototype prototype)
    {
        var stored = traces[^1];
        var files = traces.SelectMany(static trace => trace.Files).ToList();
        var tried = string.Join(" | ", traces.SelectMany(static trace =>
            trace.Files.Select(file => Hex(trace.FrameId) + ":" + file.Path + "=" + file.Outcome)));
        var missing = string.Join(" | ", files.Where(static file => file.Outcome == FalloutMapArtFileOutcome.NotFound)
            .Select(static file => file.Path).Distinct(StringComparer.OrdinalIgnoreCase));
        var parse = string.Join(" | ", files.Where(static file => file.Outcome == FalloutMapArtFileOutcome.ParseFailed)
            .Select(static file => file.Path + ": " + file.Error).Distinct(StringComparer.Ordinal));
        return Line(map, elevation, ordinal, item.Hex, Hex(item.ProtoId), item.Type.ToString(),
            prototype.FileName ?? "-", prototype.Name ?? "-", Hex(item.FrameId), FalloutArtId.Type(item.FrameId),
            FalloutArtId.Index(item.FrameId), Hex2(FalloutArtId.AnimationCode(item.FrameId)),
            FalloutArtId.WeaponCode(item.FrameId), FalloutArtId.Rotation(item.FrameId), item.Rotation, item.Frame,
            Hex(item.Flags), YesNo(item.IsFlat),
            string.Join(" ", traces.Select(static trace => Hex(trace.FrameId))), stored.ListPath ?? "-",
            stored.ListCount?.ToString(CultureInfo.InvariantCulture) ?? "-", stored.ListEntry ?? "-",
            tried.Length == 0 ? "-" : tried, missing.Length == 0 ? "-" : missing, parse.Length == 0 ? "no" : parse,
            reason);
    }

    /// <summary>One critter line (see <see cref="CritterHeader" />).</summary>
    private static string CritterLine(string map, FalloutMapElevation elevation, int ordinal, FalloutMapObject item,
        FalloutWorldPrototypes prototypes, bool hidden, (string Path, bool CodedFound)? file,
        FalloutMapSpritePlacement? drawnAs, FalloutMapSpriteCover? cover, TopCover topCover, int? topCoverOrdinal,
        bool dotKept)
    {
        var floorTile = "-";
        object? floorId = null;
        object? floorDrawn = null;
        if (FalloutWorldFrame.TryGetTile(FalloutWorldFrame.HexAnchor(item.Hex), out var column, out var row))
        {
            var tile = elevation.Tiles[row * FalloutMapFile.GridWidth + column];
            floorTile = Text($"{column},{row}");
            floorId = tile.FloorId;
            floorDrawn = YesNo(tile.HasFloor && !tile.FloorHidden);
        }

        var coverItem = topCover.Item;
        int? topCoverPixels = topCover.Index >= 0 ? topCover.Pixels : null;
        var share = cover is { Opaque: > 0 } measured
            ? (measured.Visible / (double)measured.Opaque).ToString("F4", CultureInfo.InvariantCulture)
            : null;
        return Line(map, elevation.Index, ordinal, item.Hex, Hex(item.ProtoId),
            prototypes.Resolve(item.ProtoId).Name ?? "-", Hex(item.FrameId),
            Hex2(FalloutArtId.AnimationCode(item.FrameId)), FalloutArtId.WeaponCode(item.FrameId),
            FalloutArtId.Rotation(item.FrameId), item.Rotation, item.Frame, Hex(item.Flags), YesNo(hidden),
            YesNo(item.IsFlat), YesNo(!hidden && file is not null), file?.Path ?? "-",
            file is { } found ? YesNo(found.CodedFound) : "-", floorTile, floorId, floorDrawn, drawnAs?.Left,
            drawnAs?.Top, drawnAs?.Bitmap.Width, drawnAs?.Bitmap.Height, cover?.Opaque, cover?.Covered, cover?.Visible,
            topCoverOrdinal, coverItem?.Type.ToString(), coverItem is null ? null : Hex(coverItem.ProtoId),
            coverItem is null ? null : prototypes.Resolve(coverItem.ProtoId).Name ?? "-", coverItem?.Hex,
            coverItem is null ? null : YesNo(coverItem.IsFlat), topCoverPixels, share, YesNo(dotKept));
    }

    private static void AppendElevation(StringBuilder summary, ElevationReport report)
    {
        summary.Append(Text($"\nelevation {report.Elevation}: placed non-hidden {report.Drawn + report.NotDrawn} "))
            .Append(Text($"(drawn {report.Drawn}, without a frame {report.NotDrawn}), "))
            .Append(Text($"hidden {report.Hidden}, not placed {report.NotPlaced}\n"));
        summary.Append(Text($"  without a frame by reason: {Counts(report.Reasons)}\n"));
        summary.Append(Text($"  without a frame by prototype type: {Counts(report.NotDrawnByType)}\n"));
        summary.Append(Text($"  hidden by prototype type: {Counts(report.HiddenByType)}\n"));
        summary.Append(Text($"  critters (placed, not hidden) {report.Critters}: "))
            .Append(Text($"without a frame {report.CrittersNotDrawn}, "))
            .Append(Text($"drawn and covered (< {CoveredShare:P0} of their pixels visible) {report.CrittersCovered}, "))
            .Append(Text($"coded name missing (drawn with a file other than the game's name) {report.CrittersFellBack}, "))
            .Append(Text($"animation code above 0x12 drawn standing {report.CrittersAnimatedStanding}\n"));
        AppendCover(summary, report.BelowShare, report.WithoutOpaque, report.CoveredDotsKept);
    }

    /// <summary>The cover by family (see the type remarks).</summary>
    private static void AppendCover(StringBuilder summary, IReadOnlyList<SortedDictionary<string, int>> below,
        SortedDictionary<string, int> withoutOpaque, int coveredDotsKept)
    {
        for (var share = 0; share < Shares.Length; share++)
        {
            summary.Append(Text($"  drawn objects showing less than {Shares[share]:P0} of their pixels, by type: "))
                .Append(Counts(below[share])).Append('\n');
        }

        summary.Append("  drawn objects without an opaque pixel, by type: ").Append(Counts(withoutOpaque)).Append('\n');
        summary.Append("  drawn critters and items whose dot the map keeps (below ")
            .Append(Text($"{FalloutWorldMarkers.LeastVisibleShare:P0} of their pixels, or none): {coveredDotsKept}\n"));
    }

    private static void AppendReasons(StringBuilder summary, SortedDictionary<string, int> reasons)
    {
        summary.Append("\nreasons (all counted elevations):\n");
        foreach (var (key, meaning) in Reasons)
        {
            summary.Append(Text($"  {key}\t{reasons.GetValueOrDefault(key)}\t{meaning}\n"));
        }
    }

    private static byte[] Alpha(Palette palette)
    {
        var rgba = palette.Rgba;
        var alpha = new byte[256];
        for (var i = 0; i < alpha.Length && i * 4 + 3 < rgba.Length; i++)
        {
            alpha[i] = rgba[i * 4 + 3];
        }

        return alpha;
    }

    private static string YesNo(bool value)
    {
        return value ? "yes" : "no";
    }

    private static void Increment(SortedDictionary<string, int> counts, string key)
    {
        counts[key] = counts.GetValueOrDefault(key) + 1;
    }

    private static void Merge(SortedDictionary<string, int> into, SortedDictionary<string, int> from)
    {
        foreach (var (key, count) in from)
        {
            into[key] = into.GetValueOrDefault(key) + count;
        }
    }

    private static string Counts(SortedDictionary<string, int> counts)
    {
        return counts.Count == 0 ? "-" : string.Join("; ", counts.Select(static pair => Text($"{pair.Key}={pair.Value}")));
    }

    private static string ReportDirectory()
    {
        var folder = Path.Combine(SourceContract.RepoRoot, "TestOutput", ReportFolder);
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static string Hex(uint value)
    {
        return "0x" + value.ToString("X8", CultureInfo.InvariantCulture);
    }

    private static string Hex2(int value)
    {
        return "0x" + value.ToString("X2", CultureInfo.InvariantCulture);
    }

    private static string Text(FormattableString text)
    {
        return FormattableString.Invariant(text);
    }

    /// <summary>One tab-separated line, each cell in the invariant culture with tabs and line breaks blanked.</summary>
    private static string Line(params object?[] cells)
    {
        return string.Join('\t', cells.Select(static cell =>
            (Convert.ToString(cell, CultureInfo.InvariantCulture) ?? string.Empty)
            .Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '))) + "\n";
    }

    /// <summary>The map parsed (null when it does not parse), the object walk's note, and the parse error.</summary>
    private sealed record ParsedMap(FalloutMapFile? Map, string? ObjectsNote, string? Error);

    /// <summary>The later object overlapping most of a drawn object (index -1 for none), its overlap, and the object.</summary>
    private readonly record struct TopCover(int Index, int Pixels, FalloutMapObject? Item = null);

    /// <summary>One elevation's counts.</summary>
    private sealed class ElevationReport(int elevation)
    {
        public int Elevation { get; } = elevation;

        public int NotPlaced { get; set; }

        public int Hidden { get; set; }

        public int Drawn { get; set; }

        public int NotDrawn { get; set; }

        public int Critters { get; set; }

        public int CrittersNotDrawn { get; set; }

        public int CrittersCovered { get; set; }

        public int CrittersFellBack { get; set; }

        public int CrittersAnimatedStanding { get; set; }

        public int CoveredDotsKept { get; set; }

        public IReadOnlyList<SortedDictionary<string, int>> BelowShare { get; } =
            [.. Shares.Select(static _ => new SortedDictionary<string, int>(StringComparer.Ordinal))];

        public SortedDictionary<string, int> WithoutOpaque { get; } = new(StringComparer.Ordinal);

        public SortedDictionary<string, int> Reasons { get; } = new(StringComparer.Ordinal);

        public SortedDictionary<string, int> NotDrawnByType { get; } = new(StringComparer.Ordinal);

        public SortedDictionary<string, int> HiddenByType { get; } = new(StringComparer.Ordinal);
    }
}
