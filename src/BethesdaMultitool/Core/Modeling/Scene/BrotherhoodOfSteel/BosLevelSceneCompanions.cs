using System.Globalization;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The companion clumps one level read resolves (BoS level plan, slice S4: "companions through the read context's
///     resolver, case-insensitive, for <c>&lt;code&gt;.CLP</c>, <c>&lt;code&gt;_T.CLP</c> and the global clumps"): each
///     name is asked of the read context's <see cref="ModelCompanionResolver" /> once (blocking on it, as the other scene
///     readers do) and kept for the rest of the read as a <see cref="BosLevelSceneCompanionFile" />.
/// </summary>
/// <remarks>
///     Outcomes: exactly one occurrence is opened; none is "not found"; several are "ambiguous" (never an arbitrary pick);
///     a resolver that refuses the name (Shared's default resolver throws <see cref="ArgumentException" /> for anything
///     but a basename, and the reader passes basenames) and an occurrence that cannot be opened are reported with their
///     message. Every outcome but success is kept as a note (<see cref="Notes" />), which the load passes on as a
///     diagnostic. Names are matched without regard to case by the resolvers that serve the BoS trees: the PS2 tree is
///     upper case (<c>DATA/C1/BAR/BAR.CLP</c>) and the Xbox tree lower case (<c>resx/c1/BAR/bar.clp</c>).
/// </remarks>
internal sealed class BosLevelSceneCompanions
{
    private readonly CancellationToken _cancellationToken;
    private readonly ModelReadContext _context;
    private readonly Dictionary<string, BosLevelSceneCompanionFile?> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _notes = [];
    private readonly List<BosLevelSceneCompanionFile> _opened = [];
    private readonly ModelSourceItem _owner;

    /// <summary>Creates the store for one level read.</summary>
    /// <param name="owner">The level <c>.DDF</c> occurrence whose companions are resolved.</param>
    /// <param name="context">The read context (its resolver).</param>
    /// <param name="cancellationToken">Cancels resolution and opens.</param>
    public BosLevelSceneCompanions(ModelSourceItem owner, ModelReadContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(context);
        _owner = owner;
        _context = context;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Why each name that was asked for and did not open did not, in the order asked.</summary>
    public IReadOnlyList<string> Notes => _notes;

    /// <summary>Every companion opened so far, in the order asked.</summary>
    public IReadOnlyList<BosLevelSceneCompanionFile> Opened => _opened;

    /// <summary>Resolves and opens a companion once (see the type remarks).</summary>
    /// <param name="name">The basename.</param>
    /// <returns>The companion, or null when the name does not resolve to exactly one openable occurrence.</returns>
    public BosLevelSceneCompanionFile? TryOpen(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _cancellationToken.ThrowIfCancellationRequested();
        if (!_files.TryGetValue(name, out var file))
        {
            file = Load(name);
            _files[name] = file;
            if (file is not null)
            {
                _opened.Add(file);
            }
        }

        return file;
    }

    private BosLevelSceneCompanionFile? Load(string name)
    {
        var culture = CultureInfo.InvariantCulture;
        IReadOnlyList<ModelSourceItem> found;
        try
        {
            found = _context.CompanionResolver(_owner, name, _cancellationToken).AsTask().GetAwaiter().GetResult();
        }
        catch (ArgumentException error)
        {
            _notes.Add(string.Create(culture, $"{name}: the companion resolver refused the name: {error.Message}"));
            return null;
        }

        _cancellationToken.ThrowIfCancellationRequested();
        if (found.Count == 0)
        {
            _notes.Add(string.Create(culture, $"{name}: not found"));
            return null;
        }

        if (found.Count > 1)
        {
            var candidates = string.Join(", ", found.Take(4).Select(static item => item.Reference.Path));
            _notes.Add(string.Create(culture, $"{name}: ambiguous, {found.Count} candidates ({candidates}); none is used"));
            return null;
        }

        try
        {
            return BosLevelSceneCompanionFile.Open(name, found[0], _cancellationToken);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException or
                                          UnauthorizedAccessException or ArgumentException)
        {
            _notes.Add(string.Create(culture, $"{name}: could not be opened: {error.Message}"));
            return null;
        }
    }
}
