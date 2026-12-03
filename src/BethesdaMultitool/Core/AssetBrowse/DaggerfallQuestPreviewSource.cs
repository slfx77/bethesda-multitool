using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Browsing;
using static BethesdaMultitool.Core.AssetBrowse.DaggerfallQuestPreviewIndex;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
/// Prepares two selected quests at most, under distinct source leases. Admission has no queue;
/// callers retain this owner through failed disposal and retry disposal without replaying work.
/// </summary>
/// <remarks>
/// A host's <see cref="DaggerfallQuestLinkPolicy" /> decides which links the lowered document keeps navigable, and a
/// movie link also needs its file in the quest's own folder of this opening's fixed tree
/// (<see cref="DaggerfallQuestAssetLocator.FindSibling" />): a movie the fresh catalog names but the snapshot's tree
/// does not list stays a display-only row.
/// </remarks>
internal sealed class DaggerfallQuestPreviewSource : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly BrowserSnapshot _snapshot;
    private readonly BethesdaBrowseSource _source;
    private readonly DaggerfallQbnBuild _build;
    private readonly Guid _identity = Guid.NewGuid();
    private readonly object _documentIdentity = new();
    private readonly CancellationTokenSource _retirement = new();
    // Captured once: workers test it after CompleteDisposalAsync may have disposed the source that owns it.
    private readonly CancellationToken _retirementToken;
    private readonly CancellationTokenSource _componentCancellation;
    private readonly CancellationTokenRegistration _sourceCancellation;
    private readonly HashSet<Operation> _operations = [];
    private readonly Dictionary<string, Lazy<IndexResult>> _indexes = new(StringComparer.OrdinalIgnoreCase);
    private Lazy<CatalogObservation>? _catalog;
    private TaskCompletionSource _settlement = NewSignal();
    private long _settlementVersion;
    private bool _admissionClosed;
    private bool _cleanupRequired;
    private bool _retired;
    private Task? _disposal;

    /// <summary>The caller selects the executable's opcode table; quest bytes do not identify that build.</summary>
    internal DaggerfallQuestPreviewSource(BrowserSnapshot snapshot, DaggerfallQbnBuild build)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _snapshot = snapshot;
        _source = snapshot.Source as BethesdaBrowseSource
            ?? throw new ArgumentException("Quest previews require the existing Bethesda browser source.", nameof(snapshot));
        _build = build;
        _retirementToken = _retirement.Token;
        _componentCancellation = CancellationTokenSource.CreateLinkedTokenSource(snapshot.CancellationToken,
            _retirementToken);
        _sourceCancellation = snapshot.CancellationToken.Register(CloseAdmission);
    }

    internal bool IsRetired
    {
        get
        {
            lock (_gate)
                return _retired && _disposal is { IsCompletedSuccessfully: true };
        }
    }

    /// <summary>
    /// Whether a node is a quest leaf of a Daggerfall-profiled opening, which the Assets pane previews as the quest
    /// page: a .QBN or .QRC file, decided byte-free by name and profile. A same-extension file of any other source is
    /// not one.
    /// </summary>
    internal static bool IsCandidate(BrowserSnapshot? snapshot, AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return snapshot?.Source is BethesdaBrowseSource { Session.Profile.Game: BethesdaGame.Daggerfall } &&
            node.Kind is not (AssetNodeKind.Folder or AssetNodeKind.Actor) && IsQuestPath(node.VirtualPath);
    }

    /// <summary>Prepares with every kind of link navigable (<see cref="DaggerfallQuestLinkPolicy.All" />).</summary>
    internal Task<DaggerfallQuestPreview> PrepareAsync(AssetNode node, CancellationToken selectionToken) =>
        PrepareAsync(node, DaggerfallQuestLinkPolicy.All, selectionToken);

    /// <summary>
    /// Publishes complete-operation ownership before EnsureAsync, callbacks or pre-start validation. The policy decides
    /// which links the lowered document keeps navigable.
    /// </summary>
    internal Task<DaggerfallQuestPreview> PrepareAsync(AssetNode node, DaggerfallQuestLinkPolicy policy,
        CancellationToken selectionToken)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(policy);
        Operation operation;
        lock (_gate)
        {
            if (_cleanupRequired)
                return Task.FromResult(ResultUnderLock(DaggerfallQuestPreparationStatus.CleanupRequired,
                    "Source lease cleanup requires explicit disposal retry.", node.VirtualPath));
            if (_admissionClosed)
                return Task.FromResult(ResultUnderLock(DaggerfallQuestPreparationStatus.Retired,
                    "This preview source no longer admits work.", node.VirtualPath));
            if (selectionToken.IsCancellationRequested)
                return Task.FromCanceled<DaggerfallQuestPreview>(selectionToken);
            if (_operations.Count == DaggerfallQuestPreviewLimits.Operations)
                return Task.FromResult(ResultUnderLock(DaggerfallQuestPreparationStatus.Busy,
                    "Two complete operations still own their slots.", node.VirtualPath));
            operation = new Operation();
            _operations.Add(operation);
        }
        _ = CompleteOperationAsync(operation, node, policy, selectionToken);
        return operation.Completion.Task;
    }

    /// <summary>A versioned signal avoids a lost wakeup between a Busy result and waiter registration.</summary>
    internal Task WaitForSettlementAsync(long observedVersion, CancellationToken cancellationToken)
    {
        Task signal;
        lock (_gate)
            signal = observedVersion == _settlementVersion ? _settlement.Task : Task.CompletedTask;
        // A superseded selection abandons only its wait, never the shared signal or another worker.
        return signal.WaitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TaskCompletionSource? start = null;
        Task[] admitted = [];
        Task attempt;
        lock (_gate)
        {
            _admissionClosed = true;
            if (_disposal is null || _disposal.IsFaulted || _disposal.IsCanceled)
            {
                start = NewSignal();
                _disposal = start.Task;
                admitted = _operations.Select(operation => (Task)operation.Completion.Task).ToArray();
                AdvanceUnderLock();
            }
            attempt = _disposal;
        }
        if (start is not null)
            _ = CompleteDisposalAsync(admitted, start);
        return new ValueTask(attempt);
    }

    private async Task CompleteOperationAsync(Operation operation, AssetNode node, DaggerfallQuestLinkPolicy policy,
        CancellationToken selectionToken)
    {
        // Publication above precedes even this scheduling boundary; disposal must drain this entire promise.
        await Task.Yield();
        Exception? failure = null;
        DaggerfallQuestPreview? result = null;
        CancellationToken linkedToken = default;
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(
                _snapshot.CancellationToken, selectionToken, _retirementToken);
            linkedToken = linked.Token;
            ThrowIfStopping(selectionToken, linkedToken);
            await operation.Load.EnsureAsync(_snapshot, async sourceToken =>
            {
                sourceToken.ThrowIfCancellationRequested();
                ThrowIfStopping(selectionToken, linkedToken);
                result = await Task.Run(() => PrepareWorker(node, policy, selectionToken, linkedToken), linkedToken)
                    .ConfigureAwait(false);
                ThrowIfStopping(selectionToken, linkedToken);
            }).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            failure = error;
        }

        // Ensure may retain failed final-lease cleanup. Its terminal disposal attempts that same owner once.
        try
        {
            await operation.Load.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            failure = failure is null ? error : new AggregateException("Quest preparation and terminal cleanup failed.", failure, error);
        }
        lock (_gate)
        {
            if (operation.Load.IsRetired)
                _operations.Remove(operation);
            else
            {
                _cleanupRequired = true;
                _admissionClosed = true;
            }
            AdvanceUnderLock();
            if (failure is null)
            {
                if (result is null)
                    operation.Completion.TrySetException(new InvalidOperationException("Preparation produced no result."));
                else
                    operation.Completion.TrySetResult(result);
            }
            else if (operation.Load.IsRetired && failure is OperationCanceledException canceled
                     && KnownCancellation(canceled.CancellationToken, linkedToken, selectionToken) is { } cause)
                operation.Completion.TrySetCanceled(cause);
            else
                operation.Completion.TrySetException(failure);
        }
    }

    private CancellationToken? KnownCancellation(CancellationToken thrown, CancellationToken linked,
        CancellationToken selection)
    {
        if (thrown != linked && thrown != selection && thrown != _snapshot.CancellationToken
            && thrown != _retirementToken)
            return null;
        if (!thrown.IsCancellationRequested)
            return null;
        if (_snapshot.CancellationToken.IsCancellationRequested)
            return _snapshot.CancellationToken;
        if (_retirementToken.IsCancellationRequested)
            return _retirementToken;
        return selection.IsCancellationRequested ? selection : null;
    }

    /// <summary>
    /// Throws once this source's retirement, the opening or the selection asked the worker to stop, testing each
    /// owner's own token before the linked one. CancelAsync (this source's retirement, and the snapshot's in the
    /// browser session) marks its own token at once but cancels a linked source only from a callback the thread pool
    /// runs later, so the linked token alone can let one more bounded read start after the request. Every token
    /// thrown here is one <see cref="KnownCancellation" /> maps.
    /// </summary>
    private void ThrowIfStopping(CancellationToken selectionToken, CancellationToken linkedToken)
    {
        _retirementToken.ThrowIfCancellationRequested();
        _snapshot.CancellationToken.ThrowIfCancellationRequested();
        selectionToken.ThrowIfCancellationRequested();
        linkedToken.ThrowIfCancellationRequested();
    }

    private async Task CompleteDisposalAsync(Task[] admitted, TaskCompletionSource completion)
    {
        var failures = new List<Exception>();
        try
        {
            await _retirement.CancelAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            failures.Add(error);
        }
        await Task.WhenAll(admitted).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        Operation[] retained;
        lock (_gate)
            retained = [.. _operations];
        foreach (var operation in retained)
        {
            try
            {
                await operation.Load.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            lock (_gate)
            {
                if (operation.Load.IsRetired)
                    _operations.Remove(operation);
            }
        }
        bool settled;
        lock (_gate)
        {
            settled = _operations.Count == 0;
            if (settled)
            {
                _indexes.Clear();
                _catalog = null;
            }
        }
        // No callback, token disposal or source cleanup runs under the service gate.
        if (settled && failures.Count == 0)
        {
            await _sourceCancellation.DisposeAsync().ConfigureAwait(false);
            _componentCancellation.Dispose();
            _retirement.Dispose();
        }
        lock (_gate)
        {
            _cleanupRequired = !settled;
            _retired = settled && failures.Count == 0;
            AdvanceUnderLock();
            if (failures.Count == 0 && settled)
                completion.TrySetResult();
            else
                completion.TrySetException(failures.Count == 1 ? failures[0]
                    : new AggregateException("Quest preview cleanup remains unsettled.", failures));
        }
    }

    private void CloseAdmission()
    {
        lock (_gate)
        {
            _admissionClosed = true;
            AdvanceUnderLock();
        }
    }

    private void AdvanceUnderLock()
    {
        _settlementVersion = checked(_settlementVersion + 1);
        var previous = _settlement;
        _settlement = NewSignal();
        previous.TrySetResult();
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private DaggerfallQuestPreview PrepareWorker(AssetNode node, DaggerfallQuestLinkPolicy policy,
        CancellationToken selectionToken, CancellationToken token)
    {
        ThrowIfStopping(selectionToken, token);
        if (_source.Session.Profile?.Game != BethesdaGame.Daggerfall || !IsOwnedQuest(node))
            return Result(DaggerfallQuestPreparationStatus.InvalidInput,
                "Selection must be a quest leaf in this Daggerfall snapshot's fixed tree.", node.VirtualPath);
        var filesystem = _source.Session.FileSystem;
        var stop = new ReadStop(token, _retirementToken, _snapshot.CancellationToken);
        ThrowIfStopping(selectionToken, token);
        var selected = ReadComponent(filesystem, node.VirtualPath, DaggerfallQuestPreviewLimits.HalfBytes, stop);
        var isProgram = node.VirtualPath.EndsWith(".QBN", StringComparison.OrdinalIgnoreCase);
        if (selected.Bytes is null)
            return Result(DaggerfallQuestPreparationStatus.Unavailable,
                "The selected half has no bounded readable copy; a sibling cannot replace it.", node.VirtualPath,
                isProgram ? selected.Evidence : null, isProgram ? null : selected.Evidence);
        var counterpartPath = node.VirtualPath[..^4] + (isProgram ? ".QRC" : ".QBN");
        ThrowIfStopping(selectionToken, token);
        var counterpart = ReadComponent(filesystem, counterpartPath, DaggerfallQuestPreviewLimits.HalfBytes, stop);
        if (counterpart.Bytes is null)
        {
            ThrowIfStopping(selectionToken, token);
            counterpart = counterpart with
            {
                Evidence = ObserveMissing(filesystem, counterpartPath, node.VirtualPath, stop)
            };
        }
        var program = isProgram ? selected : counterpart;
        var text = isProgram ? counterpart : selected;
        if (counterpart.Bytes is null && counterpart.Evidence.Availability != DaggerfallQuestAvailability.AbsentObserved)
            return Result(DaggerfallQuestPreparationStatus.Unavailable,
                "Counterpart absence is unproved; normal quest diagnostics and targets were not constructed.",
                node.VirtualPath, program.Evidence, text.Evidence);
        DaggerfallQuestPreviewLimits.QuestAdmission admission;
        try
        {
            admission = DaggerfallQuestPreviewLimits.Measure(program.Bytes, text.Bytes, token);
        }
        catch (InvalidDataException error)
        {
            return Result(DaggerfallQuestPreparationStatus.InvalidInput, error.Message, node.VirtualPath,
                program.Evidence, text.Evidence);
        }
        // The 1995 program stores its operand counts and resolves decimal keys within its own QBN.
        var index = admission.Program.Demo1995 ? null :
            GetIndex(ParentOf(node.VirtualPath), node.VirtualPath, filesystem, selectionToken, token);
        ThrowIfStopping(selectionToken, token);
        try
        {
            var quest = DaggerfallQuestFile.Create(EnginePath.FileNameWithoutExtension(node.VirtualPath), text.Bytes,
                program.Bytes, index?.Opcodes);
            ThrowIfStopping(selectionToken, token);
            var view = DaggerfallQuestView.Build(quest, index?.References);
            ThrowIfStopping(selectionToken, token);
            var document = DaggerfallQuestDocument.Build(view, _documentIdentity, _snapshot.Generation,
                navigable: target => Navigable(policy, node, target));
            ThrowIfStopping(selectionToken, token);
            var faces = DrawFaces(filesystem, view, node.VirtualPath, stop);
            ThrowIfStopping(selectionToken, token);
            var prepared = Result(DaggerfallQuestPreparationStatus.Prepared,
                "Selected quest prepared within preview admission.", node.VirtualPath, program.Evidence, text.Evidence,
                admission, quest, view, document, index?.Components);
            return prepared with { Faces = faces };
        }
        catch (InvalidDataException error)
        {
            return Result(DaggerfallQuestPreparationStatus.InvalidInput, error.Message, node.VirtualPath,
                program.Evidence, text.Evidence, admission, components: index?.Components);
        }
    }

    /// <summary>
    /// The quest's candidate faces (<see cref="DaggerfallQuestFaces.Of" />), drawn from the face sheets and ART_PAL.COL
    /// of the quest's own folder in this opening: each a bounded read through the live source, under the operation's
    /// lease, so a sheet the source does not give is named as not drawn rather than assumed. Nothing is read for a
    /// quest without a face action.
    /// </summary>
    private static DaggerfallQuestFaceGallery DrawFaces(IGameFileSystem filesystem, DaggerfallQuestView view,
        string questPath, ReadStop stop)
    {
        var faces = DaggerfallQuestFaces.Of(view);
        if (faces.Count == 0)
            return DaggerfallQuestFaceGallery.Empty;
        var parent = ParentOf(questPath);
        return DaggerfallQuestFacePictures.Draw(faces,
            (name, limit) => ReadFaceFile(filesystem, parent.Length == 0 ? name : parent + "\\" + name, limit, stop),
            stop.Token);
    }

    /// <summary>
    ///     One bounded read of a face file; a read the source refuses is no copy, never a fault of the page.
    /// </summary>
    private static byte[]? ReadFaceFile(IGameFileSystem filesystem, string path, int limit, ReadStop stop)
    {
        try
        {
            return ReadComponent(filesystem, path, limit, stop).Bytes;
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException
                                          or NotSupportedException)
        {
            return null;
        }
    }

    private IndexResult GetIndex(string parent, string anchor, IGameFileSystem filesystem,
        CancellationToken selectionToken, CancellationToken token)
    {
        Lazy<IndexResult>? index;
        lock (_gate)
        {
            _catalog ??= new Lazy<CatalogObservation>(() => Observe(filesystem, anchor, ComponentStop()),
                LazyThreadSafetyMode.ExecutionAndPublication);
            if (!_indexes.TryGetValue(parent, out index) && _indexes.Count < DaggerfallQuestPreviewLimits.NamespaceCount)
            {
                var catalog = _catalog;
                index = new Lazy<IndexResult>(() => CreateIndex(parent, catalog), LazyThreadSafetyMode.ExecutionAndPublication);
                _indexes.Add(parent, index);
            }
        }
        ThrowIfStopping(selectionToken, token);
        if (index is null)
            return new IndexResult(DaggerfallQuestReferenceIndex.Create(notes: ["Namespace cache budget exhausted."]),
                DaggerfallQbnOpcodes.ForBuild(_build), [Unavailable(parent, "Namespace cache budget exhausted.")]);
        var value = index.Value; // Shared builder uses source/service cancellation, never its first selection's token.
        ThrowIfStopping(selectionToken, token);
        return value;
    }

    private IndexResult CreateIndex(string parent, Lazy<CatalogObservation> catalogOwner)
    {
        // Read and check the component token before the session filesystem, whose getter throws once the session
        // retires: a canceled build reports cancellation, not ObjectDisposedException. The owners' own tokens come
        // first, as in ThrowIfStopping; never a selection's, since the builder is shared.
        var stop = ComponentStop();
        stop.ThrowIfStopping();
        return BuildIndex(_source.Session.FileSystem, _build, parent, catalogOwner, stop);
    }

    /// <summary>The shared builds' stop: the owners' own tokens, then the component token; no selection's.</summary>
    private ReadStop ComponentStop() =>
        new(_componentCancellation.Token, _retirementToken, _snapshot.CancellationToken);

    private bool IsOwnedQuest(AssetNode node)
    {
        if (node.Kind is AssetNodeKind.Folder or AssetNodeKind.Actor || !IsQuestPath(node.VirtualPath)
            || !ValidPath(node.VirtualPath) || !SamePath(EnginePath.FileName(node.VirtualPath), node.Name))
            return false;
        var cursor = node;
        while (!ReferenceEquals(cursor, _source.Session.Root))
        {
            if (cursor.Parent is not { } parent || !parent.Children.Contains(cursor))
                return false;
            cursor = parent;
        }
        return true;
    }

    /// <summary>
    /// Whether the host's policy opens a link and, for a movie, this opening's fixed tree lists the file beside the
    /// quest; runs on the worker, once per link of the one lowering an operation makes.
    /// </summary>
    private bool Navigable(DaggerfallQuestLinkPolicy policy, AssetNode quest, DaggerfallQuestLinkTarget target) =>
        policy.Allows(target.Kind) && (target.Kind != DaggerfallQuestLinkKind.Asset ||
            (target.FileName is { } fileName &&
             DaggerfallQuestAssetLocator.FindSibling(_source.Session.Root, quest.VirtualPath, fileName) is not null));

    private static bool ValidPath(string path) => path.Length > 0 && path[0] is not ('/' or '\\')
        && !path.Any(character => character is ':' or '\0' or '*' or '?' or '<' or '>' or '|' || char.IsControl(character))
        && path.Replace('/', '\\').Split('\\').All(part => part.Length > 0 && part is not ("." or ".."));

    private DaggerfallQuestPreview Result(DaggerfallQuestPreparationStatus status, string reason, string path,
        DaggerfallQuestComponent? program = null, DaggerfallQuestComponent? text = null,
        DaggerfallQuestPreviewLimits.QuestAdmission? admission = null, DaggerfallQuestFile? quest = null,
        DaggerfallQuestView? view = null, DaggerfallQuestDocument? document = null,
        IReadOnlyList<DaggerfallQuestComponent>? components = null)
    {
        lock (_gate)
            return ResultUnderLock(status, reason, path, program, text, admission, quest, view, document, components);
    }

    private DaggerfallQuestPreview ResultUnderLock(DaggerfallQuestPreparationStatus status, string reason, string path,
        DaggerfallQuestComponent? program = null, DaggerfallQuestComponent? text = null,
        DaggerfallQuestPreviewLimits.QuestAdmission? admission = null, DaggerfallQuestFile? quest = null,
        DaggerfallQuestView? view = null, DaggerfallQuestDocument? document = null,
        IReadOnlyList<DaggerfallQuestComponent>? components = null) =>
        new(_identity, _source.Id, _snapshot.Generation, _settlementVersion, status, reason, path,
            program, text, admission, quest, view, document, components ?? []);

    private sealed class Operation
    {
        internal BrowserSourceLoad Load { get; } = new();
        internal TaskCompletionSource<DaggerfallQuestPreview> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
