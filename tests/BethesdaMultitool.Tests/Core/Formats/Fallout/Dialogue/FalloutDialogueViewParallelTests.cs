using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue.FalloutDialogueViewFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The Dialogue view read by several threads (F12-COST-2, COST.md C4 and C5): the same view as one thread gives
///     when the scripts finish out of order, the failure a serial reading meets first, the scripts held only while the
///     context is not ready, the install's and the names' caches filled once by threads asking at once, and the
///     carrier index built while the scripts are read, its failure first. Each test names the near miss it fails on.
///     Every wait is bounded.
/// </summary>
public sealed class FalloutDialogueViewParallelTests
{
    [Fact]
    public void ParallelBuildsGiveTheSerialViewEveryTime()
    {
        // Four threads, eight times, against one thread: ids, names, titles, rows, choices and counts. STRAY (the one
        // script whose lines are empty: it is not listed) waits in MapsOf until TWIN's reading has begun, then 50 ms
        // more, so STRAY finishes after TWIN although it comes before it. Near miss: a projection in the order the
        // scripts finish puts TWIN first and moves their ids, as renaming STRAY to ZSTRAY (last) shows.
        var token = TestContext.Current.CancellationToken;
        var serial = Fingerprint(View(1));

        for (var run = 0; run < 8; run++)
        {
            using var twinStarted = new ManualResetEventSlim();
            var view = View(4, context => context with
            {
                MapsOf = lines =>
                {
                    if (lines.Count == 0)
                    {
                        twinStarted.Wait(TimeSpan.FromMilliseconds(500), token);
                        Thread.Sleep(50);
                    }
                    else if (lines.Contains(2))
                    {
                        twinStarted.Set();
                    }

                    return [];
                }
            });

            Assert.Equal(serial, Fingerprint(view));
        }

        Assert.Equal(serial, Fingerprint(View(1)));
        var reordered = View(1, strayStem: "ZSTRAY");
        Assert.NotEqual(F.Script(View(1), "TEST").QuestFormId, F.Script(reordered, "TEST").QuestFormId);
        Assert.NotEqual(serial, Fingerprint(reordered));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void AFailureIsTheFirstInScriptOrderAndIsNotAnAggregate(int parallelism)
    {
        // AAA (line 0) and BBB (line 1) both fail in the reader (the lookup of their maps throws); with four threads
        // AAA waits up to 500 ms until BBB has failed. The view throws AAA's own exception. Near misses:
        // Parallel.For's AggregateException, or the failure that happened first in time (BBB's).
        using var bbbFailed = new ManualResetEventSlim();
        using var files = new MemoryGameFileSystem("memory",
            (@"SCRIPTS\SCRIPTS.LST", Encoding.Latin1.GetBytes(
                "Aaa.int ; first # local_vars=0\r\nBbb.int ; second # local_vars=0\r\n")),
            (@"SCRIPTS\AAA.INT", Hello(1)),
            (@"SCRIPTS\BBB.INT", Hello(2)));
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);
        var token = TestContext.Current.CancellationToken;
        var context = FalloutConversationContext.Of(install, null, F.Strings) with
        {
            MapsOf = lines =>
            {
                if (lines.Count == 0)
                {
                    return [];
                }

                if (lines[0] == 0 && parallelism > 1)
                {
                    bbbFailed.Wait(TimeSpan.FromMilliseconds(500), token);
                }
                else
                {
                    bbbFailed.Set();
                }

                throw new InvalidOperationException("line " + lines[0].ToString(CultureInfo.InvariantCulture));
            }
        };

        var failure = Assert.Throws<InvalidOperationException>(() => FalloutDialogueView.Build(install, context,
            null, parallelism, token));

        Assert.Equal("line 0", failure.Message);
    }

