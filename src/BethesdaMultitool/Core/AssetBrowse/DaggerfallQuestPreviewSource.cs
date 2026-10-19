using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
/// Prepares two selected quests at most, under distinct source leases. Admission has no queue;
/// callers retain this owner through failed disposal and retry disposal without replaying work.
/// </summary>
internal sealed partial class DaggerfallQuestPreviewSource : IAsyncDisposable
{
    private readonly object _gate = new();
    private readonly BrowserSnapshot _snapshot;
    private readonly BethesdaBrowseSource _source;
    private readonly DaggerfallQbnBuild _build;
    private readonly Guid _identity = Guid.NewGuid();
    private readonly object _documentIdentity = new();
    private readonly CancellationTokenSource _retirement = new();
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
        _componentCancellation = CancellationTokenSource.CreateLinkedTokenSource(snapshot.CancellationToken, _retirement.Token);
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

    /// <summary>Publishes complete-operation ownership before EnsureAsync, callbacks or pre-start validation.</summary>
    internal Task<DaggerfallQuestPreview> PrepareAsync(AssetNode node, CancellationToken selectionToken)
    {
        ArgumentNullException.ThrowIfNull(node);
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
        _ = CompleteOperationAsync(operation, node, selectionToken);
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

    private async Task CompleteOperationAsync(Operation operation, AssetNode node, CancellationToken selectionToken)
    {
        // Publication above precedes even this scheduling boundary; disposal must drain this entire promise.
        await Task.Yield();
        Exception? failure = null;
        DaggerfallQuestPreview? result = null;
        CancellationToken linkedToken = default;
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(
                _snapshot.CancellationToken, selectionToken, _retirement.Token);
            linkedToken = linked.Token;
            linkedToken.ThrowIfCancellationRequested();
            await operation.Load.EnsureAsync(_snapshot, async sourceToken =>
            {
                sourceToken.ThrowIfCancellationRequested();
                linkedToken.ThrowIfCancellationRequested();
                result = await Task.Run(() => PrepareWorker(node, linkedToken), linkedToken).ConfigureAwait(false);
                linkedToken.ThrowIfCancellationRequested();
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
        if (thrown != linked && thrown != selection && thrown != _snapshot.CancellationToken && thrown != _retirement.Token)
            return null;
        if (!thrown.IsCancellationRequested)
            return null;
        if (_snapshot.CancellationToken.IsCancellationRequested)
            return _snapshot.CancellationToken;
        if (_retirement.IsCancellationRequested)
            return _retirement.Token;
        return selection.IsCancellationRequested ? selection : null;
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

    private DaggerfallQuestPreview PrepareWorker(AssetNode node, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_source.Session.Profile?.Game != BethesdaGame.Daggerfall || !IsOwnedQuest(node))
            return Result(DaggerfallQuestPreparationStatus.InvalidInput,
                "Selection must be a quest leaf in this Daggerfall snapshot's fixed tree.", node.VirtualPath);
        var filesystem = _source.Session.FileSystem;
        var selected = ReadComponent(filesystem, node.VirtualPath, DaggerfallQuestPreviewLimits.HalfBytes, token);
        var isProgram = node.VirtualPath.EndsWith(".QBN", StringComparison.OrdinalIgnoreCase);
        if (selected.Bytes is null)
            return Result(DaggerfallQuestPreparationStatus.Unavailable,
                "The selected half has no bounded readable copy; a sibling cannot replace it.", node.VirtualPath,
                isProgram ? selected.Evidence : null, isProgram ? null : selected.Evidence);
        var counterpartPath = node.VirtualPath[..^4] + (isProgram ? ".QRC" : ".QBN");
        var counterpart = ReadComponent(filesystem, counterpartPath, DaggerfallQuestPreviewLimits.HalfBytes, token);
        if (counterpart.Bytes is null)
            counterpart = counterpart with { Evidence = ObserveMissing(filesystem, counterpartPath, node.VirtualPath, token) };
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
        var index = GetIndex(ParentOf(node.VirtualPath), node.VirtualPath, filesystem, token);
        token.ThrowIfCancellationRequested();
        try
        {
            var quest = DaggerfallQuestFile.Create(EnginePath.FileNameWithoutExtension(node.VirtualPath), text.Bytes,
                program.Bytes, index.Opcodes);
            token.ThrowIfCancellationRequested();
            var view = DaggerfallQuestView.Build(quest, index.References);
            token.ThrowIfCancellationRequested();
            var document = DaggerfallQuestDocument.Build(view, _documentIdentity, _snapshot.Generation);
            token.ThrowIfCancellationRequested();
            return Result(DaggerfallQuestPreparationStatus.Prepared, "Selected quest prepared within preview admission.",
                node.VirtualPath, program.Evidence, text.Evidence, admission, quest, view, document, index.Components);
        }
        catch (InvalidDataException error)
        {
            return Result(DaggerfallQuestPreparationStatus.InvalidInput, error.Message, node.VirtualPath,
                program.Evidence, text.Evidence, admission, components: index.Components);
        }
    }

    private IndexResult GetIndex(string parent, string anchor, IGameFileSystem filesystem, CancellationToken token)
    {
        Lazy<IndexResult>? index;
        lock (_gate)
        {
            _catalog ??= new Lazy<CatalogObservation>(() => Observe(filesystem, anchor, _componentCancellation.Token),
                LazyThreadSafetyMode.ExecutionAndPublication);
            if (!_indexes.TryGetValue(parent, out index) && _indexes.Count < DaggerfallQuestPreviewLimits.NamespaceCount)
            {
                var catalog = _catalog;
                index = new Lazy<IndexResult>(() => BuildIndex(parent, catalog), LazyThreadSafetyMode.ExecutionAndPublication);
                _indexes.Add(parent, index);
            }
        }
        token.ThrowIfCancellationRequested();
        if (index is null)
            return new IndexResult(DaggerfallQuestReferenceIndex.Create(notes: ["Namespace cache budget exhausted."]),
                DaggerfallQbnOpcodes.ForBuild(_build), [Unavailable(parent, "Namespace cache budget exhausted.")]);
        var value = index.Value; // Shared builder uses source/service cancellation, never its first selection's token.
        token.ThrowIfCancellationRequested();
        return value;
    }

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

    private static bool ValidPath(string path) => path.Length > 0 && path[0] is not ('/' or '\\')
        && !path.Any(character => character is ':' or '\0' or '*' or '?' or '<' or '>' or '|' || char.IsControl(character))
        && path.Replace('/', '\\').Split('\\').All(part => part.Length > 0 && part is not ("." or ".."));

    private static bool IsQuestPath(string path) => path.EndsWith(".QBN", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".QRC", StringComparison.OrdinalIgnoreCase);

    private static bool SamePath(string left, string right) => string.Equals(left.Replace('/', '\\'),
        right.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);

    private static string ParentOf(string path) => EnginePath.DirectoryName(path).Replace('/', '\\');
    private static string Join(string parent, string name) => parent.Length == 0 ? name : parent + "\\" + name;

    private static ComponentRead ReadComponent(IGameFileSystem filesystem, string path, int maximumBytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var read = filesystem.TryReadAllBytesBounded(path, maximumBytes);
        token.ThrowIfCancellationRequested();
        if (read is null)
            return new ComponentRead(null, Unavailable(path, "No readable copy within the bounded byte allowance."));
        if (read.Data.Length > maximumBytes || !SamePath(read.Entry.Path, path))
            throw new InvalidDataException("The bounded VFS read returned bytes outside the requested path or allowance.");
        var hash = Convert.ToHexString(SHA256.HashData(read.Data));
        token.ThrowIfCancellationRequested();
        return new ComponentRead(read.Data, new DaggerfallQuestComponent(DaggerfallQuestAvailability.Readable,
            path, read.Entry.Source, read.Entry.Path, read.Data.Length, hash, "Provenance belongs to this actual bounded read.",
            [read.Entry.Source]));
    }

    private static DaggerfallQuestComponent Unavailable(string path, string reason, string? source = null) =>
        new(DaggerfallQuestAvailability.Unavailable, path, source, null, null, null, reason,
            source is null ? [] : [source]);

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

    private sealed record ComponentRead(byte[]? Bytes, DaggerfallQuestComponent Evidence);

    private sealed class Operation
    {
        internal BrowserSourceLoad Load { get; } = new();
        internal TaskCompletionSource<DaggerfallQuestPreview> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
