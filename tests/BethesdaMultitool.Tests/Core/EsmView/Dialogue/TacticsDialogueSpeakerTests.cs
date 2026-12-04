using System.Security.Cryptography;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using S = BethesdaMultitool.Tests.Core.Formats.Tactics.TacticsSpeakerFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     A Fallout Tactics row in the speaker box (TAC-SPEAKER-PICTURE, TacticsDialogueSpeaker) over the speaker fixture
///     install (TacticsSpeakerFixtures): a chosen row of a Windowed node gives its voice file and its speaker's
///     portrait, green and enlarged by 3, one frame for every position; a row with no voice file says so in the
///     Details' words and keeps its picture, and so does a row whose voice file the mount cannot read; a speaker with
///     no picture, or a picture that is no drawable ZAR, keeps the voice and shows none; a Floating row, a row the
///     game never chooses, the briefing and an empty node show nothing. The expected pixels are the d01 pins
///     TacticsSpeakerPortraitTests uses.
/// </summary>
public sealed class TacticsDialogueSpeakerTests
{
    /// <summary>Dyson's 1 x 1 gray 64 at scale 3: nine pixels of (16, 62, 27, 255).</summary>
    private static readonly byte[] DysonShown =
    [
        16, 62, 27, 255, 16, 62, 27, 255, 16, 62, 27, 255, 16, 62, 27, 255, 16, 62, 27, 255, 16, 62, 27, 255,
        16, 62, 27, 255, 16, 62, 27, 255, 16, 62, 27, 255
    ];

    private static readonly string[] NoPictureNodes = ["Twins_W", "Pair_W", "Lost_W", "Orphan_W"];

    private static readonly (string Node, string Key)[] UndrawableNodes = [("Png_W", "F_Png"), ("Bad_W", "F_Bad")];

    /// <summary>
    ///     Greet_W's F_Greet_A, opened: the box's row is the row's id; its line is F_Greet_A.mp3 with the file's seven
    ///     bytes and Octavius's portrait, gui/char/CORE_QMOctavius.zar, 6 x 6 with the pinned 144 bytes, the same
    ///     object at 0 and at an hour.
    /// </summary>
    [Fact]
    public async Task AWindowedRowGivesItsPortraitAndVoice()
    {
        var topic = S.Topic(S.View(), "Greet_W");
        var row = S.Row(topic, "F_Greet_A");
        using var speaker = new TacticsDialogueSpeaker(S.Files);

        var shown = speaker.RowToShow(row, topic.InfoChain) ??
                    throw new InvalidOperationException("F_Greet_A's row is not shown.");
        var line = await shown.PrepareAsync(TestContext.Current.CancellationToken);

        Assert.Equal(row.Info.FormId, shown.Row);
        Assert.Equal("F_Greet_A.mp3", line.VoiceName);
        Assert.Equal(S.GreetVoice, line.Voice.ToArray());
        var picture = Assert.IsType<TacticsSpeakerPicture>(line.Picture);
        Assert.Equal("gui/char/CORE_QMOctavius.zar", picture.Path);
        Assert.Equal((6, 6), (picture.Rest.Width, picture.Rest.Height));
        Assert.Equal(S.OctaviusLargeSha256, Convert.ToHexStringLower(SHA256.HashData(picture.Rest.PremultipliedBgra)));
        Assert.Same(picture.Rest, picture.At(TimeSpan.Zero));
        Assert.Same(picture.Rest, picture.At(TimeSpan.FromHours(1)));
    }

    /// <summary>
    ///     F_Greet_B has no voice file: "none: the mount holds no F_Greet_B.mp3, so the game plays nothing", no bytes,
    ///     and still Octavius's portrait.
    /// </summary>
    [Fact]
    public void ARowWithNoVoiceFileSaysSoAndKeepsItsPicture()
    {
        var line = Load("Greet_W", "F_Greet_B");

        Assert.Null(line.VoiceName);
        Assert.Equal(DialogueMediaAvailability.MissingFromSource, line.Recording.State.Availability);
        Assert.EndsWith("F_Greet_B.mp3", line.Recording.State.File, StringComparison.Ordinal);
        Assert.True(line.Voice.IsEmpty);
        var picture = Assert.IsType<TacticsSpeakerPicture>(line.Picture);
        Assert.Equal(S.OctaviusLargeSha256, Convert.ToHexStringLower(SHA256.HashData(picture.Rest.PremultipliedBgra)));
    }

