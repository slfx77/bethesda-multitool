using System.Globalization;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Localization;

/// <summary>Creates portable display catalogs over the application's cached English resources.</summary>
internal static class ApplicationStrings
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Catalogs =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["en-US"] = EnglishResources.All
        };

    /// <summary>Creates a display snapshot without changing process culture or reading resources again.</summary>
    /// <param name="culture">The requested display culture, with English fallback.</param>
    /// <param name="pseudoLocalize">Whether to expand human-facing text for localization checks.</param>
    /// <returns>The immutable-by-contract shared catalog.</returns>
    internal static IStringCatalog Create(CultureInfo culture, bool pseudoLocalize = false)
    {
        return new StringCatalog(Catalogs, culture, pseudoLocalize);
    }
}
