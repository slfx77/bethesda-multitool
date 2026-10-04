namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The tags a tagger derived for one item and the tag families it could not decide (plan section 5.4). A family is
///     undecidable for an item only when the tagger met a summarization marker on a row that family reads; the tags it
///     did derive for that family stay, since each is a fact of the item, and a comparison skips the whole family.
/// </summary>
internal sealed class MeshCensusTagSet
{
    private readonly HashSet<string> _tags = new(StringComparer.Ordinal);
    private readonly HashSet<string> _undecidable = new(StringComparer.Ordinal);

    /// <summary>The tags derived so far.</summary>
    public IReadOnlyCollection<string> Tags => _tags;

    /// <summary>The families marked undecidable so far.</summary>
    public IReadOnlyCollection<string> UndecidableFamilies => _undecidable;

    /// <summary>Adds a tag.</summary>
    /// <param name="tag">The tag text.</param>
    public void Add(string tag)
    {
        ArgumentException.ThrowIfNullOrEmpty(tag);
        _tags.Add(tag);
    }

    /// <summary>True when the tag was derived.</summary>
    /// <param name="tag">The tag text.</param>
    /// <returns>Whether the set holds it.</returns>
    public bool Contains(string tag)
    {
        return _tags.Contains(tag);
    }

    /// <summary>Marks families undecidable for the item.</summary>
    /// <param name="families">The family names (<see cref="MeshCensusTagFamily.Of" /> spells them).</param>
    public void MarkUndecidable(params string[] families)
    {
        ArgumentNullException.ThrowIfNull(families);
        foreach (var family in families)
        {
            ArgumentException.ThrowIfNullOrEmpty(family);
            _undecidable.Add(family);
        }
    }

    /// <summary>The tags in ordinal order.</summary>
    public IReadOnlyList<string> SortedTags()
    {
        return [.. _tags.Order(StringComparer.Ordinal)];
    }

    /// <summary>The undecidable families in ordinal order.</summary>
    public IReadOnlyList<string> SortedUndecidable()
    {
        return [.. _undecidable.Order(StringComparer.Ordinal)];
    }
}