    /// <summary>
    ///     F_Greet_A's voice file is in the mount but its read fails (a mount whose bounded reads of an .mp3 return
    ///     null): "F_Greet_A.mp3: could not be read" (the catalog's Dialogue_Tactics_Voice_Unread, so this also fails
    ///     while that key is not merged), no bytes, and still Octavius's portrait. Near misses: the plain mount plays
    ///     the seven bytes (AWindowedRowGivesItsPortraitAndVoice); a file the mount lacks says "none: the mount holds
    ///     no ..." (ARowWithNoVoiceFileSaysSoAndKeepsItsPicture).
    /// </summary>
    [Fact]
    public void AVoiceTheMountCannotReadSaysSoAndKeepsItsPicture()
    {
        var line = Line(S.Row(S.Topic(S.View(), "Greet_W"), "F_Greet_A"));
        using var speaker = new TacticsDialogueSpeaker(static () =>
            new WrappedFiles(S.Files(), static path => path.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)));

        var shown = speaker.Load(line, TestContext.Current.CancellationToken);

        Assert.Null(shown.VoiceName);
        Assert.Equal(DialogueMediaAvailability.Unreadable, shown.Recording.State.Availability);
        Assert.EndsWith("F_Greet_A.mp3", shown.Recording.State.File, StringComparison.Ordinal);
        Assert.True(shown.Voice.IsEmpty);
        var picture = Assert.IsType<TacticsSpeakerPicture>(shown.Picture);
        Assert.Equal("gui/char/CORE_QMOctavius.zar", picture.Path);
        Assert.Equal(S.OctaviusLargeSha256, Convert.ToHexStringLower(SHA256.HashData(picture.Rest.PremultipliedBgra)));
    }

    /// <summary>
    ///     The row shown is a chosen row of a Windowed node, the opened one, else a one-row list's: F_Greet_A opened
    ///     gives itself; nothing for F_Unset opened (never chosen), Greet_W unopened (three rows), Elder_F's row opened
    ///     or not (near miss: a Floating row whose speaker has a picture shown), Wander_F's row, the briefing and
    ///     Quiet_W (no row names a key); Dyson_W unopened (one row) gives its row. Load refuses a Floating row.
    /// </summary>
    [Fact]
    public void TheRowShownIsAChosenWindowedRow()
    {
        var view = S.View();
        var greet = S.Topic(view, "Greet_W").InfoChain;
        var greetA = S.Row(S.Topic(view, "Greet_W"), "F_Greet_A");
        var elder = S.Topic(view, "Elder_F").InfoChain;
        var wander = S.Topic(view, "Wander_F").InfoChain;
        var briefing = S.Topic(view, "Briefing").InfoChain;
        var quiet = S.Topic(view, "Quiet_W").InfoChain;
        var dyson = S.Topic(view, "Dyson_W").InfoChain;
        var floating = Assert.IsType<TacticsLineDetail>(elder[0].Info.Classic);
        using var speaker = new TacticsDialogueSpeaker(S.Files);

        Assert.Equal(greetA.Info.FormId, TacticsDialogueSpeaker.LineToShow(greetA, greet)?.Row);
        Assert.Null(TacticsDialogueSpeaker.LineToShow(S.Row(S.Topic(view, "Greet_W"), "F_Unset"), greet));
        Assert.Null(TacticsDialogueSpeaker.LineToShow(null, greet));
        Assert.Null(TacticsDialogueSpeaker.LineToShow(elder[0], elder));
        Assert.Null(TacticsDialogueSpeaker.LineToShow(null, elder));
        Assert.Null(TacticsDialogueSpeaker.LineToShow(wander[0], wander));
        Assert.Null(TacticsDialogueSpeaker.LineToShow(null, briefing));
        Assert.Null(TacticsDialogueSpeaker.LineToShow(null, quiet));
        foreach (var text in new[] { quiet[0], elder[0] })
        {
            var immediate = speaker.RowToShow(text, [text])!.Value;
            Assert.Equal(text.Info.FormId, immediate.Row);
            Assert.Null(immediate.Load);
            Assert.Equal(DialogueMediaAvailability.GameHasNone, immediate.Completed!.Recording.State.Availability);
            Assert.Equal(DialogueMediaAvailability.GameHasNone, immediate.Completed.Visual.State.Availability);
        }
        var briefingLine = Assert.IsType<TacticsLineDetail>(briefing[0].Info.Classic);
        var prepared = speaker.Load(briefingLine);
        Assert.Equal(DialogueMediaAvailability.MissingFromSource, prepared.Recording.State.Availability);
        Assert.EndsWith("_BRIEF.mp3", prepared.Recording.State.File, StringComparison.Ordinal);
        Assert.Equal(DialogueMediaAvailability.GameHasNone, prepared.Visual.State.Availability);
        Assert.Equal(dyson[0].Info.FormId, TacticsDialogueSpeaker.LineToShow(null, dyson)?.Row);
        Assert.Equal(dyson[0].Info.FormId, speaker.RowToShow(null, dyson)?.Row);
        Assert.Throws<ArgumentException>(() => speaker.Load(floating, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Term_W's speaker (mis25_terminal) has no picture: none, and its voice F_Term.mp3 (the key's spelling; the
    ///     mount holds F_TERM.MP3) with its five bytes. Twins_W (two pictures), Pair_W (the Scribe, one of its two
    ///     speakers, has none), Lost_W (no unit) and Orphan_W (nothing reaches it) show none either; Orphan_W's voice
    ///     says the mount holds no F_Orphan.mp3.
    /// </summary>
    [Fact]
    public void ASpeakerWithNoPictureKeepsTheVoice()
    {
        var term = Load("Term_W");

        Assert.Null(term.Picture);
        Assert.Equal("F_Term.mp3", term.VoiceName);
        Assert.Equal(S.TermVoice, term.Voice.ToArray());
        foreach (var node in NoPictureNodes)
        {
            Assert.Null(Load(node).Picture);
        }

        Assert.Equal(DialogueMediaAvailability.MissingFromSource, term.Visual.State.Availability);
        Assert.Null(Load("Orphan_W").VoiceName);
    }

    /// <summary>
    ///     Dyson_W's key CORE_dyson opens CORE_Dyson.zar, ignoring case as the game's archive device does: the path
    ///     spelled from the key, 3 x 3, nine pixels of gray 64 in the tint (16, 62, 27, 255), not Octavius's pixels.
    ///     Near miss: no picture by a case-sensitive lookup.
    /// </summary>
    [Fact]
    public void APictureOpensIgnoringCase()
    {
        var line = Load("Dyson_W");

        var picture = Assert.IsType<TacticsSpeakerPicture>(line.Picture);
        Assert.Equal("gui/char/CORE_dyson.zar", picture.Path);
        Assert.Equal((3, 3), (picture.Rest.Width, picture.Rest.Height));
        Assert.Equal(DysonShown, picture.Rest.PremultipliedBgra);
        Assert.Equal("F_Dyson.mp3", line.VoiceName);
        Assert.Equal(S.DysonVoice, line.Voice.ToArray());
    }

    /// <summary>
    ///     A picture the loader finds but cannot draw shows none and throws nothing: Png_W opens CORE_png.png (the
    ///     loader's third step; its bytes are no ZAR), Bad_W opens CORE_bad.zar (its block stops short). Each still
    ///     names its voice ("none: ..."). The paths resolve, so the reading, not the lookup, gives none.
    /// </summary>
    [Fact]
    public void APictureThatIsNotADrawableZarShowsNone()
    {
        using var files = S.Files();
        var install = TacticsSpeechInstall.Read(files, TestContext.Current.CancellationToken);

        Assert.Equal("gui/char/CORE_png.png", TacticsSpeakerPortrait.PictureOf(files, S.Play(install, "Png_W")));
        Assert.Equal("gui/char/CORE_bad.zar", TacticsSpeakerPortrait.PictureOf(files, S.Play(install, "Bad_W")));
        foreach (var (node, key) in UndrawableNodes)
        {
            var line = Load(node);
            Assert.Null(line.Picture);
            Assert.Null(line.VoiceName);
            Assert.EndsWith(key + ".mp3", line.Recording.State.File, StringComparison.Ordinal);
            Assert.Equal(node == "Png_W" ? DialogueMediaAvailability.UnsupportedFormat : DialogueMediaAvailability.Unreadable,
                line.Visual.State.Availability);
        }
    }

    /// <summary>
    ///     The mount opens on the first load and once only (two loads, one open); Dispose closes it once (a second
    ///     Dispose does nothing), and a load after it is refused.
    /// </summary>
    [Fact]
    public void TheMountOpensOnceAndClosesWithTheSpeaker()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var view = S.View();
        var dyson = Line(Assert.Single(S.Topic(view, "Dyson_W").InfoChain));
        var term = Line(Assert.Single(S.Topic(view, "Term_W").InfoChain));
        var opened = new List<WrappedFiles>();
        var speaker = new TacticsDialogueSpeaker(() =>
        {
            var layer = new WrappedFiles(S.Files());
            opened.Add(layer);
            return layer;
        });

        speaker.Load(dyson, cancellationToken);
        speaker.Load(term, cancellationToken);
        var beforeDispose = opened[0].Disposals;
        speaker.Dispose();
        speaker.Dispose();

        var mount = Assert.Single(opened);
        Assert.Equal(0, beforeDispose);
        Assert.Equal(1, mount.Disposals);
        Assert.Throws<ObjectDisposedException>(() => speaker.Load(dyson, cancellationToken));
    }

    [Fact]
    public void AnUnreadablePortraitLeavesTheMountedRecordingPlayable()
    {
        var row = Line(S.Row(S.Topic(S.View(), "Greet_W"), "F_Greet_A"));
        using var speaker = new TacticsDialogueSpeaker(static () =>
            new WrappedFiles(S.Files(), static path => path.EndsWith(".zar", StringComparison.OrdinalIgnoreCase)));
        var line = speaker.Load(row);
        Assert.Equal(S.GreetVoice, line.Voice.ToArray());
        Assert.Equal(DialogueMediaAvailability.Available, line.Recording.State.Availability);
        Assert.Equal(DialogueMediaAvailability.Unreadable, line.Visual.State.Availability);
        Assert.Null(line.Picture);
    }

    [Fact]
    public void BothChannelReasonsResolveInTheApplicationCatalog()
    {
        foreach (var area in Enum.GetValues<DialogueMediaArea>())
        {
            foreach (var availability in Enum.GetValues<DialogueMediaAvailability>())
            {
                var state = new DialogueMediaState(area, availability);
                Assert.NotEqual(state.ReasonKey, S.Strings.GetString(state.ReasonKey));
            }
        }
        var missing = new DialogueMediaState(DialogueMediaArea.Voice, DialogueMediaAvailability.MissingFromSource);
        Assert.Equal("Recording missing from this source", S.Strings.GetString(missing.ReasonKey));
        Assert.Equal("Portrait · gui/char/lost.zar", S.Strings.Format("DialogueMedia_PictureDetail", "gui/char/lost.zar"));
    }

    private static TacticsLineDetail Line(InfoDialogueNode row)
    {
        return Assert.IsType<TacticsLineDetail>(row.Info.Classic);
    }

    /// <summary>
    ///     The line of a node's row by a speaker of its own: the row whose key is <paramref name="key" />, opened, or
    ///     with no key the node's one row, unopened.
    /// </summary>
    private static DialoguePictureLine Load(string node, string? key = null)
    {
        var topic = S.Topic(S.View(), node);
        var row = key is null ? Assert.Single(topic.InfoChain) : S.Row(topic, key);
        var shown = TacticsDialogueSpeaker.LineToShow(key is null ? null : row, topic.InfoChain) ??
                    throw new InvalidOperationException($"{node}'s row is not shown.");
        using var speaker = new TacticsDialogueSpeaker(S.Files);
        return speaker.Load(shown.Line, TestContext.Current.CancellationToken);
    }

    /// <summary>
    ///     A mount over an in-memory layer it owns: it counts its disposals, and a read of a path that
    ///     <paramref name="unreadable" /> picks fails (null), as a file the mount holds but cannot extract.
    /// </summary>
    /// <param name="inner">The layer.</param>
    /// <param name="unreadable">Picks the paths whose reads fail; none when null.</param>
    private sealed class WrappedFiles(MemoryGameFileSystem inner, Func<string, bool>? unreadable = null)
        : IGameFileSystem
    {
        public int Disposals { get; private set; }

        public string Label => inner.Label;

        public bool Exists(string path) => inner.Exists(path);

        public GameFileEntry? TryStat(string path) => inner.TryStat(path);

        public byte[]? TryReadAllBytes(string path) => ReadFails(path) ? null : inner.TryReadAllBytes(path);

        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes) =>
            ReadFails(path) ? null : inner.TryReadAllBytesBounded(path, maximumBytes);

        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => inner.EnumerateFiles(prefix);

        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            inner.EnumerateFilesBounded(prefix, maximumEntries);

        public void Dispose()
        {
            Disposals++;
            inner.Dispose();
        }

        private bool ReadFails(string path) => unreadable is not null && unreadable(path);
    }
}
