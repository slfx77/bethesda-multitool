using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.CLI.Shared;

/// <summary>Retains and restores one CLI display context without changing process-wide culture.</summary>
internal sealed class CliTextScope : IDisposable
{
    private readonly CliTextScope? _previous;
    private bool _disposed;

    /// <summary>Adopts the supplied catalog and remembers the enclosing invocation.</summary>
    /// <param name="catalog">The display snapshot retained by this scope.</param>
    /// <exception cref="ArgumentNullException">The catalog is null.</exception>
    internal CliTextScope(IStringCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        Catalog = catalog;
        _previous = CliText.Scope;
        CliText.Scope = this;
    }

    /// <summary>Gets the retained display catalog.</summary>
    internal IStringCatalog Catalog { get; }

    /// <summary>Restores the enclosing scope; repeated disposal has no effect.</summary>
    /// <exception cref="InvalidOperationException">Scopes were disposed out of nesting order.</exception>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (!ReferenceEquals(CliText.Scope, this))
        {
            throw new InvalidOperationException("CLI display scopes must be disposed in nesting order.");
        }

        CliText.Scope = _previous;
        _disposed = true;
    }
}