    [Fact]
    public void AnEarlierScriptsProjectionFailureComesBeforeALaterReadingFailure()
    {
        // Slot 0 holds TEST's conversation, whose projection fails (its carriers' lookup throws); slot 1 holds a
        // reading failure. The walk throws TEST's, as the serial reading did script by script. Near miss: every
        // reading failure thrown before anything is projected.
        using var files = F.Files();
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);
        var token = TestContext.Current.CancellationToken;
        var context = FalloutConversationContext.Of(install, null, F.Strings);
        var test = install.ListScripts(token).Single(source => source.Stem == "TEST");
        Assert.True(install.TryReadScript(test, out var file, out var error, walkStacks: false), error);
        var slots = new FalloutDialogueView.Slots([test, test]);
        slots.Conversations[0] = FalloutConversationReader.Read(file, test.Stem, context);
        slots.Failures[1] = ExceptionDispatchInfo.Capture(new InvalidDataException("reading"));

        var failure = Assert.ThrowsAny<Exception>(() => FalloutDialogueView.Project(slots, F.Strings, install.List,
            _ => throw new FormatException("carriers")));

        Assert.IsType<FormatException>(failure);
    }

    [Fact]
    public void ScriptsDecodedBeforeTheContextIsReadyAreHeldThenReadTheSame()
    {
        // The context is not ready for the first two kept scripts: those two are held and read in one more pass, the
        // other two at once; the view is the serial one and no file stays held. With the context ready from the start
        // the second pass is never asked for (it throws here). Near misses: a reading that drops or misreads the held
        // scripts, or one that holds every script until a second pass.
        using var files = F.Files(withMute: true);
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);
        var token = TestContext.Current.CancellationToken;
        var context = FalloutConversationContext.Of(install, null, F.Strings);
        var serial = Fingerprint(View(1));
        var asked = 0;
        var waits = 0;

        var slots = FalloutDialogueView.ReadScripts(install,
            () => Interlocked.Increment(ref asked) > 2 ? context : null,
            () =>
            {
                Interlocked.Increment(ref waits);
                return context;
            }, FalloutDialogueView.MaximumHeld, 4, token);
        var direct = FalloutDialogueView.ReadScripts(install, () => context,
            () => throw new InvalidOperationException("no second pass"), FalloutDialogueView.MaximumHeld, 4, token);

        Assert.Equal(4, asked);
        Assert.Equal(1, waits);
        Assert.All(slots.Files, held => Assert.Null(held));
        Assert.Equal(serial, Fingerprint(FalloutDialogueView.Project(slots, F.Strings, install.List, null)));
        Assert.Equal(serial, Fingerprint(FalloutDialogueView.Project(direct, F.Strings, install.List, null)));
    }

    [Fact]
    public void PastTheBoundAThreadWaitsForTheContextInsteadOfHoldingAScript()
    {
        // The context is never ready while the scripts are read, and one script may be held: one kept script is
        // held, each of the three others waits for the context and is read at once, and the held one is read in the
        // second pass (four waits in all); the view is the serial one. Near miss: no bound, which holds all four and
        // waits once.
        using var files = F.Files(withMute: true);
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);
        var token = TestContext.Current.CancellationToken;
        var context = FalloutConversationContext.Of(install, null, F.Strings);
        var waits = 0;

        var slots = FalloutDialogueView.ReadScripts(install, () => null, () =>
        {
            Interlocked.Increment(ref waits);
            return context;
        }, 1, 4, token);

        Assert.Equal(4, waits);
        Assert.All(slots.Files, held => Assert.Null(held));
        Assert.Equal(Fingerprint(View(1)),
            Fingerprint(FalloutDialogueView.Project(slots, F.Strings, install.List, null)));
    }

    [Fact]
    public async Task TheInstallsListAndMessageFilesAreReadOnceByThreadsAskingAtOnce()
    {
        // Four threads ask for SCRIPTS.LST and list 1's message file at once, behind a barrier; each read takes
        // 15 ms. Each file is read once and every thread gets the same objects. Near miss: the caches unlocked (a
        // plain dictionary, a flag set before the list is read), where the threads miss them at once or see no list.
        using var inner = F.Files();
        using var files = new CountingFiles(inner, TimeSpan.FromMilliseconds(15));
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);
        using var barrier = new Barrier(4);
        var token = TestContext.Current.CancellationToken;
        var asks = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            var met = barrier.SignalAndWait(TimeSpan.FromSeconds(10), token);
            var list = install.List;
            return (Met: met, List: list, Messages: install.MessagesFor(1));
        }, token)).ToArray();

        var answers = await Task.WhenAll(asks).WaitAsync(TimeSpan.FromSeconds(10), token);

        Assert.All(answers, answer => Assert.True(answer.Met));
        Assert.NotNull(answers[0].List);
        Assert.NotNull(answers[0].Messages);
        Assert.All(answers, answer => Assert.Same(answers[0].List, answer.List));
        Assert.All(answers, answer => Assert.Same(answers[0].Messages, answer.Messages));
        Assert.Equal(2, files.Reads.Count);
        Assert.All(files.Reads.Values, count => Assert.Equal(1, count));
    }

    [Fact]
    public async Task EachMapsVariablesAreReadOnceByThreadsAskingAtOnce()
    {
        // Four threads ask for the same two maps' variable at once, behind a barrier; each read takes 30 ms. Each
        // map's .GAM is read once and every thread gets FIRST. Near miss: the cache unlocked, where every thread
        // misses it at once and reads the map itself.
        var reads = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var gam = Encoding.Latin1.GetBytes("MAP_GLOBAL_VARS:\nFIRST := 0;\n");
        var names = FalloutScriptNames.Read(path =>
        {
            if (!path.StartsWith(@"MAPS\", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            reads.AddOrUpdate(path, 1, static (_, count) => count + 1);
            Thread.Sleep(30);
            return gam;
        });
        using var barrier = new Barrier(4);
        var token = TestContext.Current.CancellationToken;
        var asks = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            var met = barrier.SignalAndWait(TimeSpan.FromSeconds(10), token);
            return (Met: met, Name: names.MapVariableName(0, ["MAPA", "MAPB"]));
        }, token)).ToArray();

        var answers = await Task.WhenAll(asks).WaitAsync(TimeSpan.FromSeconds(10), token);

        Assert.All(answers, answer => Assert.True(answer.Met));
        Assert.All(answers, answer => Assert.Equal("FIRST", answer.Name));
        Assert.Equal(2, reads.Count);
        Assert.All(reads.Values, count => Assert.Equal(1, count));
    }

    [Fact]
    public void TheIndexIsBuiltWhileTheScriptsAreRead()
    {
        // The index's work waits for the scripts' to start; the scripts find no index yet, then wait for it and find
        // it. Near miss: the index built to its end before the scripts begin, which waits out its five seconds and
        // says "alone".
        using var scriptsStarted = new ManualResetEventSlim();
        var token = TestContext.Current.CancellationToken;
        string? before = "unset";

        var overlapped = FalloutDialogueView.Overlapped(
            _ => scriptsStarted.Wait(TimeSpan.FromSeconds(5), token) ? "beside" : "alone",
            (indexWhenBuilt, indexIfBuilt) =>
            {
                before = indexIfBuilt();
                scriptsStarted.Set();
                var built = indexWhenBuilt();
                return (Built: built, After: indexIfBuilt());
            }, token);

        Assert.Null(before);
        Assert.Equal("beside", overlapped.Built);
        Assert.Equal("beside", overlapped.After);
    }

    [Theory]
    [InlineData(true, true, typeof(FormatException))]
    [InlineData(true, false, typeof(FormatException))]
    [InlineData(false, true, typeof(InvalidDataException))]
    public void TheIndexFailureComesFirstAndTheIndexHasFinished(bool indexFails, bool scriptsFail, Type thrown)
    {
        // The serial order builds the index first: its failure is the one thrown, even when the scripts failed
        // earlier in time or never asked for it; and the index has finished when the view throws. Near misses: the
        // scripts' failure rethrown when both fail, a script phase that never asks for the index losing its failure,
        // or a view that throws while the index still runs.
        var finished = false;
        var failure = Assert.ThrowsAny<Exception>(() => FalloutDialogueView.Overlapped(_ =>
        {
            Thread.Sleep(50);
            Volatile.Write(ref finished, true);
            return indexFails ? throw new FormatException("index") : "index";
        }, (_, _) => scriptsFail ? throw new InvalidDataException("scripts") : "scripts",
            TestContext.Current.CancellationToken));

        Assert.IsType(thrown, failure);
        Assert.True(Volatile.Read(ref finished));
    }

    private static byte[] Hello(int list)
    {
        return new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Int(list).Int(101).Word(0x811E).Return())
            .Build();
    }

    private static FalloutDialogueView View(
        int parallelism, Func<FalloutConversationContext, FalloutConversationContext>? hook = null,
        string strayStem = "STRAY", bool withMute = true)
    {
        using var files = F.Files(withMute, strayStem);
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);
        var context = FalloutConversationContext.Of(install, null, F.Strings);
        return FalloutDialogueView.Build(install, hook is null ? context : hook(context), null, parallelism,
            TestContext.Current.CancellationToken);
    }

    private static List<string> Fingerprint(FalloutDialogueView view)
    {
        var lines = new List<string> { view.Counts.ToString(), "skipped " + view.Skipped };
        foreach (var script in view.Scripts)
        {
            lines.Add($"script {script.Conversation.Stem} {script.QuestFormId:X8} {script.SpeakerFormId:X8} " +
                      $"{view.Names.GetEditorId(script.QuestFormId)} {view.Names.GetDisplayName(script.QuestFormId)}");
        }

        foreach (var topic in view.Tree.QuestTrees.Values.SelectMany(quest => quest.Topics).Concat(view.ExtraTopics))
        {
            lines.Add($"topic {topic.TopicFormId:X8} {topic.Topic!.QuestFormId:X8} {topic.TopicName}");
            foreach (var row in topic.InfoChain)
            {
                var choices = string.Join(" ", row.ChoiceTopics.Select(choice => choice.TopicFormId.ToString("X8",
                    CultureInfo.InvariantCulture)));
                lines.Add($"  row {row.Info.FormId:X8} {row.Info.Fallout!.Row.Label} {row.Info.SpeakerFormId:X8} " +
                          $"[{string.Join(" | ", row.Info.Responses.Select(response => response.Text))}] {choices}");
            }
        }

        return lines;
    }

    /// <summary>A mount that counts each path's reads and holds every read for a window, over a memory mount.</summary>
    private sealed class CountingFiles(MemoryGameFileSystem inner, TimeSpan window) : IGameFileSystem
    {
        public ConcurrentDictionary<string, int> Reads { get; } = new(StringComparer.OrdinalIgnoreCase);

        public string Label => inner.Label;

        public bool Exists(string path)
        {
            return inner.Exists(path);
        }

        public GameFileEntry? TryStat(string path)
        {
            return inner.TryStat(path);
        }

        public byte[]? TryReadAllBytes(string path)
        {
            Reads.AddOrUpdate(path, 1, static (_, count) => count + 1);
            Thread.Sleep(window);
            return inner.TryReadAllBytes(path);
        }

        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            return inner.TryReadAllBytesBounded(path, maximumBytes);
        }

        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null)
        {
            return inner.EnumerateFiles(prefix);
        }

        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries)
        {
            return inner.EnumerateFilesBounded(prefix, maximumEntries);
        }

        public void Dispose()
        {
            // The memory mount is the caller's.
        }
    }
}
