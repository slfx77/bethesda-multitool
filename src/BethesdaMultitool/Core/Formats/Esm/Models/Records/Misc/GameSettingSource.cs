namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

/// <summary>
///     One source's complete, unmerged Game Setting (GMST) inventory, named by the caller and placed by the caller
///     in an explicit load order.
/// </summary>
/// <remarks>
///     The caller proves that the inventory is complete and keeps the source alive while the result is used; this
///     type neither discovers omitted records nor infers load order. The records are copied, so later changes to
///     the caller's list do not reach a resolution.
/// </remarks>
public sealed class GameSettingSource : IReflectedEsmModel
{
    /// <summary>Copies one source's GMST records in their original order.</summary>
    /// <param name="name">The source identity shown in reports, for example a plugin file name.</param>
    /// <param name="settings">Every GMST record of that source, unmerged.</param>
    /// <exception cref="ArgumentException">The name is blank or the inventory contains a null record.</exception>
    /// <exception cref="ArgumentNullException">The inventory is null.</exception>
    public GameSettingSource(string name, IEnumerable<GameSettingRecord> settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(settings);
        var copy = settings.ToArray();
        if (copy.Any(static setting => setting is null))
        {
            throw new ArgumentException("A GMST inventory cannot contain a null record.", nameof(settings));
        }

        Name = name;
        Settings = Array.AsReadOnly(copy);
    }

    /// <summary>The caller's source identity.</summary>
    public string Name { get; }

    /// <summary>The copied GMST records, in source order.</summary>
    public IReadOnlyList<GameSettingRecord> Settings { get; }
}
