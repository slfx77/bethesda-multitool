using System.Collections;
using Slfx77.Multitool.Core.Records;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     A record's sections built when the Records page first draws them, never when its type is listed: a type of tens
///     of thousands of records (a dump's INFOs) lists at once, as the tree's deferred property build did.
/// </summary>
/// <remarks>A failed build is not kept: the next read builds again, as a reselected tree node did.</remarks>
internal sealed class LazyRecordSections : IReadOnlyList<RecordSection>
{
    private readonly Func<IReadOnlyList<RecordSection>> _build;
    private readonly Lock _gate = new();
    private IReadOnlyList<RecordSection>? _sections;

    /// <summary>Wraps a build of a record's sections.</summary>
    /// <param name="build">Builds the sections; called once, on the first read.</param>
    internal LazyRecordSections(Func<IReadOnlyList<RecordSection>> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        _build = build;
    }

    /// <summary>Whether the sections have been built.</summary>
    internal bool IsBuilt => Volatile.Read(ref _sections) is not null;

    /// <inheritdoc />
    public int Count => Sections.Count;

    /// <inheritdoc />
    public RecordSection this[int index] => Sections[index];

    /// <inheritdoc />
    public IEnumerator<RecordSection> GetEnumerator() => Sections.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private IReadOnlyList<RecordSection> Sections
    {
        get
        {
            if (Volatile.Read(ref _sections) is { } built)
            {
                return built;
            }

            lock (_gate)
            {
                _sections ??= _build();
                return _sections;
            }
        }
    }
}
