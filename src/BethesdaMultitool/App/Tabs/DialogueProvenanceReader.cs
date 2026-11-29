using System.Globalization;
using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Minidump;
using BethesdaMultitool.Core.Orchestration;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>
///     The Dialogue tab's "Where this came from in the dump" reads (DUMP-PROVENANCE-GUI), for a memory dump only: what
///     <c>dialogue provenance</c> prints for the opened response and its topic, read from the session's already-parsed
///     dump (no rescan, no parser context kept). One read at a time, as a <see cref="SessionTaskRunner" /> job with a
///     token linked to the session's, so the main teardown paths drain it before the session is disposed. The file and
///     folder pickers and a changed path reset the tab without that drain, so a read already running can meet a
///     disposed accessor: the inspector's reads catch that, and its result is never shown (the accessor check below).
///     The per-dump source (DumpDialogueProvenanceSource: the dump's own records by FormID and the
///     calibrated plugin file segments) is made once, off the UI thread, and kept while the session's accessor and
///     records are the same objects. Everything a read needs is captured on the UI thread; the dump's own resolver
///     names a recovered script's references (never the effective resolver, which enumerates the UI-owned load order).
///     A result is shown only while its read is still the current one and the session still holds the same accessor
///     and records.
/// </summary>
internal sealed class DialogueProvenanceReader(SessionTaskRunner tasks, Func<AnalysisSessionState> session)
{
    private CachedSource? _cached;
    private CancellationTokenSource? _read;
    private DialogueProvenanceView? _reading;
    private long _reads;

    /// <summary>
    ///     Whether the session can be read: a memory dump with its bytes mapped, valid regions and parsed records.
    /// </summary>
    internal static bool Offers(AnalysisSessionState? state) =>
        state is { FileType: AnalysisFileType.Minidump, FileSize: > 0, Accessor: not null, SemanticResult: not null } &&
        state.AnalysisResult?.MinidumpInfo is { IsValid: true };

    /// <summary>
    ///     The collapsed "Where this came from in the dump" for a response (<paramref name="infoFormId" />) and its
    ///     topic (<paramref name="topicFormId" />), either null or 0 when not asked; null when the session is not a
    ///     memory dump or nothing is asked. Nothing is read until it is opened.
    /// </summary>
    internal Expander? Expander(uint? infoFormId, uint? topicFormId, IStringCatalog strings,
        Func<string, uint, int, bool, FrameworkElement> link)
    {
        if (!Offers(session()) || (infoFormId is not > 0 && topicFormId is not > 0))
        {
            return null;
        }

        return new DialogueProvenanceView(strings, link, view => Read(view, infoFormId, topicFormId, strings))
            .Element;
    }

    /// <summary>
    ///     Cancels the read in flight, if any, and drops its content, so its expander reads again when next opened: the
    ///     opened row closes, a new step is shown (also on a theme change), or another read starts.
    /// </summary>
    internal void Cancel()
    {
        var read = _read;
        var view = _reading;
        _read = null;
        _reading = null;
        read?.Cancel();
        view?.Release();
    }

    /// <summary>The tab is reset: the read in flight is cancelled and the dump's source is dropped.</summary>
    internal void Reset()
    {
        Cancel();
        _cached = null;
    }

    private void Read(DialogueProvenanceView view, uint? infoFormId, uint? topicFormId, IStringCatalog strings)
    {
        Cancel();
        var state = session();
        if (!Offers(state) || state.Accessor is not { } accessor || state.SemanticResult is not { } records ||
            state.AnalysisResult?.MinidumpInfo is not { } minidump)
        {
            // The session went while the row was open (a new file): nothing of this dump is read.
            view.Show(new DialogueProvenancePlan(strings.GetString("Dialogue_Provenance_NotRead"), []));
            return;
        }

        var source = SourceFor(accessor, records, state.FileSize, minidump, state.Resolver ?? FormIdResolver.Empty);
        var key = "dialogue-provenance-" + (++_reads).ToString(CultureInfo.InvariantCulture);
        var shownId = infoFormId is > 0 ? infoFormId.Value : topicFormId ?? 0;
        tasks.Post(key, async sessionToken =>
        {
            using var read = CancellationTokenSource.CreateLinkedTokenSource(sessionToken);
            _read = read;
            _reading = view;
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                var made = await source.WaitAsync(read.Token);
                var sourceMilliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                var plan = made is { } found
                    ? await Task.Run(() => found.Inspect(infoFormId, topicFormId, strings, read.Token), read.Token)
                    : new DialogueProvenancePlan(strings.GetString("Dialogue_Provenance_NotRead"), []);
                if (!IsCurrent())
                {
                    return;
                }

                view.Show(plan);
                Core.Diagnostics.Logger.Instance.Debug(
                    "[Dialogue] Provenance 0x{0:X8} read in {1:0} ms (source made in {2:0} ms)", shownId,
                    System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds, sourceMilliseconds);
            }
            catch (OperationCanceledException) when (read.IsCancellationRequested)
            {
                // Closed or superseded: Cancel released the view. Cancelled through the session's token alone (a load
                // order change cancels it without Cancel): still this read, so release the view here, and a later
                // expand reads again instead of keeping "Reading the dump...".
                if (ReferenceEquals(_read, read))
                {
                    view.Release();
                }
            }
            catch (Exception exception)
            {
                if (IsCurrent())
                {
                    Core.Diagnostics.Logger.Instance.Warn(
                        "Dialogue provenance could not be read: {0}", exception.Message);
                    view.Fail(exception.Message);
                }
                else
                {
                    // A read no longer shown (a new file was opened while it ran): its failure is not the user's.
                    Core.Diagnostics.Logger.Instance.Debug("Dialogue provenance read dropped: {0}", exception.Message);
                }
            }
            finally
            {
                if (ReferenceEquals(_read, read))
                {
                    _read = null;
                    _reading = null;
                }
            }

            bool IsCurrent() => !read.IsCancellationRequested && ReferenceEquals(_read, read) &&
                ReferenceEquals(session().Accessor, accessor) && ReferenceEquals(session().SemanticResult, records);
        });
    }

    /// <summary>
    ///     The dump's source, made once per accessor and records (a new file or a new parse makes it again, as does a
    ///     failed making). Made on the thread pool with no token: it reads the records and the regions, no dump bytes,
    ///     in about 10 to 200 ms, so a source made under an older session token can never turn cancelled under a
    ///     later read (each read waits on it with its own token).
    /// </summary>
    private Task<DumpDialogueProvenanceSource?> SourceFor(MemoryMappedViewAccessor accessor, RecordCollection records,
        long fileSize, MinidumpInfo minidump, FormIdResolver resolver)
    {
        if (_cached is { } cached && ReferenceEquals(cached.Accessor, accessor) &&
            ReferenceEquals(cached.Records, records) && !cached.Source.IsCanceled && !cached.Source.IsFaulted)
        {
            return cached.Source;
        }

        var bytes = new MmfMemoryAccessor(accessor);
        var source = Task.Run(() => DumpDialogueProvenanceSource.TryCreate(AnalysisFileType.Minidump, bytes, fileSize,
            minidump, records, id => id == 0 ? null : resolver.GetEditorId(id) ?? resolver.GetDisplayName(id),
            CancellationToken.None), CancellationToken.None);
        _cached = new CachedSource(accessor, records, source);
        return source;
    }

    /// <summary>The source made for one accessor and one record collection.</summary>
    private sealed record CachedSource(
        MemoryMappedViewAccessor Accessor,
        RecordCollection Records,
        Task<DumpDialogueProvenanceSource?> Source);
}
