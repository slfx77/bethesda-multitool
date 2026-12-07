using System.Security.Cryptography;
using System.Text;

namespace BethesdaMultitool.Core.Ui;

/// <summary>Disk-backed reports shared by Explore and Recovery for the lifetime of the window.</summary>
internal sealed class TemporaryReportCache
{
    internal static TemporaryReportCache Current { get; } = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DirectoryInfo? _root;
    private bool _closed;

    internal static string SourceKey(IEnumerable<string> orderedPaths, string inputType)
    {
        var identity = new StringBuilder(inputType);
        foreach (var path in orderedPaths)
        {
            var file = new FileInfo(path);
            identity.Append('\u0000').Append(OperatingSystem.IsWindows() ? file.FullName.ToUpperInvariant() : file.FullName);
            if (file.Exists)
                identity.Append('\u0000').Append(file.Length).Append('/').Append(file.LastWriteTimeUtc.Ticks);
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity.ToString())));
    }

    internal async Task<FileInfo[]> GetAsync(string key, Func<string, Task> generate, CancellationToken token)
    {
        await _gate.WaitAsync(token);
        try
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            _root ??= Directory.CreateTempSubdirectory("BMT-reports-");
            var completed = new DirectoryInfo(Path.Combine(_root.FullName, key));
            if (!completed.Exists)
            {
                var staging = _root.CreateSubdirectory(Guid.NewGuid().ToString("N"));
                try
                {
                    await generate(staging.FullName);
                    token.ThrowIfCancellationRequested();
                    staging.MoveTo(Path.Combine(_root.FullName, key));
                }
                catch
                {
                    staging.Delete(recursive: true);
                    throw;
                }
            }
            return completed.GetFiles().OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        finally { _gate.Release(); }
    }

    internal async Task CloseAsync()
    {
        await _gate.WaitAsync();
        try
        {
            _closed = true;
            _root?.Delete(recursive: true);
            _root = null;
        }
        finally { _gate.Release(); }
    }
}
